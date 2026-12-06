namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>One embedded signature as pyHanko reads it (<see cref="PyHankoReferee.CoverageAsync"/>).</summary>
/// <param name="Field">The signature field's fully qualified name.</param>
/// <param name="ByteRange">The <c>/ByteRange</c>, as written: offset and length pairs.</param>
/// <param name="Coverage">What the byte range covers.</param>
public sealed record PyHankoSignature(string Field, IReadOnlyList<long> ByteRange, PyHankoCoverage Coverage);
