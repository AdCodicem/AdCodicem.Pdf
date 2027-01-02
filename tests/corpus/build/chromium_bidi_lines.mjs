// Writes where Chromium puts each letter of some lines whose text is not all read one way, or is spread to fill them, for BidiPlaceTests, which reads them with no browser.
//
//   node tests/corpus/build/chromium_bidi_lines.mjs tests/AdCodicem.Pdf.Html.Tests/Fixtures/chromium-bidi-lines.txt
//
// Needs Playwright with its Chromium, and the Liberation fonts; the letters of Arabic are those of tests/fonts/NotoSansArabic-Sample.ttf. The file is read and
// written again: each `-- ` is the body of a document, kept as it is, and after it come its letters, one a line with its left and its top, in CSS pixels, then the
// boxes of its elements that have an id, one for each part of a line they are on: `#`, the id, the left and the width.

import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join } from 'node:path';

const { chromium } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_MODULE ?? join(execFileSync('npm', ['root', '-g'], { encoding: 'utf8' }).trim(), 'playwright'));
const [file] = process.argv.slice(2);
const arabic = readFileSync(new URL('../../fonts/NotoSansArabic-Sample.ttf', import.meta.url)).toString('base64');
const head = `<!doctype html><style>@font-face { font-family: 'Noto Sans Arabic'; src: url(data:font/ttf;base64,${arabic}) }
  html { line-height: 1.25; font-family: 'Liberation Serif', 'Noto Sans Arabic' }</style><body style="margin: 0">`;
const bodies = readFileSync(file, 'utf8').split('\n').filter(line => line.startsWith('-- '));
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 800, height: 1000 } });
const out = [`# Chromium ${browser.version()}`];

for (const body of bodies) {
  await page.setContent(head + body.slice(3).replaceAll('\\n', '\n').replaceAll('\\t', '\t'));
  await page.evaluate(() => document.fonts.ready);
  out.push(body, ...await page.evaluate(() => {
    const [letters, boxes] = [[], []];
    const round = number => +number.toFixed(2);
    const nodes = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);

    while (nodes.nextNode()) {
      const node = nodes.currentNode;

      if (node.id) {
        boxes.push(...[...node.getClientRects()].map(box => `#${node.id} ${round(box.left)} ${round(box.width)}`));
      }

      for (let at = 0; at < (node.length ?? 0); at++) {
        const range = document.createRange();
        range.setStart(node, at);
        range.setEnd(node, at + 1);
        const [box] = range.getClientRects();

        // What has no width is a part of the letter before, or is not drawn.
        if (box?.width > 0 && node.data[at].trim()) {
          letters.push(`${node.data[at]} ${round(box.left)} ${round(box.top)}`);
        }
      }
    }

    return [...letters, ...boxes];
  }));
}

await browser.close();
writeFileSync(file, `${out.join('\n')}\n`);
