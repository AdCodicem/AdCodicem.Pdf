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

Two pages where Chromium makes one, whole and in the order of the source. The engine draws text alone so far (M12.1, slice 1): no style of the document is
read, so its fonts, colors, margins and frames are missing, its columns follow one another, and each cell of its table is a line. The footer comes at the end of
the text rather than at the foot of the page.

## report-fr

Three pages where Chromium makes four, and the same text in the same order. What is said of `invoice-fr` holds here: no style, no table, no space between paragraphs,
and no page begun where the style asks for one. Lines break elsewhere than in Chromium's, the text being wider at the size HTML starts from.
