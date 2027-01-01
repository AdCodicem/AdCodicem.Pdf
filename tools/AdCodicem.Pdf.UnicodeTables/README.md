# AdCodicem.Pdf.UnicodeTables

The generator of what the library knows of Unicode beyond `CharUnicodeInfo`, each table in the assembly that reads it, committed:

| File | Holds |
|---|---|
| `UnicodeScriptData.g.cs`, in `src/AdCodicem.Pdf/Unicode` | The script of each character, and the scripts that share it |
| `UnicodeCompositionData.g.cs`, there too | What characters compose into |
| `UnicodeBidiData.g.cs`, there too | The direction of each character (`Bidi_Class`) |
| `PdfScript.g.cs`, in `src/AdCodicem.Pdf.Abstractions/Fonts` | The named values of `PdfScript` |
| `LineBreakData.g.cs`, in `src/AdCodicem.Pdf.Html/Text` | How lines break around each character: `Line_Break`, and what UAX #14 and CSS Text 3 ask of its width and its category |
| `GraphemeData.g.cs`, there too | What each character is in a grapheme cluster: `Grapheme_Cluster_Break`, `Indic_Conjunct_Break` and `Extended_Pictographic` |
| `BidiPairData.g.cs`, there too | The brackets that go in pairs, and the characters drawn mirrored from right to left |
| `CapitalData.g.cs`, there too | The letters that have several capitals |

It is the only such generator: a later table joins it (ADR 43). Not packed, and never run by the build: `UnicodeTablesGeneratorTests` generates the files in memory on every run of the unit suite, and
fails unless they are the committed ones.

```bash
dotnet run --project tools/AdCodicem.Pdf.UnicodeTables -- generate
dotnet run --project tools/AdCodicem.Pdf.UnicodeTables -- verify
```

`source/` holds the files as <https://www.unicode.org/Public/16.0.0/ucd/> gives them, those of its folders `auxiliary`, `emoji` and `extracted` put beside the others, and
their license, which the root `NOTICE` carries. Those over 1 MB are compressed (`gzip -9n`). Four are read by no generator: `LineBreakTest.txt`, `GraphemeBreakTest.txt`,
`BidiTest.txt` and `BidiCharacterTest.txt` are Unicode's own tests, which the tests of `AdCodicem.Pdf.Html` run whole.

The files are of the version the runtime implements, **16.0.0** for .NET 11. The generator refuses files of two versions, but for `UnicodeData.txt`, which does not say its own, and `UnicodeScriptTests`
and `LineBreakDataTests` fail when a runtime gives a character to a code point these files leave unassigned: take the files of its version, all of them, and generate the tables again.
