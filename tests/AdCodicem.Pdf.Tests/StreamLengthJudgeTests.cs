using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What the length rules make of each record the reader keeps of a stream whose length the file did not confirm, and how
/// they say it: the reader's records built directly, many of them reachable only through crafted overlapping objects or a
/// spent search budget.
/// </summary>
public class StreamLengthJudgeTests
{
    private static readonly PdfObjectId Stream = new(4);

    [Theory]
    [InlineData((int)StreamLengthForm.Integer, (int)EndStreamState.Found, 10L, 12, (int)StreamLengthVerdict.LengthWrong)]
    [InlineData((int)StreamLengthForm.ObjectCut, (int)EndStreamState.Found, 10L, 12, (int)StreamLengthVerdict.None)]
    [InlineData((int)StreamLengthForm.ObjectUnindexed, (int)EndStreamState.Found, null, 12, (int)StreamLengthVerdict.None)]
    [InlineData((int)StreamLengthForm.Integer, (int)EndStreamState.MissingBeforeEndObj, 10L, 10, (int)StreamLengthVerdict.EndStreamMissing)]
    [InlineData((int)StreamLengthForm.Integer, (int)EndStreamState.MissingBeforeEndObj, 10L, 8, (int)StreamLengthVerdict.EndUnconfirmed)]
    [InlineData((int)StreamLengthForm.Integer, (int)EndStreamState.MissingBeforeNextObject, 10L, 10, (int)StreamLengthVerdict.EndUnconfirmed)]
    [InlineData((int)StreamLengthForm.Integer, (int)EndStreamState.NotSearched, 10L, 10, (int)StreamLengthVerdict.EndUnconfirmed)]
    [InlineData((int)StreamLengthForm.Integer, (int)EndStreamState.PastPlacedObject, 10L, 6, (int)StreamLengthVerdict.EndUnconfirmed)]
    [InlineData((int)StreamLengthForm.ObjectCut, (int)EndStreamState.ReadEmpty, 10L, 0, (int)StreamLengthVerdict.EndUnconfirmed)]
    public void A_record_is_judged_by_where_its_endstream_was_and_whose_its_length_is(
        int form, int endStream, long? declared, int taken, int verdict)
    {
        // The reader's enums are internal: the rows give them by value, named in the attributes.
        StreamLengthJudge.Judge(Fault((StreamLengthForm)form, (EndStreamState)endStream, declared, taken)).Should().Be((StreamLengthVerdict)verdict);
    }

    [Theory]
    [InlineData((int)StreamLengthForm.OutOfRange, -2L, null, "The stream in object 4 0 has a /Length of -2, which no stream can have")]
    [InlineData((int)StreamLengthForm.ObjectUnreadable, null, 9, "The stream in object 4 0 has a /Length naming object 9 0, which could not be read")]
    [InlineData((int)StreamLengthForm.ObjectChainCut, null, 9, "The stream in object 4 0 has a /Length naming object 9 0, whose chain of references reaches no value")]
    [InlineData((int)StreamLengthForm.ObjectMissing, null, null, "The stream in object 4 0 has a /Length naming an object, which the file lacks")]
    [InlineData((int)StreamLengthForm.Integer, 12L, 9, "The stream in object 4 0 declares a /Length of 12 through object 9 0")]
    [InlineData((int)StreamLengthForm.ObjectCut, null, 9, "The stream in object 4 0 has a /Length through object 9 0 the reader could not take")]
    [InlineData((int)StreamLengthForm.NotAnInteger, null, null, "The stream in object 4 0 has a /Length that is not an integer")]
    public void A_length_is_described_as_the_file_wrote_it(int form, long? declared, int? reference, string description)
    {
        var fault = Fault((StreamLengthForm)form, EndStreamState.Found, declared, 10) with
        {
            Reference = reference is { } number ? new PdfObjectId(number) : null,
        };

        StreamLengthJudge.DescribeLength(Stream, fault).Should().Be(description);
    }

    [Theory]
    [InlineData((int)EndStreamState.MissingBeforeNextObject, 700L, "no endstream follows its data before the next object, at offset 700")]
    [InlineData((int)EndStreamState.MissingBeforeNextObject, null, "no endstream follows its data before the next object")]
    [InlineData((int)EndStreamState.MissingBeforeEndOfFile, null, "no endstream follows its data before the end of the file")]
    [InlineData((int)EndStreamState.MissingBeforeEndObj, null, "no endstream follows its data before its object's endobj, which the declared length does not reach")]
    [InlineData((int)EndStreamState.NotSearched, null, "no endstream follows its data within what the reader searched, the document's searches having read as much of the file as they may")]
    [InlineData((int)EndStreamState.PastPlacedObject, 650L, "its data was ended at offset 650, where an index places an object inside it, short of the length that ends it")]
    [InlineData((int)EndStreamState.ReadEmpty, null, "its data was read empty, the objects the indexes place inside it ending it short of the length that ends it")]
    public void Where_no_endstream_confirms_the_data_is_said(int endStream, long? nextObject, string description)
    {
        var fault = Fault(StreamLengthForm.Integer, (EndStreamState)endStream, 10, 10) with { NextObject = nextObject };

        StreamLengthJudge.DescribeEnd(fault).Should().Be(description);
    }

    private static StreamLengthFault Fault(StreamLengthForm form, EndStreamState endStream, long? declared, int taken) => new()
    {
        Form = form,
        Declared = declared,
        Taken = taken,
        Found = endStream == EndStreamState.Found ? taken : null,
        EndStream = endStream,
        DataStart = 600,
    };
}
