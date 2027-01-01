---
title: Remove or flatten the layers of a document
sidebar_label: Remove or flatten layers
description: Take a watermark or any other layer out of a PDF with all it holds, turn layers into ordinary content as they show on a screen or on paper, and check that nothing was left.
---

# Remove or flatten the layers of a document

This guide shows how to take a layer out of a document with what it holds, and how to turn layers into ordinary content. It assumes you can open and
[save](save-a-document.md) a document. [Layers](../concepts/optional-content.md) explains what a layer is.

## Remove a layer and what it holds

```csharp
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

using var document = new PdfReader().Open("invoice.pdf");

foreach (var layer in document.Layers.Where(layer => layer.Name == "Watermark").ToList())
{
    document.Layers.Remove(layer);
}

var result = document.Save("invoice-without-watermark.pdf");
```

Two layers may have one name, hence the loop; and the list is copied first, since removing a layer changes `document.Layers`.

The layer's text, images, drawings and annotations are taken out of every page. What is around them stays where it was.

## Check that nothing was left

A damaged page is left as it is, and its layer with it. A form field in the layer stays in the form with its value, hidden. The report says both:

```csharp
foreach (var entry in result.Report.Entries.Where(entry =>
    entry.Code == PdfOperationCode.LayerContentUnreadable || entry.Code == PdfOperationCode.LayerInlineImageGuessed
    || entry.Code == PdfOperationCode.LayerFieldHidden))
{
    Console.WriteLine($"Page {(int)entry.PageIndex! + 1}: {entry.Message}");
}
```

The other entries are listed in the [report codes](../reference/annotation-and-layer-codes.md).

If what you remove must not be found again, do not save an
[incremental update](save-a-document.md): it keeps the whole file as it was, the layer included. The full rewrite, the default, does not. What the program that made the
document keeps for itself, attachments, metadata, page templates and the icons of a button that nothing draws are not looked at: they may tell what the layer held. So
may a pattern or a font the rest of the page still names.

## Flatten the layers

Flattening makes a document that looks the same in every viewer, those that ignore layers included. Say what the document is opened for:

```csharp
document.Layers.Flatten(PdfLayerEvent.Print);
```

What the document shows when printed becomes ordinary content, the rest is removed, and no layer is left. To flatten one layer and keep the others, give it:

```csharp
document.Layers.Flatten(layer, PdfLayerEvent.View);
```

## Remove the layers nothing is in

Some producers list layers no page uses, which clutter a viewer's panel:

```csharp
document.Layers.RemoveUnused();
```

From a shell, [`adpdf layers`](command-line/remove-a-layer.md) removes a layer, and [`adpdf flatten --layers`](command-line/flatten-annotations.md) flattens them all.

## When the document is signed

Removing or flattening a layer changes what the pages hold: a certified document does not allow it, and a signature reports the change. See
[Revisions and signatures](../concepts/revisions-and-signatures.md).
