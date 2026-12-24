using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What holds of a page selection over every text and every document, not over a table of them; the nightly campaign runs these
/// wider, as it does <see cref="PropertyTests"/>, whose settings they take.
/// </summary>
public class PageSelectionPropertyTests
{
    private const string Plain = "<< /Type /Catalog /Pages 2 0 R >>";

    [Fact]
    public void Any_text_gives_a_selection_or_an_error_within_it()
    {
        // Pieces of the grammar and what breaks it, in any order: the parser never throws, and a selection reads back as written.
        var pieces = Gen.Elements("1", "0", "42", "99999999999", "z", "r", "r3", "-", ",", "!", ":", ":odd", ":even", "label:", "outline:", "/", "..", ".", "\\", "a", " ", "\0", "\uD800", "é");
        var text = from parts in Gen.ArrayOf(pieces) select string.Concat(parts);

        Prop.ForAll(text.ToArbitrary(), (string text) =>
        {
            if (PdfPageSelection.TryParse(text, out var selection, out var error))
            {
                return error is null && selection.Items.Count > 0 && PdfPageSelection.Parse(selection.ToString()).Equals(selection);
            }

            return selection is null && error.Position >= 0 && error.Position <= text.Length;
        }).Check(PropertyTests.Settings);
        Prop.ForAll(ArbMap.Default.ArbFor<string>(), (string text) => PdfPageSelection.TryParse(text, out _) || true).Check(PropertyTests.Settings);
    }

    [Fact]
    public void A_selection_gives_pages_of_the_document_each_once_and_reversing_twice_is_the_identity()
    {
        var bound = from number in Gen.Choose(1, 12) from form in Gen.Elements("{0}", "r{0}", "z") select string.Format(CultureInfo.InvariantCulture, form, number);
        var item =
            from excluded in Gen.Elements(string.Empty, string.Empty, "!")
            from first in bound
            from last in Gen.OneOf(Gen.Constant(string.Empty), bound.Select(last => "-" + last))
            from parity in Gen.Elements(string.Empty, ":odd", ":even")
            select excluded + first + last + parity;
        var selections = from items in Gen.ArrayOf(item) from pages in Gen.Choose(1, 12) select ("1-z," + string.Join(',', items.Prepend("1")), pages);

        Prop.ForAll(selections.ToArbitrary(), ((string Text, int Pages) given) =>
        {
            using var document = PageLabelTests.Open(given.Pages, Plain);

            try
            {
                var pages = PageSelectionTests.Pages(PdfPageSelection.Parse(given.Text), document);
                return pages.Distinct().Count() == pages.Length && Array.TrueForAll(pages, page => page >= 0 && page < given.Pages);
            }
            catch (ArgumentOutOfRangeException)
            {
                return true;
            }
        }).Check(PropertyTests.Settings);

        Prop.ForAll(Gen.Choose(1, 40).ToArbitrary(), (int count) =>
        {
            using var document = PageLabelTests.Open(count, Plain);
            var reverse = PageSelectionTests.Pages(PdfPageSelection.Parse("z-1"), document);
            return Array.ConvertAll(reverse, page => reverse[page]).SequenceEqual(Enumerable.Range(0, count));
        }).Check(PropertyTests.Settings);
    }

    [Theory]
    [InlineData("vendor/eu-publications/distiller10-eu-consolidated-regulation-2015.pdf")]
    [InlineData("vendor/us-federal/designer-distiller23-uscis-i9-javascript-form.pdf")]
    [InlineData("vendor/opf-format-corpus/distiller6-pscript5-va-bariatric-bibliography.pdf")]
    public void A_selection_made_of_a_real_document_s_labels_names_its_pages_or_is_refused(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var count = document.Pages.Count;
        var labels = PageLabelTests.Labels(document.Pages.Labels, count);
        var pieces = Gen.OneOf(
            Gen.Elements(labels).Select(label => "label:" + label),
            Gen.Elements(labels),
            Gen.Elements("..", ",", ",", "!", ":odd", ":even", "-", "z", "r1", "1", "\\", "label:", "/"));

        Prop.ForAll(Gen.ArrayOf(pieces).Select(string.Concat).ToArbitrary(), (string text) =>
        {
            if (!PdfPageSelection.TryParse(text, out var selection, out _))
            {
                return true;
            }

            try
            {
                var pages = PageSelectionTests.Pages(selection, document);
                return pages.Distinct().Count() == pages.Length && Array.TrueForAll(pages, page => page >= 0 && page < count);
            }
            catch (ArgumentException)
            {
                return true;
            }
        }).Check(PropertyTests.Settings);

        // Each label, escaped, names the first page that shows it.
        for (var page = 0; page < count; page++)
        {
            var escaped = labels[page].Replace("\\", "\\\\", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal);

            if (escaped.Length > 0)
            {
                PageSelectionTests.Pages(PdfPageSelection.Parse("label:" + escaped), document).Should().Equal(Array.IndexOf(labels, labels[page]));
            }
        }
    }
}
