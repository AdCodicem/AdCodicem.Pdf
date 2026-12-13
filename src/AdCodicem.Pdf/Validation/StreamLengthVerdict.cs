namespace AdCodicem.Pdf.Validation;

/// <summary>What the stream rules make of a stream whose length the file did not confirm.</summary>
internal enum StreamLengthVerdict
{
    /// <summary>Nothing the stream rules judge: the length is a guard's, which reported it.</summary>
    None,

    /// <summary>The <c>/Length</c> is wrong, and an <c>endstream</c> ends the data (<see cref="PdfValidationRuleId.StreamLengthWrong"/>).</summary>
    LengthWrong,

    /// <summary>
    /// No <c>endstream</c>, the declared length confirmed by its object's <c>endobj</c>
    /// (<see cref="PdfValidationRuleId.StreamEndStreamMissing"/>).
    /// </summary>
    EndStreamMissing,

    /// <summary>Nothing confirms where the data ends (<see cref="PdfValidationRuleId.StreamEndUnconfirmed"/>).</summary>
    EndUnconfirmed,
}
