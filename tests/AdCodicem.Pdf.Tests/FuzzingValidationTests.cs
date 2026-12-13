using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The validator's target of the mutation campaign (<see cref="FuzzingTests"/>): every mutant the reader opens is
/// validated, under the same budgets, and no exception is allowed.
/// </summary>
public sealed class FuzzingValidationTests
{
    [Theory]
    [MemberData(nameof(FuzzingTests.SeedDocuments), MemberType = typeof(FuzzingTests))]
    public void Validating_a_mutated_document_the_reader_opens_reports_rather_than_throws(string file)
    {
        // The validator walks the page tree and every object the trailer reaches: a mutation there must give
        // findings, within the same budgets as reading, never an exception.
        var original = Corpus.Read(file);

        for (var seed = 0; seed < FuzzingTests.Iterations; seed++)
        {
            var mutated = FuzzingTests.Mutate(original, seed);
            PdfDocument document;

            try
            {
                document = new PdfReader(FuzzingTests.ReaderOptions).Open(mutated);
            }
            catch (PdfException)
            {
                // Refused at opening, which FuzzingTests holds to its own outcome.
                continue;
            }

            using (document)
            {
                FuzzingTests.Survives(
                    () => new PdfValidator().Validate(document),
                    mutated,
                    $"validating {Corpus.Get(file).Name}, seed {seed}",
                    allowTypedExceptions: false);
            }
        }
    }
}
