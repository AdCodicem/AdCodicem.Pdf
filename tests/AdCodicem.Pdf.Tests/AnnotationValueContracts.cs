using AdCodicem.Pdf.Annotations;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What an annotation's name owes as a value object.</summary>
public sealed class PdfAnnotationNameContract : ValueObjectContract<PdfAnnotationName, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["a", " ", "c3f1-4d", "Pièce n° 2", "\ud83d\ude00"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\nb", "a\0", "a\u0085b"];

    /// <summary>The kit writes what it rejects in JSON, which has no lone surrogate to give back.</summary>
    [Fact]
    public void A_lone_surrogate_is_in_no_name()
    {
        foreach (var value in (string[])["\ud800", "a\udc00", "\ude00\ud83d"])
        {
            PdfAnnotationName.TryCreate(value, out _, out var validation).Should().BeFalse();
            validation.ErrorMessage.Should().Be("An annotation's name holds no lone surrogate, which UTF-16 does not encode.");
        }
    }
}

/// <summary>What a subtype owes as a value object.</summary>
public sealed class PdfAnnotationSubtypeContract : ValueObjectContract<PdfAnnotationSubtype, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Highlight", "Of our own", "é", "ÿ"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0b", "\u0100", new string('a', 128)];
}

/// <summary>What an icon of a note owes as a value object.</summary>
public sealed class PdfNoteIconContract : ValueObjectContract<PdfNoteIcon, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Comment", "Of our own", "é", "ÿ"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0b", "\u0100", new string('a', 128)];

    [Fact]
    public void An_empty_text_is_not_valid() => PdfNoteIcon.ValidateValue(string.Empty).IsValid.Should().BeFalse();
}

/// <summary>What an icon of a file owes as a value object.</summary>
public sealed class PdfAttachmentIconContract : ValueObjectContract<PdfAttachmentIcon, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Paperclip", "Of our own", "é", "ÿ"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0b", "\u0100", new string('a', 128)];
}

/// <summary>What a stamp's name owes as a value object.</summary>
public sealed class PdfStampNameContract : ValueObjectContract<PdfStampName, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Approved", "Of our own", "é", "ÿ"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0b", "\u0100", new string('a', 128)];
}

/// <summary>What a line's ending owes as a value object.</summary>
public sealed class PdfLineEndingContract : ValueObjectContract<PdfLineEnding, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["OpenArrow", "Of our own", "é", "ÿ"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0b", "\u0100", new string('a', 128)];
}

/// <summary>What a review state owes as a value object.</summary>
public sealed class PdfReviewStateContract : ValueObjectContract<PdfReviewState, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Accepted", "Of our own", "é", "承認"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0b", new string('a', 128)];

    [Fact]
    public void An_empty_text_is_not_valid() => PdfReviewState.ValidateValue(string.Empty).IsValid.Should().BeFalse();
}
