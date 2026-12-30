using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The text more than one verb writes.</summary>
internal static class TextWriterExtensions
{
    extension(TextWriter writer)
    {
        /// <summary>Writes what an assembly of files gave: <paramref name="verb"/>, the parts, the pages and the size, then the counts by code.</summary>
        public void WriteAssembly(string verb, AssemblyResult result, string output)
        {
            var noun = result.Plan.Parts.Count == 1 ? "part" : "parts";
            writer.WriteLine($"{verb} {result.Plan.Parts.Count} {noun} into {output.Printable()}: {result.Plan.PageCount} pages, {result.BytesWritten} bytes.");
            writer.WriteCountsByCode(result.Report);
        }

        /// <summary>
        /// Writes how many entries of an operation's report carry each code, then how many of its diagnostics, one line a code
        /// in the order the codes come: a removal or an assembly reports each reference it dropped, hundreds on a long
        /// document, and a part read with its index rebuilt as many diagnostics, which the JSON lists.
        /// </summary>
        public void WriteCountsByCode(PdfOperationReport report) => writer.WriteCountsByCode([report]);

        /// <summary>Writes the counts by code of what a save reported, then of the document's diagnostics: what was drawn, or read, otherwise than asked.</summary>
        public void WriteCountsByCode(PdfSaveResult saved)
        {
            writer.WriteCountsByCode(saved.Report);

            foreach (var code in saved.Diagnostics.CountBy(static diagnostic => diagnostic.Code.Value, StringComparer.Ordinal))
            {
                writer.WriteLine($"  {code.Key}: {code.Value}");
            }
        }

        /// <summary>Writes the counts by code of <paramref name="reports"/> together, the entries of each first.</summary>
        public void WriteCountsByCode(ReadOnlySpan<PdfOperationReport> reports)
        {
            var codes = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var report in reports)
            {
                foreach (var entry in report.Entries)
                {
                    Count(entry.Code.Value);
                }

                foreach (var (diagnostic, _) in report.Diagnostics)
                {
                    Count(diagnostic.Code.Value);
                }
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
