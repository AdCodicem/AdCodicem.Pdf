using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>The case file M09 stamps the pieces of: a contract and its schedule, two exhibits of the schedule, a tagged chapter and slides.</summary>
public static class ExhibitSet
{
    /// <summary>The firm each stamp names.</summary>
    public const string Firm = "Cabinet Martin";

    /// <summary>The piece whose PDF/UA-1 claim veraPDF upholds.</summary>
    public const string Tagged = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf";

    /// <summary>The stamp: the French preset, a separator before each piece.</summary>
    public static PdfExhibitStamp Stamp { get; } = PdfExhibitStamp.French(Firm).ToBuilder().InsertSeparators("Pièce n°\u00A0{piece}").Build();

    /// <summary>The pieces, in the case file's order: the number, the title and the file of each.</summary>
    public static IReadOnlyList<(string Number, string Title, string File)> Pieces { get; } =
    [
        ("1", "Contrat de prestation", "documents/contract/chromium-contract-fr.pdf"),
        ("2", "Annexe au contrat", "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf"),
        ("2.1", "Avis d'enquête", "vendor/us-federal/xerox-workcentre-5335-ocr-hud-fonsi-linearized.pdf"),
        ("2.2", "Facture", "documents/invoice/libreoffice-invoice-fr.pdf"),
        ("3", "Chapitre d'un ouvrage de référence, extrait de la troisième édition revue et augmentée", Tagged),
        ("4", "Support de formation", "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf"),
    ];

    /// <summary>Stamps each piece as a document, and gives it to <paramref name="save"/> with where it is.</summary>
    public static void EachDocument(Action<string, IPdfDocument, PdfStampedPiece> save)
    {
        ArgumentNullException.ThrowIfNull(save);

        foreach (var (number, title, file) in Pieces)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file));
            save(file, document, new PdfStamper().Stamp(document, Stamp, [new PdfPiece(PdfExhibitNumber.Create(number)) { Title = title }])[0]);
        }
    }

    /// <summary>Assembles the pieces in one volume, stamps them there from the last to the first, and gives the volume to <paramref name="save"/> with where each is, the last first.</summary>
    /// <param name="save">Takes the volume stamped.</param>
    /// <param name="unstamped">Takes it before that.</param>
    public static void AsVolume(Action<IPdfDocument, IReadOnlyList<PdfStampedPiece>> save, Action<IPdfDocument>? unstamped = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        var assembler = new PdfAssembler();
        var volume = new MemoryStream();
        _ = assembler.Write(assembler.Analyze([.. Pieces.Select(static piece => PdfAssemblyPart.FromFile(Corpus.PathOf(piece.File)))]), volume);
        using var document = new PdfReader().Open(volume.ToArray());
        unstamped?.Invoke(document);
        var pieces = new List<PdfPiece>();
        var first = 0;

        foreach (var (number, title, file) in Pieces)
        {
            var count = Corpus.Get(file).Expect.Pages!.Value;
            pieces.Add(new PdfPiece(PdfExhibitNumber.Create(number), [first..(first + count)]) { Title = title });
            first += count;
        }

        pieces.Reverse();
        save(document, new PdfStamper().Stamp(document, Stamp, pieces));
    }
}
