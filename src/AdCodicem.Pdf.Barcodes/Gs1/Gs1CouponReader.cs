namespace AdCodicem.Pdf.Barcodes;

/// <summary>Reads a coupon of North America, AI (8110) or (8112): fields of digits, many of which start with a digit that says their length.</summary>
/// <remarks>Its first flaw stays, and what is read after it reads nothing.</remarks>
internal ref struct Gs1CouponReader
{
    private const string AnyDigit = "0123456789";

    private readonly ReadOnlySpan<char> _digits;
    private int _place;

    /// <summary>Starts to read a coupon.</summary>
    public Gs1CouponReader(ReadOnlySpan<char> value)
    {
        _digits = value;
        Flaw = value.IndexOfAnyExceptInRange('0', '9') is >= 0 and var place ? new(place, "a coupon has digits alone.") : null;
    }

    /// <summary>Gets what is wrong; null where nothing is.</summary>
    public Gs1Flaw? Flaw { get; private set; }

    /// <summary>Reads AI (8112): the number of an offer, by who funds it.</summary>
    public void ReadPositiveOffer()
    {
        Choice("format", "01");
        Sized("funder", "0123456", 6);
        Take("offer code", 6);
        Sized("serial number", AnyDigit, 6);
        End();
    }

    /// <summary>Reads AI (8110): an offer, what must be bought for it, then the fields it has, each after its digit, in the order of these.</summary>
    public void ReadOffer()
    {
        Sized("company prefix", "0123456", 6);
        Take("offer code", 6);
        Sized("save value", "12345", 0);
        Purchase("first purchase");

        if (Has('1'))
        {
            Choice("additional purchase rule", "0123");
            Purchase("second purchase");
            CompanyOrNone("second purchase's company prefix");
        }

        if (Has('2'))
        {
            Purchase("third purchase");
            CompanyOrNone("third purchase's company prefix");
        }

        var expiry = Has('3') ? Date("expiration date") : [];

        if (Has('4'))
        {
            var place = _place;
            var start = Date("start date");

            if (Flaw is null && !expiry.IsEmpty && start.SequenceCompareTo(expiry) > 0)
            {
                Flaw = new(place, "the coupon starts after it expires.");
            }
        }

        if (Has('5'))
        {
            Sized("serial number", AnyDigit, 6);
        }

        if (Has('6'))
        {
            Sized("retailer's number", "1234567", 6);
        }

        if (Has('9'))
        {
            Choice("save value code", "01256");
            Choice("item the save value applies to", "012");
            Choice("store coupon flag", AnyDigit);
            Choice("flag against multiplying", "01");
        }

        End();
    }

    /// <summary>Reads what must be bought: how much, in what unit, and of which family.</summary>
    private void Purchase(string name)
    {
        Sized($"{name}'s requirement", "12345", 0);
        Choice($"{name}'s requirement code", "012349");
        Take($"{name}'s family code", 3);
    }

    private void CompanyOrNone(string name)
    {
        if (Flaw is null && _place < _digits.Length && _digits[_place] == '9')
        {
            _place++;
            return;
        }

        Sized(name, "0123456", 6);
    }

    private ReadOnlySpan<char> Date(string name)
    {
        var place = _place;
        var date = Take(name, 6);

        if (Flaw is null && Gs1Linters.Yymmdd(date) is { } flaw)
        {
            Flaw = new(place + flaw.Place, $"the {name} is wrong: {flaw.Message}");
        }

        return date;
    }

    /// <summary>Says whether an optional field is there, and goes past its digit.</summary>
    private bool Has(char field)
    {
        var has = Flaw is null && _place < _digits.Length && _digits[_place] == field;
        _place += has ? 1 : 0;
        return has;
    }

    /// <summary>Reads a field after the digit that says its length, <paramref name="more"/> digits left out.</summary>
    private void Sized(string name, string allowed, int more)
    {
        if (Choice($"length of the {name}", allowed) is { } digit)
        {
            Take(name, digit - '0' + more);
        }
    }

    /// <summary>Reads one digit among some; null where it is not one of them.</summary>
    private char? Choice(string name, string allowed)
    {
        if (Take(name, 1) is not [var digit])
        {
            return null;
        }

        if (!allowed.Contains(digit, StringComparison.Ordinal))
        {
            Flaw = new(_place - 1, $"{digit} is no {name}.");
            return null;
        }

        return digit;
    }

    /// <summary>Reads some digits; none where there is a flaw.</summary>
    private ReadOnlySpan<char> Take(string name, int count)
    {
        if (Flaw is null && _digits.Length - _place < count)
        {
            Flaw = new(_digits.Length, FormattableString.Invariant($"the {name} has {count} digits, and {_digits.Length - _place} are left."));
        }

        if (Flaw is not null)
        {
            return [];
        }

        _place += count;
        return _digits.Slice(_place - count, count);
    }

    private void End()
    {
        if (Flaw is null && _place < _digits.Length)
        {
            Flaw = new(_place, "no field of a coupon starts here.");
        }
    }
}
