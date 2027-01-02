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

One page, as Chromium makes. Its colors, its frames, its margins and its sizes are those of the stylesheet, and its two tables are Chromium's, each text, line and background within a point, but that they are lower on
the page. What differs is what is laid out as blocks until the engine has it, and is reported: the head and the two parties, in flexible boxes, are one under the other, which is what puts the rest lower. The
footer, whose position is fixed, is 8 CSS pixels to the left of where Chromium has it: its style does not say how far from the left it is, which
[#1573](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1573) is for.

## report-fr

Four pages, as Chromium makes. The first three are Chromium's, line for line, with the same frame, colors and page ends, the table of the third within a point. The annex starts a page, as the style asks; its two
columns are one, in which its text is justified, and are reported. The links of the summary are in their color, and lead nowhere yet.
