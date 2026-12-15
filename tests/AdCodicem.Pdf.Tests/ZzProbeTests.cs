#pragma warning disable CA1305
using System.Text;
using AdCodicem.Pdf.Documents;


namespace AdCodicem.Pdf.Tests;

public class ZzProbeTests
{
    private static byte[] Build(bool idInOld)
    {
        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");
        var o1 = sb.Length; sb.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var o2 = sb.Length; sb.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>\nendobj\n");
        var o3 = sb.Length; sb.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n");
        var x1 = sb.Length;
        sb.Append("xref\n0 4\n0000000000 65535 f \n");
        sb.Append($"{o1:D10} 00000 n \n{o2:D10} 00000 n \n{o3:D10} 00000 n \n");
        sb.Append("trailer\n<< /Size 4 /Root 1 0 R " + (idInOld ? "/ID [<AABB> <AABB>] " : "") + ">>\nstartxref\n" + x1 + "\n%%EOF\n");
        var x2 = sb.Length;
        sb.Append("xref\n0 4\n0000000000 65535 f \n");
        sb.Append($"{o1:D10} 00000 n \n{o2:D10} 00000 n \n{99999:D10} 00000 n \n");
        sb.Append("trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n" + x2 + "\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    [Fact]
    public void Probe()
    {
        var bytes = Build(true);
        using (var d = new PdfReader().Open(bytes))
        {
            Console.Error.WriteLine("open id: " + (d.Trailer.ContainsKey(AdCodicem.Pdf.Objects.PdfName.ID)));
            _ = d.Pages.Count;
            Console.Error.WriteLine("after id: " + (d.Trailer.ContainsKey(AdCodicem.Pdf.Objects.PdfName.ID)));
            foreach (var x in d.Diagnostics) Console.Error.WriteLine(x.ToString());
        }
        var a = new PdfAssembler();
        var plan = a.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]);
        var r = a.Write(plan, new MemoryStream());
        Console.Error.WriteLine("written " + r.Diagnostics.Count);
    }
}
public class ZzProbe2Tests
{
    [Fact]
    public void Corpus()
    {
        var a = new PdfAssembler(new PdfAssemblyOptions { SignedParts = PdfSignedPartPolicy.CarryUnsigned, CertifiedParts = PdfCertifiedPartPolicy.Insist });
        foreach (var f in Directory.GetFiles("/home/user/AdCodicem.Pdf/tests/corpus", "*.pdf", SearchOption.AllDirectories))
        {
            IPdfAssemblyPlan plan;
            try { plan = a.Analyze([PdfAssemblyPart.FromFile(f)]); } catch (Exception) { continue; }
            Console.Error.WriteLine("ok");
            try { a.Write(plan, new MemoryStream()); }
            catch (ArgumentException e) when (e.Message.Contains("not the one analyzed", StringComparison.Ordinal)) { Console.Error.WriteLine("FP " + f); }
            catch (Exception e) { Console.Error.WriteLine("other " + f + " " + e.GetType().Name); }
        }
    }
}
public class ZzProbe3Tests
{
    [Fact]
    public void Held()
    {
        var a = new PdfAssembler(new PdfAssemblyOptions { SignedParts = PdfSignedPartPolicy.CarryUnsigned, CertifiedParts = PdfCertifiedPartPolicy.Insist });
        int ok = 0;
        foreach (var f in Directory.GetFiles("/home/user/AdCodicem.Pdf/tests/corpus", "*.pdf", SearchOption.AllDirectories))
        {
            PdfDocument d;
            try { d = new PdfReader().Open(f); } catch (Exception) { continue; }
            using (d)
            {
                IPdfAssemblyPlan plan;
                try { plan = a.Analyze([PdfAssemblyPart.FromDocument(d), PdfAssemblyPart.FromDocument(d), PdfAssemblyPart.FromFile(f), PdfAssemblyPart.FromFile(f)]); } catch (Exception) { continue; }
                try { var r = a.Write(plan, new MemoryStream()); ok++; if (r.Diagnostics.Any(x => x.Part == 1)) Console.Error.WriteLine("part1 " + f);
                    var p0 = r.Diagnostics.Count(x => x.Part == 2); var p1 = r.Diagnostics.Count(x => x.Part == 3); if (p0 != p1) Console.Error.WriteLine($"asym {p0} {p1} {f}"); }
                catch (Exception e) { Console.Error.WriteLine("other " + f + " " + e.GetType().Name + " " + e.Message); }
            }
        }
        Console.Error.WriteLine("count " + ok);
    }
}
