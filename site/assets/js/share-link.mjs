import { parseShareFragment } from "./invitation.mjs";

function validHost(host) {
  if (/^[0-9.]+$/.test(host)) {
    const octets = host.split(".");
    return octets.length === 4 && octets.every(part => /^(0|[1-9]\d{0,2})$/.test(part) && Number(part) <= 255);
  }
  return host.replace(/\.$/, "").split(".").every(label =>
    /^[\p{L}\p{N}](?:[\p{L}\p{N}-]{0,61}[\p{L}\p{N}])?$/u.test(label));
}

async function matchesStation(id, publicKey) {
  // Match the desktop app's canonical P-256 key and the first 16 bytes of its SHA-256 fingerprint.
  const bytes = Uint8Array.from(atob(publicKey.replaceAll("-", "+").replaceAll("_", "/")), c => c.charCodeAt(0));
  const key = await crypto.subtle.importKey("spki", bytes, { name: "ECDSA", namedCurve: "P-256" }, true, ["verify"]);
  const canonical = new Uint8Array(await crypto.subtle.exportKey("spki", key));
  const encoded = btoa(String.fromCharCode(...canonical)).replaceAll("+", "-").replaceAll("/", "_").replace(/=+$/, "");
  if (encoded !== publicKey) return false;

  const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
  const prefix = Array.from(digest.subarray(0, 16), byte => byte.toString(16).padStart(2, "0")).join("");
  return prefix === id.replaceAll("-", "").toLowerCase();
}

export async function checkInvitation(invitation) {
  if (!/^openwave:\/\/join\//i.test(invitation)) {
    return { error: "Paste an OpenWave invitation starting with openwave://join/." };
  }
  if (invitation.length > 4096 || /[\s#\p{Cs}]/u.test(invitation) ||
      !parseShareFragment(`#invite=${encodeURIComponent(invitation)}`)) {
    return { error: "Check the station ID, host, port (1–65535) and public key." };
  }

  const url = new URL(invitation);
  const host = url.searchParams.get("host");
  if (invitation.split("?")[0].toLowerCase() !== `openwave://join${url.pathname.toLowerCase()}` ||
      !url.search.slice(1).split("&").every(pair => /^(host|port|pub)=/.test(pair)) || !validHost(host)) {
    return { error: "Check the invitation URL and station address." };
  }
  if (!globalThis.crypto?.subtle) {
    return { error: "Open this page over HTTPS to check the station key." };
  }
  try {
    if (!await matchesStation(url.pathname.slice(1), url.searchParams.get("pub"))) {
      return { error: "The public key does not match the station ID. Request a new invitation." };
    }
  } catch {
    return { error: "The station public key is invalid. Copy the full invitation again." };
  }

  return { note: networkNoteFor(host) };
}

function networkNoteFor(host) {
  const ipv4 = /^[0-9.]+$/.test(host);
  if (/^localhost\.?$/i.test(host) || (ipv4 && host.startsWith("127."))) {
    return "This address only works on the broadcaster’s device.";
  }
  if (ipv4 && /^(?:10\.|192\.168\.|172\.(?:1[6-9]|2\d|3[01])\.|169\.254\.)/.test(host)) {
    return "This station uses a private address. Listeners need access to its network.";
  }
  return "";
}

function escapeComponent(value) {
  // Match Uri.EscapeDataString in the desktop app, including spaces and punctuation.
  return encodeURIComponent(value).replace(/[!'()*]/g, c => `%${c.charCodeAt(0).toString(16).toUpperCase()}`);
}

export function shareLink(landingPage, invitation, name) {
  const fragment = `#invite=${escapeComponent(invitation)}`;
  const displayName = name.trim();
  return displayName ? `${landingPage}${fragment}&name=${escapeComponent(displayName)}` : `${landingPage}${fragment}`;
}
