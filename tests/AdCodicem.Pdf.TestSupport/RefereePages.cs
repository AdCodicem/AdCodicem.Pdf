using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// Holds the pages the library lists (<see cref="PdfDocument.Pages"/>) to what pikepdf lists once qpdf has pushed each
/// page's inherited attributes down onto it: the referee gives the values each page holds as its own, and the library's
/// effective boxes, rotation and user unit must be what those values make under the rules <see cref="PdfPage"/> documents.
/// </summary>
public static class RefereePages
{
    /// <summary>
    /// Compares the library's <paramref name="pages"/> with the referee's answer, <paramref name="answer"/>'s
    /// <c>pages</c> array as <c>pikepdf_referee.py pages</c> writes it.
    /// </summary>
    /// <returns>Every difference, one line each; none when they agree.</returns>
    public static List<string> Compare(PdfPageCollection pages, JsonElement answer)
    {
        var differences = new List<string>();
        var listed = answer.GetArrayLength();

        if (pages.Count != listed)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"the library lists {pages.Count} pages, pikepdf {listed}"));
            return differences;
        }

        var index = 0;

        foreach (var referee in answer.EnumerateArray())
        {
            var page = pages[(PdfPageIndex)index];
            Check(differences, page, referee);
            index++;
        }

        return differences;
    }

    private static void Check(List<string> differences, PdfPage page, JsonElement referee)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"page {page.Index}");

        // A stand-in is a kid that is no page: qpdf lists something of its own in its place, which is not compared.
        if (page.IsStandIn)
        {
            return;
        }

        if (referee.GetProperty("object") is { ValueKind: JsonValueKind.Array } id && page.Id is { } own &&
            (id[0].GetInt32() != own.Number || id[1].GetInt32() != own.Generation))
        {
            differences.Add($"{where}: object {own}, pikepdf {id[0]} {id[1]} R");
        }

        var media = Box(referee.GetProperty("mediaBox")) ?? PdfRectangle.Letter;
        var crop = Within(Box(referee.GetProperty("cropBox")), media);
        Expect(differences, where, "media box", page.MediaBox, media);
        Expect(differences, where, "crop box", page.CropBox, crop);
        Expect(differences, where, "bleed box", page.BleedBox, Within(Box(referee.GetProperty("bleedBox")), crop));
        Expect(differences, where, "trim box", page.TrimBox, Within(Box(referee.GetProperty("trimBox")), crop));
        Expect(differences, where, "art box", page.ArtBox, Within(Box(referee.GetProperty("artBox")), crop));

        var rotate = referee.GetProperty("rotate") is { ValueKind: JsonValueKind.Object } given &&
            given.GetProperty("integer").GetBoolean() && given.GetProperty("value").GetDouble() % 90 == 0
                ? (int)((((long)given.GetProperty("value").GetDouble() % 360) + 360) % 360)
                : 0;

        if (page.Rotate.Value != rotate)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: rotation {page.Rotate.Value}, expected {rotate}"));
        }

        var unit = referee.GetProperty("userUnit") is { ValueKind: JsonValueKind.Object } userUnit &&
            userUnit.GetProperty("value").GetDouble() is > 0 and var positive
                ? positive
                : 1;

        if (page.UserUnit != unit)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: user unit {page.UserUnit}, expected {unit}"));
        }

        CheckResources(differences, where, page.Resources, referee.GetProperty("resources"));
    }

    private static void CheckResources(List<string> differences, string where, PdfDictionary? resources, JsonElement referee)
    {
        // qpdf gives a page with no resources an empty dictionary, saying it repaired it: that is no resource either.
        if (referee.ValueKind != JsonValueKind.Object || (resources is null && referee.GetProperty("keys").GetArrayLength() == 0))
        {
            if (resources is not null)
            {
                differences.Add($"{where}: resources found, pikepdf has none");
            }

            return;
        }

        if (resources is null)
        {
            differences.Add($"{where}: no resources, pikepdf has some");
            return;
        }

        var keys = new List<string>();

        foreach (var (key, _) in resources)
        {
            keys.Add("/" + key.Value);
        }

        keys.Sort(StringComparer.Ordinal);
        var expected = new List<string>();

        foreach (var key in referee.GetProperty("keys").EnumerateArray())
        {
            expected.Add(key.GetString()!);
        }

        if (!keys.SequenceEqual(expected, StringComparer.Ordinal))
        {
            differences.Add($"{where}: resources hold {string.Join(' ', keys)}, pikepdf's {string.Join(' ', expected)}");
        }
    }

    private static void Expect(List<string> differences, string where, string what, PdfRectangle actual, PdfRectangle expected)
    {
        if (actual != expected)
        {
            differences.Add($"{where}: {what} {actual}, expected {expected}");
        }
    }

    private static PdfRectangle? Box(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 4)
        {
            return null;
        }

        var box = new PdfRectangle(value[0].GetDouble(), value[1].GetDouble(), value[2].GetDouble(), value[3].GetDouble());
        return box.IsEmpty ? null : box;
    }

    private static PdfRectangle Within(PdfRectangle? box, PdfRectangle bounds) => box?.IntersectionWith(bounds) ?? bounds;
}
