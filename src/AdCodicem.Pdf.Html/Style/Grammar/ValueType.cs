namespace AdCodicem.Pdf.Html.Style;

/// <summary>The types of value that are read from the tokens themselves. Those of <see cref="NumericKind"/> come first, in its order.</summary>
internal enum ValueType
{
    /// <summary><c>&lt;number&gt;</c>.</summary>
    Number,

    /// <summary><c>&lt;integer&gt;</c>.</summary>
    Integer,

    /// <summary><c>&lt;percentage&gt;</c>.</summary>
    Percentage,

    /// <summary><c>&lt;length&gt;</c>, zero without a unit included.</summary>
    Length,

    /// <summary><c>&lt;length-percentage&gt;</c>.</summary>
    LengthPercentage,

    /// <summary><c>&lt;angle&gt;</c>.</summary>
    Angle,

    /// <summary><c>&lt;time&gt;</c>.</summary>
    Time,

    /// <summary><c>&lt;resolution&gt;</c>.</summary>
    Resolution,

    /// <summary><c>&lt;flex&gt;</c>.</summary>
    Flex,

    /// <summary><c>&lt;zero&gt;</c>, an angle where CSS keeps an old one without a unit.</summary>
    Zero,

    /// <summary><c>&lt;string&gt;</c>.</summary>
    String,

    /// <summary><c>&lt;opentype-tag&gt;</c>: a string of four visible characters of ASCII, or spaces.</summary>
    OpentypeTag,

    /// <summary><c>&lt;path-data&gt;</c>: a string that is the data of a path of SVG (<see cref="PathData"/>).</summary>
    PathData,

    /// <summary><c>&lt;url&gt;</c>.</summary>
    Url,

    /// <summary><c>&lt;color&gt;</c>.</summary>
    Color,

    /// <summary><c>&lt;custom-ident&gt;</c>, which the keywords of every property are not.</summary>
    CustomIdent,

    /// <summary>Any name, those included.</summary>
    AnyIdent,

    /// <summary><c>&lt;family-name&gt;</c>: a string, or names that are joined.</summary>
    FamilyName,

    /// <summary><c>&lt;line-names&gt;</c>: names between brackets.</summary>
    LineNames,
}
