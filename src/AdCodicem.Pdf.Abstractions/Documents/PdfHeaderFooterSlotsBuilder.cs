using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfHeaderFooterSlots"/> a call at a time, from nothing (<see cref="PdfHeaderFooterSlots.CreateBuilder"/>) or from
/// an instance (<see cref="PdfHeaderFooterSlots.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A slot no call names says nothing. A builder is not safe to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfHeaderFooterSlotsBuilder
{
    private PdfHeaderFooterSlots _slots;

    internal PdfHeaderFooterSlotsBuilder(PdfHeaderFooterSlots slots) => _slots = slots;

    /// <summary>Sets <see cref="PdfHeaderFooterSlots.Left"/>.</summary>
    /// <param name="text">What is written against the left margin, with fields each page fills: <c>Page {page} of {pages}</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a field an exhibit stamp alone fills.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has another field, or a brace alone.</exception>
    public PdfHeaderFooterSlotsBuilder Left(string text)
    {
        _slots = _slots with { Left = PdfStamp.TextOf(text) };
        return this;
    }

    /// <summary>Writes nothing there: <see cref="PdfHeaderFooterSlots.Left"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfHeaderFooterSlotsBuilder WithoutLeft()
    {
        _slots = _slots with { Left = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfHeaderFooterSlots.Center"/>.</summary>
    /// <param name="text">What is written in the middle of the page, with fields each page fills: <c>Page {page} of {pages}</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a field an exhibit stamp alone fills.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has another field, or a brace alone.</exception>
    public PdfHeaderFooterSlotsBuilder Center(string text)
    {
        _slots = _slots with { Center = PdfStamp.TextOf(text) };
        return this;
    }

    /// <summary>Writes nothing there: <see cref="PdfHeaderFooterSlots.Center"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfHeaderFooterSlotsBuilder WithoutCenter()
    {
        _slots = _slots with { Center = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfHeaderFooterSlots.Right"/>.</summary>
    /// <param name="text">What is written against the right margin, with fields each page fills: <c>Page {page} of {pages}</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a field an exhibit stamp alone fills.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has another field, or a brace alone.</exception>
    public PdfHeaderFooterSlotsBuilder Right(string text)
    {
        _slots = _slots with { Right = PdfStamp.TextOf(text) };
        return this;
    }

    /// <summary>Writes nothing there: <see cref="PdfHeaderFooterSlots.Right"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfHeaderFooterSlotsBuilder WithoutRight()
    {
        _slots = _slots with { Right = null };
        return this;
    }

    /// <summary>Gives the slots as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfHeaderFooterSlots Build() => _slots;
}
