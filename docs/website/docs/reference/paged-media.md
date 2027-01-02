---
title: Paged media
description: What a stylesheet says of the pages of a PDF rendered from HTML - their size, their margins, which of them a rule is for, and what runs in their margins.
---

# Paged media

What a stylesheet says of pages, as [CSS Paged Media 3](https://www.w3.org/TR/css-page-3/) and
[CSS Generated Content for Paged Media 3](https://www.w3.org/TR/css-gcpm-3/) have it. [CSS support](css-support.md#what-page-alone-takes) says which of it is applied in
this version, and [Put headers and footers on pages](../guides/page-headers-and-footers.md) how to use it.

## The sheet

| Declaration in `@page` | What it does |
|---|---|
| `size: 210mm 297mm` | The width and the height of the sheet; one length is both |
| `size: A4 landscape` | A name, a direction or both: `A5`, `A4`, `A3`, `B5`, `B4`, `JIS-B5`, `JIS-B4`, `letter`, `legal`, `ledger`; `portrait`, `landscape` |
| `size: auto` | The sheet of the options, as when nothing is said |
| `margin`, `border`, `padding` | What is around the content. A share is of the sheet: of its width across, of its height down |
| `width`, `height`, and their least and most | The content itself; the margins that are `auto` take what is left |
| `background` | Under the whole sheet, its margins included |
| `page-orientation: rotate-left` | The page is laid out as it is, and a reader shows it turned; `rotate-right` turns it the other way |

A page inherits from the root element: `font-size` on `html` is what an `em` of `@page` is of. The lengths `vw` and `vh` are shares of the content of the first page.

A page that cannot be is given one that can, which is [reported](diagnostics.md#codes-a-render-reports) as `layout.page-adjusted`.

## Which pages a rule is for

| Selector | The pages |
|---|---|
| `@page` | All |
| `@page :first` | The first of the document |
| `@page :left`, `@page :right` | Those on the left, on the right, of two that face each other; the first is on the right, or on the left where the document goes from right to left |
| `@page :blank` | Those with nothing of the document, which `break-before: right` and the like leave |
| `@page annex` | Those an element with `page: annex` is on |
| `@page :nth(2n+1)` | By their number in the document |
| `@page :nth(1 of chapter)` | By their number in a [group](#the-pages-of-a-group): each element with `page: chapter` and a forced break of its own starts one |
| `@page annex:first` | Several at once: all must hold |

A page ends where the name changes. Of two rules that say the same thing, the one with a name is the stronger, then the one with more of `:first`, `:blank` and `:nth()`, then the one with more of
`:left` and `:right`, then the last.

## The boxes of the margins

Sixteen boxes are around the content, clockwise:

| Side | Boxes |
|---|---|
| Top | `@top-left-corner`, `@top-left`, `@top-center`, `@top-right`, `@top-right-corner` |
| Right | `@right-top`, `@right-middle`, `@right-bottom` |
| Bottom | `@bottom-right-corner`, `@bottom-right`, `@bottom-center`, `@bottom-left`, `@bottom-left-corner` |
| Left | `@left-bottom`, `@left-middle`, `@left-top` |

- A box is there where its `content` is neither `normal` nor `none`.
- The three of a side share it by what they hold, the one in the middle staying there. `width`, or `height` on the left and the right, says otherwise.
- `text-align` and `vertical-align` (`top`, `middle`, `bottom`) place what a box holds; each starts with those its name says. An element that runs has the `text-align` of its place in the document.
- A box takes `margin`, `border`, `padding`, `background` and `overflow`. `z-index` puts one over another, and under the document where it is less than 0.
- A box inherits from its page.

## What they hold

`content` takes any number of these, one after the other, but for `element()`, which is alone.

| Value | What it shows |
|---|---|
| `"Draft"` | The text |
| `counter(page)`, `counter(page, lower-roman)` | The number of the page, in a counter style |
| `counter(pages)` | How many pages there are |
| `counter(-adcp-group-pages)` | How many there are in the [group](#the-pages-of-a-group) the page is in |
| `string(name)` | The text a [named string](#named-strings) has on the page |
| `element(name)` | The [element that runs](#elements-that-run) there |
| `open-quote`, `close-quote` | The marks of the language of the document |

### The counters of pages

`page` goes up by one on each page, a blank one too. A rule changes that: `counter-reset`, `counter-set` and `counter-increment` in `@page`, for `page` or for a counter of its own. The page is counted after the reset: `counter-reset: page` has it be 1, as `counter-set: page 1` does. Those the elements
of the document count are not seen from the margins.

### The pages of a group

`counter(-adcp-group-pages)` is how many pages there are in the group the page is in: each element that has both a name for its [`page`](#which-pages-a-rule-is-for) and
a forced `break-before` or `break-after` of its own starts a group. A break that an element beside it or in it asks for starts none for it.
Where a group is in another, it is that of the one within. A page that is in none, as a blank one between two groups, has the number of the document.

No specification has such a counter. Another engine takes it for one that nothing counts, and shows 0. In the text, as opposed to the margins and to what runs there, it is left out and reported as
[`css.value-unsupported`](diagnostics.md#codes-a-stylesheet-reports).

### The number of pages in the text

`counter(pages)` is also what the text of a document says it is, in `::before`, `::after` or `::marker`. The document is laid out as if it had one page, then again with the number it came to, until the
text is right: [`PdfRenderResult.LayoutPasses`](api/AdCodicem.Pdf.Html.PdfRenderResult.md) says how many times.

| The output | How many times |
|---|---|
| A file or a `MemoryStream`, written at its end | Twice, or once for a document of one page; three times where the number itself adds pages |
| A stream that cannot seek, as the response of a web server | Once more: nothing is written before the number is right |

It stops at [`PdfRenderLimits.MaxLayoutPasses`](render-limits.md), or where the numbers come round, and the places that are wrong are reported as
[`layout.forward-reference-unsettled`](diagnostics.md#codes-a-stylesheet-reports).

A document [given in sections](api/AdCodicem.Pdf.Html.HtmlSource.md) is enumerated each time, and gives the same sections. Put the rule that asks for `counter(pages)` in its head: one in the stylesheet of a section
comes when the pages before are written, and is right only in an output that can be written again. Such a rule has the document laid out twice for a stream that cannot seek, though it is of an element that runs in the margins.

`counter(page)` shows nothing in the text: it is for the margins alone.

### Named strings

`string-set` on an element gives a name a text, which the pages from there on have:

```css
h1 { string-set: title content() }
```

| In `string-set` | The text |
|---|---|
| `content()`, `content(text)` | That of the element |
| `content(before)`, `content(after)` | That of its `::before`, of its `::after` |
| `content(first-letter)` | Its first letter |
| `attr(data-title)` | That of an attribute |
| `counter(chapter)`, `counters(section, ".")` | The value of a counter there |
| `"text"` | Itself |

One element may set several, with a comma between two.

### Elements that run

`position: running(name)` takes an element out of the document and puts it where `element(name)` is, on its page and those after it, with its own styles. A later one of the same name takes its place.

### Which one, where a page has several

`string(name, …)` and `element(name, …)` take one of these:

| Word | What is shown |
|---|---|
| `first`, or nothing | The first the page sets; where it sets none, what the page before ended with |
| `start` | What the page before ended with, unless the page starts with an element that sets one |
| `last` | The last the page sets |
| `first-except` | Nothing on a page that sets one; elsewhere, what the page before ended with |
