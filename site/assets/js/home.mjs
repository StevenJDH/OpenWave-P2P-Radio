import { checkInvitation, shareLink } from "./share-link.mjs";

const landingPage = new URL("listen/", document.baseURI);
const invitation = document.getElementById("invitation");
const stationName = document.getElementById("station-name");
const output = document.getElementById("share-link");
const copy = document.getElementById("copy");
const testLink = document.getElementById("test-link");
const copyStatus = document.getElementById("copy-status");
const validation = document.getElementById("validation");
const error = document.getElementById("invitation-error");
const networkNote = document.getElementById("network-note");
let validInvitation = "";

function updateLink() {
  output.value = validInvitation ? shareLink(landingPage, validInvitation, stationName.value) : "";
  copy.disabled = !output.value;
  testLink.disabled = !output.value;
  copyStatus.textContent = "";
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

async function copyLink() {
  const link = output.value;
  if (!link) return;
  try {
    await navigator.clipboard.writeText(link);
    if (output.value === link) copyStatus.textContent = "Copied";
  } catch {
    if (output.value !== link) return;
    output.focus();
    output.select();
    copyStatus.textContent = "Copy the selected link manually.";
  }
}

invitation.addEventListener("input", updateInvitation);
stationName.addEventListener("input", updateLink);
copy.addEventListener("click", copyLink);
testLink.addEventListener("click", () => {
  if (output.value) window.open(output.value, "_blank", "noopener,noreferrer");
});
document.getElementById("share").hidden = false;
updateInvitation();
