---
title: Register fonts
description: Register font files, folders and web fonts, name the families a generic one stands for, choose the font of a script, and see which font draws which character.
---

# Register fonts

A text whose style names a family needs a font registry. This guide builds one, and shows what it chooses.

## Give it font files

```csharp
using AdCodicem.Pdf.Fonts;

var fonts = new PdfFontRegistry(options => options
    .AddFont("fonts/Inter-Regular.ttf")
    .AddFont("fonts/Inter-Bold.ttf")
    .AddFont("fonts/NotoSansCJK.ttc")
    .UseForSansSerif((PdfFontFamily)"Inter"));
```

`AddFont` takes a path, bytes in memory or a stream, of a TrueType, an OpenType or a web font (WOFF, WOFF 2.0). Of a collection, every
face is registered. Each font says its own family, weight, width and slope. A file that holds no font the library draws, one of bitmaps
among them, throws a `PdfFontFormatException`.

A font file longer than [`MaxFontLength`](../reference/reader-limits.md), 64 MB, is read as far as that. Where a face cannot be used so, the registry
leaves it out and says it in its `Diagnostics`: give your font more room with `Limit(limits => limits.CapFontLength(…))`.

Build the registry once and keep it: it reads every file as it is built, and serves any number of threads afterward. Leave the files
where they are, and do not write over them: the library reads them again when it measures or draws with them, and a document whose font file is cut
while it is drawn fails with a `PdfFontFormatException`, in the call that draws or in `Finish`.

`AddFolder` registers every font file of a folder and of those within it. One that holds no font, or cannot be read, is left out and reported,
rather than refused:

```csharp
var fonts = new PdfFontRegistry(options => options.AddFolder("fonts"));

foreach (var diagnostic in fonts.Diagnostics)
{
    Console.WriteLine($"{diagnostic.Severity}: {diagnostic.Message}");
}
```

The library never looks at the fonts of the machine unless you give their folder. Your documents then depend on the machine.

## Start without a font of your own

A registry given no font holds one of the library's own, Liberation Sans Regular. For its bold, its italic, and a serif and a monospace
family beside it, add the `AdCodicem.Pdf.Fonts` package:

```bash
dotnet add package AdCodicem.Pdf.Fonts --prerelease
```

```csharp
var fonts = new PdfFontRegistry(options => options.AddLiberationFonts());
```

A style can then ask for Arial, Times New Roman, Courier New, Helvetica, Times or Courier: the Liberation font of the same widths is
drawn, unless you registered a font of that name. The registry holds the twelve fonts in memory, 4.4 MB: build it once.

They cover Latin, Greek and Cyrillic writing, and the letters of Hebrew. Register a font of your own for the others.

## Correct what a font says of itself

Some fonts name themselves badly, or are not what they say. Say it in their place:

```csharp
var fonts = new PdfFontRegistry(options => options
    .AddFont("fonts/brand-07.otf", font => font.KnownAs((PdfFontFamily)"Brand").OfWeight(PdfFontWeight.Bold)));
```

The font answers to `Brand` and to none of its own names.

## Say what a generic family stands for

`UseForSerif`, `UseForSansSerif` and `UseForMonospace` name the families of the three generic ones, the preferred one first. A style that names no
family asks for a sans-serif. Where none of those you name is registered, the Liberation font of the kind is drawn, if it is.

## Choose the font of a script

A character the style's families lack is looked for in every font registered, in the order you gave them, the face of each family
nearest to the style first. To decide yourself, name
the families of its script:

```csharp
var fonts = new PdfFontRegistry(options => options
    .AddFolder("fonts")
    .UseForSansSerif((PdfFontFamily)"Inter")
    .UseForScript(PdfScript.Han, (PdfFontFamily)"Noto Sans CJK SC")
    .UseForScript(PdfScript.Arabic, (PdfFontFamily)"Noto Naskh Arabic"));
```

This matters most for Han, whose characters a Japanese, a Korean and a Chinese font draw each in their own way. Japanese is written in
three scripts: give `Hiragana` and `Katakana` the same font as `Han`, or its sentences are drawn from two.

## See what is chosen

`Resolve` gives the faces that draw a text in a font named by its families, and `Measure` the width in points of a text in a style, before
anything is drawn:

```csharp
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

var inter = PdfTextFont.OfFamily((PdfFontFamily)"Inter") with { Weight = PdfFontWeight.Bold };

foreach (var run in fonts.Resolve(text, inter))
{
    Console.WriteLine($"{run.Face.Family} {run.Face.StyleName}: {text[run.Range]}{(run.IsMissing ? " (no font has it)" : "")}");
}

var width = fonts.Measure(text, new PdfTextStyle { Font = inter, Size = (PdfLength)11 });
```

Give the registry to a `PdfGenerator` to draw with its fonts: [Generate a document](generating-a-document.md#draw-with-your-own-fonts).

## Use a font whose license forbids embedding

A font can state that it may not be embedded. It is then left out of the registry, with a warning, since a document embeds what it draws
with. Where your license gives you the right the font does not state, say so with `EmbedRestrictedFonts()`: the registry's
diagnostics keep a trace of it, and so does the report of each document that embeds the font.

## Register it as a service

```csharp
builder.Services.AddPdfFontRegistry(fonts => fonts.AddFolder("fonts").UseForSansSerif((PdfFontFamily)"Inter"));
```

`IPdfFontRegistry` is then a singleton, whose fonts are read the first time it is resolved, and the `IPdfGenerator` registered draws with it.
[Register the services](register-the-services.md) covers the rest.

[Fonts](../concepts/fonts.md) explains how a face is chosen, and
[the diagnostics](../reference/diagnostics.md#codes-a-font-registry-reports) what a registry reports.
