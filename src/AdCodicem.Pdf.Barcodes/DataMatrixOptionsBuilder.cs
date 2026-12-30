using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="DataMatrixOptions"/> a call at a time, from its defaults (<see cref="DataMatrixOptions.CreateBuilder"/>) or from an instance
/// (<see cref="DataMatrixOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class DataMatrixOptionsBuilder
{
    private DataMatrixOptions _options;

    internal DataMatrixOptionsBuilder(DataMatrixOptions options) => _options = options;

    /// <summary>Sets <see cref="DataMatrixOptions.Shape"/> to <see cref="DataMatrixShape.Square"/>, the default.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public DataMatrixOptionsBuilder AsSquare()
    {
        _options = _options with { Shape = DataMatrixShape.Square };
        return this;
    }

    /// <summary>Sets <see cref="DataMatrixOptions.Shape"/> to <see cref="DataMatrixShape.Rectangle"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public DataMatrixOptionsBuilder AsRectangle()
    {
        _options = _options with { Shape = DataMatrixShape.Rectangle };
        return this;
    }

    /// <summary>Has a text outside ASCII say that it is in UTF-8, the default: <see cref="DataMatrixOptions.DeclareEncoding"/> is true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public DataMatrixOptionsBuilder DeclareEncoding()
    {
        _options = _options with { DeclareEncoding = true };
        return this;
    }

    /// <summary>Leaves a reader to guess the encoding of a text: <see cref="DataMatrixOptions.DeclareEncoding"/> is false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public DataMatrixOptionsBuilder LeaveEncodingUndeclared()
    {
        _options = _options with { DeclareEncoding = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public DataMatrixOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static DataMatrixOptions Apply(Action<DataMatrixOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = DataMatrixOptions.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
