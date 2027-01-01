namespace AdCodicem.Pdf.CssProperties;

/// <summary>
/// The command line: <c>dotnet run --project tools/AdCodicem.Pdf.CssProperties -- generate</c> writes the tables, and
/// <c>verify</c> says whether the committed ones are what generating gives.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is not (["generate"] or ["verify"]))
        {
            Console.Error.WriteLine("usage: dotnet run --project tools/AdCodicem.Pdf.CssProperties -- generate | verify");
            return 1;
        }

        var failed = false;

        foreach (var (path, text) in Generator.Generate(Generator.FindRepository(AppContext.BaseDirectory)))
        {
            if (args[0] == "generate")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
                Console.WriteLine($"Wrote {path}");
            }
            else if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != text)
            {
                Console.Error.WriteLine($"{path} is not what generating gives: run the generate command.");
                failed = true;
            }
        }

        return failed ? 1 : 0;
    }
}
