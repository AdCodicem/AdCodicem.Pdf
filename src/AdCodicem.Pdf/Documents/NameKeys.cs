using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives each key of a merged name tree, in the order the parts come, the key it is written under (M06, *Catalog structures*):
/// a key not taken yet keeps itself; a later colliding key takes the smallest free suffix <c>~2</c>, <c>~3</c>… that collides
/// with nothing — no key given before, and no key any part holds, so that a key renamed never lands on one a later part keeps.
/// </summary>
/// <remarks>
/// <para>
/// Keys are bytes, held a character each (<see cref="System.Text.Encoding.Latin1"/> reads a key's bytes so), compared as
/// bytes. The suffix is written as the
/// key is: after a key in UTF-16BE, with its byte order mark, as UTF-16BE code units, so that the key still reads as text;
/// after any other, as ASCII bytes.
/// </para>
/// <para>
/// The search for a free suffix starts, for each key, where the last one for that key ended: a merge of many parts holding
/// one key costs one step a key, not one a key for each key before it.
/// </para>
/// </remarks>
/// <param name="held">Every key any part holds, the keys of entries left out included.</param>
internal sealed class NameKeys(HashSet<string> held)
{
    private readonly HashSet<string> _given = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _next = new(StringComparer.Ordinal);

    /// <summary>Gives the key <paramref name="key"/> is written under, and takes it.</summary>
    public string Give(string key)
    {
        if (_given.Add(key))
        {
            return key;
        }

        var suffix = _next.GetValueOrDefault(key, 2);

        while (true)
        {
            var candidate = Suffixed(key, suffix);
            suffix++;

            if (!held.Contains(candidate) && _given.Add(candidate))
            {
                _next[key] = suffix;
                return candidate;
            }
        }
    }

    /// <summary>Gives <paramref name="key"/> followed by <c>~</c> and <paramref name="suffix"/>, written as the key is.</summary>
    internal static string Suffixed(string key, int suffix)
    {
        var digits = suffix.ToString(CultureInfo.InvariantCulture);

        if (key.Length < 2 || key[0] != 'þ' || key[1] != 'ÿ' || key.Length % 2 != 0)
        {
            return string.Concat(key, "~", digits);
        }

        return string.Create(key.Length + (2 * (digits.Length + 1)), (key, digits), static (span, state) =>
        {
            state.key.AsSpan().CopyTo(span);
            var at = state.key.Length;
            span[at++] = '\0';
            span[at++] = '~';

            foreach (var digit in state.digits)
            {
                span[at++] = '\0';
                span[at++] = digit;
            }
        });
    }
}
