using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>A form's fields named as qpdf's form helper names them, through pikepdf: what <c>expect.formFields</c> records.</summary>
internal static class FormFieldNames
{
    /// <summary>
    /// Gives the fully qualified name of every field of <paramref name="document"/>'s form that has a widget, once each, in the
    /// order the walk meets them; none for a document with no form.
    /// </summary>
    /// <remarks>
    /// A widget's field is the widget itself where it has a <c>/T</c> or is named by <c>/Fields</c>, and its parent otherwise,
    /// as qpdf decides it.
    /// </remarks>
    public static List<string> Of(PdfDocument document) => FormFieldTree.Of(document) is { } tree ? Of(tree) : [];

    /// <inheritdoc cref="Of(PdfDocument)"/>
    public static List<string> Of(FormFieldTree tree)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var listed = new HashSet<int>();

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];

            if (node.Kids is not null || node.HasKids || !node.IsAnnotation)
            {
                continue;
            }

            var field = node.Partial is not null || node.Parent < 0 ? i : node.Parent;

            if (listed.Add(field) && tree.Nodes[field].Named && seen.Add(tree.FullName(field, int.MaxValue, int.MaxValue)))
            {
                names.Add(tree.FullName(field, int.MaxValue, int.MaxValue));
            }
        }

        return names;
    }
}
