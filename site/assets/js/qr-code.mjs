import { generate, correction } from "./lib/lean-qr.min.mjs";

const quietZone = 4;
const minimumPixels = 1024;

export function drawQrCode(canvas, link) {
  const qr = generate(link, {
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
  canvas.style.setProperty("--qr-grid", `${grid}px`);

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
}
