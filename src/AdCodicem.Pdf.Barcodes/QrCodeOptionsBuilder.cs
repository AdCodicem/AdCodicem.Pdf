using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="QrCodeOptions"/> a call at a time, from its defaults (<see cref="QrCodeOptions.CreateBuilder"/>) or from an instance
/// (<see cref="QrCodeOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class QrCodeOptionsBuilder
{
    private QrCodeOptions _options;

    internal QrCodeOptionsBuilder(QrCodeOptions options) => _options = options;

    /// <summary>Sets <see cref="QrCodeOptions.Correction"/> to <see cref="QrCodeCorrection.Low"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public QrCodeOptionsBuilder CorrectLow() => Correct(QrCodeCorrection.Low);

    /// <summary>Sets <see cref="QrCodeOptions.Correction"/> to <see cref="QrCodeCorrection.Medium"/>, the default.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public QrCodeOptionsBuilder CorrectMedium() => Correct(QrCodeCorrection.Medium);

    /// <summary>Sets <see cref="QrCodeOptions.Correction"/> to <see cref="QrCodeCorrection.Quartile"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public QrCodeOptionsBuilder CorrectQuartile() => Correct(QrCodeCorrection.Quartile);

    /// <summary>Sets <see cref="QrCodeOptions.Correction"/> to <see cref="QrCodeCorrection.High"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public QrCodeOptionsBuilder CorrectHigh() => Correct(QrCodeCorrection.High);

    /// <summary>Sets <see cref="QrCodeOptions.MinimumVersion"/>.</summary>
    /// <param name="version">The smallest version the code may have, 1 to 40.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjects.ValueObjectException"><paramref name="version"/> is not from 1 to 40.</exception>
    public QrCodeOptionsBuilder AtLeastVersion(int version)
    {
        _options = _options with { MinimumVersion = QrCodeVersion.Create(version) };
        return this;
    }

    /// <summary>Has a text outside ASCII say that it is in UTF-8, the default: <see cref="QrCodeOptions.DeclareEncoding"/> is true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public QrCodeOptionsBuilder DeclareEncoding()
    {
        _options = _options with { DeclareEncoding = true };
        return this;
    }

    /// <summary>Leaves a reader to guess the encoding of a text: <see cref="QrCodeOptions.DeclareEncoding"/> is false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public QrCodeOptionsBuilder LeaveEncodingUndeclared()
    {
        _options = _options with { DeclareEncoding = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public QrCodeOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static QrCodeOptions Apply(Action<QrCodeOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = QrCodeOptions.CreateBuilder();
        configure(builder);
        return builder.Build();
    }

    private QrCodeOptionsBuilder Correct(QrCodeCorrection correction)
    {
        _options = _options with { Correction = correction };
        return this;
    }
}
