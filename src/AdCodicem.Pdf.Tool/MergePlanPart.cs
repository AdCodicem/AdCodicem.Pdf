using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>A part a merge plan names: its file, the pages it gives — null for all —, and its options but the pages.</summary>
internal sealed record MergePlanPart(string Path, PageRanges? Pages, PdfAssemblyPartOptions Options);
