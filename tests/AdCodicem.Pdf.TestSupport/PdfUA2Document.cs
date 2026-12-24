namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A document of two pages that keeps its PDF/UA-2 claim, as veraPDF's profile checks it: a tagged square on each, and a link
/// from the first to the second.
/// </summary>
public static class PdfUA2Document
{
    private const string Packet = """
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/">
        <pdfuaid:part>2</pdfuaid:part><pdfuaid:rev>2024</pdfuaid:rev>
        <dc:title><rdf:Alt><rdf:li xml:lang="x-default">Two pages</rdf:li></rdf:Alt></dc:title>
        </rdf:Description></rdf:RDF></x:xmpmeta>
        <?xpacket end="w"?>
        """;

    private const string Box = "/A << /O /Layout /BBox [10 10 30 30] /Placement /Block >>";

    /// <summary>Builds the document.</summary>
    /// <param name="tagged">Whether the second page's square is an element's content; an artifact otherwise, on a page no element is on.</param>
    /// <param name="catalog">What the catalog holds more, such as an outline or named destinations.</param>
    /// <param name="objects">Objects it leads to, numbered from 20.</param>
    public static byte[] Build(bool tagged = true, string catalog = "", params string[] objects)
    {
        var second = tagged ? "14 0 R" : "12 0 R";
        var builder = new TestPdfBuilder();

        for (var at = 0; at < objects.Length; at++)
        {
            _ = builder.WithObject(20 + at, objects[at]);
        }

        return builder
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Lang (en) /MarkInfo << /Marked true >> /ViewerPreferences << /DisplayDocTitle true >> /Metadata 9 0 R /StructTreeRoot 10 0 R {catalog} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] /Resources << >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R /StructParents 0 /Tabs /S /Annots [7 0 R] >>")
            .WithObject(4, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Tabs /S {(tagged ? "/StructParents 1" : string.Empty)} >>")
            .WithObject(5, Stream("/Figure << /MCID 0 >> BDC 10 10 20 20 re f EMC /Link << /MCID 1 >> BDC 50 50 20 20 re f EMC"))
            .WithObject(6, Stream(tagged ? "/Figure << /MCID 0 >> BDC 10 10 20 20 re f EMC" : "/Artifact BMC 10 10 20 20 re f EMC"))
            .WithObject(7, $"<< /Type /Annot /Subtype /Link /Rect [50 50 70 70] /F 4 /Contents (To the second page) /StructParent 2 /P 3 0 R /A << /S /GoTo /D [4 0 R /Fit] /SD [{second} /Fit] >> >>")
            .WithObject(9, Stream(Packet, "/Type /Metadata /Subtype /XML"))
            .WithObject(10, "<< /Type /StructTreeRoot /K [11 0 R] /ParentTree 15 0 R /ParentTreeNextKey 3 /Namespaces [16 0 R] >>")
            .WithObject(11, $"<< /Type /StructElem /S /Document /NS 16 0 R /P 10 0 R /K [12 0 R 13 0 R {(tagged ? "14 0 R" : string.Empty)}] >>")
            .WithObject(12, $"<< /Type /StructElem /S /Figure /NS 16 0 R /P 11 0 R /Pg 3 0 R /K 0 /Alt (A square) {Box} >>")
            .WithObject(13, "<< /Type /StructElem /S /Link /NS 16 0 R /P 11 0 R /Pg 3 0 R /K [1 << /Type /OBJR /Obj 7 0 R /Pg 3 0 R >>] /Alt (To the second page) >>")
            .WithObject(14, $"<< /Type /StructElem /S /Figure /NS 16 0 R /P 11 0 R /Pg 4 0 R /K 0 /Alt (A second square) {Box} >>")
            .WithObject(15, $"<< /Nums [0 [12 0 R 13 0 R] {(tagged ? "1 [14 0 R]" : string.Empty)} 2 13 0 R] >>")
            .WithObject(16, "<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>")
            .BuildClassic(rootNumber: 1, trailerEntries: "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]", version: "2.0");
    }

    private static string Stream(string data, string entries = "") => $"<< {entries} /Length {data.Length} >>\nstream\n{data}\nendstream";
}
