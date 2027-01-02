---
title: Allow the resources of a template
description: Say where the stylesheets, images and fonts an HTML template names may come from — a folder, an assembly, your own store — and find out why one did not come.
---

# Allow the resources of a template

:::warning In progress

Of the resources of a document, only the stylesheets it links to, and those they import, are asked for today. Images, fonts, attachments and addresses on the network come with later previews, through what is shown here.

:::

A renderer loads nothing you have not allowed, not even what is beside the document. What a person typed into a template can name a file of your server or a machine of its network, and the PDF would show it.

## Allow a folder

```csharp
var renderer = new PdfRenderer(options => options
    .LoadResources(resources => resources.AllowFolder("templates")));
```

Addresses are looked for from that folder: `<link rel="stylesheet" href="css/invoice.css">` is `templates/css/invoice.css`, wherever the document itself came from. A stylesheet names others from
where it is: in `css/invoice.css`, `../img/logo.svg` is `templates/img/logo.svg`.

Where your documents are written for another folder, say so in them with `<base href="invoices/">`.

Nothing outside the folder is ever read, whether the address climbs out of it, is a full `file:` address, or goes through a link. Allow a folder that holds nothing but what documents may show:
a settings file in it can be named as well as a logo. A named pipe in it holds the render until something writes to it, canceled or not.

## Allow what is embedded in an assembly

```csharp
.LoadResources(resources => resources.AllowEmbedded(typeof(Program).Assembly, "MyApp.Templates."))
```

`css/invoice.css` is then the resource `MyApp.Templates.css.invoice.css`, the name the build gives a file of that folder marked `<EmbeddedResource>`. End the prefix with a period: `MyApp.Templates`
alone allows `MyApp.TemplatesOfOthers` too.

The build takes `logo.fr.svg` for the French version of `logo.svg`, and puts it in another assembly, where it is not found. Say that it is a file like the others:

```xml
<EmbeddedResource Include="Templates\**" WithCulture="false" />
```

## Answer for them yourself

Where templates are in a database or a store of files, write an `IHtmlResourceResolver`:

```csharp
sealed class TemplateStore(ITemplates templates) : IHtmlResourceResolver
{
    public async ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken)
    {
        if (request.Kind is HtmlResourceKind.Attachment)
        {
            return new HtmlResourceRefused("Templates attach nothing.");
        }

        return await templates.FindAsync(request.Address, cancellationToken) is { } bytes
            ? HtmlResourceContent.FromBytes(bytes)
            : new HtmlResourceMissing();
    }
}
```

```csharp
.LoadResources(resources => resources.AskResolver(new TemplateStore(templates)))
```

It is asked for absolute addresses too, `https://` ones among them. One that leaves out its scheme, `//cdn.example.com/a.css`, is refused unless a `<base>` gives one: write `https:` in the
template. `request.Address` comes from the document. Look it up as it is, or, where your templates are files, join its names to their folder:

```csharp
var path = request.Address.Names is [_, ..] names ? Path.Join([folder, .. names]) : null;
```

The names are decoded, and none leads out of the folder, but through a link that is in it. Never join the address itself: what follows its question mark is anything. An absolute address has no names:
open one only after you have checked it against those you know.

An exception your resolver throws ends the render. To go on without the resource, catch it and answer `HtmlResourceFailed`.

## Allow several places

```csharp
.LoadResources(resources => resources
    .AllowFolder("customers/acme")
    .AllowFolder("templates"))
```

They are asked in that order, and the first that has the resource gives it: here a customer's own logo goes before the common one. One that refuses or fails ends the search.

## Find out why a resource did not come

A render goes on without a resource that does not come, unless your resolver throws or the options ask for an exception where a limit is reached. What is missing is in its report, and what was asked for is in its result:

```csharp
foreach (var use in result.Resources)
{
    var outcome = use.Outcome switch
    {
        HtmlResourceLoaded loaded => $"{loaded.Length} bytes",
        HtmlResourceRefused refused => refused.Reason,
        HtmlResourceMissing => "not found",
        HtmlResourceFailed failed => failed.Reason,
        null => "",
    };

    Console.WriteLine($"{use.Request.Address}, line {use.Request.Location.Line}: {outcome}");
}
```

| Code | What to do |
|---|---|
| `resource.refused` | Allow the place it comes from, if you trust it. The message gives the rule it broke |
| `resource.not-found` | Check the address against the folder you allowed, not against the document's own |
| `resource.failed` | Check that the file may be read, or what your resolver says |
| `resource.type-mismatch` | Have your resolver give a stylesheet as `text/css`, or with no media type |
| `limit.resource-count`, `limit.resource-length`, `limit.resource-total-length`, `limit.stylesheet-total-length`, `limit.import-depth` | Raise the [limit](../reference/render-limits.md) the message names, for documents that need it |

What a `data:` address holds needs no permission: it is in the document already.
