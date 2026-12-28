// A share link is untrusted input. Only allow the existing OpenWave join URL shape.
// This is an early browser-side check; the desktop app performs authoritative validation.
const stationIdPattern = /^\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const publicKeyPattern = /^[A-Za-z0-9_-]{40,700}$/;

export function parseShareFragment(fragment) {
  if (typeof fragment !== "string" || fragment.length > 8192) return null;

  const options = new URLSearchParams(fragment.replace(/^#/, ""));
  const values = options.getAll("invite");
  if (values.length !== 1 || !values[0] || values[0].length > 4096) return null;

  const invitation = values[0];
  if (/[\u0000-\u001F\u007F]/.test(invitation)) return null;

  let parsed;
  try { parsed = new URL(invitation); }
  catch { return null; }

  if (parsed.protocol !== "openwave:" || parsed.hostname !== "join" ||
      parsed.username || parsed.password || parsed.port || parsed.hash ||
      !stationIdPattern.test(parsed.pathname)) return null;

  const parameters = [...parsed.searchParams.keys()];
  if (parameters.length !== 3 || new Set(parameters).size !== 3 ||
      !["host", "port", "pub"].every(key => parsed.searchParams.has(key))) return null;

  const host = parsed.searchParams.get("host");
  const port = parsed.searchParams.get("port");
  const publicKey = parsed.searchParams.get("pub");
  if (!host || host.length > 253 || /\s/.test(host) ||
      !port || !/^[0-9]{1,5}$/.test(port) || Number(port) < 1 || Number(port) > 65535 ||
      !publicKey || !publicKeyPattern.test(publicKey)) return null;

  const rawName = options.get("name");
  const name = rawName && rawName.length <= 80 && !/[\u0000-\u001F\u007F]/.test(rawName)
    ? rawName.trim() : "";
  return { invitation, name: name || "My OpenWave Station" };
}
