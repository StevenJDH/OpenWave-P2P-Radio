import { checkInvitation, shareLink } from "./share-link.mjs";

const landingPage = new URL("listen/", document.baseURI);
const invitation = document.getElementById("invitation");
const stationName = document.getElementById("station-name");
const output = document.getElementById("share-link");
const nativeShare = document.getElementById("native-share");
const copy = document.getElementById("copy");
const testLink = document.getElementById("test-link");
const copyStatus = document.getElementById("copy-status");
const validation = document.getElementById("validation");
const error = document.getElementById("invitation-error");
const linkError = document.getElementById("link-error");
const networkNote = document.getElementById("network-note");
let validInvitation = "";
let sharing = false;

function clearLinkFeedback() {
  copyStatus.textContent = "";
  linkError.textContent = "";
}

function updateLink() {
  output.value = validInvitation ? shareLink(landingPage, validInvitation, stationName.value) : "";
  nativeShare.disabled = nativeShare.hidden || !output.value || sharing;
  copy.disabled = !output.value;
  testLink.disabled = !output.value;
  clearLinkFeedback();
}

async function updateInvitation() {
  validInvitation = "";
  updateLink();
  const value = invitation.value.trim();
  invitation.removeAttribute("aria-invalid");
  error.textContent = "";
  networkNote.textContent = "";
  validation.textContent = "";
  if (!value) return;

  const result = await checkInvitation(value);
  if (invitation.value.trim() !== value) return;
  if (result.error) {
    invitation.setAttribute("aria-invalid", "true");
    error.textContent = result.error;
    return;
  }

  validInvitation = value;
  validation.textContent = "Valid invitation";
  networkNote.textContent = result.note;
  updateLink();
}

async function shareStation() {
  const url = output.value;
  if (!url || sharing || nativeShare.hidden) return;

  clearLinkFeedback();
  const data = { title: document.title, url };
  sharing = true;
  nativeShare.disabled = true;
  try {
    if (navigator.canShare?.(data) !== false) {
      await navigator.share(data);
      return;
    }
  } catch (failure) {
    if (failure?.name === "AbortError") return;
  } finally {
    sharing = false;
    nativeShare.disabled = !output.value;
  }

  if (output.value === url) linkError.textContent = "Sharing is unavailable. Use Copy instead.";
}

async function copyLink() {
  const link = output.value;
  if (!link) return;
  clearLinkFeedback();
  try {
    await navigator.clipboard.writeText(link);
    if (output.value === link) copyStatus.textContent = "Copied";
  } catch {
    if (output.value !== link) return;
    output.focus();
    output.select();
    linkError.textContent = "Copy the selected link manually.";
  }
}

nativeShare.hidden = !window.isSecureContext || typeof navigator.share !== "function";
invitation.addEventListener("input", updateInvitation);
stationName.addEventListener("input", updateLink);
nativeShare.addEventListener("click", shareStation);
copy.addEventListener("click", copyLink);
testLink.addEventListener("click", () => {
  if (output.value) window.open(output.value, "_blank", "noopener,noreferrer");
});
document.getElementById("share").hidden = false;
updateInvitation();
