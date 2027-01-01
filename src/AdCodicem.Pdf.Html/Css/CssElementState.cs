namespace AdCodicem.Pdf.Html.Css;

/// <summary>The states an element's attributes give it, where nobody acts on it (HTML, 4.16.3).</summary>
[Flags]
internal enum CssElementState : ushort
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>A link: <c>:link</c>, <c>:any-link</c>.</summary>
    Link = 1 << 0,

    /// <summary>A box checked, or an option selected: <c>:checked</c>.</summary>
    Checked = 1 << 1,

    /// <summary>A control that is disabled: <c>:disabled</c>.</summary>
    Disabled = 1 << 2,

    /// <summary>A control that is not: <c>:enabled</c>.</summary>
    Enabled = 1 << 3,

    /// <summary>A control that must be filled: <c>:required</c>.</summary>
    Required = 1 << 4,

    /// <summary>A control that may be left: <c>:optional</c>.</summary>
    Optional = 1 << 5,

    /// <summary>A control or a content its reader could write in: <c>:read-write</c>.</summary>
    ReadWrite = 1 << 6,

    /// <summary>Any other element: <c>:read-only</c>.</summary>
    ReadOnly = 1 << 7,

    /// <summary>A control that shows its placeholder: <c>:placeholder-shown</c>.</summary>
    PlaceholderShown = 1 << 8,

    /// <summary>A control as the form has it at first: <c>:default</c>.</summary>
    Default = 1 << 9,

    /// <summary>A control whose value is unknown: <c>:indeterminate</c>.</summary>
    Indeterminate = 1 << 10,

    /// <summary>An element the language has: <c>:defined</c>.</summary>
    Defined = 1 << 11,

    /// <summary><c>:open</c>: a <c>details</c> or a <c>dialog</c> that shows what it has.</summary>
    Open = 1 << 12,
}
