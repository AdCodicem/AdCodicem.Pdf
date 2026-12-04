namespace AdCodicem.Pdf.IO;

/// <summary>
/// Where the reader's counts of the cuts a read keeps for itself alone stood at a moment
/// (<see cref="PdfFileReader.CutTransientlySince"/>).
/// </summary>
/// <param name="Nesting">How many loads <see cref="Documents.PdfReaderLimits.MaxNestedLoads"/> had cut, and reads served what it cut.</param>
/// <param name="Transient">How many loads or parses the thread's stack had cut, and objects a probe had read as null.</param>
/// <param name="Holders">How many objects a probe had read as null.</param>
internal readonly record struct TransientCutMark(int Nesting, int Transient, int Holders);
