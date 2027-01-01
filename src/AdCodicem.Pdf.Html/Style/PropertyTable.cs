using System.Collections.Frozen;
using System.Text;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The properties of the declared level, generated from <c>tools/AdCodicem.Pdf.CssProperties/properties.json</c>.</summary>
internal static partial class PropertyTable
{
    /// <summary>Gets how many properties there are that an element has a computed value of, or that stand for one.</summary>
    internal static int Count => Definitions.Length;

    /// <summary>Gives a property that an element has a computed value of, or that stands for one.</summary>
    /// <param name="id">Which.</param>
    /// <returns>Its definition.</returns>
    internal static PropertyDefinition Get(PropertyId id) => Definitions[(int)id];

    /// <summary>Gives a property that an element has a computed value of.</summary>
    /// <param name="id">Which, before <see cref="LonghandCount"/>.</param>
    /// <returns>Its definition.</returns>
    internal static LonghandProperty GetLonghand(PropertyId id) => (LonghandProperty)Definitions[(int)id];

    /// <summary>Gives the property that says what a property takes: itself, or the longhand a logical one stands for.</summary>
    /// <param name="id">Which.</param>
    /// <returns>The longhand.</returns>
    internal static LonghandProperty GrammarOf(PropertyId id) =>
        GetLonghand(Definitions[(int)id] is LogicalProperty logical ? logical.LeftToRight : id);

    /// <summary>Gives the longhand a property is for an element.</summary>
    /// <param name="id">Which.</param>
    /// <param name="isRightToLeft">Whether the element's text goes from right to left.</param>
    /// <returns>The longhand.</returns>
    internal static PropertyId ToPhysical(PropertyId id, bool isRightToLeft) =>
        (int)id < LonghandCount ? id : Definitions[(int)id] is LogicalProperty logical ? (isRightToLeft ? logical.RightToLeft : logical.LeftToRight) : id;

    /// <summary>Gives whether <c>all</c> stands for a property, a custom one never being (CSS Cascade 5, section 3.2).</summary>
    /// <param name="id">Which.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsInAll(PropertyId id) => id is not (PropertyId.Direction or PropertyId.UnicodeBidi);

    /// <summary>Gets the properties that do not apply to the marker of a list item: those no text inherits, but for the few said to (CSS Lists 3, section 3.1.1).</summary>
    /// <remarks>Those of counters are not among these few: browsers, and the tests they share, have a marker change them.</remarks>
    internal static ReadOnlySpan<PropertyId> NotOfMarkers => Groups.NotOfMarkers;

    /// <summary>Gives the properties of a group, in the order of their places in it.</summary>
    /// <param name="group">The group.</param>
    /// <returns>Its properties.</returns>
    internal static ReadOnlySpan<PropertyId> MembersOf(StyleGroupId group) => Groups.Members[(int)group];

    /// <summary>Gets every property, in no promised order, without their other names.</summary>
    internal static IEnumerable<PropertyDefinition> All => Definitions.Concat(Others);

    /// <summary>Finds a property by its name, the case of ASCII letters aside.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The property; null where the declared level has none of that name.</returns>
    internal static PropertyDefinition? Find(ReadOnlySpan<char> name) => Ascii.IsValid(name) && ByName.Spans.TryGetValue(name, out var property) ? property : null;

    /// <summary>Gives the grammar of a type that grammars name between angle brackets.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The grammar.</returns>
    /// <exception cref="InvalidOperationException">There is none of that name.</exception>
    internal static string TypeOf(string name) =>
        Array.Find(Types, type => type.Name == name).Grammar ?? throw new InvalidOperationException($"A grammar names the type {name}, which is not there.");

    /// <summary>The groups, apart from the table for it to be made first.</summary>
    private static class Groups
    {
        internal static readonly PropertyId[][] Members =
            [.. Enum.GetValues<StyleGroupId>().Select(group => Definitions.OfType<LonghandProperty>().Where(property => property.Group == group).Select(property => property.Id).ToArray())];

        internal static readonly PropertyId[] NotOfMarkers =
        [
            .. Definitions.OfType<LonghandProperty>().Where(property => !property.IsInherited && property.Id is not (
                PropertyId.Content or PropertyId.UnicodeBidi or PropertyId.CounterReset or PropertyId.CounterIncrement or PropertyId.CounterSet)).Select(property => property.Id),
        ];
    }

    /// <summary>The names, apart from the table for it to be made first.</summary>
    private static class ByName
    {
        private static readonly FrozenDictionary<string, PropertyDefinition> Properties = Create();

        internal static readonly FrozenDictionary<string, PropertyDefinition>.AlternateLookup<ReadOnlySpan<char>> Spans = Properties.GetAlternateLookup<ReadOnlySpan<char>>();

        private static FrozenDictionary<string, PropertyDefinition> Create()
        {
            var properties = All.ToDictionary(property => property.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var (name, of) in Aliases)
            {
                properties.Add(name, properties[of]);
            }

            return properties.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }
    }
}
