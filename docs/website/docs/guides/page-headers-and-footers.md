---
title: Put headers and footers on pages
description: Number the pages of a PDF rendered from HTML, repeat the title of the section, put a letterhead on the first page alone, and turn an annex to landscape.
---

# Put headers and footers on pages

A stylesheet says what is in the margins of each page, in `@page`. There is no option for it: the same rules work in any engine that implements
[CSS paged media](../reference/paged-media.md), which the reference has in full.

:::warning In progress

Images are not drawn. [CSS support](../reference/css-support.md) says what else of these rules this version applies.

:::

## Number the pages

```css
@page {
  size: A4;
  margin: 25mm 20mm;
  @bottom-right { content: "Page " counter(page) " of " counter(pages); font-size: 8pt }
}
```

Make the margins high enough for what they hold: a box of the margins never pushes the document.

How many pages there are is known once the last is laid out, so the margins keep room for it: four digits, enough for 9,999 pages. For a longer document, or to have no more room
than a short one needs, say how many with [`ReserveCounterDigits`](../reference/api/AdCodicem.Pdf.Html.PdfRenderOptionsBuilder.md):

```csharp
var renderer = new PdfRenderer(options => options.ReserveCounterDigits(2));
```

In a box at the center or the right, the room left shows as a gap before a shorter number: fewer digits make it narrower.

## Number each invoice of a document on its own

Invoices that are one document have each their own "page 1 of 2". Name their pages, have each start on a new one, and ask for the pages of its group:

```css
.invoice { page: invoice; break-before: page }

@page { @bottom-right { content: "Page " counter(page) " of " counter(-adcp-group-pages) } }
@page invoice:nth(1 of invoice) { counter-reset: page }
```

Give the break to every invoice, the first too, before which it leaves no blank page: one without is in no group, and has the number of the whole document.

`-adcp-group-pages` is of this engine: [the reference](../reference/paged-media.md#the-pages-of-a-group) says what a group is, and what another engine shows.

## Say in the text how many pages there are

```css
.page-count::before { content: counter(pages) }
```

```html
<p>This contract has <span class="page-count"></span> pages.</p>
```

The document is then laid out again with the number, which [takes more time](../reference/paged-media.md#the-number-of-pages-in-the-text). In `@page` it does not.

## Repeat the title of the section

```css
h1 { string-set: section content() }

@page {
  @top-left { content: string(section) }
}
```

A page with a new `h1` shows that one, and the pages after it until the next. To show on it the section it starts in, ask for `string(section, start)`.

## Put a logo or a table in the margins

Text is not enough for a letterhead: take an element of the document out of it.

```html
<header class="letterhead"><strong>Acme</strong> <span>12 rue des Lilas, Lyon</span></header>
```

```css
.letterhead { position: running(letterhead); text-align: center }

@page {
  @top-center { content: element(letterhead) }
}
```

Put the element before what it is to be above: it goes with what follows it, and a page has it from there on. It keeps the style it has where it is in the document, so its
alignment is set on it, not on the box of the margin.

## Have another first page

```css
@page :first {
  margin-top: 60mm;
  @top-left { content: none }
}
```

The first page of each chapter is not the first of the document. Name the pages of a chapter, and ask for the first of each group:

```css
.chapter { page: chapter; break-before: page }

@page chapter:nth(1 of chapter) {
  @top-left { content: none }
}
```

## Turn an annex to landscape

```css
.annex { page: annex }

@page annex { size: A4 landscape }
```

A new page starts before the annex, and after it.

## Mirror the margins of a bound document

```css
@page :left  { margin: 25mm 30mm 25mm 20mm; @bottom-left  { content: counter(page) } }
@page :right { margin: 25mm 20mm 25mm 30mm; @bottom-right { content: counter(page) } }

.part { break-before: right }
```

A part that would start on the left leaves that page blank. Empty its margins with `@page :blank`, where they name them:

```css
@page :blank { @bottom-left { content: none } @bottom-right { content: none } }
```
