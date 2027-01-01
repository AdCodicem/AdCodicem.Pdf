// Writes the lines Chromium puts each paragraph of the HTML sources in, for CorpusPaginationTests, which reads them with no browser.
//
//   node tests/corpus/build/chromium_lines.mjs > tests/AdCodicem.Pdf.Html.Tests/Fixtures/chromium-lines.txt
//
// Needs Playwright with its Chromium, and the Liberation fonts. A paragraph starts with `-- ` and the width of the block it is in, in CSS pixels, or `fit` where the
// block is as wide as its text; each of its lines follows, white space collapsed.

import { execFileSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const { chromium } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_MODULE ?? join(execFileSync('npm', ['root', '-g'], { encoding: 'utf8' }).trim(), 'playwright'));
const sources = join(dirname(fileURLToPath(import.meta.url)), '..', 'sources');

// The width an A4 page leaves between the margins each source gives it.
const widths = { 'contract-fr.html': '170mm', 'invoice-fr.html': '178mm', 'report-fr.html': '174mm' };

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 674, height: 1000 } });
await page.emulateMedia({ media: 'print' });

const out = [`# Chromium ${browser.version()}`];

for (const [name, width] of Object.entries(widths)) {
  await page.goto(pathToFileURL(join(sources, name)).href);
  await page.addStyleTag({ content: `html { width: ${width} } body { margin: 0 }` });
  out.push(`== ${name}`);
  out.push(...await page.evaluate(() => {
    const said = [];
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    let block = null;
    let top = 0;

    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      let around = node.parentElement;

      while (getComputedStyle(around).display === 'inline') {
        around = around.parentElement;
      }

      for (let at = 0; at < node.length; at++) {
        const range = document.createRange();
        range.setStart(node, at);
        range.setEnd(node, at + 1);
        const box = [...range.getClientRects()].findLast(one => one.width > 0);

        if (!box) {
          continue;
        }

        if (around !== block) {
          const style = getComputedStyle(around);
          const inside = around.getBoundingClientRect().width - ['paddingLeft', 'paddingRight', 'borderLeftWidth', 'borderRightWidth'].reduce((sum, edge) => sum + parseFloat(style[edge]), 0);

          // The blocks of the invoice's header are as wide as their text, which each of us measures with its own rounding of a font's size.
          said.push(around.closest('header') ? '-- fit' : `-- ${+inside.toFixed(6)}`, '');
          block = around;
        } else if (Math.abs(box.bottom - top) > 4) {
          said.push('');
        }

        top = box.bottom;
        said[said.length - 1] += /\s/.test(node.data[at]) && node.data[at] !== '\u00A0' ? ' ' : node.data[at];
      }
    }

    return said.map(line => line.trimEnd());
  }));
}

await browser.close();
console.log(out.join('\n'));
