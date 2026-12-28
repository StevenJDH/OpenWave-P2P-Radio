import test from "node:test";
import assert from "node:assert/strict";
import { parseShareFragment } from "../assets/js/invitation.mjs";

const invitation = "openwave://join/550e8400-e29b-41d4-a716-446655440000?host=radio.example&port=43120&pub=" + "A".repeat(120);
const fragment = "#invite=" + encodeURIComponent(invitation);

test("accepts a valid encoded invitation without a name", () => {
  assert.deepEqual(parseShareFragment(fragment), { invitation, name: "My OpenWave Station" });
});

test("accepts and preserves a safely encoded station name", () => {
  const result = parseShareFragment(fragment + "&name=" + encodeURIComponent("Jazz & Blues"));
  assert.equal(result?.name, "Jazz & Blues");
});

test("rejects missing and malformed invitations", () => {
  for (const candidate of ["", "#invite=", "#invite=not-a-url", "#invite=javascript%3Aalert(1)",
    "#invite=" + encodeURIComponent("https://example.com"),
    "#invite=" + encodeURIComponent(invitation.replace("join/", "other/")),
    "#invite=" + encodeURIComponent(invitation.replace("43120", "0")),
    "#invite=" + encodeURIComponent(invitation.replace("radio.example", "bad host")),
    fragment + "&invite=" + encodeURIComponent(invitation)]) {
    assert.equal(parseShareFragment(candidate), null, candidate);
  }
});

test("rejects duplicate invitation parameters", () => {
  assert.equal(parseShareFragment("#invite=" + encodeURIComponent(invitation + "&port=43121")), null);
});

test("rejects extra URL paths and fragments", () => {
  assert.equal(parseShareFragment("#invite=" + encodeURIComponent(invitation.replace("?host", "/extra?host"))), null);
  assert.equal(parseShareFragment("#invite=" + encodeURIComponent(invitation + "#extra")), null);
});

test("drops unsafe display names while retaining the invitation", () => {
  const unsafeName = encodeURIComponent("Bad\nname");
  assert.equal(parseShareFragment(`${fragment}&name=${unsafeName}`)?.name, "My OpenWave Station");
});
