---
title: Hyphenate words
description: Find where the words of a language may be cut at the end of a line, add the patterns of a language the package does not carry, and register the hyphenator.
---

# Hyphenate words

`AdCodicem.Pdf.Hyphenation` finds where a word may be cut at the end of a line, by the patterns TeX uses. It carries those of French, American and British English, German in its
1996 orthography, Spanish, Italian and Dutch.

:::warning In progress

The [HTML engine](html-to-pdf.md) cuts the words of a document with it, where the document asks for `hyphens: auto` and says its language: [give it to the renderer](#register-the-hyphenator). Your own code may call it too.

:::

## Find the places of a word

```csharp
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;

var hyphenator = new PdfHyphenator();
var language = (PdfLanguage)"fr";

const string Word = "développement";
var positions = new int[Word.Length];
var count = hyphenator.Hyphenate(Word, language, positions);

// 2, 4, 7, 9: dé-ve-lop-pe-ment
Console.WriteLine(string.Join(", ", positions[..count]));
```

Each position is the index of the first character after the cut. The buffer is as long as the word, or longer: use one for many words, and nothing is allocated for them.

Build one hyphenator and share it: it serves every thread, and reads the patterns of a language once, with the first word asked for in it.

## Choose the language

Give the tag the text has. A region without patterns of its own takes its language's:

| Tag | Patterns |
|---|---|
| `fr`, `fr-CA`, `fr-BE` | French |
| `en`, `en-US`, and the territories of the United States, such as `en-PR` | American English |
| `en-GB`, and every other region, such as `en-AU` or `en-IE` | British English |
| `de`, `de-AT`, `de-CH` | German |
| `de-1901`, the orthography before 1996 | None: [add them](#add-a-language) |

A language with no patterns has no place to cut, and `Supports` is false for it. `Languages` lists those the hyphenator has patterns for.

## Add a language

[hyph-utf8](https://github.com/hyphenation/tex-hyphen/tree/master/hyph-utf8/tex/generic/hyph-utf8/patterns/tex) has the patterns of some eighty languages. Take the file of yours, **read the license it opens
with** — they differ from one language to the next, and several are copyleft —, and give its text:

```csharp
var hyphenator = new PdfHyphenator(options => options
    .AddPatterns("sv", File.ReadAllText("hyph-sv.tex"), minimumBefore: 2, minimumAfter: 2));
```

The minima are the fewest letters a word keeps on each side of a cut. The header of the file states them, under `hyphenmins`; the text is not searched for them.

Patterns given for a language the package carries replace its own, exceptions included. A region that has its own keeps them: to replace those of English, give `en-US` and `en-GB`, not `en`.
`de-1901` is not taken for `de-AT-1901` nor `de-CH-1901`: give each that your texts name.

A text that is not in TeX's format is refused with a `PdfHyphenationPatternsException`, a `FormatException` whose `Line` says where. No command of TeX is run, so a file that writes its letters as
`^^e9` or `\'e` is refused too: those of hyph-utf8 write them as they are. A text has 4,194,304 characters at most, and a pattern 63 letters.

## Correct a word

The patterns get some words wrong. List those that matter in `\hyphenation{…}`, each with a hyphen where it may be cut, or with none to keep it whole:

```csharp
var patterns = @"\hyphenation{AdCodicem fak-tu-ra}" + File.ReadAllText("hyph-sv.tex");
```

Put them before the text of the file: some end with `\endinput`, and patterns or exceptions after it are refused. An exception answers for that word alone, in any case, and not for its plural.
A word given twice takes the last, so remove from the text an exception the file has for the same word.

## Register the hyphenator

```csharp
builder.Services.AddPdfHyphenator();
builder.Services.AddPdfHyphenator(options => options.AddPatterns("sv", patterns));
```

It is registered as `IPdfHyphenator`, a singleton. Each callback adds to those before it. To use a dictionary of your own, implement `IPdfHyphenator` and register it instead.

To give a renderer a hyphenator of its own, or none, whatever is registered:

```csharp
var renderer = new PdfRenderer(options => options.HyphenateWith(hyphenator));
var plain = new PdfRenderer(options => options.HyphenateNothing());
```
