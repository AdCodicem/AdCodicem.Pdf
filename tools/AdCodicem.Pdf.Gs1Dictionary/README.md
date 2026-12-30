# AdCodicem.Pdf.Gs1Dictionary

The generator of the table of the GS1 Application Identifiers, `Gs1Dictionary.g.cs` in `src/AdCodicem.Pdf.Barcodes/Gs1`, which is committed.
Not packed, and never run by the build: `Gs1DictionaryTests` generates the file in memory on every run of the unit suite, and fails
unless it is the committed one.

```bash
dotnet run --project tools/AdCodicem.Pdf.Gs1Dictionary -- generate
dotnet run --project tools/AdCodicem.Pdf.Gs1Dictionary -- verify
```

`source/` holds files of <https://github.com/gs1/gs1-syntax-dictionary>, unmodified, at the commit `source/commit.txt` names:
`gs1-syntax-dictionary.txt`, the five files of its `src/` that hold a list of codes (countries, currencies, media, packages), and their license,
Apache-2.0, which the root `NOTICE` names.

To move to another commit, copy the files again, write the commit in `commit.txt` and in `NOTICE`, and generate. A linter the dictionary names
and `Gs1Linters` lacks fails the build: write it there, with its tests.
