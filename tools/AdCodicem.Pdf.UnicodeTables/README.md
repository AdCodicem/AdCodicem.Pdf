# AdCodicem.Pdf.UnicodeTables

The generator of what the library knows of Unicode beyond `CharUnicodeInfo`: the script of each character, the scripts that share
it, and what characters compose into. It writes `UnicodeScriptData.g.cs` and `UnicodeCompositionData.g.cs` in `src/AdCodicem.Pdf/Unicode`, and the named values of `PdfScript` in
`src/AdCodicem.Pdf.Abstractions/Fonts`, which are committed. It is the only such generator: a later table joins it (ADR 43). Not
packed, and never run by the build: `UnicodeTablesGeneratorTests` generates the files in memory on every run of the unit suite, and
fails unless they are the committed ones.

```bash
dotnet run --project tools/AdCodicem.Pdf.UnicodeTables -- generate
dotnet run --project tools/AdCodicem.Pdf.UnicodeTables -- verify
```

`source/` holds `Scripts.txt`, `ScriptExtensions.txt`, `PropertyValueAliases.txt` and `CompositionExclusions.txt` as
<https://www.unicode.org/Public/16.0.0/ucd/> gives them, `UnicodeData.txt` compressed (`gzip -9n`), being over the size the repository
takes of a file, and their license, which the root `NOTICE` carries.

The files are of the version the runtime implements, **16.0.0** for .NET 11. `UnicodeScriptTests` fails when a runtime gives a character
to a code point these files leave unassigned: take the files of its version, and generate the tables again.
