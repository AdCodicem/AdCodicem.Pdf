using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Judges and describes what the reader found of a stream whose length the file did not confirm
/// (<see cref="PdfFileReader.TryGetStreamLengthFault"/>), for the three length rules, which read no stream data.
/// </summary>
/// <remarks>
/// The reader records such a stream only where it reported it — as <c>stream.length-invalid</c> or
/// <c>stream.truncated</c> —, as its reading kept it last, by object number: the rules ask it of the streams the validation
/// lists (<see cref="ValidationContext.JudgedStreams"/>): those the object graph walked; the object streams the chain's
/// index or the rebuilt one places objects in, as the probe's reading found them; the cross-reference streams the chain
/// read, as their reading for the chain recorded them; and, once the index is rebuilt, those its scan met. So what the
/// caller read before validating, of those streams or of others, changes nothing (ADR 50) — but where the reader's searches for <c>endstream</c>, or the lengths it takes without
/// reading where the data ends, had read as much of the file as they may, which only objects that share a stretch of the
/// file make them do: what the reader recorded then depends on which object was read first, as the walks' reads do (#280). A length a guard cut or left out of the index is the guard's, and the reader records
/// it only where the data's end is the file's fault still: an <c>endstream</c> missing.
/// </remarks>
internal static class StreamLengthJudge
{
    /// <summary>Gives what the stream rules make of <paramref name="fault"/>.</summary>
    public static StreamLengthVerdict Judge(in StreamLengthFault fault)
    {
        // Data kept short of a length an endstream confirmed, or read empty: what the reader took is not what confirmed it.
        if (fault.KeptShort)
        {
            return StreamLengthVerdict.EndUnconfirmed;
        }

        return fault.EndStream switch
        {
            EndStreamState.Found => fault.Form is StreamLengthForm.ObjectUnindexed or StreamLengthForm.ObjectCut
                ? StreamLengthVerdict.None
                : StreamLengthVerdict.LengthWrong,
            EndStreamState.MissingBeforeEndObj when fault.Declared == fault.Taken => StreamLengthVerdict.EndStreamMissing,
            _ => StreamLengthVerdict.EndUnconfirmed,
        };
    }

    /// <summary>
    /// Tells whether the data the reader took is the file's and has another length than <paramref name="fault"/>'s
    /// <c>/Length</c> gives: ended by an <c>endstream</c>, or, for want of one, by the object's <c>endobj</c>, the next object
    /// or the end of the file. Not where what ended it is a guard's, which cut the <c>/Length</c> or left it out of the index,
    /// or a bound of the reader's, which kept the data short, took no more than an <see cref="int"/> counts or searched for no
    /// <c>endstream</c>, nor where the <c>/Length</c> runs past the next object with neither <c>endstream</c> nor
    /// <c>endobj</c> before it, which may be one the data itself holds, a PDF file attached as it is: the length declared may
    /// then be the right one, or nearer to it.
    /// </summary>
    public static bool IsCorrected(in StreamLengthFault fault) =>
        fault.Declared != fault.Taken && fault.Taken < int.MaxValue && !fault.KeptShort && fault.EndStream != EndStreamState.NotSearched &&
        !(fault.EndStream == EndStreamState.MissingBeforeNextObject && fault.Declared > fault.Taken) &&
        fault.Form is not (StreamLengthForm.ObjectUnindexed or StreamLengthForm.ObjectCut);

    /// <summary>Gives where a finding on stream <paramref name="id"/> is placed: at the object, where its data starts.</summary>
    public static PdfValidationLocation Locate(PdfObjectId id, in StreamLengthFault fault) =>
        PdfValidationLocation.OfObject(id, fault.DataStart);

    /// <summary>Says how the <c>/Length</c> of stream <paramref name="id"/> was written: "The stream in object 4 0 has no /Length".</summary>
    public static string DescribeLength(PdfObjectId id, in StreamLengthFault fault)
    {
        var through = fault.Reference is { } reference
            ? string.Create(CultureInfo.InvariantCulture, $" through object {reference.Number} {reference.Generation}")
            : string.Empty;
        var named = fault.Reference is { } target
            ? string.Create(CultureInfo.InvariantCulture, $"object {target.Number} {target.Generation}")
            : "an object";

        var length = fault.Form switch
        {
            StreamLengthForm.Absent => "has no /Length",
            StreamLengthForm.NotAnInteger => $"has a /Length{through} that is {fault.Kind ?? "not an integer"}",
            StreamLengthForm.OutOfRange => string.Create(
                CultureInfo.InvariantCulture, $"has a /Length{through} of {fault.Declared}, which no stream can have"),
            StreamLengthForm.ObjectMissing => $"has a /Length naming {named}, which the file lacks",
            StreamLengthForm.ObjectUnreadable => $"has a /Length naming {named}, which could not be read",
            StreamLengthForm.ObjectChainCut => $"has a /Length naming {named}, whose chain of references reaches no value",
            _ when fault.Declared is { } declared => string.Create(CultureInfo.InvariantCulture, $"declares a /Length of {declared}{through}"),
            _ => $"has a /Length{through} the reader could not take",
        };

        return string.Create(CultureInfo.InvariantCulture, $"The stream in object {id.Number} {id.Generation} {length}");
    }

    /// <summary>Says where no <c>endstream</c> was found, or why the data ended short, for a stream whose end nothing confirms.</summary>
    public static string DescribeEnd(in StreamLengthFault fault) => fault.EndStream switch
    {
        EndStreamState.MissingBeforeNextObject when fault.NextObject is { } next => string.Create(
            CultureInfo.InvariantCulture, $"no endstream follows its data before the next object, at offset {next}"),
        EndStreamState.MissingBeforeNextObject => "no endstream follows its data before the next object",
        EndStreamState.MissingBeforeEndOfFile => "no endstream follows its data before the end of the file",
        EndStreamState.MissingBeforeEndObj => "no endstream follows its data before its object's endobj, which the declared length does not reach",
        EndStreamState.NotSearched => "no endstream follows its data within what the reader searched, the document's searches having read as much of the file as they may",
        EndStreamState.PastPlacedObject when fault.NextObject is { } placed => string.Create(
            CultureInfo.InvariantCulture, $"its data was ended at offset {placed}, where an index places an object inside it, short of the length that ends it"),
        _ => "its data was read empty, the objects the indexes place inside it ending it short of the length that ends it",
    };
}
