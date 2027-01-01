using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The initial value of each property, as if it was declared.</summary>
internal static class InitialValues
{
    private static readonly StyleValue[] Values = Read();

    /// <summary>Gives the initial value of a property.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The value, which the property that stands for another has from it.</returns>
    internal static StyleValue Of(PropertyId property) => Values[(int)PropertyTable.GrammarOf(property).Id];

    private static StyleValue[] Read()
    {
        var reader = new ValueReader();
        var values = new StyleValue[PropertyTable.LonghandCount];

        for (var index = 0; index < values.Length; index++)
        {
            var property = PropertyTable.GetLonghand((PropertyId)index);
            using var tokens = CssTokenList.Read(property.InitialText);
            reader.Start(new CssComponentValues(tokens, 0, tokens.Count), string.Empty);
            values[index] = ValueForms.Of(
                property.Id,
                reader.ReadWhole(property.Grammar) ?? throw new InvalidOperationException($"{property.Name} does not take its initial value, {property.InitialText}."));
        }

        return values;
    }
}
