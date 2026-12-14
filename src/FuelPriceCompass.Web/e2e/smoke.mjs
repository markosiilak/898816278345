// Browser smoke test: every page at three widths, checked for horizontal scroll, JavaScript errors and
// console errors. Uses an installed Chrome through playwright-core, so no browser download is needed.
//
// Usage (from src/FuelPriceCompass.Web, with the API on :5080 and Vite on :7100 running):
//   npm run e2e
// Environment: BASE_URL, CHROME_PATH and SHOTS_DIR override the defaults.

import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

const BASE = process.env.BASE_URL ?? 'http://localhost:7100';
const CHROME = process.env.CHROME_PATH ?? '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const SHOTS = process.env.SHOTS_DIR ?? join(fileURLToPath(new URL('.', import.meta.url)), 'screenshots');

const VIEWPORTS = [
  { name: 'phone', width: 375 },
  { name: 'tablet', width: 768 },
  { name: 'desktop', width: 1280 },
];

// The landing page carousel overflows on purpose: its slides are clipped by the Embla container.
const PAGES = [
  { name: 'home', path: '/', allowOverflow: true },
  { name: 'prices', path: '/prices' },
  { name: 'demand', path: '/demand' },
  { name: 'electricity', path: '/electricity' },
  { name: 'notfound', path: '/nope' },
];

const browser = await chromium.launch({ executablePath: CHROME, headless: true });
mkdirSync(SHOTS, { recursive: true });

const failures = [];
for (const vp of VIEWPORTS) {
  for (const pg of PAGES) {
    const page = await browser.newPage({ viewport: { width: vp.width, height: 900 } });
    const errors = [];
    page.on('pageerror', (e) => errors.push(`pageerror: ${e.message}`));
    page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));

    await page.goto(BASE + pg.path, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);

    const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
    if (!pg.allowOverflow && scrollWidth > vp.width) {
      failures.push(`${vp.name} ${pg.name}: horizontal scroll (${scrollWidth}px)`);
    }
    if (errors.length) failures.push(`${vp.name} ${pg.name}: ${errors.slice(0, 2).join(' | ')}`);

    await page.screenshot({ path: join(SHOTS, `${vp.name}-${pg.name}.png`), fullPage: true });
    await page.close();
  }
}
await browser.close();

if (failures.length) {
  console.error('Smoke test failed:\n' + failures.join('\n'));
  process.exit(1);
}
console.log(`Smoke test passed: ${VIEWPORTS.length} widths x ${PAGES.length} pages. Screenshots in ${SHOTS}`);
