using System.Globalization;
using AdCodicem.Pdf.IO;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The states of the links, the form controls and the custom elements of a document, from their attributes alone (HTML, 4.16.3): a form
/// is printed as it is sent, before anyone fills it.
/// </summary>
internal sealed class CssElementStates
{
    private readonly ElementTree _tree;
    private readonly CssElementState[] _states;
    private readonly bool[] _isInDisabledFieldset;
    private readonly bool[] _isInDisabledGroup;
    private readonly bool[] _isInDisabledSelect;
    private readonly bool[] _isEditable;
    private readonly int[] _forms;
    private readonly Dictionary<(long Form, long Name), int> _checkedRadios = new(SeededComparer.Instance);
    private readonly List<(int Radio, int Name)> _radios = [];
    private readonly List<int> _selects = [];
    private readonly HashSet<int> _formsWithDefault = new(SeededComparer.Instance);
    private Dictionary<string, int>? _ids;

    /// <summary>Finds the states of every element of a document.</summary>
    /// <param name="tree">The document.</param>
    internal CssElementStates(ElementTree tree)
    {
        _tree = tree;
        _states = new CssElementState[tree.Count];
        _isInDisabledFieldset = new bool[tree.Count];
        _isInDisabledGroup = new bool[tree.Count];
        _isInDisabledSelect = new bool[tree.Count];
        _isEditable = new bool[tree.Count];
        _forms = new int[tree.Count];

        for (var i = 0; i < tree.Count; i++)
        {
            _states[i] = StateOf(i);
        }

        FinishRadios();

        foreach (var select in _selects)
        {
            FinishOptions(select);
        }
    }

    /// <summary>Gets the states of an element.</summary>
    /// <param name="index">The index of the element.</param>
    /// <returns>Its states.</returns>
    internal CssElementState this[int index] => _states[index];

    private CssElementState StateOf(int index)
    {
        ref readonly var element = ref _tree[index];
        var source = element.Source;
        var parent = element.Parent;
        _forms[index] = parent < 0 ? -1 : _forms[parent];
        _isInDisabledFieldset[index] = parent >= 0 && (_isInDisabledFieldset[parent] || IsDisabledBy(parent, index));
        _isInDisabledGroup[index] = parent >= 0 && (_isInDisabledGroup[parent] || IsDisabled(_tree[parent], "optgroup"));
        _isInDisabledSelect[index] = parent >= 0 && (_isInDisabledSelect[parent] || IsDisabled(_tree[parent], "select"));
        _isEditable[index] = parent >= 0 && _isEditable[parent];

        if (!element.IsHtml)
        {
            var isSvgLink = source.LocalName == "a" && source.NamespaceUri == ElementTree.SvgNamespace && HasAttribute(element, "href");

            return CssElementState.Defined | (isSvgLink ? CssElementState.Link : CssElementState.None);
        }

        _isEditable[index] = source.GetAttribute("contenteditable") switch
        {
            null => _isEditable[index],
            "" => true,
            var value when IsOneOf(value, "true", "plaintext-only") => true,
            var value => !IsOneOf(value, "false") && _isEditable[index],
        };

        var name = source.LocalName;
        var state = (name.Contains('-') && !IsReserved(name)) || source.HasAttribute("is") ? CssElementState.None : CssElementState.Defined;
        var isDisabled = false;
        var isWritable = _isEditable[index];

        switch (name)
        {
            case "a" or "area":
                state |= source.HasAttribute("href") ? CssElementState.Link : CssElementState.None;
                break;
            case "details" or "dialog":
                state |= source.HasAttribute("open") ? CssElementState.Open : CssElementState.None;
                break;
            case "form":
                _forms[index] = index;
                break;
            case "progress":
                state |= source.HasAttribute("value") ? CssElementState.None : CssElementState.Indeterminate;
                break;
            case "fieldset":
                isDisabled = source.HasAttribute("disabled") || _isInDisabledFieldset[index];
                state |= isDisabled ? CssElementState.Disabled : CssElementState.Enabled;
                break;
            case "optgroup":
                isDisabled = source.HasAttribute("disabled") || _isInDisabledSelect[index];
                state |= isDisabled ? CssElementState.Disabled : CssElementState.Enabled;
                break;
            case "option":
                isDisabled = IsDisabledOption(index) || _isInDisabledSelect[index];
                state |= isDisabled ? CssElementState.Disabled : CssElementState.Enabled;
                state |= source.HasAttribute("selected") ? CssElementState.Default | CssElementState.Checked : CssElementState.None;
                break;
            case "button" or "input" or "select" or "textarea":
                isDisabled = source.HasAttribute("disabled") || _isInDisabledFieldset[index];
                state |= isDisabled ? CssElementState.Disabled : CssElementState.Enabled;
                state |= ControlStateOf(index, name, isDisabled, ref isWritable);
                break;
            default:
                break;
        }

        return state | (isWritable ? CssElementState.ReadWrite : CssElementState.ReadOnly);
    }

    private CssElementState ControlStateOf(int index, string name, bool isDisabled, ref bool isWritable)
    {
        var source = _tree[index].Source;

        switch (name)
        {
            case "button":
                // One that says no type and commands another element submits nothing (HTML, 4.10.6).
                return IsOneOf(source.GetAttribute("type") ?? string.Empty, "button", "reset")
                    || (!source.HasAttribute("type") && (source.HasAttribute("command") || source.HasAttribute("commandfor")))
                    ? CssElementState.None
                    : DefaultOf(index);
            case "select":
                _selects.Add(index);
                return Requirement(source);
            case "textarea":
                isWritable = !isDisabled && !source.HasAttribute("readonly");
                return Requirement(source) | (source.HasAttribute("placeholder") && source.TextContent.Length == 0 ? CssElementState.PlaceholderShown : CssElementState.None);
            default:
                break;
        }

        var type = CssNames.Lowercase(source.GetAttribute("type") ?? "text");
        isWritable = !isDisabled
            && !source.HasAttribute("readonly")
            && type is not ("hidden" or "range" or "color" or "checkbox" or "radio" or "file" or "submit" or "image" or "reset" or "button");
        var state = type is "hidden" or "range" or "color" or "submit" or "image" or "reset" or "button" ? CssElementState.None : Requirement(source);

        switch (type)
        {
            case "submit" or "image":
                state |= DefaultOf(index);
                break;
            case "checkbox":
                state |= source.HasAttribute("checked") ? CssElementState.Checked | CssElementState.Default : CssElementState.None;
                break;
            case "radio":
                // Whether it is checked waits for the last of its group.
                var group = _tree.Names.NumberOf(source.GetAttribute("name"));
                _radios.Add((index, group));
                state |= source.HasAttribute("checked") ? CssElementState.Default : CssElementState.None;

                if (group != CssNames.None && source.HasAttribute("checked"))
                {
                    _checkedRadios[(FormOf(index), group)] = index;
                }

                break;
            case "hidden" or "range" or "color" or "file" or "reset" or "button" or "date" or "month" or "week" or "time" or "datetime-local":
                break;
            default:
                var isShown = source.HasAttribute("placeholder") && string.IsNullOrEmpty(source.GetAttribute("value"));
                state |= isShown ? CssElementState.PlaceholderShown : CssElementState.None;
                break;
        }

        return state;
    }

    /// <summary>Gives whether a name with a hyphen is no custom element's, for SVG and MathML have it (HTML, 4.13.3).</summary>
    private static bool IsReserved(string name) => name is "annotation-xml" or "color-profile" or "font-face" or "font-face-src" or "font-face-uri"
        or "font-face-format" or "font-face-name" or "missing-glyph";

    private static CssElementState Requirement(IElement source) => source.HasAttribute("required") ? CssElementState.Required : CssElementState.Optional;

    /// <summary>Gives whether an element is of a fieldset that is disabled, but for the first legend, where what disables it is.</summary>
    private bool IsDisabledBy(int parent, int index)
    {
        ref readonly var fieldset = ref _tree[parent];

        if (!IsDisabled(fieldset, "fieldset"))
        {
            return false;
        }

        // The places among the elements of a name are counted for all at once: going back to the first legend would take each a walk.
        var isLegend = _tree[index].IsHtml && _tree[index].Source.LocalName == "legend";

        return !isLegend || _tree.TypePlaceOf(index, fromEnd: false) != 1;
    }

    private static bool IsDisabled(in CssElement element, string name) => element.IsHtml && element.Source.LocalName == name && element.Source.HasAttribute("disabled");

    private bool IsDisabledOption(int index) => _isInDisabledGroup[index] || _tree[index].Source.HasAttribute("disabled");

    /// <summary>Gives the form a control is of: the one its <c>form</c> names, or else the one it is in.</summary>
    private int FormOf(int index)
    {
        if (_tree[index].Source.GetAttribute("form") is not { } id)
        {
            return _forms[index];
        }

        if (_ids is null)
        {
            _ids = new Dictionary<string, int>(StringComparer.Ordinal);

            for (var i = 0; i < _tree.Count; i++)
            {
                if (_tree[i].Source.GetAttribute("id") is { } other)
                {
                    _ids.TryAdd(other, i);
                }
            }
        }

        return _ids.TryGetValue(id, out var form) && _tree[form].IsHtml && _tree[form].Source.LocalName == "form" ? form : -1;
    }

    /// <summary>Gives the state of a button that sends a form, which is its default where it is its first.</summary>
    private CssElementState DefaultOf(int index)
    {
        var form = FormOf(index);

        return form >= 0 && _formsWithDefault.Add(form) ? CssElementState.Default : CssElementState.None;
    }

    private void FinishRadios()
    {
        foreach (var (radio, name) in _radios)
        {
            var hasLast = _checkedRadios.TryGetValue((FormOf(radio), name), out var last);
            var isChecked = name == CssNames.None ? _tree[radio].Source.HasAttribute("checked") : hasLast && last == radio;
            var hasChecked = isChecked || hasLast;
            _states[radio] |= (isChecked ? CssElementState.Checked : CssElementState.None) | (hasChecked ? CssElementState.None : CssElementState.Indeterminate);
        }
    }

    /// <summary>Leaves one option selected where the list has one: the last said to be, or the first that can be, which it shows.</summary>
    private void FinishOptions(int select)
    {
        var source = _tree[select].Source;

        if (source.HasAttribute("multiple"))
        {
            return;
        }

        var (first, last) = (-1, -1);

        for (var i = select + 1; i < _tree[select].End; i++)
        {
            if (!_tree[i].IsHtml || _tree[i].Source.LocalName != "option")
            {
                continue;
            }

            first = first < 0 && !IsDisabledOption(i) ? i : first;
            last = (_states[i] & CssElementState.Checked) != 0 ? i : last;
            _states[i] &= ~CssElementState.Checked;
        }

        var isList = int.TryParse(source.GetAttribute("size"), NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size > 1;
        var selected = last >= 0 || isList ? last : first;

        if (selected >= 0)
        {
            _states[selected] |= CssElementState.Checked;
        }
    }

    private bool HasAttribute(in CssElement element, string name)
    {
        var number = _tree.Names.NumberOf(name);

        foreach (var attribute in _tree.AttributesOf(element))
        {
            if (attribute == number || attribute == ~number)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOneOf(string value, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (CssText.AreEqual(value, name, ignoresCase: true))
            {
                return true;
            }
        }

        return false;
    }
}
