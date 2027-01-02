# Approved renderings

A directory here holds the pages of one document as they were approved, `page-NNN.png`, drawn by MuPDF at 150 dpi in the referees' container. `VisualReferenceTests` draws
each document again and fails where a page differs from its reference by more than the regression threshold, which `pymupdf_referee.py` states.

A reference is written on request only, and reviewed as code is:

1. Run the class for the documents meant to change, by name, or `all`:

   ```bash
   ADCODICEM_APPROVE_VISUAL=invoice-fr,report-fr dotnet test --project tests/AdCodicem.Pdf.IntegrationTests/AdCodicem.Pdf.IntegrationTests.csproj \
     -c Release -- --filter-class '*.VisualReferenceTests'
   ```

2. Look at `artifacts/visual/<document>/page-NNN.png`: our page, the one approved until then, where they differ, and Chromium's and LibreOffice's
   renderings of the same source where the corpus has them. In CI the same reports are the `visual-report` artifact of a run that fails on a page, or of
   a pull request that changes a reference.
3. Say in the document's section below what differs from Chromium's rendering, and why it is right that it does.

## contract-fr

Two pages, as Chromium makes, which end at the same place, and every line of the text, which is justified, has the words Chromium's has, each within a point of where Chromium puts
it. The two signatures are in a flexible box, which is laid out as blocks until the engine has them, and is reported: one is under the other instead of beside it.

## invoice-fr

Two pages where Chromium makes one. Its colors, its frames, its margins and its sizes are those of the stylesheet, and the texts that no table nor flexible box holds are where Chromium has them. What differs
is what is laid out as blocks until the engine has it, each reported once: the head and the two parties, in flexible boxes, are one under the other; each cell of the two tables is a block as wide
as its table, aligned as the stylesheet says, with its line under it, which is why there is a second page. The footer, whose position is fixed, is at the foot of both pages, 8 CSS pixels to the left of
where Chromium has it: its style does not say how far from the left it is, which [#1573](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1573) is for.

## report-fr

Six pages where Chromium makes four. The first two are Chromium's, line for line, with the same frame, colors and page end, and the third starts with the same heading and paragraph. Its table is then laid out as blocks, a cell
under the other, over the rest of that page and two more. The annex starts a page, as the style asks; its two columns are one, in which its text is justified. The table and the columns are
reported. The links of the summary are in their color, and lead nowhere yet.
