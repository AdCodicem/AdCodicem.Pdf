---
title: Put headers and footers on pages
description: Number the pages of a PDF rendered from HTML, repeat the title of the section, put a letterhead on the first page alone, and turn an annex to landscape.
---

# Put headers and footers on pages

A stylesheet says what is in the margins of each page, in `@page`. There is no option for it: the same rules work in any engine that implements
[CSS paged media](../reference/paged-media.md), which the reference has in full.

:::warning In progress

How many pages there are, `counter(pages)`, is left blank, and images are not drawn. [CSS support](../reference/css-support.md) says what else of these rules this version applies.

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
