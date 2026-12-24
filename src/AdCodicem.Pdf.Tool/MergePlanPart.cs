using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>A part a merge plan names: its file and its options, the pages it gives among them.</summary>
internal sealed record MergePlanPart(string Path, PdfAssemblyPartOptions Options);
