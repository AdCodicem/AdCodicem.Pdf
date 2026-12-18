using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The text more than one verb writes.</summary>
internal static class TextWriterExtensions
{
    extension(TextWriter writer)
    {
        /// <summary>
        /// Writes how many entries of an operation's report carry each code, then how many of its diagnostics, one line a code
        /// in the order the codes come: a removal or an assembly reports each reference it dropped, hundreds on a long
        /// document, and a part read with its index rebuilt as many diagnostics, which the JSON lists.
        /// </summary>
        public void WriteCountsByCode(PdfOperationReport report)
        {
            var codes = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var entry in report.Entries)
            {
                Count(entry.Code.Value);
            }

            foreach (var (diagnostic, _) in report.Diagnostics)
            {
                Count(diagnostic.Code.Value);
            }

            foreach (var code in codes)
            {
                writer.WriteLine($"  {code}: {counts[code]}");
            }

            void Count(string code)
            {
                if (counts.TryGetValue(code, out var count))
                {
                    counts[code] = count + 1;
                }
                else
                {
                    codes.Add(code);
                    counts.Add(code, 1);
                }
            }
        }

        /// <summary>Writes each diagnostic on a line of its own, indented: its severity, its code and its message.</summary>
        public void WriteDiagnosticLines(PdfDiagnostics diagnostics)
        {
            foreach (var diagnostic in diagnostics)
            {
                writer.WriteLine($"  {diagnostic.Severity.ToCamelCase(),-17}{diagnostic.Code}  {ToolApplication.ForTheTool(diagnostic).Printable()}");
            }
        }
    }
}
