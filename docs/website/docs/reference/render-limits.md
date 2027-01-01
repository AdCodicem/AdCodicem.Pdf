---
title: Render limits
description: The bounds a renderer puts on what an HTML document may make it do, their defaults, and what happens when one is reached.
---

# Render limits

[`PdfRenderLimits`](api/AdCodicem.Pdf.Html.PdfRenderLimits.md), which `PdfRenderOptions.Limits` holds, bounds what a document may make a renderer do. Every limit is on by default,
and set where no ordinary document comes near.

| Limit | Default | What it bounds | When it is reached | Code |
|---|---|---|---|---|
| `MaxPages` | 100,000 | The pages of a document | What comes after the last page is left out | `limit.pages` |

A limit reached is a warning of the report, whose message names the property that lifts it. With `PdfRenderOptions.ThrowOnLimit`, it is a
[`PdfLimitExceededException`](api/AdCodicem.Pdf.Diagnostics.PdfLimitExceededException.md) instead, which ends the render.

`PdfRenderLimits.Unbounded` lifts them all, for documents the application trusts.

The limits of a [PDF that is read](reader-limits.md) are others: `PdfReaderLimits`.
