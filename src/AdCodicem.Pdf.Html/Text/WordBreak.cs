namespace AdCodicem.Pdf.Html.Text;

/// <summary>Where the letters of a text may be parted: the values of <c>word-break</c> (CSS Text 3, 5.1).</summary>
/// <remarks><c>break-word</c> is <see cref="Normal"/>, with <c>overflow-wrap: anywhere</c>.</remarks>
internal enum WordBreak : byte
{
    /// <summary>As the writing of each has it.</summary>
    Normal,

    /// <summary>Between any two.</summary>
    BreakAll,

    /// <summary>Between none, Chinese, Japanese and Korean ones included.</summary>
    KeepAll,
}
