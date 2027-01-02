---
title: Register the services for dependency injection
description: Register the reader, the validator, the repairer, the assembler, the splitter, the imposer, the unpacker, the generator, the stamper, the annotator and the fonts in a service container, set their options in code or in appsettings.json, and replace one in a test.
---

# Register the services for dependency injection

This guide shows how to make the library's services — `IPdfReader`, `IPdfValidator`, `IPdfRepairer`, `IPdfAssembler`,
`IPdfSplitter`, `IPdfImposer`, `IPdfUnpacker`, `IPdfGenerator`, `IPdfStamper`, `IPdfAnnotator` and `IPdfFontRegistry` — available to
an application built on `Microsoft.Extensions.DependencyInjection`: an ASP.NET Core application, a worker, a console
with a generic host. The registration comes with `AdCodicem.Pdf` itself; on .NET 11 it needs no other package.

Each service is registered as a singleton, built the first time it is resolved with the options in force then. Your
classes depend on the interfaces:

```csharp
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

public sealed class UploadChecker(IPdfReader reader, IPdfValidator validator)
{
    public bool Accepts(ReadOnlyMemory<byte> upload)
    {
        using var document = reader.Open(upload);
        return !validator.Validate(document).HasErrors;
    }
}
```

## Register every service

One call registers every service of the core with its default options:

```csharp
builder.Services.AddAdCodicemPdf();
```

To change options, give a callback. It takes the options' builder, which starts from the options so far, those a
configuration section set included:

```csharp
builder.Services.AddAdCodicemPdf(pdf => pdf
    .ConfigureReader(reader => reader.ThrowOnLimit())
    .ConfigureValidator(validator => validator.SkipContent())
    .ConfigureRepairer(repairer => repairer.Rebuild())
    .ConfigureAssembler(assembler => assembler.KeepStructure())
    .ConfigureUnpacker(unpacker => unpacker.CapMembers(500))
    .ConfigureGenerator(generator => generator.WritePdf20())
    .ConfigureFonts(fonts => fonts.AddFolder("fonts").UseForSansSerif((PdfFontFamily)"Inter")));
```

A callback changes the builder it is given, and what it returns is not read: `ConfigureReader(_ => new PdfReaderOptions { … })`
compiles and changes nothing. Give options built whole to the service's own method, below.

## Register one service

When the application needs one service only, register it alone, with its options, a callback, or neither:

```csharp
builder.Services.AddPdfValidator(new PdfValidatorOptions { FindingCapacity = 100 });
builder.Services.AddPdfRepairer(repairer => repairer.Rebuild());
builder.Services.AddPdfReader();
```

`IPdfRenderer`, which [renders HTML](html-to-pdf.md), is in a package of its own, `AdCodicem.Pdf.Html`, and is registered by its own method, beside the
others or alone. It draws with the fonts registered, or with the Liberation ones where none is:

```csharp
builder.Services.AddAdCodicemPdf(builder.Configuration.GetSection("AdCodicem:Pdf"));
builder.Services.AddPdfRenderer(renderer => renderer.OnPagesOf(PdfPageSize.Letter));
```

`IPdfHyphenator`, which [finds where words may be cut](hyphenation.md), is in a package of its own too, `AdCodicem.Pdf.Hyphenation`, and is registered by
`AddPdfHyphenator`. It takes options or a callback, and no configuration section. The renderer takes the one registered, where its own options name none:
`HyphenateWith` names another, and `HyphenateNothing` keeps every word whole but at its soft hyphens.

Options given whole replace every option set before them, by a configuration section or a callback too; a callback
changes what it names, and a registration without options keeps them all.

## Set the options in appsettings.json

Give the section that holds the options. Its `Reader`, `Validator`, `Repairer`, `Assembler`, `Splitter`, `Imposer`, `Unpacker`, `Generator`, `Stamper`, `Annotator`, `Renderer` and `Fonts` sections set each service's
options, under the names of their properties; a section you leave out keeps its defaults. The `Assembler` section sets the
options that describe an application's policy — the reader's options its parts are opened under, and what becomes of
signed and certified parts, colliding fields and the structure —; those that describe the documents it makes, such as the
save options or the page labels, are set in code. The `Splitter` section likewise sets the names of the files, the
attachments, the structure, the front matter, the links across parts, what becomes of separator pages and the signed and certified documents' policies; where a part starts is set in code. The `Imposer` section sets `Margin`, `CellSpacing`, `Borders`, `TurnPages` and `FlattenAnnotations`; the layout, the sheet
and the save options are set in code. The assembler opens its parts under its own `ReaderOptions`, never under
the `Reader` section's: give the limits in both where both read untrusted files. The `Unpacker` section names every option of
the unpacker: `ScratchStorage` is the path of a directory, and `AssemblyOptions` a section with the keys of `Assembler`,
which the unpacker does not read. The `Generator` section sets the version written, the language, the compression and what becomes of a missing
character; what a document says of itself is set in code. The `Stamper` section sets `Conformance`, to `RefuseConformanceLoss` or `RemoveBrokenClaims`, and `ReplacesMarks`; the `Annotator` section, `Conformance` alone. The `Renderer` section sets `Resolution`, `Generation`, whose keys are those of `Generator`, `ReservedCounterDigits`, `FindingCapacity`, `Limits` and `ThrowOnLimit`; the pages, the stylesheets and where resources come from are set in code. The `Fonts` section sets `EmbedRestrictedFonts` and `Limits`; the fonts are [registered in code](registering-fonts.md).

```json
{
  "AdCodicem": {
    "Pdf": {
      "Reader": { "ThrowOnLimit": true, "Limits": { "MaxStreamLength": 536870912 } },
      "Validator": { "Profile": "structural", "IncludeContentRules": false },
      "Repairer": { "Mode": "Rebuild" },
      "Assembler": { "FieldCollisions": "Nest", "ReaderOptions": { "Limits": { "MaxStreamLength": 536870912 } } },
      "Splitter": { "FileNames": "{index}-{label}", "Attachments": "EveryPart" }
    }
  }
}
```

```csharp
builder.Services.AddAdCodicemPdf(builder.Configuration.GetSection("AdCodicem:Pdf"));
```

`AddPdfReader`, `AddPdfValidator`, `AddPdfRepairer`, `AddPdfAssembler`, `AddPdfSplitter`, `AddPdfImposer`, `AddPdfUnpacker`, `AddPdfFontRegistry`, `AddPdfGenerator`, `AddPdfStamper`, `AddPdfAnnotator` and `AddPdfRenderer` take one service's section the same way. A callback given with
the section applies after it, so code can still adjust what the configuration set.

Inside the `Reader`, `Validator`, `Repairer`, `Assembler`, `Splitter`, `Imposer`, `Unpacker`, `Fonts`, `Generator`, `Stamper`, `Annotator` and `Renderer` sections, a misspelled key is an error, not a key silently ignored:
resolving the service throws an `InvalidOperationException` that names the key's path and the keys the options have.
So does a value of the wrong kind, or one the option refuses. A section of another name is left to the packages that
extend the library, so check the spelling of those twelve: a misspelled one leaves its service's options as they were. The [`PdfServiceCollectionExtensions`](../reference/api/Microsoft.Extensions.DependencyInjection.PdfServiceCollectionExtensions.md)
reference lists the keys of each section.

## Check the options at startup

The options are ordinary `Microsoft.Extensions.Options` options: a class can take `IOptions<PdfReaderOptions>`, and the
validations you register apply after the configuration and the callbacks. To hold an application to a policy, and fail
at startup rather than at the first document:

```csharp
builder.Services.AddOptions<PdfReaderOptions>()
    .Validate(options => options.Limits != PdfReaderLimits.Unbounded, "This application reads untrusted files.")
    .ValidateOnStart();
builder.Services.AddOptions<PdfAssemblyOptions>()
    .Validate(options => options.ReaderOptions.Limits != PdfReaderLimits.Unbounded, "This application merges untrusted files.")
    .ValidateOnStart();
```

`Configure` and `PostConfigure`, which change options in place, cannot change immutable options: the library refuses
them when the options are built, rather than ignoring them. Use the callback of `AddAdCodicemPdf` instead.

## Replace a service

A service you register before `AddAdCodicemPdf` is kept, and one you register after replaces the library's, as a test
host does:

```csharp
services.AddAdCodicemPdf();
services.AddSingleton(Substitute.For<IPdfRepairer>());
```
