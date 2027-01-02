---
title: Render limits
description: The bounds a renderer puts on what an HTML document may make it do, their defaults, and what happens when one is reached.
---

# Render limits

[`PdfRenderLimits`](api/AdCodicem.Pdf.Html.PdfRenderLimits.md), which `PdfRenderOptions.Limits` holds, bounds what a document may make a renderer do. Every limit is on by default,
and set where no ordinary document comes near.

| Limit | Default | What it bounds | When it is reached | Code |
|---|---|---|---|---|
| `MaxDocumentLength` | 33,554,432 | The length of a document, or of each of its sections: characters of a text, bytes of a file or a stream; and what its stylesheets add to it, text and counters | What comes after is not read, or not added | `limit.document-length` |
| `MaxNodes` | 1,000,000 | The elements and attributes of a document, or of each of its sections, [those HTML adds](#elements-html-adds) counted; apart, its comments; apart, those that are out of the flow, counted again for each page they go on to; and, apart, [the places of its tables that have no cell of their own](api/AdCodicem.Pdf.Html.PdfRenderLimits.md#AdCodicem_Pdf_Html_PdfRenderLimits_MaxNodes) | What comes after is not read, what is left of those is left out, or the rows that come after are not shown | `limit.nodes` |
| `MaxBoxDepth` | 512 | How deep elements are nested, `html` being the first level and `body` the second | The elements too deep are laid out side by side, under the last allowed | `limit.box-depth` |
| `MaxPages` | 100,000 | The pages of a document | What comes after the last page is left out | `limit.pages` |
| `MaxLayoutPasses` | 4 | How many times a document is laid out, where its text says [how many pages there are](paged-media.md#the-number-of-pages-in-the-text) | The text stays as it is, which may be wrong | `layout.forward-reference-unsettled` |
| `MaxTableColumns` | 10,000 | The columns of a table, each that a `colspan` takes counted | The columns past it are not shown | `limit.table-columns` |
| `MaxSelectorMatchingSteps` | 50,000,000 | [What matching the selectors takes](api/AdCodicem.Pdf.Html.PdfRenderLimits.md#AdCodicem_Pdf_Html_PdfRenderLimits_MaxSelectorMatchingSteps) of a document's stylesheets, or of those of each section, and making the styles of its elements: `:has()` asks for the most | Selectors with a combinator or others in them match nothing from there on, and none does past twice as many steps; `@page` rules are counted apart, and past as many steps a page and those that follow have none | `limit.selector-cost` |
| `MaxSelectorDepth` | 32 | How deep selectors are within each other, as `:not(:is(a))` is two deep, and rules nested in each other | What is deeper is left out, with the selector it is in | `limit.selector-depth` |
| `MaxShapingStepsPerCharacter` | 2,000 | [What the layout tables of a font ask for](api/AdCodicem.Pdf.Html.PdfRenderLimits.md#AdCodicem_Pdf_Html_PdfRenderLimits_MaxShapingStepsPerCharacter) for a character: what they may ask, far above what is done | The text is drawn without them, and so without ligatures, kerning or letters that join; in a font that always asks for more, every text is | `limit.shaping-cost` |
| `MaxCustomPropertyExpansion` | 65,536 | The CSS of one value once its `var()` are replaced, in tokens, and [64 times that](api/AdCodicem.Pdf.Html.PdfRenderLimits.md#AdCodicem_Pdf_Html_PdfRenderLimits_MaxCustomPropertyExpansion) for all the elements of a document, or of each section | The property has no value, as when it is not valid | `limit.custom-property-expansion` |
| `MaxResourceCount` | 1,024 | The resources a document asks for, each once, those refused or not found counted | Those after are not asked for | `limit.resource-count` |
| `MaxResourceLength` | 33,554,432 | The bytes of a resource | It is left out whole | `limit.resource-length` |
| `MaxTotalResourceLength` | 536,870,912 | The bytes read for the resources of a document together, those of one then left out too; what comes is held until the render ends | The one that goes past is left out whole; a shorter one after it may fit, unless that one was read up to the limit, as one that does not say its length is | `limit.resource-total-length` |
| `MaxTotalStylesheetLength` | 8,388,608 | The length of the stylesheets that apply together, characters of a text, bytes of a file: those of a document, of the head of its sections, of each of them, or of the options, each counted as often as it is named or imported, with the address it is relative to | The one that goes past is left out whole; a shorter one after it may fit | `limit.stylesheet-total-length` |
| `MaxImportDepth` | 8 | How deep stylesheets import one another, one a document names importing at the first | Those deeper are left out | `limit.import-depth` |

What a `data:` address holds counts in none of the limits on resources: it is part of the document, or of the resource, that names it.

A limit reached is a warning of the report, whose message names the property that lifts it. With `PdfRenderOptions.ThrowOnLimit`, it is a
[`PdfLimitExceededException`](api/AdCodicem.Pdf.Diagnostics.PdfLimitExceededException.md) instead, which ends the render.

Two bounds are no option, being far past what a page has: a text is drawn at 10,000 CSS pixels at most, as browsers do, and a calculation that waits for the size of its element, such as `max(1%, 2px)`,
has 1,024 steps at most; a longer one is a [value that is not supported](diagnostics.md#codes-a-stylesheet-reports).

`PdfRenderLimits.Unbounded` lifts them all, for documents the application trusts. Selectors are then read [10,000 deep](api/AdCodicem.Pdf.Html.PdfRenderLimits.md#AdCodicem_Pdf_Html_PdfRenderLimits_MaxSelectorDepth).

## Elements HTML adds

A document has more elements than its tags. The HTML Standard adds some that were left out, such as the `tbody` of a table, and repeats others: after a `<b>` that is not closed,
each paragraph starts with a `<b>` of its own, its attributes with it. So a text of 60 KB can ask for two million elements, which `MaxNodes` stops and `MaxDocumentLength` cannot.

The limits of a [PDF that is read](reader-limits.md) are others: `PdfReaderLimits`.
