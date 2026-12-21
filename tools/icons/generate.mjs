// Regenerates src/Assets/*.png from tools/icons/logo.svg (the Mani logo, https://manicli.com/img/logo.svg).
// The logo is dark + red, so it is drawn on a light rounded plate to stay visible in dark themes.
//
//   cd tools/icons && npm i --no-save @resvg/resvg-js && node generate.mjs
import { Resvg } from '@resvg/resvg-js';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const assets = path.resolve(here, '../../src/Assets');
const logo = fs.readFileSync(path.join(here, 'logo.svg'));
const logoUri = `data:image/svg+xml;base64,${logo.toString('base64')}`;
const LOGO_RATIO = 65.616669 / 56.797222;

const PLATE = '#F4F4F5';

// name, width, height, plate size as a fraction of min(width, height), logo size as a fraction of the plate
const targets = [
  ['StoreLogo.png', 128, 128, 1.0, 0.78],
  ['Square44x44Logo.scale-200.png', 88, 88, 1.0, 0.78],
  ['Square44x44Logo.targetsize-24_altform-unplated.png', 88, 88, 1.0, 0.78],
  ['LockScreenLogo.scale-200.png', 88, 88, 1.0, 0.78],
  ['Square150x150Logo.scale-200.png', 300, 300, 0.86, 0.74],
  ['Wide310x150Logo.scale-200.png', 620, 300, 0.86, 0.74],
  ['SplashScreen.scale-200.png', 1240, 600, 0.72, 0.74],
];

for (const [name, w, h, plateFrac, logoFrac] of targets) {
  const plate = Math.round(Math.min(w, h) * plateFrac);
  const px = (w - plate) / 2;
  const py = (h - plate) / 2;
  const radius = Math.round(plate * 0.22);
  const lw = plate * logoFrac;
  const lh = lw / LOGO_RATIO;
  const lx = px + (plate - lw) / 2;
  const ly = py + (plate - lh) / 2;

  const svg = `<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">
  <rect x="${px}" y="${py}" width="${plate}" height="${plate}" rx="${radius}" fill="${PLATE}"/>
  <image x="${lx}" y="${ly}" width="${lw}" height="${lh}" xlink:href="${logoUri}"/>
</svg>`;

  const png = new Resvg(svg, { fitTo: { mode: 'original' } }).render().asPng();
  fs.writeFileSync(path.join(assets, name), png);
  console.log(`${name} ${w}x${h}`);
}
