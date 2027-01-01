# AdCodicem.Pdf.CssProperties

`properties.json` is the one place the HTML engine's CSS properties are described: the grammar of each, its initial value, whether it is
inherited, what it applies to, its status in the declared level, the part of M12 that brings its effect, and what a render applies of it today; with them the at-rules, the
selectors, the functions and the units. This tool writes from it what is committed: the C# the engine runs on, `*.g.cs` in `src/AdCodicem.Pdf.Html/Style`; the page
`docs/website/docs/reference/css-support.md`; and `tests/corpus/sources/unsupported.css`, which has every name outside the level, one a line, but the conditions of `@supports`. Not packed, and never run by the build: `PropertyTableTests` generates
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
| `unsupported` | The properties outside the level: those of the W3C's index, those of the specifications that it does not have, and the names of WebKit's templates still have |
| `prefix` | What the names of our own properties start with (ADR 77); none is there yet, and one that comes is entered as any other |
| `atRules`, `selectors`, `pageSelectors`, `functions`, `units` | What CSS has besides properties, each with a `sample` that `DeclaredLevelTests` has the engine read |
| `leftOut` | The names of `index.json` that are nowhere else, each with the reason |

`refused`, beside a `note`, lists what the note says is left out, and `DeclaredLevelTests` has the engine refuse each: a change that reads one more takes it from both.

`applied`, on a longhand, an at-rule or a selector, is what the page says a render does with it: `Yes`, or the part it does. Without it, the page says *not yet*.
`DeclaredLevelTests` renders a document with and without each, and fails where the page is wrong: a change that lays out one more property adds its `applied`. A property that
needs something else to be seen, another property or a font, needs it in that document. It has that for most, and not for all. Of these, among others, the test would see
nothing: `content` and the counters, `order`, `table-layout`, `empty-cells`, `quotes`, `tab-size`, `grid-template-areas`, `grid-auto-columns`, `writing-mode`,
`font-feature-settings`, `font-variation-settings`, the ligatures, the figures and the East Asian forms of `font-variant`, the markers and the gradients of SVG. What brings one adds to the document what shows it. `@charset` is the one rule whose sample says only that it is no obstacle: what it does
takes a file, which `CssEncodingTests` reads.

`index.json` has the names CSS gives, taken on 2027-01-01: the properties of <https://www.w3.org/Style/CSS/all-properties.en.json>; the at-rules, the selectors and the
functions of <https://drafts.csswg.org/indexes/>, a selector that takes something written `:name()`; the units of CSS Values 4, CSS Grid 2 and CSS Conditional Rules 5. A test
fails where one is neither in the table nor left out. Replacing it by a later list is how a property that CSS has gained is noticed.
