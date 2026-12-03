namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The names the font rules weigh a font's entries against: the standard 14 fonts, the predefined encodings and CMaps, and
/// the character names a simple font's <c>/Differences</c> may use for its text to map to Unicode (ISO 32000-1, 9.6.2.2,
/// 9.6.6, 9.7.5.2, 9.10.2, Annex D).
/// </summary>
/// <remarks>
/// The standard Latin character set (Annex D.2, 230 names) and the Symbol font's characters (Annex D.5, 189 names)
/// were taken from pdfminer.six's <c>latin_enc</c> and ReportLab's <c>SymbolEncoding</c>, which transcribe those tables;
/// the predefined CMaps are ISO 32000-1's Table 118 with the UTF-32 and JIS 2004 CMaps ISO 32000-2's Table 116 adds.
/// </remarks>
internal static class FontNames
{
    /// <summary>The standard 14 fonts, by their exact <c>/BaseFont</c> (9.6.2.2).</summary>
    public static readonly HashSet<string> Standard14 = new(StringComparer.Ordinal)
    {
        "Times-Roman", "Times-Bold", "Times-Italic", "Times-BoldItalic", "Helvetica", "Helvetica-Bold", "Helvetica-Oblique",
        "Helvetica-BoldOblique", "Courier", "Courier-Bold", "Courier-Oblique", "Courier-BoldOblique", "Symbol", "ZapfDingbats",
    };

    /// <summary>The predefined encodings a simple font's <c>/Encoding</c> or <c>/BaseEncoding</c> may name (Tables 111 and 114).</summary>
    public static readonly HashSet<string> Encodings = new(StringComparer.Ordinal)
    {
        "MacRomanEncoding", "MacExpertEncoding", "WinAnsiEncoding",
    };

    /// <summary>The predefined CMaps a Type 0 font's <c>/Encoding</c> may name (Table 118, and ISO 32000-2's Table 116).</summary>
    public static readonly HashSet<string> CMaps = new(StringComparer.Ordinal)
    {
        "GB-EUC-H", "GB-EUC-V", "GBpc-EUC-H", "GBpc-EUC-V", "GBK-EUC-H", "GBK-EUC-V", "GBKp-EUC-H", "GBKp-EUC-V",
        "GBK2K-H", "GBK2K-V", "UniGB-UCS2-H", "UniGB-UCS2-V", "UniGB-UTF16-H", "UniGB-UTF16-V", "UniGB-UTF32-H",
        "UniGB-UTF32-V", "B5pc-H", "B5pc-V", "HKscs-B5-H", "HKscs-B5-V", "ETen-B5-H", "ETen-B5-V", "ETenms-B5-H",
        "ETenms-B5-V", "CNS-EUC-H", "CNS-EUC-V", "UniCNS-UCS2-H", "UniCNS-UCS2-V", "UniCNS-UTF16-H", "UniCNS-UTF16-V",
        "UniCNS-UTF32-H", "UniCNS-UTF32-V", "83pv-RKSJ-H", "90ms-RKSJ-H", "90ms-RKSJ-V", "90msp-RKSJ-H",
        "90msp-RKSJ-V", "90pv-RKSJ-H", "Add-RKSJ-H", "Add-RKSJ-V", "EUC-H", "EUC-V", "Ext-RKSJ-H", "Ext-RKSJ-V", "H",
        "V", "UniJIS-UCS2-H", "UniJIS-UCS2-V", "UniJIS-UCS2-HW-H", "UniJIS-UCS2-HW-V", "UniJIS-UTF16-H",
        "UniJIS-UTF16-V", "UniJIS-UTF32-H", "UniJIS-UTF32-V", "UniJIS2004-UTF16-H", "UniJIS2004-UTF16-V",
        "UniJIS2004-UTF32-H", "UniJIS2004-UTF32-V", "UniJISX0213-UTF32-H", "UniJISX0213-UTF32-V",
        "UniJISX02132004-UTF32-H", "UniJISX02132004-UTF32-V", "KSC-EUC-H", "KSC-EUC-V", "KSCms-UHC-H", "KSCms-UHC-V",
        "KSCms-UHC-HW-H", "KSCms-UHC-HW-V", "KSCpc-EUC-H", "UniKS-UCS2-H", "UniKS-UCS2-V", "UniKS-UTF16-H",
        "UniKS-UTF16-V", "UniKS-UTF32-H", "UniKS-UTF32-V", "Identity-H", "Identity-V",
    };

    /// <summary>The character names of the standard Latin character set and of the Symbol font (Annex D.2 and D.5).</summary>
    public static readonly HashSet<string> Characters = new(StringComparer.Ordinal)
    {
        "A", "AE", "Aacute", "Acircumflex", "Adieresis", "Agrave", "Alpha", "Aring", "Atilde", "B", "Beta", "C",
        "Ccedilla", "Chi", "D", "Delta", "E", "Eacute", "Ecircumflex", "Edieresis", "Egrave", "Epsilon", "Eta", "Eth",
        "Euro", "F", "G", "Gamma", "H", "I", "Iacute", "Icircumflex", "Idieresis", "Ifraktur", "Igrave", "Iota", "J",
        "K", "Kappa", "L", "Lambda", "Lslash", "M", "Mu", "N", "Ntilde", "Nu", "O", "OE", "Oacute", "Ocircumflex",
        "Odieresis", "Ograve", "Omega", "Omicron", "Oslash", "Otilde", "P", "Phi", "Pi", "Psi", "Q", "R", "Rfraktur",
        "Rho", "S", "Scaron", "Sigma", "T", "Tau", "Theta", "Thorn", "U", "Uacute", "Ucircumflex", "Udieresis",
        "Ugrave", "Upsilon", "Upsilon1", "V", "W", "X", "Xi", "Y", "Yacute", "Ydieresis", "Z", "Zcaron", "Zeta", "a",
        "aacute", "acircumflex", "acute", "adieresis", "ae", "agrave", "aleph", "alpha", "ampersand", "angle",
        "angleleft", "angleright", "approxequal", "aring", "arrowboth", "arrowdblboth", "arrowdbldown", "arrowdblleft",
        "arrowdblright", "arrowdblup", "arrowdown", "arrowhorizex", "arrowleft", "arrowright", "arrowup",
        "arrowvertex", "asciicircum", "asciitilde", "asterisk", "asteriskmath", "at", "atilde", "b", "backslash",
        "bar", "beta", "braceex", "braceleft", "braceleftbt", "braceleftmid", "bracelefttp", "braceright",
        "bracerightbt", "bracerightmid", "bracerighttp", "bracketleft", "bracketleftbt", "bracketleftex",
        "bracketlefttp", "bracketright", "bracketrightbt", "bracketrightex", "bracketrighttp", "breve", "brokenbar",
        "bullet", "c", "caron", "carriagereturn", "ccedilla", "cedilla", "cent", "chi", "circlemultiply", "circleplus",
        "circumflex", "club", "colon", "comma", "congruent", "copyright", "copyrightsans", "copyrightserif",
        "currency", "d", "dagger", "daggerdbl", "degree", "delta", "diamond", "dieresis", "divide", "dollar",
        "dotaccent", "dotlessi", "dotmath", "e", "eacute", "ecircumflex", "edieresis", "egrave", "eight", "element",
        "ellipsis", "emdash", "emptyset", "endash", "epsilon", "equal", "equivalence", "eta", "eth", "exclam",
        "exclamdown", "existential", "f", "fi", "five", "fl", "florin", "four", "fraction", "g", "gamma", "germandbls",
        "gradient", "grave", "greater", "greaterequal", "guillemotleft", "guillemotright", "guilsinglleft",
        "guilsinglright", "h", "heart", "hungarumlaut", "hyphen", "i", "iacute", "icircumflex", "idieresis", "igrave",
        "infinity", "integral", "integralbt", "integralex", "integraltp", "intersection", "iota", "j", "k", "kappa",
        "l", "lambda", "less", "lessequal", "logicaland", "logicalnot", "logicalor", "lozenge", "lslash", "m",
        "macron", "minus", "minute", "mu", "multiply", "n", "nbspace", "nine", "notelement", "notequal", "notsubset",
        "ntilde", "nu", "numbersign", "o", "oacute", "ocircumflex", "odieresis", "oe", "ogonek", "ograve", "omega",
        "omega1", "omicron", "one", "onehalf", "onequarter", "onesuperior", "ordfeminine", "ordmasculine", "oslash",
        "otilde", "p", "paragraph", "parenleft", "parenleftbt", "parenleftex", "parenlefttp", "parenright",
        "parenrightbt", "parenrightex", "parenrighttp", "partialdiff", "percent", "period", "periodcentered",
        "perpendicular", "perthousand", "phi", "phi1", "pi", "plus", "plusminus", "product", "propersubset",
        "propersuperset", "proportional", "psi", "q", "question", "questiondown", "quotedbl", "quotedblbase",
        "quotedblleft", "quotedblright", "quoteleft", "quoteright", "quotesinglbase", "quotesingle", "r", "radical",
        "radicalex", "reflexsubset", "reflexsuperset", "registered", "registersans", "registerserif", "rho", "ring",
        "s", "scaron", "second", "section", "semicolon", "seven", "sigma", "sigma1", "similar", "six", "slash",
        "space", "spade", "sterling", "suchthat", "summation", "t", "tau", "therefore", "theta", "theta1", "thorn",
        "three", "threequarters", "threesuperior", "tilde", "trademark", "trademarksans", "trademarkserif", "two",
        "twosuperior", "u", "uacute", "ucircumflex", "udieresis", "ugrave", "underscore", "union", "universal",
        "upsilon", "v", "w", "weierstrass", "x", "xi", "y", "yacute", "ydieresis", "yen", "z", "zcaron", "zero",
        "zeta",
    };
}
