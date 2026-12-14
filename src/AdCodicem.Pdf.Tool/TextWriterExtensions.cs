using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The text more than one verb writes.</summary>
internal static class TextWriterExtensions
{
    extension(TextWriter writer)
    {
        /// <summary>
        /// Writes how many entries of an operation's report carry each code, one line a code in the order the codes come:
        /// a removal or an assembly reports each reference it dropped, hundreds on a long document, which the JSON lists.
        /// </summary>
        public void WriteCountsByCode(PdfOperationReport report)
        {
            var codes = new List<PdfOperationCode>();
            var counts = new Dictionary<PdfOperationCode, int>();

            foreach (var entry in report.Entries)
            {
                if (counts.TryGetValue(entry.Code, out var count))
                {
                    counts[entry.Code] = count + 1;
                }
                else
                {
                    codes.Add(entry.Code);
                    counts.Add(entry.Code, 1);
                }
            }

            foreach (var code in codes)
            {
                writer.WriteLine($"  {code}: {counts[code]}");
            }
        }

        /// <summary>Writes each diagnostic on a line of its own, indented: its severity, its code and its message.</summary>
        public void WriteDiagnosticLines(PdfDiagnostics diagnostics)
        {
            foreach (var diagnostic in diagnostics)
            {
                writer.WriteLine($"  {diagnostic.Severity.ToCamelCase(),-17}{diagnostic.Code}  {diagnostic.Message.Printable()}");
            }
        }
    }
}
