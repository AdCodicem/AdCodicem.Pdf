namespace AdCodicem.Pdf.Validation;

/// <summary>What the stream rules make of a stream whose length the file did not confirm.</summary>
internal enum StreamLengthVerdict
{
    /// <summary>Nothing the stream rules judge: the length is a guard's, which reported it.</summary>
    None,

    /// <summary>The <c>/Length</c> is wrong, and an <c>endstream</c> ends the data (<see cref="PdfValidationRuleIds.StreamLengthWrong"/>).</summary>
    LengthWrong,

    /// <summary>
    /// No <c>endstream</c>, the declared length confirmed by its object's <c>endobj</c>
    /// (<see cref="PdfValidationRuleIds.StreamEndStreamMissing"/>).
    /// </summary>
    EndStreamMissing,

    /// <summary>Nothing confirms where the data ends (<see cref="PdfValidationRuleIds.StreamEndUnconfirmed"/>).</summary>
    EndUnconfirmed,
}
