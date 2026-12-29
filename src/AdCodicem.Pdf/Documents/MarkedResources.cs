using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives the resources a page the library marked has without its marks: those the page's record says it had, or, where they are no longer what
/// the page has beside the marks', as another program or the caller changed them since, those it has now without what the marks name.
/// </summary>
/// <param name="weigh">Is told what comparing takes, past what the file holds for the page: many pages may name the same resources.</param>
internal sealed class MarkedResources(Action<long> weigh)
{
    /// <summary>How many values compared, and how many categories left without the marks' names, are remembered: pages share them.</summary>
    private const int Remembered = 8;

    /// <summary>What an entry read again weighs.</summary>
    private const long EntryCost = 16;

    private readonly Action<long> _weigh = weigh;
    private readonly Queue<(PdfObject Now, PdfObject Had, bool IsWhole, bool AreSame)> _compared = new(Remembered);
    private readonly Queue<(PdfDictionary Now, PdfDictionary Marks, PdfDictionary Left)> _left = new(Remembered);

    /// <summary>Gives <paramref name="record"/> with the resources the page has but for the marks'.</summary>
    /// <param name="written">The page's own <c>/Resources</c>; null for none.</param>
    /// <param name="record">What the page's record says.</param>
    public PageMarks Of(PdfObject? written, PageMarks record)
    {
        if (written?.Resolve() is not PdfDictionary now)
        {
            return record;
        }

        _weigh(now.Count * EntryCost);
        var marks = PageMarks.NamedBy(record.Marks);

        if (AreSame(now, record.Resources?.Resolve() as PdfDictionary ?? new PdfDictionary(0), marks))
        {
            return record;
        }

        var own = new PdfDictionary(now.Count) { IsCut = now.IsCut };

        foreach (var (key, value) in now)
        {
            if (marks.GetRaw(key) is not PdfDictionary names || value.Resolve() is not PdfDictionary category)
            {
                own.Set(key, value);
            }
            else if (Left(category, names) is { Count: > 0 } left)
            {
                own.Set(key, left);
            }
        }

        return record with { Resources = own, IsInherited = false };
    }

    /// <summary>Whether <paramref name="now"/> holds what <paramref name="had"/> does and what <paramref name="marks"/> name, and nothing else.</summary>
    private bool AreSame(PdfDictionary now, PdfDictionary had, PdfDictionary marks)
    {
        foreach (var (key, _) in had)
        {
            if (!now.ContainsKey(key))
            {
                return false;
            }
        }

        foreach (var (key, _) in marks)
        {
            if (!now.ContainsKey(key))
            {
                return false;
            }
        }

        foreach (var (key, value) in now)
        {
            var before = had.GetRaw(key);

            if (marks.GetRaw(key) is not PdfDictionary names)
            {
                if (before is null || !AreSame(value, before))
                {
                    return false;
                }

                continue;
            }

            var others = before?.Resolve() as PdfDictionary;

            if (value.Resolve() is not PdfDictionary category || category.Count != names.Count + (others?.Count ?? 0) || !Holds(category, names)
                || (others is not null && !Compared(category, others, isWhole: false, static (all, some) => Holds((PdfDictionary)all, (PdfDictionary)some))))
            {
                return false;
            }
        }

        return true;
    }

    private bool AreSame(PdfObject now, PdfObject had) =>
        (now is PdfReference one && had is PdfReference other && one.Id == other.Id) || Compared(now.Resolve(), had.Resolve(), isWhole: true, static (left, right) =>
            ReferenceEquals(left, right) || (left is not PdfStream && PdfObjectComparer.Compare(left, right) == PdfObjectComparison.Identical));

    /// <summary>Compares two values, once where the pages that share them follow each other.</summary>
    /// <param name="now">What the page has.</param>
    /// <param name="had">What it had.</param>
    /// <param name="isWhole">Whether the two are to be the same, or the first to hold the second.</param>
    /// <param name="compare">Tells it.</param>
    private bool Compared(PdfObject now, PdfObject had, bool isWhole, Func<PdfObject, PdfObject, bool> compare)
    {
        foreach (var (left, right, whole, areSame) in _compared)
        {
            if (ReferenceEquals(left, now) && ReferenceEquals(right, had) && whole == isWhole)
            {
                return areSame;
            }
        }

        _weigh(PageResources.WeightOf(had));

        if (_compared.Count == Remembered)
        {
            _ = _compared.Dequeue();
        }

        var answer = compare(now, had);
        _compared.Enqueue((now, had, isWhole, answer));
        return answer;
    }

    /// <summary>Whether <paramref name="all"/> has each entry of <paramref name="some"/>, the same.</summary>
    private static bool Holds(PdfDictionary all, PdfDictionary some)
    {
        foreach (var (name, value) in some)
        {
            if (all.GetRaw(name) is not { } held || PdfObjectComparer.Compare(held, value) != PdfObjectComparison.Identical)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives <paramref name="category"/> without the names of <paramref name="marks"/>, the same object for the pages that share both.</summary>
    private PdfDictionary Left(PdfDictionary category, PdfDictionary marks)
    {
        foreach (var (now, names, known) in _left)
        {
            if (ReferenceEquals(now, category) && names.Count == marks.Count && Holds(names, marks))
            {
                return known;
            }
        }

        _weigh(category.Count * EntryCost);
        var left = new PdfDictionary(category.Count) { IsCut = category.IsCut };

        foreach (var (name, value) in category)
        {
            if (!marks.ContainsKey(name))
            {
                left.Set(name, value);
            }
        }

        if (_left.Count == Remembered)
        {
            _ = _left.Dequeue();
        }

        _left.Enqueue((category, marks, left));
        return left;
    }
}
