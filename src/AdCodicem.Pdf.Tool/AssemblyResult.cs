using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>What a verb that writes an assembly reports of it: the plan, the size of the file written and the service's report.</summary>
internal sealed record AssemblyResult(IPdfAssemblyPlan Plan, long BytesWritten, PdfOperationReport Report);
