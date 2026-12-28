import test from "node:test";
import assert from "node:assert/strict";
import { parseShareFragment } from "../assets/js/invitation.mjs";
import { drawQrCode } from "../assets/js/qr-code.mjs";
import { checkInvitation, shareLink } from "../assets/js/share-link.mjs";

const landing = new URL("listen/", "https://example.org/OpenWave-P2P-Radio/");
const id = "ffd69a66-0547-d43b-e30d-627cfd64872e";
const key = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEK9CRKrcNglnCqlqGbHm7AW-B7Vc7yDXGm-bkYcJb1Jv1kQshQQlIsNwMMTPM13fpyibt2joWlqJbw2iiry43AA";
const invitation = `openwave://join/${id}?host=radio.example&port=43120&pub=${key}`;

test("creates a link the listener can open with the original invitation and display name", async () => {
  assert.deepEqual(await checkInvitation(invitation), { note: "" });
  const name = "Rock & Roll #1 (live) + Café";
  const link = shareLink(landing, invitation, name);
  assert.equal(link, `${landing}#invite=${encodeURIComponent(invitation)}&name=Rock%20%26%20Roll%20%231%20%28live%29%20%2B%20Caf%C3%A9`);
  assert.deepEqual(parseShareFragment(new URL(link).hash), { invitation, name });
});

test("uses the listener's default name when the optional field is blank", () => {
  const link = shareLink(landing, invitation, "  ");
  assert.equal(link, `${landing}#invite=${encodeURIComponent(invitation)}`);
  assert.equal(parseShareFragment(new URL(link).hash).name, "My OpenWave Station");
});

test("keeps a four-module white border and whole pixels for short and long QR links", t => {
  for (const name of ["", "音".repeat(80)]) {
    const fills = [];
    const context = {
      fillRect(x, y, width, height) {
        fills.push({ color: this.fillStyle, x, y, width, height });
      }
    };
    const canvas = { getContext: () => context, style: { setProperty: t.mock.fn() } };
    drawQrCode(canvas, shareLink(landing, invitation, name));

    assert.ok(canvas.width >= 1024);
    assert.equal(canvas.height, canvas.width);
    const [background, ...modules] = fills;
    assert.deepEqual(background, { color: "#fff", x: 0, y: 0, width: canvas.width, height: canvas.height });
    const cell = modules[0].width;
    assert.ok(Number.isInteger(cell) && cell > 0);
    const border = 4 * cell;
    const last = canvas.width - border - cell;
    assert.ok(modules.some(({ x, y }) => x === border && y === border));
    for (const { color, x, y, width, height } of modules) {
      assert.equal(color, "#000");
      assert.equal(width, cell);
      assert.equal(height, cell);
      assert.ok(x % cell === 0 && x >= border && x <= last);
      assert.ok(y % cell === 0 && y >= border && y <= last);
    }
  }
});

test("keeps local invitations usable and warns about reachability", async () => {
  const lan = invitation.replace("radio.example", "192.168.1.7");
  assert.match((await checkInvitation(lan)).note, /private address/);
  assert.match((await checkInvitation(lan.replace("192.168.1.7", "localhost"))).note, /device/);
  assert.equal(parseShareFragment(new URL(shareLink(landing, lan, "")).hash).invitation, lan);
});

test("rejects malformed, ambiguous or already wrapped invitations", async () => {
  for (const candidate of ["", shareLink(landing, invitation, "Example"),
    invitation.replace(id, "bad-id"), invitation.replace("43120", "65536"),
    invitation.replace("radio.example", "256.0.0.1"), invitation.replace("radio.example", "bad..example"),
    invitation.replace("join/", "join/other/../"), `${invitation}&port=9000`, `${invitation}#test`]) {
    assert.ok((await checkInvitation(candidate)).error, candidate);
  }
});

test("rejects a malformed public key or one belonging to a different station", async () => {
  const invalid = invitation.replace(key, "A".repeat(122));
  assert.match((await checkInvitation(invalid)).error, /public key/);
  const mismatch = invitation.replace("ffd69a66", "afd69a66");
  assert.match((await checkInvitation(mismatch)).error, /does not match/);
});
