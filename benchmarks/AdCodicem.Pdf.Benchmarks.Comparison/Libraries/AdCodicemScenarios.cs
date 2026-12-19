using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.Benchmarks.Comparison.Libraries;

/// <summary>
/// Each scenario as a caller of AdCodicem.Pdf writes it, through the public services and nothing internal, so that the
/// in-process benchmarks, the Native AOT run and the export of outputs for the fidelity check run the same code.
/// </summary>
internal static class AdCodicemScenarios
{
    private static readonly PdfReader Reader = new();

    private static readonly PdfAssembler Assembler = new();

    /// <summary>
    /// The assembly doing what the others' page copy does: no deduplication of resources, no structure tree, no outline.
    /// Forms, named destinations and labels still go across: no option leaves them, and they cost little next to the pages.
    /// </summary>
    private static readonly PdfAssembler PagesOnlyAssembler = new(new PdfAssemblyOptions
    {
        Deduplicate = false,
        Structure = PdfStructurePolicy.Drop,
    });

    private static readonly PdfAssemblyPartOptions NoOutline = new() { Outline = PdfOutlinePlacement.Drop };

    private static readonly PdfRepairer Rebuilder = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });

    private static readonly PdfRepairer Conservative = new(new PdfRepairOptions { Mode = PdfRepairMode.Conservative });

    private static readonly PdfRepairer QuickRebuilder = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild, IncludeContentRules = false });

    private static readonly PdfSaveOptions Incremental = new() { Mode = PdfSaveMode.Incremental };

    public static int PageCount(byte[] bytes)
    {
        using var document = Reader.Open(bytes);
        return document.Pages.Count;
    }

    public static long DecodeContent(byte[] bytes)
    {
        using var document = Reader.Open(bytes);
        long total = 0;

        foreach (var page in document.Pages)
        {
            if (page.Dictionary.GetArray(PdfName.Contents) is { } parts)
            {
                for (var index = 0; index < parts.Count; index++)
                {
                    total += parts.Resolved(index).AsStream()?.Decode().Length ?? 0;
                }
            }
            else
            {
                total += page.Dictionary.GetStream(PdfName.Contents)?.Decode().Length ?? 0;
            }
        }

        return total;
    }

    public static long Merge(byte[][] inputs, Stream output, bool pagesOnly)
    {
        var documents = new IPdfDocument[inputs.Length];

        try
        {
            var parts = new PdfAssemblyPart[inputs.Length];

            for (var index = 0; index < inputs.Length; index++)
            {
                documents[index] = Reader.Open(inputs[index]);
                parts[index] = PdfAssemblyPart.FromDocument(documents[index], pagesOnly ? NoOutline : null);
            }

            var assembler = pagesOnly ? PagesOnlyAssembler : Assembler;
            return assembler.Write(assembler.Analyze(parts), output).Entries.Count;
        }
        finally
        {
            foreach (var document in documents)
            {
                document?.Dispose();
            }
        }
    }

    public static long Split(byte[] bytes, Stream output)
    {
        using var document = Reader.Open(bytes);
        var count = document.Pages.Count;
        var indexes = new PdfPageIndex[(count + 1) / 2];

        for (var index = 0; index < indexes.Length; index++)
        {
            indexes[index] = (PdfPageIndex)(index * 2);
        }

        return document.Pages.Extract(output, indexes).BytesWritten;
    }

    public static long Edit(byte[] bytes, Stream output, bool incremental)
    {
        using var document = Reader.Open(bytes);
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);

        if (document.Pages.Count > 1)
        {
            document.Pages.RemoveAt((PdfPageIndex)(document.Pages.Count - 1));
        }

        return document.Save(output, incremental ? Incremental : null).BytesWritten;
    }

    public static long Rewrite(byte[] bytes, Stream output)
    {
        using var document = Reader.Open(bytes);
        return document.Save(output).BytesWritten;
    }

    public static long Repair(byte[] bytes, Stream output, bool rebuild, bool checkContent = true)
    {
        using var document = Reader.Open(bytes);
        var repairer = !rebuild ? Conservative : checkContent ? Rebuilder : QuickRebuilder;
        return repairer.Apply(repairer.Analyze(document), output).BytesWritten;
    }
}
