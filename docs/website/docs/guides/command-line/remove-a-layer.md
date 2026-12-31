---
title: Remove a layer from the command line
description: List the layers of a PDF with adpdf layers, see what is shown and printed of each, and remove one with all it holds.
---

# Remove a layer from the command line

```bash
adpdf layers plan.pdf list
adpdf layers plan.pdf remove "Internal remarks" -o plan-public.pdf
```

`list` says of each layer whether a viewer shows it and whether it is printed. `remove` takes the layer out with everything it draws and the annotations on it; where several layers have the
name, all of them go.

Do not add `--incremental` to a file you are about to send: an incremental update keeps in the file what the layer held. Check the exit code too: it is 5 where a page could not be read, and the
layer then stays in the file, hidden. To keep what the layers show and drop the rest, [flatten them](flatten-annotations.md). [Layers](../layers.md) says more on what a removal reads.
