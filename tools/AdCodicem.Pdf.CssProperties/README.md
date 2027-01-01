# AdCodicem.Pdf.CssProperties

`properties.json` is the one place the HTML engine's CSS properties are described: the grammar of each, its initial value, whether it is
inherited, what it applies to, its status in the declared level and the part of M12 that brings its effect. This tool writes from it the C# the engine runs
on, `*.g.cs` in `src/AdCodicem.Pdf.Html/Style`, which is committed. Not packed, and never run by the build: `PropertyTableTests` generates
the files in memory on every run of the unit suite, and fails unless they are the committed ones.

```bash
dotnet run --project tools/AdCodicem.Pdf.CssProperties -- generate
dotnet run --project tools/AdCodicem.Pdf.CssProperties -- verify
```

A grammar is written in the value definition syntax of [CSS Values 4](https://drafts.csswg.org/css-values-4/#value-defs), and holds what the
declared level takes, which may be less than the specification it is from. Three things are of our own: a name with its opening
parenthesis, `minmax(`, is a function; `<custom-ident except span auto>` leaves names out; a list is told from a repetition without commas by `#`
alone. Of two alternatives that take as much, the first written wins.

| In the file | What it is |
|---|---|
| `types` | The grammars the properties name between angle brackets |
| `longhands` | The properties an element has a computed value of, in the groups its style is made of |
| `logical` | Those that stand for a longhand by the direction of the text |
| `shorthands` | Those that set several; the grammar is for a reader and a test, `ShorthandReader` reads them |
| `parsed` | Those that are accepted and do nothing in print, and are never reported |
| `aliases` | Other names |
| `unsupported` | What the W3C's index of properties has besides |
