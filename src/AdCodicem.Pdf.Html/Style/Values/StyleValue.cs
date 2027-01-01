using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>A value of a property, as the grammar of the property reads it. Immutable, and compared by what it holds.</summary>
internal closed record StyleValue
{
    /// <summary>The most a length has, either way, in CSS pixels: what 1/64 of a pixel counts in 32 bits, as browsers have it.</summary>
    internal const double MaxPixels = int.MaxValue / 64;

    /// <summary>How many characters a text may have to be compared with another in no time.</summary>
    private protected const int ShortText = 256;

    /// <summary>How many parts a value may have for the same.</summary>
    private protected const int ShortCount = 32;

    private protected StyleValue()
    {
    }

    /// <summary>Makes what a copy starts from: its mark is its own, for it says something else.</summary>
    /// <param name="original">What is copied.</param>
    protected StyleValue(StyleValue original)
    {
    }

    /// <summary>Gets whether the value is its own computed value: nothing of it depends on a font or on the page.</summary>
    internal abstract bool IsComputed { get; }

    /// <summary>Gets how many values it is made of, which is what it takes to compute it and to keep it.</summary>
    internal virtual int Weight => 1;

    /// <summary>Gets whether comparing it with its equal takes long: it is then done once (<see cref="AreEqual(StyleValue, StyleValue)"/>).</summary>
    internal virtual bool IsLong => false;

    private EqualityMark Mark => field ??= new EqualityMark();

    /// <summary>Gives whether two values are equal, which is read but once where they are long.</summary>
    /// <param name="left">A value.</param>
    /// <param name="right">Another.</param>
    /// <returns>Whether they are.</returns>
    internal static bool AreEqual(StyleValue left, StyleValue right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (!left.IsLong || !right.IsLong)
        {
            return left.Equals(right);
        }

        if (left.GetHashCode() != right.GetHashCode())
        {
            return false;
        }

        if (EqualityMark.AreUnited(left.Mark, right.Mark))
        {
            return true;
        }

        if (!left.Equals(right))
        {
            return false;
        }

        left.Mark.Unite(right.Mark);

        return true;
    }

    /// <summary>Gives whether values are equal, each to the one at its place.</summary>
    /// <param name="left">The values.</param>
    /// <param name="right">The others.</param>
    /// <returns>Whether they are.</returns>
    internal static bool AreEqual(ReadOnlySpan<StyleValue> left, ReadOnlySpan<StyleValue> right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            if (!AreEqual(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives whether another value is of the same kind: the mark of a value is no part of what it says.</summary>
    /// <param name="other">The other.</param>
    /// <returns>Whether it is.</returns>
    public virtual bool Equals(StyleValue? other) => other is not null && EqualityContract == other.EqualityContract;

    /// <inheritdoc/>
    public override int GetHashCode() => EqualityContract.GetHashCode();

    /// <summary>Gives the value with what depends on a font or on the page resolved.</summary>
    /// <param name="lengths">The fonts and the page.</param>
    /// <returns>The value, the same one where nothing of it does.</returns>
    internal abstract StyleValue Compute(LengthContext lengths);

    /// <summary>
    /// Adds the value to a hash, its kind and every bit of its numbers included, so that a document cannot choose values that collide: <c>1px</c> and <c>1%</c>
    /// are the same number.
    /// </summary>
    /// <param name="hash">The hash, seeded for the process.</param>
    internal void AddTo(ref HashCode hash)
    {
        hash.Add(EqualityContract);
        AddContentTo(ref hash);
    }

    /// <summary>Adds what the value holds to a hash.</summary>
    /// <param name="hash">The hash.</param>
    private protected abstract void AddContentTo(ref HashCode hash);

    /// <summary>Writes the value as CSS.</summary>
    /// <param name="text">Where it is written.</param>
    internal abstract void WriteTo(StringBuilder text);

    /// <summary>Gives the value as CSS.</summary>
    /// <returns>Text that reads back to an equal value.</returns>
    public sealed override string ToString()
    {
        var text = new StringBuilder();
        WriteTo(text);

        return text.ToString();
    }

    /// <summary>Adds a number to a hash, both halves of it.</summary>
    private protected static void Add(ref HashCode hash, double number)
    {
        var bits = BitConverter.DoubleToInt64Bits(number);
        hash.Add((int)bits);
        hash.Add((int)(bits >> 32));
    }

    /// <summary>Writes a number, and the unit after it.</summary>
    private protected static void Write(StringBuilder text, double number, string unit = "") => text.Append(CultureInfo.InvariantCulture, $"{number}{unit}");
}

/// <summary>A keyword: <c>auto</c>. There is one of each (<see cref="Keywords.ValueOf"/>).</summary>
/// <param name="Keyword">Which.</param>
internal sealed record KeywordValue(Keyword Keyword) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add((int)Keyword);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => text.Append(Keywords.NameOf(Keyword));
}

/// <summary>A name the author chose: a counter, a page, a font family. Its case counts.</summary>
/// <param name="Name">The name.</param>
internal sealed record IdentValue(string Name) : StyleValue
{
    /// <summary>Its hash, found once: every style that has the value asks for it, and its text may be long.</summary>
    private readonly int _hash = Name.GetHashCode(StringComparison.Ordinal);

    /// <inheritdoc/>
    internal override bool IsLong => Name.Length > ShortText;

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add(_hash);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => CssWriter.WriteIdent(text, Name);
}

/// <summary>A quoted text.</summary>
/// <param name="Text">The text, without its quotes nor escapes.</param>
internal sealed record StringValue(string Text) : StyleValue
{
    /// <summary>Its hash, found once: every style that has the value asks for it, and its text may be long.</summary>
    private readonly int _hash = Text.GetHashCode(StringComparison.Ordinal);

    /// <inheritdoc/>
    internal override bool IsLong => Text.Length > ShortText;

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add(_hash);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => CssWriter.WriteString(text, Text);
}

/// <summary>An address.</summary>
/// <param name="Address">The address, as written.</param>
/// <param name="Base">What it is relative to: the name of the source it is written in.</param>
internal sealed record UrlValue(string Address, string Base) : StyleValue
{
    /// <summary>Its hash, found once: every style that has the value asks for it, and its text may be long.</summary>
    private readonly int _hash = HashCode.Combine(Address, Base);

    /// <inheritdoc/>
    internal override bool IsLong => Address.Length + Base.Length > ShortText;

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add(_hash);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text)
    {
        text.Append("url(");
        CssWriter.WriteString(text, Address);
        text.Append(')');
    }
}

/// <summary>A number.</summary>
/// <param name="Number">The number, finite.</param>
internal sealed record NumberValue(double Number) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, Number);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Number);
}

/// <summary>A share of what the property says.</summary>
/// <param name="Percent">How many hundredths: 50 for <c>50%</c>.</param>
internal sealed record PercentageValue(double Percent) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, Percent);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Percent, "%");
}

/// <summary>A length that depends on nothing.</summary>
internal sealed record LengthValue : StyleValue
{
    /// <summary>No length.</summary>
    internal static readonly LengthValue Zero = new(0);

    private LengthValue(double pixels) => Pixels = pixels;

    /// <summary>Gets the length, in CSS pixels, no further from zero than <see cref="StyleValue.MaxPixels"/>.</summary>
    internal double Pixels { get; }

    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <summary>Makes a length.</summary>
    /// <param name="pixels">The length, in CSS pixels.</param>
    /// <returns>The value.</returns>
    internal static LengthValue Of(double pixels) => pixels == 0 ? Zero : new LengthValue(Math.Clamp(pixels, -MaxPixels, MaxPixels));

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, Pixels);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Pixels, "px");
}

/// <summary>A length that depends on a font or on the page.</summary>
/// <param name="Number">How many of the unit.</param>
/// <param name="Unit">The unit.</param>
internal sealed record RelativeLengthValue(double Number, LengthUnit Unit) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => false;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => LengthValue.Of(Number * lengths.PixelsOf(Unit));

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash)
    {
        Add(ref hash, Number);
        hash.Add((int)Unit);
    }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Number, LengthContext.NameOf(Unit));
}

/// <summary>An angle.</summary>
/// <param name="Degrees">The angle, in degrees.</param>
internal sealed record AngleValue(double Degrees) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, Degrees);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Degrees, "deg");
}

/// <summary>A duration.</summary>
/// <param name="Seconds">The duration, in seconds.</param>
internal sealed record TimeValue(double Seconds) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, Seconds);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Seconds, "s");
}

/// <summary>A resolution.</summary>
/// <param name="DotsPerPixel">How many dots a CSS pixel has.</param>
internal sealed record ResolutionValue(double DotsPerPixel) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, DotsPerPixel);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, DotsPerPixel, "dppx");
}

/// <summary>A share of a grid's free space.</summary>
/// <param name="Factor">The share, among those of the other tracks.</param>
internal sealed record FlexibleValue(double Factor) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => Add(ref hash, Factor);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Write(text, Factor, "fr");
}

/// <summary>A color of sRGB. <c>currentcolor</c> is a keyword, resolved where the color is used.</summary>
/// <param name="Red">Its red.</param>
/// <param name="Green">Its green.</param>
/// <param name="Blue">Its blue.</param>
/// <param name="Alpha">Its opacity, from 0 to 1.</param>
internal sealed record ColorValue(byte Red, byte Green, byte Blue, double Alpha = 1) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash)
    {
        hash.Add((Red << 16) | (Green << 8) | Blue);
        Add(ref hash, Alpha);
    }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text)
    {
        text.Append(CultureInfo.InvariantCulture, $"{(Alpha < 1 ? "rgba" : "rgb")}({Red}, {Green}, {Blue}");

        if (Alpha < 1)
        {
            text.Append(CultureInfo.InvariantCulture, $", {Alpha}");
        }

        text.Append(')');
    }
}

/// <summary>A math function that could not be worked out yet: a share, or a unit that depends on a font or on the page, is left in it.</summary>
/// <param name="Expression">The function.</param>
/// <param name="Kind">What it measures.</param>
/// <param name="Min">The least the property takes, which the result is brought to.</param>
/// <param name="Max">The most the property takes, which the result is brought to.</param>
internal sealed record MathValue(MathExpression Expression, NumericKind Kind, double Min, double Max) : StyleValue
{
    /// <summary>Its hash, found once: every style that has the value asks for it, and its text may be long.</summary>
    private readonly int _hash = HashCode.Combine(Expression, Kind, Min, Max);

    /// <inheritdoc/>
    internal override bool IsLong => Expression.Count > ShortCount;

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    internal override bool IsComputed => !Expression.HasRelativeUnit;

    /// <inheritdoc/>
    internal override int Weight => Expression.Count;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => IsComputed ? this : Expression.Resolve(lengths).ToValue(Kind, Min, Max);

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add(_hash);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text) => Expression.WriteTo(text);

    /// <summary>Gives the length there is once the share is of something, for a computed value.</summary>
    /// <param name="whole">What a share is of, in CSS pixels.</param>
    /// <returns>The length, in CSS pixels, a multiple of 1/64.</returns>
    internal double PixelsOf(double whole) => MathExpression.RoundPixels(Math.Clamp(Expression.Evaluate(whole), Math.Max(Min, -MaxPixels), Math.Min(Max, MaxPixels)));
}

/// <summary>Names between brackets, of the lines of a grid.</summary>
/// <param name="Names">The names.</param>
internal sealed record LineNamesValue(string[] Names) : StyleValue
{
    private readonly int _hash = HashOf(Names);

    /// <inheritdoc/>
    internal override bool IsLong => Names.Length > ShortCount || Array.Exists(Names, name => name.Length > ShortText);

    /// <inheritdoc/>
    internal override bool IsComputed => true;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => this;

    /// <inheritdoc/>
    public bool Equals(LineNamesValue? other) => other is not null && _hash == other._hash && Names.AsSpan().SequenceEqual(other.Names);

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add(_hash);

    private static int HashOf(string[] names)
    {
        var hash = default(HashCode);

        foreach (var name in names)
        {
            hash.Add(name);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text)
    {
        text.Append('[');

        for (var index = 0; index < Names.Length; index++)
        {
            CssWriter.WriteIdent(index == 0 ? text : text.Append(' '), Names[index]);
        }

        text.Append(']');
    }
}

/// <summary>Values one after the other.</summary>
internal sealed record ListValue : StyleValue
{
    private readonly StyleValue[] _items;

    /// <summary>Its hash, found once: every style that has the list asks for it.</summary>
    private readonly int _hash;

    /// <summary>Makes a list.</summary>
    /// <param name="separator">What is between its values.</param>
    /// <param name="items">Its values, which are the list's from then on.</param>
    internal ListValue(ListSeparator separator, params StyleValue[] items)
    {
        Separator = separator;
        _items = items;
        IsComputed = true;
        Weight = 1;
        var hash = default(HashCode);
        hash.Add(((int)separator << 24) ^ items.Length);

        foreach (var item in items)
        {
            IsComputed &= item.IsComputed;
            Weight += item.Weight;
            IsLong |= item.IsLong;
            item.AddTo(ref hash);
        }

        IsLong |= Weight > ShortCount;
        _hash = hash.ToHashCode();
    }

    /// <summary>Gets what is between the values.</summary>
    internal ListSeparator Separator { get; }

    /// <summary>Gets the values.</summary>
    internal ReadOnlySpan<StyleValue> Items => _items;

    /// <inheritdoc/>
    internal override bool IsComputed { get; }

    /// <inheritdoc/>
    internal override int Weight { get; }

    /// <inheritdoc/>
    internal override bool IsLong { get; }

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => IsComputed ? this : new ListValue(Separator, Array.ConvertAll(_items, item => item.Compute(lengths)));

    /// <inheritdoc/>
    public bool Equals(ListValue? other) => ReferenceEquals(this, other) || (other is not null && _hash == other._hash && Separator == other.Separator && AreEqual(Items, other.Items));

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash) => hash.Add(_hash);

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text)
    {
        var separator = Separator switch
        {
            ListSeparator.Comma => ", ",
            ListSeparator.Slash => " / ",
            _ => " ",
        };

        for (var index = 0; index < _items.Length; index++)
        {
            _items[index].WriteTo(index == 0 ? text : text.Append(separator));
        }
    }
}

/// <summary>A function, with what is between its parentheses: <c>minmax(0, 1fr)</c>.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Arguments">What it is given: a list separated by commas where there are some, and the value itself where there is but one.</param>
internal sealed record FunctionValue(Keyword Name, StyleValue Arguments) : StyleValue
{
    /// <inheritdoc/>
    internal override bool IsLong => Arguments.IsLong;

    /// <inheritdoc/>
    internal override bool IsComputed => Arguments.IsComputed;

    /// <inheritdoc/>
    internal override int Weight => 1 + Arguments.Weight;

    /// <inheritdoc/>
    internal override StyleValue Compute(LengthContext lengths) => IsComputed ? this : this with { Arguments = Arguments.Compute(lengths) };

    /// <inheritdoc/>
    public bool Equals(FunctionValue? other) => other is not null && Name == other.Name && AreEqual(Arguments, other.Arguments);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine((int)Name, Arguments);

    /// <inheritdoc/>
    private protected override void AddContentTo(ref HashCode hash)
    {
        hash.Add((int)Name);
        Arguments.AddTo(ref hash);
    }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder text)
    {
        text.Append(Keywords.NameOf(Name)).Append('(');
        Arguments.WriteTo(text);
        text.Append(')');
    }
}
