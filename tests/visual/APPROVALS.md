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

## invoice-fr

One page, as Chromium makes, whole and in the order of the source, in the fonts and at the sizes its stylesheet gives. The engine draws text alone so far (M12.1): the
frames, the lines and the backgrounds are missing, its columns follow one another, and each cell of its table is a line, until the layout has them. No space is left
between blocks, no text is turned into capitals or spaced out, and the footer comes at the end of the text rather than at the foot of the page. The text is black: the
head of the table is white on a background that is not drawn yet, and would not be seen.

## report-fr

Three pages where Chromium makes four, and the same text in the same order, in the fonts and at the sizes of its stylesheet, so that most of its lines break where
Chromium's do. What is said of `invoice-fr` holds here: no color, no frame, no table, no column in the annex, and no space between lines and paragraphs but that of the font, which
is why it is shorter. No page begins where the style asks for one.
