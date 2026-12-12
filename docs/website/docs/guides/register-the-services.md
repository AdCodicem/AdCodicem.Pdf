---
title: Register the services for dependency injection
description: Register the reader, the validator and the repairer in a service container, set their options in code or in appsettings.json, and replace one in a test.
---

# Register the services for dependency injection

This guide shows how to make the library's services — `IPdfReader`, `IPdfValidator` and `IPdfRepairer` — available to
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

One call registers the three services with their default options:

```csharp
builder.Services.AddAdCodicemPdf();
```

To change options, give a callback. Each options type is an immutable record: return the options you want from the
options so far, with a `with` expression:

```csharp
builder.Services.AddAdCodicemPdf(pdf => pdf
    .ConfigureReader(options => options with { ThrowOnLimit = true })
    .ConfigureValidator(options => options with { IncludeContentRules = false })
    .ConfigureRepairer(options => options with { Mode = PdfRepairMode.Rebuild }));
```

## Register one service

When the application needs one service only, register it alone, with its options or without:

```csharp
builder.Services.AddPdfValidator(new PdfValidatorOptions { FindingCapacity = 100 });
builder.Services.AddPdfReader();
```

Options given whole replace every option set before them, by a configuration section or a callback too; a
registration without options keeps them.

## Set the options in appsettings.json

Give the section that holds the options. Its `Reader`, `Validator` and `Repairer` sections set each service's options,
under the names of their properties; a section you leave out keeps its defaults:

```json
{
  "AdCodicem": {
    "Pdf": {
      "Reader": { "ThrowOnLimit": true, "Limits": { "MaxStreamLength": 536870912 } },
      "Validator": { "Profile": "structural", "IncludeContentRules": false },
      "Repairer": { "Mode": "Rebuild" }
    }
  }
}
```

```csharp
builder.Services.AddAdCodicemPdf(builder.Configuration.GetSection("AdCodicem:Pdf"));
```

`AddPdfReader`, `AddPdfValidator` and `AddPdfRepairer` take one service's section the same way. A callback given with
the section applies after it, so code can still adjust what the configuration set.

Inside the `Reader`, `Validator` and `Repairer` sections, a misspelled key is an error, not a key silently ignored:
resolving the service throws an `InvalidOperationException` that names the key's path and the keys the options have.
So does a value of the wrong kind, or one the option refuses. A section of another name is left to the packages that
extend the library, so check the spelling of those three: a misspelled one leaves its service's options as they were. The [`PdfServiceCollectionExtensions`](../reference/api/Microsoft.Extensions.DependencyInjection.PdfServiceCollectionExtensions.md)
reference lists the keys of each section.

## Check the options at startup

The options are ordinary `Microsoft.Extensions.Options` options: a class can take `IOptions<PdfReaderOptions>`, and the
validations you register apply after the configuration and the callbacks. To hold an application to a policy, and fail
at startup rather than at the first document:

```csharp
builder.Services.AddOptions<PdfReaderOptions>()
    .Validate(options => options.Limits != PdfReaderLimits.Unbounded, "This application reads untrusted files.")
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
