import { generate, correction } from "./lib/lean-qr.min.mjs";

const quietZone = 4;
const minimumPixels = 1024;
const maxLogoFraction = 0.20;
const dataTooLong = 4; // Lean QR capacity error.

function generateForLogo(link) {
  try {
    return generate(link, { minCorrectionLevel: correction.H });
  } catch (error) {
    if (error.code !== dataTooLong) throw error;
    return null;
  }
}

function drawLogo(context, logo, modules, cell) {
  // Align the white backing to whole modules and leave one module around the logo.
  const inset = Math.ceil(modules * (1 - maxLogoFraction) / 2);
  const start = (quietZone + inset) * cell;
  const size = (modules - 2 * inset) * cell;
  const logoSize = size - 2 * cell;
  context.fillStyle = "#fff";
  context.fillRect(start, start, size, size);
  context.imageSmoothingQuality = "high";
  context.drawImage(logo, start + cell, start + cell, logoSize, logoSize);
  return logoSize;
}

export function drawQrCode(canvas, link, logo = null) {
  // Only cover modules at level H. Longer links retain the original level M capacity.
  const branded = logo ? generateForLogo(link) : null;
  const qr = branded ?? generate(link, {
    minCorrectionLevel: correction.M,
    maxCorrectionLevel: correction.M
  });

  // Keep the four-module white border and draw every module on whole pixels.
  const modules = qr.size;
  const grid = modules + 2 * quietZone;
  const cell = Math.ceil(minimumPixels / grid);
  const side = grid * cell;
  canvas.width = side;
  canvas.height = side;

  const context = canvas.getContext("2d");
  context.fillStyle = "#fff";
  context.fillRect(0, 0, side, side);
  context.fillStyle = "#000";
  for (let row = 0; row < modules; row++) {
    for (let col = 0; col < modules; col++) {
      if (qr.get(col, row)) {
        context.fillRect((col + quietZone) * cell, (row + quietZone) * cell, cell, cell);
      }
    }
  }

  const logoSize = branded ? drawLogo(context, logo, modules, cell) : 0;
  return { grid, logoSize };
}
