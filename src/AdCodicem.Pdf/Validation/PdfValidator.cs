using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Validates documents against a profile, and says what is wrong with them — separately from whether they
/// could be read at all.
/// </summary>
/// <remarks>
/// <para>
/// A validator holds no state beyond its options, so one instance serves any number of threads and can be
/// registered as a singleton, as the <see cref="IPdfValidator"/> its callers depend on. A <see cref="PdfDocument"/>, on the
/// other hand, belongs to one thread at a time, validation included.
/// </para>
/// <para>
/// Validation reads through the document lazily, once it has settled the index as the next paragraph says, and within
/// the document's reader limits: what its rules resolve joins the document's cache — the cross-reference rules read each
/// object stream, and the objects its decoding keys lead through, outside it, where the file's own index places them, or,
/// for the objects written as a stream that only an index the reader rebuilt places, where that index places their
/// stream —, and what the reader notices on the way joins <see cref="PdfDocument.Diagnostics"/>. Opening the document with
/// raised limits lets it check more. The rules are one of the library's walks that
/// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> bounds: what that guard leaves unread is the reader's limit,
/// not a fault of the file, as for any guard.
/// </para>
/// <para>
/// Before its first rule, it rebuilds the document's index when a read could still set off that rebuild — the index is
/// incomplete through damage, or an entry places its object where neither its offset nor the 512 bytes either side of it
/// hold its header —, as reading that object would. No rule then reads part of the document before a rebuild and part
/// after it, and two validations of the same document give the same report, whatever the caller read before them (#237).
/// Five things change that: the caller changing the document between them; a rebuild that reaches a guard of a document
/// opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, which throws once, in the first validation, the index
/// rebuilt whole — a later validation throws only where its rules read what the guard cut or left out, as any read
/// does —; a file crafted so that where a damaged stream's data ends depends on which stream was read first (#138); a
/// file whose object streams the rules decode again past <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>,
/// where what the reader kept before the validation decides which objects that guard leaves unread; and a thread with
/// little stack, where the reader's stack probe cuts sooner, even with nothing read first, and so does the probe the
/// walks of the object streams make before each level they go down, which the document reports (#312). A load past the
/// reader's deepest nesting does not make the report depend on what was read before (#163), nor does a value an object
/// stream's decoding reads that a stream on a loop holds (#313).
/// </para>
/// </remarks>
public sealed class PdfValidator : IPdfValidator
{
    /// <summary>Initializes a validator.</summary>
    /// <param name="options">How to validate; <see cref="PdfValidatorOptions.Default"/> when null.</param>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfValidator(PdfValidatorOptions? options = null) => Options = options ?? PdfValidatorOptions.Default;

    /// <summary>Initializes a validator with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how to validate, from <see cref="PdfValidatorOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfValidator(Action<PdfValidatorOptionsBuilder> configure)
        : this(PdfValidatorOptionsBuilder.Apply(PdfValidatorOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfValidatorOptions Options { get; }

    /// <summary>Validates a document against the profile of <see cref="Options"/>.</summary>
    /// <param name="document">A document the caller opened, and keeps: it is left open.</param>
    /// <param name="progress">
    /// Where the validation reports how far it has gone (<see cref="PdfProgressStage.Validating"/>, a unit a rule, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index before its first rule), or null. It is called on
    /// the validation's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the validation, checked before each rule, and before each object, page or entry its walks visit.
    /// </param>
    /// <returns>What the profile found, which is empty for a sound document.</returns>
    /// <remarks>
    /// A document the reader could open is reported on, never refused: what is wrong with it is what the report
    /// is for. A validation canceled leaves the document as usable as before it: what it read stays read, a rebuild of the
    /// index it began is run again before anything describes or reads the index (<see cref="PdfDocument"/>), and the next
    /// validation gives the report an uninterrupted one would have given.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one a <see cref="PdfReader"/> opened.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="document"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save or another validation runs on <paramref name="document"/>, or it is reading an object or rebuilding its index: the validation was
    /// started while a <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the
    /// caller's source.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Validation reached one of the document's reader limits — in a rule, or in the rebuild it runs before the first —, and
    /// the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>. Without it, a rule reports at most that
    /// what the reader cut was not checked whole.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfValidationReport Validate(
        IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        ValidateUnder(PdfDocument.Of(document), new OperationMonitor(progress, cancellationToken));

    /// <summary>
    /// Validates a document as <see cref="Validate(IPdfDocument, IProgress{PdfProgress}?, CancellationToken)"/> does, under a
    /// monitor already made: the tests cancel at each of its checks in turn.
    /// </summary>
    internal PdfValidationReport ValidateUnder(PdfDocument document, OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.ThrowIfDisposed();
        var reader = document.Reader;

        // Refused from inside a save or another validation, whose token and reporter it would take; ended below.
        document.BeginOperation(PdfDocument.ValidationOperation);

        // The validation is one operation under the caller's token and reporter, its rebuild before the first rule included;
        // what the caller reads after checks and reports nothing (ADR 61).
        reader.BeginOperation(monitor);

        // The rules judge the file as it is read: the edits recorded in the document's change set are not the file's, and
        // every object a rule reads is then one the reader read — read-only, a tree the parser built, which no walk can find
        // a cycle in (ADR 59, #310).
        document.BeginFileRead();

        try
        {
            reader.Monitor.Check();

            // A rebuild a read could still set off runs now, before the first rule: every rule then reads the document as it
            // stays, whatever was read before this validation and whatever the rules read (#237).
            reader.SettleIndex();
            return RunRules(document);
        }
        finally
        {
            document.EndFileRead();
            reader.EndOperation();
            document.EndOperation();
        }
    }

    /// <summary>Runs the profile's rules over a document whose index is settled, a rule a unit of the validation.</summary>
    private PdfValidationReport RunRules(PdfDocument document)
    {
        var reader = document.Reader;
        var profile = Options.Profile;
        var context = new ValidationContext(document, Options.FindingCapacity);
        var skipped = Options.IncludeContentRules ? (IReadOnlyList<PdfValidationRuleId>)[] : profile.ContentRuleIds;
        var total = Options.IncludeContentRules ? profile.Rules.Count : profile.Rules.Count - profile.ContentRuleIds.Count;
        var done = 0;
        reader.Monitor.Start(PdfProgressStage.Validating, total);

        // The rules are one of the library's walks: what they decode again of the object streams the reader let go is
        // weighed against PdfReaderLimits.MaxObjectStreamDecodePasses (#181).
        reader.BeginWalk("validation");

        try
        {
            for (var index = 0; index < profile.Rules.Count; index++)
            {
                var rule = profile.Rules[index];

                // A content rule left out reads no stream data, and the report names it (ADR 57).
                if (rule.ReadsContent && !Options.IncludeContentRules)
                {
                    continue;
                }

                reader.Monitor.Advance(done);
                rule.Check(context);
                done++;
            }
        }
        finally
        {
            reader.EndWalk();
        }

        reader.Monitor.End(done);
        return context.ToReport(profile, skipped);
    }
}
