import { checkInvitation, shareLink } from "./share-link.mjs";

const landingPage = new URL("listen/", document.baseURI);
const invitation = document.getElementById("invitation");
const paste = document.getElementById("paste");
const stationName = document.getElementById("station-name");
const output = document.getElementById("share-link");
const qrButton = document.getElementById("show-qr");
const qrDialog = document.getElementById("qr-dialog");
const qrPreview = document.getElementById("qr-preview");
const qrImage = document.getElementById("qr-image");
const qrLogo = document.getElementById("qr-logo");
const qrDownload = document.getElementById("qr-download");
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
  qrButton.disabled = !output.value;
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

async function pasteInvitation() {
  if (paste.ariaDisabled === "true") return;

  const previous = invitation.value;
  paste.ariaDisabled = "true";
  let text;
  try {
    text = (await navigator.clipboard.readText()).trim();
  } catch (failure) {
    // Dismissing the browser's Paste prompt can look like a permission denial.
    if (failure?.name === "NotAllowedError" || failure?.name === "AbortError") return;
    text = null;
  } finally {
    paste.ariaDisabled = "false";
  }

  // Keep any edits made while the browser requested clipboard access.
  if (invitation.value !== previous) return;
  if (!text) {
    invitation.focus();
    invitation.select();
    error.textContent = text === null
      ? "Clipboard access unavailable. Paste the invitation manually."
      : "The clipboard contains no text. Paste the invitation manually.";
    return;
  }

  invitation.value = text;
  await updateInvitation();
}

async function getQrLogo() {
  if (!qrLogo) return null;

  try {
    await qrLogo.decode();
    return qrLogo;
  } catch {
    // Keep the unbranded code available if the image cannot be loaded.
    return null;
  }
}

async function showQrCode() {
  const url = output.value;
  if (!url || qrDialog.open) return;

  clearLinkFeedback();
  try {
    const [{ drawQrCode }, logo] = await Promise.all([import("./qr-code.mjs"), getQrLogo()]);
    // The invitation or station name may have changed while the module and logo loaded.
    if (url !== output.value || qrDialog.open) return;

    const { grid, logoSize } = drawQrCode(qrImage, url, logo);
    qrPreview.style.setProperty("--qr-grid", `${grid}px`);
    if (qrLogo) {
      qrLogo.hidden = logoSize === 0;
      qrLogo.style.width = `${100 * logoSize / qrImage.width}%`;
    }
    qrDownload.href = qrImage.toDataURL("image/png");
    qrDownload.download = "openwave-station-qr.png";
    document.getElementById("qr-station").textContent = stationName.value.trim() || stationName.placeholder;
    document.getElementById("qr-note").textContent = networkNote.textContent;
    qrDialog.showModal();
  } catch {
    if (url === output.value) linkError.textContent = "Could not create a QR code. You can still copy the shareable link.";
  }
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

qrButton.hidden = typeof qrDialog.showModal !== "function";
nativeShare.hidden = !window.isSecureContext || typeof navigator.share !== "function";
invitation.addEventListener("input", updateInvitation);
paste.addEventListener("click", pasteInvitation);
stationName.addEventListener("input", updateLink);
qrButton.addEventListener("click", showQrCode);
document.getElementById("qr-close").addEventListener("click", () => qrDialog.close());
qrDialog.addEventListener("click", event => {
  if (event.target === qrDialog) qrDialog.close();
});
qrDialog.addEventListener("close", () => {
  if (qrDialog.open) return;
  qrDownload.removeAttribute("download");
  qrDownload.removeAttribute("href");
  qrImage.width = 0;
});
nativeShare.addEventListener("click", shareStation);
copy.addEventListener("click", copyLink);
testLink.addEventListener("click", () => {
  if (output.value) window.open(output.value, "_blank", "noopener,noreferrer");
});
document.getElementById("share").hidden = false;
updateInvitation();
