using System.Text;
using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.HyphenationPatterns;

/// <summary>Makes the tries of the vendored pattern files, and the notices that travel with them.</summary>
internal static class Generator
{
    /// <summary>Finds the repository that holds <paramref name="start"/>.</summary>
    public static string FindRepository(string start)
    {
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "AdCodicem.Pdf.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"No folder above {start} holds AdCodicem.Pdf.slnx.");
    }

    /// <summary>Gives the folder of the vendored files.</summary>
    public static string SourceOf(string repository) => Path.Combine(repository, "tools", "AdCodicem.Pdf.HyphenationPatterns", "source");

    /// <summary>Gives the path of a language's trie.</summary>
    public static string TrieOf(string repository, string file) => Path.Combine(repository, "src", "AdCodicem.Pdf.Hyphenation", "Patterns", file + ".trie.br");

    /// <summary>Makes the trie of a vendored file.</summary>
    public static HyphenationTrie Generate(string repository, string file) => TeXPatternReader.Read(File.ReadAllText(Path.Combine(SourceOf(repository), file + ".tex")));

    /// <summary>Gives the text of the notices: the header of each file, where its copyright and its license are, word for word.</summary>
    public static string Notices(string repository)
    {
        var text = new StringBuilder("The hyphenation patterns of AdCodicem.Pdf.Hyphenation are made from the files below, of hyph-utf8\n")
            .Append("(https://github.com/hyphenation/tex-hyphen), commit ").Append(File.ReadAllText(Path.Combine(SourceOf(repository), "commit.txt")).Trim()).Append(".\n")
            .Append("They were changed: compiled into tries, their comments left out. What follows is the comment each file opens\n")
            .Append("with, word for word, which holds its copyright and its license, after what that comment leaves out. hyph-it.tex\n")
            .Append("is taken under the MIT License.\n");

        foreach (var (_, file, _, _) in HyphenationLanguages.Shipped)
        {
            text.Append("\n\n").Append(file).Append(".tex\n\n").Append(LeftOut(file));

            foreach (var line in File.ReadLines(Path.Combine(SourceOf(repository), file + ".tex")).TakeWhile(line => line.Length == 0 || line[0] == '%'))
            {
                text.Append(line.TrimEnd()).Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>Gives what the comment of a file says of a license without its text.</summary>
    private static string LeftOut(string file) => file switch
    {
        "hyph-en-us" => """
            The first patterns of this file and its exceptions are those of Donald E. Knuth's hyphen.tex, made by Frank M. Liang. They are
            carried here, and were changed, under the notice of that file:

              Unlimited copying and redistribution of this file are permitted as long
              as this file is not modified. Modifications are permitted, but only if
              the resulting file is not named hyphen.tex.


            """.ReplaceLineEndings("\n"),
        "hyph-es" => "Parts of the patterns are (c) by Francesc Carmona, used with the permission the comment below states.\n\n",
        "hyph-nl" => """
            The MIT License the comment below names:

              Copyright (C) 1996 Piet Tutelaers

              Permission is hereby granted, free of charge, to any person obtaining a
              copy of this software and associated documentation files (the
              "Software"), to deal in the Software without restriction, including
              without limitation the rights to use, copy, modify, merge, publish,
              distribute, sublicense, and/or sell copies of the Software, and to
              permit persons to whom the Software is furnished to do so, subject to
              the following conditions:

              The above copyright notice and this permission notice shall be included
              in all copies or substantial portions of the Software.

              THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
              OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
              MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
              IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
              CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
              TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
              SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.


            """.ReplaceLineEndings("\n"),
        _ => string.Empty,
    };
}
