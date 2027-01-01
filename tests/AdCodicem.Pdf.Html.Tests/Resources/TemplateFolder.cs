namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>A folder of templates a test allows, <see cref="Allowed"/>, with a secret beside it.</summary>
internal sealed class TemplateFolder : IDisposable
{
    private readonly string _path = Directory.CreateTempSubdirectory("adcp-").FullName;

    public TemplateFolder()
    {
        Directory.CreateDirectory(Allowed);
        Write("templates/site.css", "p { color: red }");
        Write("secret.css", "secret");
    }

    /// <summary>The folder allowed.</summary>
    public string Allowed => PathOf("templates");

    public string PathOf(string name) => Path.Combine(_path, name.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The <c>file:</c> address of a name.</summary>
    public string AddressOf(string name) => new Uri(PathOf(name)).AbsoluteUri;

    public void Write(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name))!);
        File.WriteAllText(PathOf(name), text);
    }

    public void Dispose() => Directory.Delete(_path, recursive: true);
}
