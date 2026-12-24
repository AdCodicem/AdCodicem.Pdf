using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The assembly service as the verbs run it: what stops it turned into the exit code's exception, its output written whole or not at all.</summary>
internal static class AssemblerExtensions
{
    extension(IPdfAssembler assembler)
    {
        /// <summary>Analyzes <paramref name="parts"/>.</summary>
        /// <exception cref="ToolInputException">A part cannot be read.</exception>
        public IPdfAssemblyPlan AnalyzeParts(IReadOnlyList<PdfAssemblyPart> parts, CancellationToken cancellationToken)
        {
            try
            {
                return assembler.Analyze(parts, cancellationToken: cancellationToken);
            }
            catch (PdfEncryptedException exception)
            {
                throw new ToolInputException($"{exception.Message} A part cannot be encrypted until M16.", exception);
            }
            // A part its signature policy refuses is refused by the plan, before a byte is written: the refusal's own exit code.
            catch (Exception exception) when (exception is (PdfException and not PdfSignatureInvalidationException) or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw new ToolInputException(exception is PdfException library ? ToolApplication.ForTheTool(library) : exception.Message, exception);
            }
        }

        /// <summary>
        /// Writes the document <paramref name="plan"/> makes to a file beside <paramref name="output"/>, moved into its place once
        /// whole.
        /// </summary>
        /// <exception cref="ToolOutputException">The file cannot be written; <paramref name="output"/> is left as it was.</exception>
        public AssemblyResult WriteFile(IPdfAssemblyPlan plan, string output, CancellationToken cancellationToken) =>
            new OutputFile(output, beside: true).Write(stream =>
            {
                var report = assembler.Write(plan, stream, cancellationToken: cancellationToken);
                return new AssemblyResult(plan, stream.Length, report);
            });
    }
}
