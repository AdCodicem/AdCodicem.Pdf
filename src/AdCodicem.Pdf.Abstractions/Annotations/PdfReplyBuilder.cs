using System.Runtime.CompilerServices;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfReply"/> a call at a time (<see cref="PdfReply.CreateBuilder"/>), or from an instance (<see cref="PdfReply.ToBuilder"/>).</summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it. A builder is not safe to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfReplyBuilder
{
    private PdfReply _reply;

    internal PdfReplyBuilder(PdfReply reply) => _reply = reply;

    /// <summary>Sets <see cref="PdfReply.Contents"/>.</summary>
    /// <param name="text">What the answer says.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a lone surrogate.</exception>
    public PdfReplyBuilder Saying(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _reply = _reply with { Contents = text };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Contents"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReplyBuilder WithoutContents()
    {
        _reply = _reply with { Contents = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Author"/>.</summary>
    /// <param name="author">Who answers.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> has a lone surrogate.</exception>
    public PdfReplyBuilder By(string author)
    {
        ArgumentNullException.ThrowIfNull(author);
        _reply = _reply with { Author = author };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Author"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReplyBuilder WithoutAuthor()
    {
        _reply = _reply with { Author = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Subject"/>.</summary>
    /// <param name="subject">What the answer is about, in a few words.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="subject"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="subject"/> has a lone surrogate.</exception>
    public PdfReplyBuilder About(string subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        _reply = _reply with { Subject = subject };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Subject"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReplyBuilder WithoutSubject()
    {
        _reply = _reply with { Subject = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Date"/>.</summary>
    /// <param name="date">When the answer was made.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReplyBuilder At(DateTimeOffset date)
    {
        _reply = _reply with { Date = date };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Date"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReplyBuilder WithoutDate()
    {
        _reply = _reply with { Date = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Name"/>.</summary>
    /// <param name="name">What the answer is known by among the annotations of its page.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="name"/> is empty, or holds a control character or a lone surrogate.</exception>
    public PdfReplyBuilder KnownAs(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _reply = _reply with { Name = PdfAnnotationName.Create(name) };
        return this;
    }

    /// <summary>Sets <see cref="PdfReply.Name"/> to null: the annotator derives one.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReplyBuilder WithoutName()
    {
        _reply = _reply with { Name = null };
        return this;
    }

    /// <summary>Gives the answer as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfReply Build() => _reply;

    /// <summary>Gives what <paramref name="configure"/> makes of an answer that says nothing.</summary>
    /// <param name="configure">Says what the answer says.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfReply Apply(Action<PdfReplyBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = PdfReply.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
