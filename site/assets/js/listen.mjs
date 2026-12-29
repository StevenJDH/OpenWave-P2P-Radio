import { parseShareFragment } from "./invitation.mjs";

const siteTitle = document.title;
const openLink = document.getElementById("open-application");
const stationName = document.getElementById("station-name");
const status = document.getElementById("launch-status");
let lastAttemptedInvitation = null;

function showInvitation() {
  const share = parseShareFragment(window.location.hash);
  if (share === null) {
    document.title = siteTitle;
    stationName.textContent = "Station invitation unavailable";
    openLink.hidden = true;
    openLink.removeAttribute("href");
    status.textContent = "This link has no valid station invitation. Ask the broadcaster for a new shareable link.";
    return;
  }

  stationName.textContent = share.name;
  document.title = `Listen to ${share.name} | ${siteTitle}`;
  openLink.href = share.invitation;
  openLink.hidden = false;
  status.textContent = "If the application did not open, select the button above. Your browser may ask for permission.";

  // External-protocol launch from a page load may be blocked by browser policy.
  // Try once per invitation; the visible link provides a user-initiated fallback.
  if (lastAttemptedInvitation !== share.invitation) {
    lastAttemptedInvitation = share.invitation;
    window.location.assign(share.invitation);
  }
}

window.addEventListener("hashchange", showInvitation);
showInvitation();
