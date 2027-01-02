# Journal

What each session and pull request did and decided, newest first. It moved here from [`status.md`](status.md) on
2026-11-11 ([ADR 54](adr/0054-review-and-documentation-effort-follow-what-protects-the-library.md)), so that a
session's first reading is the project's state and not its history, and its entries before that day were summarized
to about thirty lines each; the unabridged text is the
[journal of `e38ebbc`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/e38ebbc471b86779c3f6ac5b320ca1ecd531b2c1/docs/status.md#journal). A session reads an entry when it needs the
reason for a past decision. A new entry is short, about thirty lines; the detail is in the pull request's body.

## 2027-01-02 — The review of M12.2, layout, text and pagination ([#1547])

- **34 findings kept of 40**: no blocker, nine majors, 15 minors and 10 trivial ([`docs/reviews/M12.2.md`](reviews/M12.2.md)). Five were refuted, one was another's, and four candidates were known or said already.
- **Where nothing had compared it, what is cut over pages was wrong in three shapes**: a title alone before a block that is not to be cut ([#1630]), a right float on a page of another width ([#1631]), and a box gone
  through whole on each of its pages ([#1629]). Each part is right alone: two rules that meet, two widths, two sizes.
- **The guards were tried at the whole of their defaults**, some sixty shapes. One line that changes direction at each word takes 2.3 GB at 4 million characters, an eighth of what is allowed ([#1628]).
- **A blocker was told too soon**: a running element laid out again on each page was canceled at 40 s, and ends by its guard at 51. A hostile document is to be let run to its guard before its cost is said unbounded.
- **Tests had the faults in them**: one expected the wrong number of a counter ([#1632]), another took out the U+200B that `<wbr>` leaves before it compared ([#1634]).
- **The maintainer decided** that the two hostile shapes are majors, as [#1596] is, and that counters go as Chromium's, where two versions of CSS Lists 3 differ.
- **Fixed here**: nine texts, among them the names of acceptance tests that `M12.md` gave and the code had otherwise.
- **Left under M12**: [#1628] to [#1636]; and, under M23, [#1637] and a measure on [#1622].

## 2027-01-02 — M12.3: tables ([#1585], [#1586]), and what resources cost ([#1602], [#1604])

- **Tables are laid out**: fixed and automatic columns, captions, cells that take several rows or columns, borders apart or shared, and pages that end between rows. The invoice is on one page and the report on four, as in Chromium.
- **Where CSS Tables 3 leaves columns and rows open, they follow what Chromium was measured to do**, over tables written for it and others drawn at random, and 299 documents of the W3C's tests.
- **A cell is laid out once, then made as high as its row**: what is positioned in it waits for that height. What a cell holds that is a share of its height is the exception.
- **A table has 10,000 columns at most**, a guard (`MaxTableColumns`): a few kilobytes can ask for millions, a thousand a cell.
- **A source that is far away is opened by a function that is awaited** ([#1604]), so no thread waits for it. Six findings of the review of M12.1 are paid on what is loaded: among them, the encoding of a `data:` stylesheet, and the total
  of what is read, which counts what is then left out.
- **Documents drawn at random were compared with Chromium for floats too**, some 50,000 of them: a block with a width of its own went under a float it does not touch. It stays beside it now. What else was read there is Chromium leaving CSS,
  or floats wider than what they are in.
- **Found and left**: no suite runs on Windows or macOS ([#1621]), where the confinement of folders has branches of its own that have never run; [#1611], [#1613], [#1623] and [#1624]; and, for later, [#1612] and [#1622].

## 2027-01-02 — M12.2: floats and positions ([#1535], [#1540], [#1542])

- **Floats go to their side, with the text and the blocks beside them**, and what has no room at the end of a page goes to the next. Boxes are positioned in the block that contains them, over pages too, and drawn in the order
  of CSS 2.2, appendix E. A fixed element is on every page and written once: it is found before the first page is laid out, since the footer of the invoice is the last child of its `body`.
- **Held to Chromium** over 316 documents of the W3C's tests, 70 pages of one behavior each and 142 texts beside floats. Random documents found four crashes and overflows that neither these nor the reviews had.
- **The last of eight rounds of review still found a major**: a page break asked for by a title was lost where a float came before it in its block. Only what is in the flow asks for a break, as in Chromium.
- **Pages without end, found the day it was to land, were the test's own**: a stand-in for lines left at its default what the code had just begun to rely on. That value has to be given now, in the tests as in the code.
- **A hundred thousand floats take a time in proportion to how many they are**, side by side or one in the other. The tests count what is looked at, not the seconds: a count is the same on any machine.
- **Left**: the review of M12.2 ([#1547]); [#1572] to [#1575]; and, for later, [#1609].

## 2027-01-02 — M12.2: how many pages there are ([#1545])

- **A number known only at the end is a form reserved on each page and drawn at the end**: the margins take no second layout, and a run of a thousand invoices holds nothing of those that ended. Room is kept for four digits.
- **In the text it takes passes**, since the number may move the text: twice most often, four times at most. A number that comes back to one it had is a circle, and is said to be.
- **An invoice of a run says its own number of pages**, `counter(-adcp-group-pages)`, which no specification has.
- **The reserved form is public**: a caller who draws without HTML has the same need. Nobody but the library makes one, as with the other types of its kind.
- **The review found the guide wrong, not the engine**: its own CSS printed "Page 2 of 2" first. A test renders it now.
- **Fonts ([#1536]) and fragmentation ([#1541]) are closed.** Two proofs went to later slices, as their layout does: the report over its four pages with the tables (M12.3), the invoice's own brand with the flexible boxes (M12.4).
  The documents of the W3C left out of the subset of pagination are listed in `M12.md`, each with its reason.
- **Left**: floats and positions ([#1542]), which waits for the floats met in a line; [#1581], [#1605] and, for later, [#1595] and [#1606].

## 2027-01-02 — The review of M12.1, the CSS engine ([#1525])

- **48 findings kept of 58**: one blocker, two majors, 24 minors and 21 trivial ([`docs/reviews/M12.1.md`](reviews/M12.1.md)). Eight were refuted, and two were debts already open.
- **The blocker was told at once and fixed by another session**: a weight or a width of a font worked out from a unit relative to the font or the page ended the render with an `InvalidCastException`.
- **The hostile set tried a quarter of what a limit allows.** At the whole of it, twelve shapes of stylesheet take from 1 to 2.3 GB, and a process held to 1.5 GB ends without a typed exception ([#1596]). A guard is to be
  tried at its own default.
- **A referee is as good as what it skips**: the one of computed styles let by 0.017 on every number, and whole values for one color in them ([#1601]).
- **The maintainer decided** that `calc()` keeps its exact value and that the layout rounds ([#1600]), and that `HtmlSource.FromStream` gets an asynchronous opening ([#1604]).
- **Fixed here**: eighteen texts, among them the doctype the recipe for sections did not have, which put every document made from it in quirks mode, and the application's own stylesheets, which no guide showed.
- **Left under M12**: [#1596] to [#1604]; and, under M23, the units of media queries, on [#1529].

## 2027-01-02 — M12.2: headers and footers drawn ([#1543], [#1544])

- **A page draws its background, its borders and the boxes of its margins**: its number, the title it has come to, texts, and the elements that run, with those under the document where a `z-index` asks. They are marked as
  headers, footers and artifacts of pagination, so no reader takes them for the text of the document.
- **An element that runs is written once for all the pages it looks alike on**, found by a digest of what is drawn.
- **What runs between two blocks is of the page of the second**: the header put before an invoice was on the last page of the invoice before.
- **The margins held every element of a document given whole**, through its styles, which [#1546] had let go of: found in putting the two together. They have styles of their own now, and a thousand pages with headers hold 1.25 MB.
- **Two mutants said to change nothing did**, by a `body` that runs itself, and a second agent found both: the third time in three pull requests.
- **Left**: `counter(pages)` ([#1545]), [#1562], [#1563], [#1571] and, for later, [#1570] and [#1577].

## 2027-01-02 — M12.2: a long document held a page at a time ([#1546])

- **A report of 1,000 pages given in sections holds under 1 MB from its first page to its last.** Given whole, its elements are all read first, and let go with their boxes as the pages with them are written: 25 MB at
  the start and half of one at the end.
- **One thread lays out all the pages of a render**, where each page started its own, a third of the time of a document of 100,000. Lines of Arabic made a copy of the whole text for each page: 175 GB allocated, 8 now.
- **A section is read alone**, so a selector that looks past it is answered as if it were the whole body, and says so: `css.streamed-selector-approximated`. What it says was compared with the same document given whole, on
  100,000 lists of sections drawn at random.
- **The review's one major was made by this work**: a text read again from its start on each page, 129 s where 15 are enough.
- **Two elements that differ by `lang` alone have one style object**: a second agent found it, in the check of a mutant of [#1539] said to change nothing. What is kept by style has to be kept by language too.
- **Left**: a list or a table of more than 16,384 items given whole keeps its elements to the end ([#1584]).

## 2027-01-02 — M12.2: justified lines, and words cut at their end ([#1539])

- **What fills a line is added to the advance of a glyph**, so a page writes it with `TJ`, and a space is still drawn and read. The gaps are between words, or between characters for Chinese and Japanese,
  as `text-justify` asks. The 308 words of the contract's first page are each within 0.7 point of where Chromium puts them.
- **A word is cut by the hyphenator of the options**, or the one the application registered, asked word by word and only where a line does not fit; what it answers is held to the word, since one outside of
  it stopped the render. The hyphen a line adds reads as a soft one. A language no hyphenator knows is said once.
- **A time bound of the tests found what reading had not**: each line of a long word counted its letters again, looked for its two ends, and measured its hyphen at each place it may be cut. Each is done once a word.
  The bound held here and not in CI, whose machines run such a text before it is optimized, under coverage, and slower: a bound is to be tried in both at once.
- **The Chromium of its publisher puts each letter at a whole pixel, on paper too**, unless it is run with `--font-render-hinting=none`: the one installed here does not, so a comparison passed here and failed in
  the container. Its image was moved to another version before that was known, and moved back: three other comparisons differ there ([#1576]).
- **Left**: two limits of hyphenated lines ([#1579]).

## 2027-01-02 — M12.2: the first pages laid out and drawn, in both directions ([#1535], [#1538], [#1540], [#1541])

- **A render draws boxes, lines and pages**, in place of a text that ran down the page: margins, borders, backgrounds, lists, counters, and the sheets `@page` asks for. A page is let go of once it is
  written. Three sessions had written the parts side by side; a fourth step put them together, and the invoice, the report and the contract have new references, each with what differs from Chromium said.
- **What is not laid out yet is a block, and says so**: floats, positions, tables, flexible boxes, grids and columns, once each, in one place of the code that loses a line with each slice.
- **The tests of hostile documents measured the wrong thread.** A layout that runs out of stack goes on in another, whose time was not counted: one calculation as long as a stylesheet may be took a
  minute for 20,000 boxes. They now count the threads a layout starts, and a calculation that waits for its box has 1,024 steps at most.
- **Sections were the other half of the work**: a document given in parts has to end as one given whole, its counters, its last list item and the lines around its body included.
- **A border of no width was drawn as a hairline** by every reader, where borders of one color were filled as one shape.
- **A text is read both ways over a copy of it** that has the control characters `direction`, `unicode-bidi`, `<bdi>`, `<bdo>` and `dir` stand for, 125 boxes deep; nothing of that copy is drawn or extracted.
  A font is asked for the mirror image of a sign, and no letter joins one across an isolate. Three documents in Arabic and Hebrew extract in the order they are read.
- **Three of the eight mutants said to change nothing did change something**, by the second agent's check of the two directions: the rule of ADR 53 that asks for one pays for itself.

## 2027-01-02 — M12.2: what the margins of pages hold ([#1544])

- **Running elements and named strings are read from finished pages**, rather than followed while pages are laid out: it is simpler, and a page end taken back costs nothing.
- **WeasyPrint is a referee now**, in a container of its own: it says the same of each margin box of each page of a report written for paper, which joins the corpus with its rendering and Chromium's.
- **What has no text was counted against no limit**: a `content()` of a part that is not there, or a `string()` with no value, took 15 s for 4,000 elements. Names looked up are counted too.
- **Mutation showed that the budget was tested for stopping, and not for what it counts**: exact counts are asserted now. Twenty of its 65 mutants asked for tests.
- **The review of M12.1, begun the same night, found in its first hour what the reviews of the slices had not**: a `font-weight` worked out from a unit of the font or of the page ended the render with an
  exception. Each property of the table is now sampled with such a value, and read as the layout reads it: only that one and `font-width` failed.

## 2027-01-02 — M12.2: pages, lines, and the rules of `@page` ([#1524], [#1537], [#1540], [#1541])

- **A text is put in lines**, by UAX #14 with what CSS Text 3 changes of it: line boxes, `vertical-align`, inline boxes across lines, alignment, `text-wrap: balance`, `text-overflow`, decorations.
  Lines are made one at a time and start again from any place, at another width too, so that a page asks only for its own; glyphs are made some 4,000 characters at a time and let go behind them.
- **A document is laid out page after page**, each ending where CSS asks or as near as it can be: forced breaks, `orphans` and `widows`, what is not to be cut, margins at the edges. A page that ends
  too late goes back to its best place, and no content is laid out many times over for it, whatever a document asks.
- **The rules of `@page` are read and resolved**: which are a page's, its sheet, and the sixteen boxes of its margins, sized and placed. 100,000 pages that 250 rules match each hold 11 MB. A page
  without room keeps its sheet and has the margins of the options, or none, as a label has; `layout.page-adjusted` says so.
- **Nothing of it is drawn yet**: the renderer still puts the text alone on its pages. Three sessions wrote these parts side by side and agreed on where they meet first.
- **The worst found by the reviews was time again**: a fix of the first review of the lines made soft hyphens quadratic, which the second found; and one rule of `@page`, taken once for each of its
  selectors, made 2 GB of 118 KB.
- **The mutation step found most of the bounds on the cost of lines held by no test**: fifty of 95 mutants survived at first, and a second agent refused four of the thirteen said to change nothing.
- **Alike elements share their style**: 21 styles are computed for the 13,806 elements of the report a hundred times over, with Bootstrap. That closes M12.1's slices ([#1524]).
- **A test that failed once in a whole run was worth finding out about** ([#1559]): the runtime empties the shared pool of arrays when memory is short, which a threshold of 1 % shows at every run.

## 2027-01-01 — M12.2: fonts chosen and shaped, counters, markers and quotes ([#1536], [#1543])

- **HarfBuzz is in `AdCodicem.Pdf.Html`, and nowhere else.** A text and its styles give runs of glyphs: the fonts CSS asks for, another for the cluster one lacks, the features of CSS, letter and
  word spacing, and the capitals, the bold and the oblique a face has not. What was shaped once is kept, within bounds.
- **Most of the work was hostile fonts.** HarfBuzz checks where a table leads, not how long it takes, and nothing stops a call: a few kilobytes held it for hours. The work is counted twice, from the
  tables before the call and by HarfBuzz's own messages during it, and the limit is for a character, four times what the heaviest real font asks for.
- **Seven reviews each found work nothing counted**, and the agent that checked the equivalent mutants one more: the version 1.2 of `GSUB`, which went round every limit. The threat model says that some
  may remain.
- **A survey of 331 real fonts after each change was worth as much as the reviews**: it caught a fix that took their tables from ten Noto fonts.
- **An exemption for light fonts, made for speed, was itself a hole.** Without it, Arabic that is not kept yet takes three times as long, and French as long as before.
- **Counters, `@counter-style`, markers and quotes are in the tree of boxes**; the numbers of pages keep a place, for the slices that know the pages. All that is written for them is charged to
  `MaxDocumentLength`: the reviews had found three ways to have it for nothing.
- **Boxes within each other measured each other again at every level**, which is quadratic: a box is measured eight times at most.
- **345 documents of the W3C's tests say what their references do**, and Chromium has the blocks of lists where the engine puts them.
- **The CI refused what nothing here had**: a file packed twice, and a test past its five seconds. The packages are now made before a push, as the CI makes them. The test measured something else
  than it said: its rules gave `<style>` a display, and five million characters of stylesheet were laid out as text. Its budget stayed.

## 2027-01-01 — M12: the cascade on the page, the CSS supported published, and boxes laid out ([#1520], [#1523], [#1535])

- **The styles of a document now show on its pages**: fonts, sizes, and what is not displayed. Colors are computed and not drawn, since white text on a background not drawn yet would vanish.
- **What is matched has to be paid for after it is matched, too.** The guard on selectors counted how rules are matched, and nothing of what the cascade does with those that match: 615,000 rules
  over 100,000 paragraphs took 232 s. The reviews of the cascade had not seen it; a measure of a whole document at its limits did, and is made for each part before it lands.
- **That fix took seven reviews.** Each found work of the same kind that nothing counted: equal values of a megabyte compared for every element, variables in a circle, names without end, fonts
  measured again. What is long is now hashed and compared once, and the rest is taken from the steps of the selectors, by the time it takes.
- **CSS support is published from the table the engine runs on.** The reviews found the page wrong more often than the code: what it says is read is now proved by values that have to be refused, and
  what it says is applied by rendering each feature with it and without.
- **Blocks were written against Chromium, and random documents found what fixtures had not**: of 36,000, some showed two faults of ours, and the rest one behavior of Chromium that CSS 2.2 does not
  have, which is not followed and is named in the test.
- **A stylesheet given back kept its text**, 14 MB for 7 million characters: the task that had loaded it, completed, was still on the stack. Only the code coverage of CI showed it, and a
  memory dump gave its path.
- **Each table of names is held by a test to all of its names**, and to each of them with one letter wrong: a name taken out would otherwise fail nothing.
- **The groups of pages are those of GCPM 3**, each element with `page` and a forced break, and not a run of pages of one name, as the milestone had it: two chapters one after the other would have
  had one first page.

## 2027-01-01 — M12.2: where lines may end, two directions, and hyphenation, before any layout ([#1537], [#1538], [#1539])

- **Unicode's own test files are vendored and run whole**: 861,948 cases of two directions, 1,093 of clusters, 16,672 of line breaks. Where CSS departs from UAX #14, the test counts each departure, so
  that a new one fails it.
- **One conformance file is not enough.** `BidiCharacterTest` had passed whole when `BidiTest` found a sign that one rule had turned into a number read by the rule before it.
- **Chromium was asked wherever CSS leaves the choice.** It breaks after every space, even before a closing mark: UAX #14 is kept there. Thai, Lao, Khmer and Burmese, which need a
  dictionary, are cut between any two clusters.
- **A line in two directions is reordered by joining its runs once each**, not by reversing them at every level, so that depth costs nothing.
- **Hyphenation is a service of the abstractions, and its patterns a package of their own**: an application that hyphenates nothing carries none. A language is read with its first word; a word
  is cut with no allocation. Patterns given by the caller may come from anyone: bounded, read without recursion, refused with the line that is wrong.
- **The runtime's normalization was the one flaw of the hyphenator, twice**: quadratic on a run of accents, then refusing characters it should have let through, which the first fix had
  brought. Accents are composed from a table of our own.
- **Pyphen cuts 138,293 words in the same places**, from the same patterns.
- **The limit of 63 letters a pattern is TeX's**: checked in its source, where it had been written from memory.

## 2027-01-01 — M12: resources loaded, stylesheets read, the style of an element computed, and M12.2 opened ([#1521], [#1522])

- **Each property is described once**, in `properties.json`, from which a tool writes the C#; a test holds the two together. Values, shorthands, logical properties, `calc()`, `var()` and
  `@property` are read by the grammars of their specifications, and Chromium's `getComputedStyle()` referees some 3,500 declarations.
- **A limit on each value alone was none**: every element expands for itself. The document has a budget of its own, 64 times the limit of a value, which the review found missing.
- **What `calc()` nests is never read by recursion**; a number it cannot have, `NaN`, reached the style after a simplification, and was found by the review of the next slice, not of this one.
- **System colors are read**, although of CSS Color 4: Word writes `windowtext` in the HTML it exports.
- **A limit has to count before the work it bounds.** A stylesheet too long was decoded whole once per encoding, 38 s from 10 KB of HTML; its bytes are counted first now, 0.4 s. The defect came
  from the fix of the round before, and only a review of the fixes alone, done again, found it.
- **The same address asked for as two kinds is two resources**; what a `data:` address holds is part of what names it, and counts in none of the limits on resources.
- **On Linux the file opened is the file checked**; on Windows and macOS a link swapped between the two can escape the folder, which the threat model says.
- **A second reader of the mutants overturned four verdicts of "equivalent"** over the two parts of the slice, and changing the encoding of a link showed a defect no mutant had: the encoding a
  caller names did not reach the stylesheets.
- **The engine's own suite is not enough**: a rule of the core's suite reads every source, and refused a dictionary of both slices.
- **M12.2 was opened while M12.1 is in flight**, by what needs no CSS: line breaking, bidirectional text and hyphenation. Its names were asked in two calls of questions.
- **The licenses of the hyphenation patterns were read in the files**, not in the list that sums them up: American English holds Knuth's patterns beside Kuiken's, whose terms are in `hyphen.tex`
  alone. Seven languages ship; any other is the caller's to give.
- **The nesting of selectors and rules is to be a guard** ([#1524]): 32 levels are an internal constant, which a valid stylesheet can pass.

## 2027-01-01 — M12 opens: the contract of the renderer, the text of a document on pages, CSS read and its selectors matched ([#1517] to [#1519])

- **The frame of the API was settled before any code** (ADR 77), in three calls of questions, and three more once the contract existed: what a sub-milestone adds is asked when it
  opens, rather than all at once for a year of work.
- **The length of a document bounds nothing by itself.** HTML copies the elements left open in each block that follows, so that 60 KB ask for two million: elements and attributes are
  counted as the parser makes them (`MaxNodes`). A fragment cannot be counted from outside AngleSharp, so a section is read as a document of its own.
- **Two blockers were in the parser and not in our code**, and no test of ours had their shape: the `srcdoc` of an `iframe` read as a document, twice at each level; and the whole text
  searched again after each `<meta>`. The first is left out as it is parsed; the second asked for AngleSharp 1.11.4, published a week before.
- **The parser counts lines and columns in 16 bits**: past 65,535 a finding was placed elsewhere, which a page minified in one line reaches. The place is computed from the index, and
  only once a finding asks for it.
- **A finding that is not kept still counts**: a report full of ignored scripts hid that a limit had cut the document.
- **A reference image is the most severe of the thresholds proposed**: 2 of 255 a channel, where 24 had been written before anything was measured. The same renderer on the same
  machine gives the same pixels; what the harness proves is that a page has not changed, not that it is right.
- **The elements of AngleSharp do more than hold what was read**: made, they resolve their address, whose every `@` starts it again, and a choice looks through its options at each one
  more. Each of two reviews found such a costly element where the one before had one fixed; the third answer was to make none of them. A tag at a time, the list would never have ended.
- **A script of mine ran the tests of the build before when the build failed**, so that two commits were said to pass and did not compile. It stops there now; what says that a check
  passed has to fail when the check did not run.
- **Hostile selectors got round the first guard three ways**: it counted walks alone. Everything read is counted now. Past the guard, what is asked of an element alone goes on, so that a
  document keeps its simple rules ([#1519]).
- **Unknown is not false**: a list with `:host` or `:valid` keeps its other selectors, but `:not(:valid)` must not match everything, which a fix of the first review had it do.
- **Chromium decided where the text left a doubt**, and contradicted two reviewers. A mutant held equivalent was not, and showed that what `:has()` remembers stopped too early.
- **A resolution and a media type are value objects wherever they are met**, which changes two members of M06 and M07. A media type of a file that is none is reported and read as absent.

## 2027-01-01 — M11: what its review found is paid, and the milestone closed

- **Six sessions beside the assembly** paid what the review filed and the debts of the slices, landed as four groups: the verbs that take an option back ([#1499], [#1500]), the
  corrections of the review itself ([#1502]), the drawing, the certified documents and the remote corpus ([#1509]), then hostile files, what removal and flattening leave, rich text and
  layers.
- **A caption, a caret and a dot stand as the page is shown** ([#1494]), on its four rotations. One flat figure in a document stopped every missing appearance of it.
- **A free text is drawn in one style** ([#1503]): what its rich text asks for besides is reported rather than drawn piece by piece. An identity table of the first version was keyed
  by a list, which no targeted test saw and the whole suite did.
- **A page list walked while the index is rebuilt is walked again** ([#1493]): the count the broken index gave was kept. Rich text and JSON are weighed by what they take and write, not
  by what was read. The fuzz target written after it finds the first of these in 5,000 mutants.
- **Nothing names what was taken out** ([#1496]): an action of the page, the structure, an answer to what is no comment. A redaction flattened is not a redaction applied, and the
  report says so, since a reader would otherwise believe the text gone.
- **A list that memberships share is written once** ([#1492], [#1486]): two small files exhausted memory when a layer was removed, one cost for each pair of a layer and a condition.
- **A mark taken back leaves a tagged structure as it was** ([#1479]). The agent that checked the mutants held equivalent refuted most of them and found a true defect; the first fix of
  that defect could lose the whole structure, and the recheck caught it before it was delivered.
- **A merge changes no layer in silence** ([#1495]): the intents of its parts are united, which may hide a layer its document shows. Comparing what each condition comes to say would
  have a merge read the resources of every page: the documentation says it is not done.
- **The last comment of a certified document goes** ([#1488]): metadata written again with a comment, as Acrobat does, no longer stops the comment from being taken out of a document certified to take it.
- **The benchmark of the closing found what no review did**: each annotation added had the whole page tree walked again for the next, 41 ms and 14 MB a call on 20,000 pages. An
  annotation writes no node of the tree, so the list stands. Two annotations on each page of the 1,000-page journal take 99 ms rather than 931.
- **A test bounded by the clock fails for what runs beside it**: one took fifteen seconds twice in a row, and half a second alone. Those of the parallel suite now count the processor's
  time of their own thread (#342), but the tool's, whose command runs on another thread, where that count sees nothing.
- **A remote row found a wrong test at its first run** ([#1498]): a highlight on a PDF/A-1a file, which allows no transparency. What no run reads proves nothing.

## 2026-12-31 — M11's adversarial review ([#1446])

- **Run by a session that worked on none of M11**, as `docs/milestone-review.md` describes, over `6db64548`..`97abed95`. Report: `docs/reviews/M11.md`. It began with six known debts
  of the milestone open, being paid beside it.
- **77 findings kept of 85**: five blockers, three majors, 22 minors, 47 nits. 38 are fixed with it; 37 are filed under M11, [#1492] to [#1499] and [#1486], moved from M23; two are
  recorded on [#1450].
- **The blockers are all of one kind**, a small file that costs or crashes: a list of layers written once for each membership that shares it ([#1492]), the same list read again on a page
  that cannot be read ([#1486]), and in the reading of annotations ([#1493]) rich text nested by the million, a number weighed without its indentation, and a count of pages read before
  the index was rebuilt. The last needs one byte changed in a committed file.
- **A blocker had been filed under M23** because only a hand-made file reaches it. ADR 54 says the contrary: what crashes or exhausts is a blocker whoever made the file.
- **What two engines agree on is not always right**: the caption of a line is upside down on a turned page in pdf.js and in MuPDF alike, since both draw what we wrote.
- **A fuzz target would have found R-04 in a minute**: 6,408 mutants, 50 seconds. The threat model said that none reached annotations, and nobody had weighed it.
- **The maintainer decided** that the check of a merge's layers is built, that a caret stands upright on a turned page, and that the builders of M11 gain the verbs that take an option
  back, whose names are theirs to settle.
- **Tests the acceptance table asked for and lacked** are written: flattening in poppler and as pdf.js prints it, every annotation we create under veraPDF, removal and flattening refused
  under a certification, a differential test that counts what it compares. None found a defect.

## 2026-12-31 — M11: annotations removed and flattened, layers added, and their verbs

- **Four parallel sessions**, landed as one group: removing and flattening ([#1439], [#1440]), adding layers and marks seen on paper or on the screen alone ([#1442]), the debts of what
  annotates ([#1460], [#1465], [#1466], [#1471], [#1473]), and the tool ([#1444]). They pay [#1448] and [#1451] too.
- **An annotation goes with what says nothing without it**: its popup, its answers, its element of the structure, the files it pinned. Each is reported, by page and by number.
- **Flattening draws what a viewer shows**, in the state it shows it: what is seen nowhere stays an annotation and is reported, since a page that suddenly shows it would be a
  surprise, and a removal that hides it would be another.
- **A certified document keeps its structure as signed**: the first version changed it with the annotation, and the save was refused. Certified at P 3, the annotation now goes and the
  certification holds, as pyHanko confirms; what the structure still says of it is reported (`annotate.tag-kept`).
- **Where a mark is printed only depends on the document**: an annotation where nothing reads it aloud, a layer in a tagged document or in PDF/A-4. MuPDF opens the first alternate
  configuration rather than the default one, and is no witness of layers.
- **A pinned file replaced and then removed is gone**: removing the pin gave the former file back, by a rule written for attachments that annotations do not have.
- **The assembly found what no branch could**: an annotation flattened, then its layer removed before the save, left a content that names a layer no catalog lists; a mark printed only,
  flattened, then removed by its name, took its drawing out of the page.
- **Each listing and each verb of the tool reads what the other writes**: `annotations add` takes what `annotations list --json` gives, and says what it leaves out. A kind or an author
  that no annotation has is named, since a file about to be sent would otherwise keep what was asked out of it.
- **What a hostile file could still turn into cost** was found by each review: a name decoded for each configuration that shares it, a list of kids copied for each element, a
  layer looked for again for each annotation put in it.

## 2026-12-31 — M11: annotations read and written, and layers removed

- **Six parallel sessions wrote seven slices on one frame**, assembled and landed as one group: reading and marked text ([#1433], [#1434]), notes, replies and pins ([#1435]), free
  texts and stamps ([#1436]), shapes ([#1437]), links and tagging ([#1438]), layers removed ([#1443]). They pay [#956], [#959] and [#974].
- **An annotation is drawn in the file**, whatever its kind, so that every viewer shows it alike: pdf.js and MuPDF are compared on what each annotation changes of its page.
- **The assembly found what no branch could**: an element `Annot`, right on a tagged PDF/A-2, is no type PDF 1.4 has, and veraPDF refused it on the PDF/A-1a journal once links' tagging
  met the frame's claims.
- **What annotations share is read once.** Each review found it anew: a list of points, a text, a layer or an appearance named by thousands of annotations, read again for each — a
  file of 3.2 MB took 50 seconds and 75 GB of allocations. One table of values read, weighed against `MaxContentCheckLength`, now serves every kind.
- **Listing and putting are weighed alike**: a page whose annotations a guard cut takes no new one, since writing the array back would lose those left out.
- **A reply is no annotation a caller places**: it has no rectangle to choose, so `Reply` takes a `PdfReply`, and what a viewer shows of it is its comment's window.
- **pdf.js is no witness of what a file says where it draws instead**: a shape without appearance is given the area pdf.js draws, and a grouped annotation the text of the one it is
  grouped with. The listing is held to pikepdf on those.
- **One type says where a mark and an annotation are seen**, `PdfVisibility`, before slice 10 gives it to stamps.

## 2026-12-31 — M11: the layers of a document, and the corpus of annotations

- **`document.Layers` reads the layers** ([#1441]): what each configuration shows, for a screen, paper or an export, and what a content waits on. A usage counts where the
  configuration applies it (`/AS`), as ISO 32000-1 says. pdf.js applies it always, and to hide only: the AR-11 form's print-only layer, the one real case, prints for us and not
  for it. The test states that difference and keeps the list of the layers it reaches.
- **Three blockers found by its review were costs a hostile file could turn**: a language list read once a layer, a cache that mixed two states of a document, lists of
  configurations multiplied by layers. None shows on a real document.
- **Thirty of eighty mutants survived the first tests**, and all are killed; the four classed equivalent were not, as the second agent showed.
- **A magnification is a value object**, above 0: a file's 0 is no magnification.
- **The corpus gains what others annotated** ([#1445]): Foxit, Okular, Acrobat and six editors on one page, from pdf.js's tests. Its repository is under Apache-2.0 and states nothing of
  its test files: only a file added by who made it is committed, with the commit that added it; twelve others are fetched and not redistributed.
- **A document with layers brings its expectations**: the four new ones failed five tests when the two branches met, for want of the manifest's list.
- **What M11 holds two engines to is changed**: M09's rule refused the same outline drawn by pdf.js and by MuPDF. The milestone file has the new one and what it was measured on.

## 2026-12-31 — M11 opens: its public API and its slices

- **The maintainer settled the API of annotations and layers** in four rounds of questions, then read the text of [ADR 76](adr/0076-the-api-of-annotations-and-layers-of-m11.md):
  `document.Annotations` reads one closed family, `IPdfAnnotator` writes another, removes and flattens; `document.Layers` reads and changes the layers; being printed only,
  or in a layer, is an option of every mark rather than a stamp of its own.
- **Seven value objects**: the name of an annotation, its subtype, two icons, the name of a stamp, a review state, a line's ending. An author and a layer's name have no rule and
  stay text.
- **The milestone file follows the record**, and gains a slice for the corpus ([#1445]): the maintainer allowed reading public repositories for files annotated by others.
  What Acrobat writes is still wanted ([#73]).

## 2026-12-31 — M10: what its review found is paid, and the milestone closed

- **M10 is closed without SIX's portal**, by the maintainer's decision: only a person can use it, SwissQRBill's validator accepts every payload in CI, and [#1432] keeps the
  submission.
- **Seven issues, by three parallel sessions**, landed as one group: [#1422] to [#1427], and [#1428], which the payment of [#1424] brought. The maintainer settled the names (ADR 75, points 24 to 27).
- **A received Swiss bill faulty in its additional lines alone is given without them** ([#1422]), as `SwissQrBillWithFaults`: SIX asks not to reject it. A third case of the union was
  preferred to a looser rule, so that nothing is dropped in silence; `FromPayload` still throws.
- **The slip asks to be printed at its size** ([#1425]): `M10.md` promised it, and nothing wrote it, for want of the option. The generation options take M06's viewer preferences.
- **A drawing on a caller's canvas sets every line parameter it relies on** ([#1423]): the slip set its color and its width, and inherited the page's dash.
- **A save reports a mark scaled down with its drawing** ([#1426]), once a stamp or a call. A first version keyed its table by `PdfMark`, a type others derive from, which
  `SeededComparerTests` refused.
- **The advice to put a 0 before twelve digits drew another article's code** about one time in ten ([#1424]): both readings are given now. A refused character has its own place, which the
  tool gives in what was typed ([#1428]).
- **An array seen as `IList<T>` says that it is read-only and takes a write all the same** ([#1427]): a test of a read-only list tries the write.
- **A timing job was red on a pull request without code**: `GC.GetTotalMemory` counts 8 KB for each other thread that allocates. The growth of three documents is judged, and
  the exact count of the collector is [#1430]'s.

## 2026-12-31 — M10: its adversarial review

- **A fresh session reviewed M10** ([#1409], [`docs/reviews/M10.md`](reviews/M10.md)): 36 candidates from seven critics who read no justification, one more from what
  the records say, two refuted. 35 are kept, none of them major: 24 are tests and texts, fixed with the report, and 11 are code, in [#1422] to [#1427].
- **No code drawn was wrong.** 7,000 random contents, two million UPC-E, 140,000 GS1 strings, 399 SEPA texts and 3,947 Swiss bills agree with a second implementation each.
- **What the maintainer decided**: the check of a received Swiss bill gains a case, the bill and its faults, where only additional lines are faulty, since SIX forbids to
  refuse it; the slip asks to be printed at its size; a save reports a code scaled down with its mark; the narrowing of bars is a value object; `SwissQrBillException`
  is a `FormatException`.
- **What the tests did not hold**: six ties of the encoders, the length of a run in a Data Matrix, the space printed for a DELETE. Each has a test, which its mutant fails.
- **The tests of codes failed on a machine set to French**, by five lines of the tests that wrote a decimal comma. They pass under `fr_FR`, `ar_SA` and `de_CH`.
- **Where GS1's engine and a standard differ**, we follow the standard, and the reference says so: the padding of AI 8030, and Kosovo in AI 8007.

## 2026-12-30 — M10: the barcode specification, and the end of its slices

- **`BarcodeSpecification` reads `qr?data=…&width=80`** into a code and its size ([#1408]): `Parse` throws the fault and its place, `Check` gives it. The content is bounded
  before its escapes are decoded, and any text gives a code or a fault. `adpdf barcode` draws a code on a page of its size; `stamp --barcode`, a stamp plan's `barcode`
  element and `bates --barcode` put codes on pages.
- **Its review found two faults**, both fixed: a size a reader's numbers allow, 2.5e38, was accepted, then refused by the drawing of the text, so that a side is
  now bounded by a page's, 14,400 points; and `bates --start` at the greatest number crashed with a code, where it now says that no number is left, as without one.
- **An EAN or a UPC without its check digit is refused with the digit**, never completed. Twelve digits that are a whole UPC-A, given as an EAN-13, are named as such.
- **What the milestone asked and no slice had**: `qpdf --check` over every code we draw, the slip in its five languages, and the documents that got codes, which it
  finds no more fault with; the benchmarks of PDF417, and of a Data Matrix drawn; the costs, in `status.md`.
- **The mutants**: 48, of which 43 killed, four by tests written for them, three equivalent, and one that showed a condition no input could tell apart, removed.

## 2026-12-30 — M10: the codes, the payments and the marks

- **Four parallel sessions**, their work landed as groups, a commit each ([#1411], [#1413], [#1414], then the group of Data Matrix, GS1 data and `adpdf qrbill`): the
  package and Code 128, QR Code, PDF417, EAN and UPC, the SEPA code, the Swiss QR-bill, codes on received pages, Data Matrix, GS1 data, the tool's first verb.
- **Decided by the maintainer as the slices were written**, recorded in ADR 75, points 10 to 21: what a missing background meant has a name; the versions
  of a QR code, and the columns and the levels of a PDF417, are value objects; `Complete` alone computes a check digit, since a number typed with a digit left out would give
  another article's; SIX's guidelines win over our milestone file; `Gs1Data.ParseLabel` checks a label's codes together.
- **A second implementation for each encoder** was what found faults, ours and theirs: 2,720 QR codes compared with segno, whose padding is wrong in 1.6.6;
  216 SEPA texts equal to segno's; over 1,000 Swiss texts read by SwissQRBill. ISO/IEC 15438 says that a PDF417 holds 1,033 bytes at level 5, and its
  own rules give 1,034. Annex A of the Swiss guidelines prints a creditor reference with wrong check digits, which is refused.
- **Penalty rule 3 of the QR Code** has four readings in use. The one kept is the only one that gives the standard's own example its mask.
- **The largest Data Matrix, 144 by 144, has two orders in use.** Ours is the standard's, whose correction restarts at the first block; BWIPP and Zint start at the
  ninth. zxing-cpp reads both, dmtxread the standard's alone; no scanner was tried, and the documentation says so.
- **GS1's own files make the table of its identifiers**, at a pinned commit, and its own engine reads back what a scanner would send. The digital signature needs a serial
  part beside it by a rule of the engine and of the General Specifications which the dictionary has not. A date's century is always 2000, so that no answer depends on a clock.
- **The referee reads everything twice**: zxing-cpp and zbar, on poppler and MuPDF, at 300 and 150 dpi. zbar reads no PDF417, and no UPC-E of number system 1.
  A PDF417 wants modules of 1.2 points to be read at 150 dpi.
- **On received pages**, a QR Code of its digest reads back upright from the first page of each of the 189 documents that can be marked and rendered, and a Code 128 from every
  page of the Bates set. Two documents have a form field in the top right corner, which viewers show over any stamp.
- **Measured** (short jobs): a link encodes as a QR Code in 86 µs and 328 bytes, the largest one in 0.9 ms; a line as a PDF417 in 21 µs; an EAN-13 in 0.25 µs; a link as a Data Matrix in 13 µs; GS1 data is
  read in 2 µs, and its GS1-128 made in 1.3 µs. Of 1,000 pages, a stamp's shared code adds 0.2 byte a page, a code each 123 bytes, and saves take 100 and 149 ms, against 12 ms for the save alone.
- **The tool carries what it draws with**: the barcodes, GS1's table with its license, and the twelve Liberation faces. The linux-x64 executable went from 18.7 to 21.1 MB before
  the table and Data Matrix.
- **SIX's portal judges a code, not a slip**: it takes an image of the code or its text. The layout is held by our tests and by what SwissQRBill draws.
- **Left as it is**: an account of a country outside SEPA is not refused in a SEPA transfer.

## 2026-12-30 — What the review of M09 filed, and M10 opened

- **The nine issues, and one found on the way**, paid by three sessions and landed as one group: geometry ([#1383], [#1385]), pages ([#1384], [#1386],
  [#1387]), marks and messages ([#1388], [#1389], [#1390], [#1391], [#1394]).
- **A link follows its page** whatever its flags. NoRotate, which 3-Heights writes on every link, had left them beside their text: of 55 links, 36 fell on
  it in MuPDF and 43 in PDFium, and all do now. Text a viewer draws for want of an appearance, and an annotation several pages list, are
  reported; the borders of links are scaled on a sheet.
- **The index is settled before pages are counted**, by `Find`, by the check of a page a stamp draws and by the tool. The list of attachments settles
  nothing, since a test holds that listing rebuilds no index: it goes through the pages listed as it began.
- **A mark reads the pages it is put on.** The look for the layers still used goes out from there both ways: one way only made the other order quadratic. Of 5,000
  pages stamped one call each, 13.9 s and 6.4 GB became 161 ms and 145 MB. Pages that marks brought something to are slower to remove one call at a time.
- **A page removed takes away what only its marks brought**, by the path `Remove` takes. Once saved, the layers are the file's, and stay.
- **Two bounds of ours are gone**, of 64 output intents and of 10,000 areas a link: what they held back is weighed against `MaxContentCheckLength`. The
  first one hid a cost each mark paid again, found twice, first the walk, then the objects the cache had let go.
- **The tool's refusals** name its own options, say what may still refuse with them, and name a refused document by its place among those given.
- **A mutant classed equivalent was not**: the second agent found the public call that tells it apart. Another check paid as well: the suite run again on
  the group found that each document edited had a table few edits need, made now on first use.
- **M09 closed**: `Remote corpus` run 289 and `Fuzzing` run 118 are green at `cdf2011a`. The referees other than Python's took 47 minutes, against 30 on `main` that
  morning: the machine was 1.6 times slower from end to end, for the same 12,400 commands.
- **M10 opened**: the maintainer settled its API in three series of questions, and read ADR 75 before it was written here. Codes are checked values,
  drawn on any canvas; the milestone file, older than the canvas and the marks, is written again for it. SIX's guidelines are now 2.4, in force since
  14 November.

## 2026-12-30 — The review of M09

- **48 findings kept of 50** ([#1327], `docs/reviews/M09.md`), from a session that worked on none of the milestone: no blocker, one major. A
  first pass by six readings, blind; a second with the journal, the issues and the pull requests; then four refuters, who narrowed 23 and
  refuted two.
- **Nineteen filed under M09**, in nine issues it waits on: links with the NoRotate flag moved off their text by a rotation flattened
  ([#1383], the major), a crash on a page list that shrinks while it is read ([#1384]), what a change of scale leaves as it was in silence
  ([#1385]), what a stamp brought and its page's removal leaves ([#1386]), a call a page in the square of the pages ([#1387]), messages
  that mislead ([#1388]), three points of the API ([#1389]), nulls with a meaning ([#1390]), two bounds without a limit ([#1391]).
- **Decided by the maintainer**: the triage as proposed; a link follows its page, whatever its flags; page numbers stay headers and
  footers in PDF 2.0, where three documents said `PageNum`; the verbs `WithoutLeft`, `WithoutCenter` and `WithoutRight`. ADR 74 has the first two, and gets the names with [#1389].
- **27 fixed in the review**, none a caller can observe. The one worth knowing: around a page that restores more states than it saves, our
  `q` makes poppler and PDFium take a `Q` they passed over, so that such a page can look different once marked. The texts promised it could
  not. No committed document does it.
- **Tests added**: the save of the 1,000-page journal is held to three times its measured time, 400 ms; PyMuPDF looks at the corners of the
  pages hardest to mark, Chromium's flipped ones among them; a highlight still covers its words once fitted; a signed form is straightened
  only where the caller insists; the default gray is refused where a claim has no output intent.
- **What made the difference** was a second implementation for each claim: 549 destinations, 771 pages of marks and 25,600 mutations found one
  defect of effect and one crash. The rows of `M09.md` were where most of the rest was: written before the API was settled, they named
  tests, counts and behaviors that had changed.
- **Not run by the review**: the remote corpus and the benchmarks.

## 2026-12-30 — M09: marks, page geometry and imposition

- **Fourteen slices in two days**, by parallel sessions, one of which coordinated and read every difference whole; what was ready together
  landed as one group, a commit each (ADR 71). The detail is in the pull requests: [#1328], [#1332], [#1339], [#1342], [#1345], [#1347],
  [#1349], [#1351], [#1358], [#1360] and [#1373].
- **Marks** never write a page's content again: a prefix and a suffix go around it, and a balance read once says what they must close. Past
  data damaged beyond repair, poppler, MuPDF and PDFium show nothing: a mark goes under such a page, and the report says so.
- **A caller's drawing runs at the save**, not when it is put: only the save knows which resource names a page leaves free, and what version
  and claims it writes. A refusal met there is kept and thrown again, since a lambda could catch it.
- **What a mark was is recorded in the page's own streams**, not in the catalog, so that a merge or a split carries it. That is what finds,
  replaces and removes it.
- **Numbering returns its range** and keeps no counter: a set is a loop, and stopping halfway leaves the number to go on from.
- **Decided by the maintainer** as the slices went, in some ten series of questions: the policy on signed documents is the save's; damaged
  pages are marked under, and reported; `adpdf bates` is all or nothing; a plan of `adpdf stamp` holds every kind of mark. ADR 74 is
  amended.
- **What the reviews found most** was work a hostile file could ask for without its being weighed, up to the fifth round of the wrapper. On
  the geometry it was `/UserUnit`: the corners a page is given are now what is checked, not its matrix.
- **Found by the remote corpus** ([#1363], in [#1372]), and older than M09: an update of a file whose index was rebuilt gave viewers a sound
  index and left them the wrong lengths, so that MuPDF, which no longer repaired, showed blank pages. The update writes those streams again.
- **A referee is asked about the document as it came, too**: what MuPDF, veraPDF or pikepdf cannot read there is no fault of ours. What each
  said is kept for the run: asking again took some 18 of the 60 minutes the referees have. MuPDF 1.28.2 frees memory twice on one document,
  which waits for a later one ([#1354]).
- **M08's API was read again for ADR 70** ([#1329], the maintainer's request): six changes. A style says its weight, width and slope on the font
  that has them; a language and a line of text are types.
- **`help wanted` moved out of M09**: [#82] to M15, [#83] and [#84] to M19, [#71] to M14, [#88] to M11, [#66] and [#70] to M23. [#54], the
  registration of the prefix `ADCP`, moves to M23 too: it holds the first stable release back, which `docs/releasing.md` now says.
- **Debts**: [#1337], M08's bare nulls, is paid with the tool. What the slices found is paid under M09 before its review, or filed under M23:
  the letterheads' layers and what thousands of pages share ([#1374]), then boxes that stayed where they were ([#1335]), layers whose lists
  are objects ([#1361], [#1375]), and sticky notes turned with their page ([#1377]).
- **An annotation the crop hid shows again once a page is fitted**: the maintainer has it reported, one entry each, and left as it is
  ([#1334]). Clipping hides content, and an annotation is none.

## 2026-12-29 — M09 opened: its API settled

- **Settled by the maintainer**, in five series of questions, then by reading the text ([ADR 74](adr/0074-the-api-of-marks-page-geometry-and-imposition-of-m09.md)):
  the milestone file predated the services, the builders and the value objects. Its design, its slices and its tool section are
  brought in line, and M10, M15 and M18 name what now exists.
- **What changed most**: no batch service, since a set is a loop and a range's `Next`; no `{date}`, `{firm}` nor `{bates}` field, a date
  formatted here following the machine's culture data; one method per kind of mark, so that an exhibit stamp without a piece does not
  compile; two marks of one identifier on a page refused before a save, where one would have replaced the other in silence.
- **The key of our marks stays the library's**, `ADCP`. No library looked at lets its caller choose it: iText, Foxit, PDFlib, PDF-XChange,
  Datalogics, callas and qpdf registered a prefix, PDFBox, Aspose, Syncfusion, Apryse and QuestPDF did not. [#54] waits for the first stable
  release. Acrobat's own key, without which its menus are not expected to remove our marks, is [#1311], under M19.
- **Two slices added, to start in parallel**: imposition no longer waits on the wrapper, and the values come apart from the exhibit stamps.

## 2026-12-29 — M08 closed: what its review and the remote corpus found

- **The first run of the remote corpus that held M08's tests failed on 11 cases** ([#1294], [#1295]). Most were what the files do, now held by
  the tests with its reason. Two were ours: a resource dictionary the page tree also lists as a page lost its fonts in `adpdf fonts` and in the font
  rules, and a font not embedded whose CIDFont is lost was said to be `CID Type 0`. The review of the fix found two defects older than it:
  resources nested some thousands deep ended the process, and 498 KB whose pages each led to one dictionary took 12 s and 1 GB.
- **The eight issues of the review**, by two parallel sessions and this one, in one group ([#1309], ADR 71): an accent with a width goes over
  its letter ([#1296]); a generated document writes its XMP ([#1297]); a font the length guard cuts leaves its place to another ([#1298]) and is
  not called damaged ([#1299]); a restricted font embedded is said in the document's report ([#1300]); what a font lacks is named, and
  nothing else ([#1301]); a font file cut in place fails the document ([#1302]); two-byte codes are written as literal strings ([#1303]).
- **Decided by the maintainer**: `IPdfDocumentWriter` is an `IDisposable`, whose `Dispose` writes nothing and does not finish the document; the names
  and the codes the slices added; a standard font falls back on a registered one. ADR 72 is amended.
- **An exception kept, for the scripts of India and its neighbors**: some vowels Unicode holds for nonspacing are drawn after the letter by the
  fonts, and would hide it if put over it. They keep their place and width.
- **A mutant called equivalent was not** ([#1295]): the second agent that checks them built the file that tells it apart. A test holds it now.
- **`Remote corpus` runs on three machines** ([#1064]): run 279 was cut at the job's 80 minutes on a slow one, two minutes before its end and without
  a failing test. In three parts, run 280 took 44 minutes. The bounds, the maintainer's, stay.
- **`help wanted` moved out of M08**: [#66], [#70] and [#88] to M09, [#69] and [#81] to M11, [#63] and [#89] to M15, [#65] to M21, [#72] to M22.
- **Left under M23**: [#1304], objects past the cache read again for each entry that names them; [#1306], a font cut in part whose blank letters no
  report names.

## 2026-12-29 — The review of M08

- **29 findings kept of 30** ([#1252], `docs/reviews/M08.md`), from a session that worked on none of the milestone: no blocker, one major. A
  first pass by six readings, blind; a second with the journal, the issues and the pull requests; then four refuters, who narrowed 14 and
  refuted one, already filed as [#1293].
- **Eight filed under M08**, which waits on them: accents some fonts draw beside their letter ([#1296], the major), no XMP in a generated
  document ([#1297]), a font the length guard cuts that is still chosen ([#1298]) or called damaged ([#1299]), the license option the
  document's report does not say ([#1300]), characters reported missing that the font has ([#1301]), a font file cut before `Finish`
  ([#1302]), hexadecimal text ([#1303]).
- **Decided by the maintainer**: the triage as proposed; the accents put over their letter under M08, and not only documented; the XMP of
  ADR 40 written under M08, and not left to M12.
- **21 fixed in the review**, none a caller can observe: texts that promised more than is done, on when a page leaves, on the memory a page
  costs, on the order of the last fallback, on inline images and on the odds of a wrong repair; ADR 72 given the names settled since;
  `PdfPage.AppendContent` handed to M09; a content reader that made its report again for each operand dropped.
- **Tests**: a web font with transformed metrics and STIX join the mutation campaign, which decoded no such metrics before; the property of
  the fallback says what a missing character is.
- **Not run by the review**: the remote corpus, the referees in containers, the benchmarks. The closing needs a green `Remote corpus`.

## 2026-12-29 — M08: text drawn with the fonts registered, and its budgets

- **Drawing** ([#1247], which closes with it): `PdfGenerator` takes a registry, and `DrawText` a style that names families. Each character
  seen as one is drawn with the face the registry chooses, embedded with the glyphs shown. A bold or an oblique no face has is imitated.
  Three codes say what was done: `text.fallback-used`, `text.style-synthesized`, `text.shaping-required`.
- **A standard font falls back too.** `Ж` in Helvetica was a box; it is drawn with a registered font, or with the core's Liberation Sans,
  which the document then embeds. The review found that the milestone asked for it and that the first version did not do it.
- **A letter no font has whole** ([#1277]) is drawn with its accents apart, each put over the middle of its letter where the font leaves it
  beside. Poppler sees a space after an accent so moved: [#1285], under M12, whose shaping places such accents.
- **Lines break at spaces alone**, so a block of Chinese or Japanese breaks wherever its width ends; line breaking is M12's.
- **Budgets** ([#1251]): the heap a document holds at 10, 100 and 1,000 pages, with a standard font and with one embedded, in the timing
  job. An independent test reads the codes the pages draw and the glyphs of each font embedded: those drawn, their parts and `.notdef`,
  no other but the blank ones of [#1267], and each font passes the OpenType sanitizer.
- **A ligature of Arabic comes out with its letters turned round** ([#1288], under M12) in poppler, MuPDF, PDFium and PDF.js, from
  LibreOffice's file as from ours: the text is written in the order it is read, as ISO 32000 asks. An `/ActualText` on it repairs
  PDFium and breaks PDF.js; the order seen is right in the four, and is to be tried in Acrobat first.
- **The same text by three producers** ([#1289]): Chromium, LibreOffice and WeasyPrint, with the test fonts, and what is extracted from
  each is held to the lines ours is. Of a font with CFF outlines, Chromium makes a Type 3, LibreOffice a Type 1; WeasyPrint alone keeps
  them. Chromium's showed that `adpdf fonts` gave such a Type 3 font no name, though its descriptor has one ([#1292]).
- **Filed**: [#1284], [#1286] and [#1293], under M23.

## 2026-12-28 — M08: fonts embedded, and runs of glyphs drawn

- **Embedding** ([#1246]): `DrawGlyphs` draws a run a shaper made, with its face embedded as a `Type0` font. What the rounding of the
  declared widths leaves is carried from a glyph to the next, so that no error adds up. A cluster several glyphs draw says its text, and a
  code maps to one text, so ligatures, marks and glyphs out of order extract as the text given. A stamp drawn with a registry given no
  font embeds the core's own face, and passes veraPDF's font clauses of PDF/A-1b, PDF/A-2u and PDF/UA-1.
- **One font for each face, never two**, where the milestone file started a second subset once the numbers ran out: a hand-made font
  made it embed a whole program for each glyph drawn. Past the numbers, the page says the text.
- **The smallest subsets** ([#1267]) are filled up with blank glyphs to ten: FreeType bounds the loops of a font's instructions by its
  number of glyphs, and refused every glyph of a subset of two.
- **The documents under way share one opened file for each face**, closed with the last that finishes or fails. A document given up holds
  that one until it is collected, since a caller has nothing to dispose of: a question for the maintainer.

## 2026-12-28 — M08: the Liberation fonts

- **`AdCodicem.Pdf.Fonts`** ([#1249], which closes [#34]): the twelve Liberation fonts, 1.97 MB, registered by `AddLiberationFonts`. The
  core carries Liberation Sans Regular alone, 169 KB, which a registry given no font holds, so that it no longer throws. ADR 73 records
  which fonts, where, and in what form: the release's own files compressed with Brotli, each held to the release's SHA-256.
- **Decided on the way**: the fonts that stand for Arial, Times New Roman, Courier New and the generic families are a table of the
  registry, not options `AddLiberationFonts` sets, so that a font the application registers under the name wins whatever the order.
- **The milestone file was wrong** on the widths: Adobe's own Helvetica and Times differ from the set in five characters, `¯`, `±`, `µ`,
  `·` and `÷`. Against Arial, Times New Roman and Courier New, as Word, Distiller and PDFMaker wrote them, no glyph moves.

## 2026-12-28 — M08: the font registry

- **`PdfFontRegistry`** ([#1247], but for its drawing, which waits for the embedding): the fonts an application adds, the face that draws
  each part of a text, and how wide a text is. A bold face that states a regular weight ([#1254]) and the codes of one byte of a font of
  symbols ([#1255]) are paid with it. `AddForm` refuses an `async` lambda as it compiles.
- **Decided on the way**: what no script has to itself stays with the last letter's face; a font of symbols draws ordinary characters only
  where the style names it; what the faces of a collection cost to read is held to `MaxFontLength`, without a new limit; Unicode's
  composition is our own table, since the runtime's does nothing without globalization data.
- **The review's blocker**: a small collection whose faces share costly tables took some twenty seconds, then twelve once each face was
  bounded alone; a face is charged for what reading it does, and it takes a tenth of a second.
- **Filed**: [#1277], under M08, a letter with its accent in a font that has the two apart; [#1278] and [#1279], under M23.

## 2026-12-28 — The dependency updates that waited

- **One pull request, a commit each**, for the updates Renovate and Dependabot had proposed: semantic-release 26 and its plugins, the
  site, two actions, commitlint, the .NET packages, `AdCodicem.ValueObjects` 1.0.0 and the veraPDF image. Two could not pass alone,
  each needing the other.
- **What the updates would have broken unseen.** The new preset of the release notes ignores `hidden` and would have listed every `ci`
  and `chore` commit: `.releaserc.json` says `"effect": "hidden"` now. The scenarios of the release scripts caught it. Over the
  history, the old and new tools give the same versions and list the same commits.
- **Renovate never read `tests/`**, which the preset it extends ignores, so the rules written for the referees there never applied, and
  the veraPDF image moved in two of its three places. `renovate.json` says what is ignored now, and `RenovateTests` holds it.
- **Left**: advisories in what npm bundles, in what Docusaurus depends on, and in Pillow, which have no version we can take. None is in
  a published package.

## 2026-12-28 — M08: documents generated with the standard 14 fonts, subsets, and `adpdf fonts`

- **Generation** ([#1243]): a page is written as the next is added. What a text leaves over is a view of the text given, not a
  string: copied for each page, a long text cost the square of its length. What a letter and its accent make is a table, not
  `String.Normalize`, whose answer depends on the host's globalization data, so that the same text gives the same bytes anywhere.
- **Text in what several pages repeat, and the document's language** ([#1272]), the maintainer's choices: `AddForm` takes a box and a
  lambda, given the `IPdfCanvas` a page is as well. A text always carries the language its style gives, even the document's, since
  its page may be merged into a document of another. The maintainer confirmed the interface's name, and that an `async` lambda is
  refused when it is compiled.
- **Subsets** ([#1244], [#1245]), which nothing uses yet: a glyph has a number for each text it stands for, so that a code maps back to
  one text. The tag comes from the program written, where the milestone file took it from the face's name and its glyphs, which would
  give one tag to two programs that number them otherwise. fontTools and FreeType draw each glyph as the source's, and the OpenType
  Sanitizer accepts them, on the test fonts and on the corpus's embedded programs, one listed exception apart.
- **`adpdf fonts`** ([#1250]): `pdffonts`' columns, and what our parser makes of each program. Its walk stays internal until M15's
  inventory needs it. Six documents of the corpus differ from `pdffonts`, each listed with its reason.
- **Hand-made fonts took the most work**: the reviews of the subsets and of `adpdf fonts` found, round after round, small CFF fonts
  that held the reader for minutes. What the programs of a document cost to read counts against `MaxContentCheckLength` now; the worst
  file known takes some thirty seconds, as documented.
- **Filed**: [#1267], under M08 and paid with the embedding, FreeType does not hint a subset of one or two glyphs as it does its
  source; [#1269], under M23, a glyph a hand-made font loses without a report.

## 2026-12-28 — M08: web fonts, and a memory test that depended on its neighbors

- **WOFF 1.0 and WOFF 2.0** ([#1248]) are decoded whole in memory, under `MaxFontLength`, then read as any font; one that is longer, or
  decodes to more, is refused, since it gives nothing until it is decoded whole. The lengths the format calls `totalSfntSize` and
  `origLength` are hints and are not read, where the milestone file checked them. What comes out is what fontTools and Google's
  `woff2` give, a collection's `checksumAdjustment` apart, left at 0.
- **Filed**: [#1266], under M23, no test holds what is rented past a gigabyte, which takes a font of that size.
- **`main` failed once** on the search for a line ending ([#810]), 85 KB allocated for a budget of 64. The search rents its arrays, and the
  tests beside it had taken all those of 64 KB the shared pool had, so it was given a new one. The budget has room for the
  arrays of 32 and 64 KB now, and still refuses a hundred bytes an edit, which a change made on purpose confirmed.

## 2026-12-28 — M08's first slices: font programs, content streams, and the resumable inflater

- **Font programs** ([#1240], [#1241]): one internal parser for TrueType, OpenType, collections and the bare CFF a PDF embeds. Its
  advances, character maps and boxes are FreeType's and fontTools', on the test fonts and on the corpus's embedded programs.
  Where a font's preferred character map is cut short, the one that maps the most characters is taken: over 1,178 real faces,
  whole and cut, none loses a character. Filed under M08 for the registry: [#1254], bold faces that state a regular weight, and
  [#1255], a symbol font that finds none of the ordinary characters it draws.
- **Content streams** ([#1242]): what is out of place is refused where it is written, and nothing of it is written. A matrix's scaling
  elements keep ten decimals, where every other number has four: 72/2540 at four misplaces the far corner of an A4 page by a
  point. The reader agrees with pikepdf's on every page of the corpus but 11, each listed with its reason. Filed under M23:
  [#1256], [#1257].
- **The inflater** ([#810]) decodes an edit only until it falls back in step with the data as it is, so that the search is linear: the
  damaged Word document's object 3, left damaged in 4.4 ms, is repaired in 0.76. What it finds is decoded again by the
  framework's before it is kept. Hand-made zeros after stored line feeds go from 0.44 to 1.1 s; [#1259], under M23, has the rest.
- **A trap of the compiler** ([#1262]): under runtime async, SDK 11.0.101 accepts a span kept across an `await`, which then reads wrong
  data. The issue said that `src/` had no async method; it has, and a build without the feature named one such place, in the
  incremental update. What it writes is held in memory and never suspends, so no file is known to be wrong. CI builds the
  solution once without runtime async, where the compiler refuses it. 11.0.101 is the latest release; daily builds of 11.0.200
  and 12.0 refuse the span, that of 11.0.103 does not: [#1265], under M23, moves to that band once it is out.
- **macOS** was not checked by the first merge of the day: GitHub gave that leg no machine in three attempts.

## 2026-12-28 — M08 opened: its public API, ADR 72

- **The milestone file predated ADR 64, 65, 69 and 70**, as M07's had predated ADR 63 and 64: its static `PdfDocumentBuilder`, its
  registry with no interface and its strings for font families are put in the shape those records ask for, and the later milestones'
  files follow the new names.
- **The maintainer chose**: pages added in sequence, each finishing the one before; `Writer` for what writes forward, `Builder`
  staying for options; a font registry that is a service of its own; a value object for each of a font's family, weight and width, the
  14 standard fonts and scripts; the reader of content streams internal; `Helvetica` and its like giving an embedded face; a
  missing character drawn by default and refused on request; `adpdf fonts` with `pdffonts`' columns and our parser's verdict.
- **The Liberation set is no longer WOFF2**: measured, the twelve faces take 1.66 MB as WOFF2 and 1.95 MB as Brotli over the
  release's files. The OFL counts a change of format as a modification, which the reserved name forbids, and its FAQ's exception for
  WOFF asks for unchanged data, where WOFF2 encodes the outlines again. The larger one raises no question.
- **What the measurement also found**: the set has no ballot box (U+2610, U+2611), which M12 and M17 will need from elsewhere, and
  its Mono faces no U+202F. Its five widths that are not Helvetica's are Arial's.
- **Two slices more than the file had**: `adpdf fonts` needs only the parser, so it leaves the slice of the budgets and the site.

## 2026-12-25 — The elements a merge adds are in PDF 2.0's namespace, as PDF/UA-2 asks ([#1227])

- **The issue's diagnosis was wrong, its measurement right**: the merge writes one `Document` element under the root, as asked.
  What veraPDF refuses (8.2.5.2-2) is its namespace: it named none, which puts it in PDF 1.7's.
- **The claim is made true rather than taken out**: written in PDF 2.0, the `Document` and `Part` elements a merge or an
  insertion adds name PDF 2.0's standard structure namespace, one object for each merge or insertion. veraPDF passes both
  policies, merged and inserted. A document in PDF 1.7 is written as before.
- **A claim removed for one part names it** (`PdfOperationEntry.Part`): the one whose title, or whose link made internal, the entry's
  message tells of; none where the caller's outline, opening or a folder's bookmark does.
- **Left under M23**, both there before and found by the review: pages inserted inside a section ([#1236]), and a document given
  as several parts whose links lose their structure destination ([#1237]), keep a claim that veraPDF refuses.
- **The integration step's limit goes from 15 to 20 minutes**: a shard takes about 12 since M07, and a runner a third slower on every
  tool reached the limit with thirty files left.
- **The Homebrew tap stayed a preview behind for three days**: GitHub gave its macOS test no machine on the 23rd, 24th and 25th.
  Its workflow now runs every six hours rather than daily (the maintainer's choice, over a retry workflow as here and over
  publishing without macOS); a run asked again the same evening published `0.2.0-preview.1172`.

## 2026-12-24 — M07 closed: what its review found, paid as one group

- **Twelve issues, one pull request, a commit each** (ADR 71): the eight the review filed ([#1209] to [#1216]) and the three
  found while paying them ([#1223], [#1225], [#1226]), and one the group's own checks found ([#1232]). Four parallel sessions
  wrote the first eleven; each commit had its own review rounds and mutations, and the group one more review for what the
  commits do to each other.
- **The maintainer** named the two public additions: `PdfReaderLimits.MaxResourceSearchMemory` (128 MiB, one total for the
  search of unused resources, `limit.resource-search`, [#1213]), and one code, `assembly.page-repeated`, for a split and an
  unpacking alike ([#1214]).
- **A signed part's original follows the rule of any attached file** ([#1209]): the claim goes under PDF/A-1, -2 and -4. Keeping it
  where the part itself claims PDF/A was tried and refused: a byte after the original's `%%EOF`, which the copy of its pages
  mends, makes veraPDF refuse the volume.
- **The fix an issue proposes is a hypothesis** ([#1210]): reading the stream found again still reported members as empty in 282
  to 320 of 846 damaged variants. The index is settled before the members are listed: 0.
- **The closing run of the mutation campaign paid for itself** ([#1232]): the target of page content, merged the same day, failed
  on its first run at 20,000 iterations, where the suite's share had passed. A split judged pages blank, and a merge listed them,
  before a damaged index was rebuilt; both settle it first now, as [#1210]'s unpacking does. The review of that fix found it lost the pages
  inserted into such a file, and that an edit of the attachments lost files or crashed there, on `main` too: a cache that is read
  again calls for every edit to settle first.
- **A title repeated multiplies** ([#1214]): a bookmark's title of 1 MB given to each part a repeated page starts cost 15 GB over
  2,000 parts; such a part takes 200 characters of it.
- **The closing run on the branch, before the pull request**, as M06's was: the merge by rebase keeps the tree, so one CI is enough.
- **Left under M23**: [#1224], [#1227] to [#1231], [#1233].

## 2026-12-24 — M07's adversarial review ([#1123], `docs/reviews/M07.md`)

- **30 candidates, 29 kept**: five blind agents and four refuters. 15 fixed with the review, 8 filed under M07 ([#1209] to
  [#1216]), 5 under M23 ([#1217] to [#1221]), one recorded on [#1044]. M07 waits on its eight.
- **The two that matter most**: a volume that attaches signed originals keeps a PDF/A-1 claim ([#1209]), and one damaged
  member can end a whole unpacking on an exception ([#1210]).
- **The maintainer** moved two findings from M23 to M07 (a page listed twice, [#1214]; an EXIF orientation written as a LONG,
  [#1215]), and kept a volume's title its first member's: the guide on portfolios now says so.
- **Tests that covered less than their row**: a remote split by bookmark, the memory of an unpacking, determinism by every
  strategy of the rows, and 14 fax streams, seven of them masks that `pdfimages` lists under the image they mask.
- **Docker runs in a cloud session** once `dockerd` is started by hand, but a container has no network: the referee's
  `apk add` fails and its tests skip. An image tagged `alpine:3.21` with the tools installed through the session's proxy
  ran them; nothing of that is committed.
- **A refuter fetched two remote documents** with `curl`, one from a repository outside the session's scope: a brief to an
  agent must say that the remote corpus is out of bounds.

## 2026-12-24 — M07's last wave, the second group

- **Insertions prune** ([#1130]): some of another document's pages bring only the resources they use, by default, as an extraction
  and an assembly do; `KeepUnusedResources()` brings them all.
- **A page the file cuts** ([#1193]) is no separator: the parser marks a dictionary or an array cut before its end. A save does
  not keep the mark.
- **What `-o` names** ([#1189], [#1196]): a file that exists is replaced only with `--overwrite`, and a pipe, a device or a
  descriptor is written into. `Save(path)` refuses the last three, which it replaced. On Linux a descriptor .NET opened for
  itself is told from one the shell gave: `-o /dev/fd/5` without its redirection wrote into the runtime's own files.
- **The tool's last options** ([#1122]): splits by size and at blank pages, `--links`, `--keep-unused-resources`; its guide is a
  page for each task.
- **Bare nulls** ([#1140]): the library's own calls pass none but two, kept on purpose. An optional parameter is not always the
  answer: where forgetting it would compile and lose data, the copier has two constructors, or a method with its own name.
- **Every options type has its builder** ([#1126]), held by a test that finds the types itself.
- **The batch check** refused any branch based on a group, for the number a commit's subject carries: it accepts it now.
- **The remote documents** failed two of M07's tests on the night of the first group: one opened an encrypted document, the
  other expected an outline to go into a document with no catalog, which the tool refuses. The tests were wrong, not the code.
- **A memory test failed on `main`** alone, at 36 MB for a bound of 33 and 26 as a rule: .NET's shared pool had let go of a
  large buffer, left by another test, between the baseline and the peak of the smaller of its two measures. Reproduced with
  a buffer left on purpose; the measure is taken again when what was alive before it went away, and the bound stays.
- **Filed**: [#1202] under M23, no test holding the refusal of a block device; [#1207] under M23, the other memory tests, which
  can pass for the same reason; [#1208] under M23, the repair `adpdf` advises for a document with no catalog, which fails too.

## 2026-12-24 — M07's second wave, landed as one group (ADR 71)

- **Asked by the maintainer**: the pull requests that were ready went into one, tested by one run of CI and merged by rebase, a
  commit each. ADR 71 makes it a way to merge from now on. The settings that allow it are the maintainer's to change: this
  session may not write them.
- **Commit messages**: checked by the hook of web sessions ([#1195]), then by the required `pre-commit` check over each commit.
- **Splits by file size** ([#1178]) **and at separator pages** ([#1200]), which end [#1114]. A part is measured by writing it, so
  no part is longer than asked. On the USGS volume of 1902 (146.7 MB, heaviest page 2.2 MB) a split holds 0.5 to 0.9 MB. In
  doubt, a page is no separator: an annotation without an appearance keeps it, which corrects M07.md.
- **Links between pieces** ([#1116], in [#1199]): a link to a part's file leads into the volume, by default. LibreOffice's
  `page3D2`, a destination no document defines, is read as page 2, and reported.
- **Pruning** ([#1111], in [#1192]): pages copied leave behind the resources their content does not use, by default. Ten review
  passes, the last two by the maintainer's decision; every blocker needed a hand-made file. What is left is [#1198].
- **Signature values** ([#925] and [#1014], in [#1188]): a copy leaves out those of fields the form does not reach.
- **The tool**: `images`, `collate` and `outline` ([#1187]), `split` and `unpack` ([#1197]).
- **Tests**: two ratios measured the reader's cache of 8,192 objects rather than the defense they name ([#1134], in [#1194]).
- **Settled by the maintainer**: the names in ADR 69, ADR 70 and `M07.md`; `Parse` alone on `PdfOpenParameters`; `-o` writes into
  a pipe or a device, and refuses a file that exists unless `--overwrite` is given ([#1189], [#1196]), in every verb.
- **Filed**: [#1193] under M07; [#1177], [#1179], [#1180], [#1185], [#1186] and [#1198] under M23.

## 2026-12-24 — M07's first wave: selection, splits, images, outlines, portfolios

Twenty-one pull requests of parallel sessions. Each has its own journal in its body, with its review rounds, its mutants and
its reasons.

- **Page selection and collation** ([#1110], in [#1137] and [#1165]). The writer now tells a page's rank among the parts'
  pages from its place in the volume.
- **Outlines and their JSON** ([#1115], in [#1145] and [#1154]; [#1001] paid, and [#1150] in [#1168]). Every item is weighed when it is
  read, whatever it turns out to be: weighing only what was kept left a way around the guard in four review rounds.
- **Images to pages** ([#1118] in [#1136], [#1120] in [#1155], [#1119] in [#1162] and [#1174]). An image is a small virtual
  PDF whose data is a window on its file. A file that changes between the analysis and the write is refused.
- **Splits** ([#1112] in [#1173], [#1113] in [#1175], [#1151] and [#1161] in [#1183]). One guard counts what all the parts
  read of the catalog. One index then serves them all: a form of a thousand pages of twenty fields, split page by page, goes
  from 111 s to 3.9 s.
- **Portfolios** ([#1121], in [#1166]). `SignedMembers` decides in place of the assembly's two policies.
- **The corpus beyond PDF** ([#1117], in [#1129] and [#1143]): image files, pieces that link to one another, a portfolio and
  a scan batch.
- **Options and invalid states**: builders for the options that existed ([#1141]), `PdfPageLabelPlan` a closed record
  ([#1139], in [#1147]), and the internal code's bare nulls brought down to 23 ([#1170], [#1181]).
- **Debts of earlier milestones**: [#39] with the PNG files; [#1056], [#1058] and [#1059] in [#1135]; [#1005] and [#1020] in
  [#1148], with [#1125] found on the way.
- **What the reviews kept finding**: hand-made files under 2 MB whose shared objects made output, memory or time grow without
  measure. The pull requests give each case, its bound and its test.
- **Settled by the maintainer on the way**: the guard on splits rather than a wait for the index; signed members attached or
  refused; a portfolio's cover kept where no member gives a page; the bounds of an imported outline.
- **Left under M23**: what one shared `/Annots` ([#1171]) or an attachment behind two Flate filters ([#1176]) still costs, and
  what each part goes over of a form's fields ([#1182]).

## 2026-12-23 — An invalid state is not written (ADR 70, [#1139], [#1140])

- **Asked by the maintainer**: no bare null in a parameter unless it is optional, and an evaluation of C# 15's unions over the
  solution. The two meet: a kind beside nullable properties is where most of the public nulls came from.
- **Evaluated with the pinned SDK**: a union takes an interface as a case, but its default holds null and passes a switch without
  a warning; a closed record has no such hole. Hence a union for cases without a common parent, a closed record for ours.
- **Twelve types take one form or the other during M07**, all but two before they reach `main`; `PdfPageLabelPlan` is [#1139].
- **ADR 69 amended**: a verb goes back to a default, where null did. The names are the maintainer's.
- **Left**: about 230 lines of internal code that pass a null, once the open pull requests have merged ([#1140]).

## 2026-12-23 — Every options type has a fluent builder (ADR 69, [#1126])

- **Asked by the maintainer** once M07 was open: options are built with fluent builders, those that exist included. ADR 69
  records the form and the names, settled through questions: a builder per type over the immutable records, which stay; a
  lambda wherever options are taken; dependency injection configured through the builder, in place of a function from options
  to options; three descriptive values included.
- **Against the recommendation**: chosen verbs rather than `With` and the property's name, so the builders are written by hand
  and each new option's name is the maintainer's to settle; verbs of action for the save, the validator and the repair.
- Paid under M07 by a session of its own; the options M07's slices add get their builders with them.

## 2026-12-23 — M07 opened, its public API settled (ADR 68)

- Its thirteen slices are issues [#1110] to [#1122], its adversarial review [#1123], blocked by every slice and by the nine
  debts filed under the milestone.
- **The maintainer's decisions**, through questions, recorded in ADR 68: one `PdfPageSelection` in place of the list of
  ranges, written as text or as a C# collection expression with C#'s own indexes and ranges; collation an option of the
  assembly; a split a plan, then a write; an image a part of an assembly; an outline an immutable value; links between the
  pieces of a volume made internal by default; an image's page at true size up to A4; a portfolio read by the document and
  unpacked by a service; `adpdf split --by`. Each is the recommended option, the selection with the collection expression
  the maintainer asked for.
- **How it runs**: the slices in parallel sessions, one branch each; this session merges their pull requests once CI is
  green and the review loop of ADR 54 has stopped, and starts the final review in a session of its own, whose triage the
  maintainer sees first.
- `docs/milestones/M07.md` follows ADR 63, ADR 64 and ADR 68: the static and mutable facades it drew are gone.

## 2026-12-22 — The first container image, and a preview tag pushed by hand ([#1107], [#1108])

- **Shipped**: `0.2.0-preview.1172`, dispatched by the maintainer's decision so as to push the first image. It took
  five attempts:
  - two attempts where `osx-arm64` got no runner;
  - a third, asked by hand because #1103 had stopped `native-retry.yml`;
  - a fourth, because nuget.org served three of its packages only after the publish job's thirty minutes;
  - a fifth for the prerelease.
- **The image's package came out public.** GHCR links it to the repository through its source label, and it takes the
  repository's visibility, which the maintainer did not touch. The step *Also configured by hand, once* that
  `releasing.md` held is gone, and so is what `status.md`, `GOVERNANCE.md` and #1089 said about it.
- **Found**: the prerelease job could not tag `ca44ee59`, answering `Resource not accessible by integration`. `main`'s
  workflows had changed since, through #1104 and #1106 merged during the run, and the workflow's token cannot hold the
  `workflows` permission. The maintainer let this session push the tag from their clone, and the job, re-run, published
  the prerelease with its eleven files. A repair, which tags an older commit, meets it too.
- **Decided** (the maintainer, 2026-12-22): the hand repair stays the answer, and [#1107] closes as an accepted risk.
  The guide gives the repair, and the workflow is unchanged. Two cases meet it, both rare: a re-run of the job after a
  workflow change on `main`, and a repair whose base predates one. Rejected:
  - a fallback through the releases API, which might meet the same check;
  - a GitHub App that holds `workflows`, which would put a long-lived key, able to write workflows, within reach of
    every preview run. The release App holds no `workflows`, and it bypasses `main`'s ruleset, so it is not widened.

## 2026-12-22 — The site waits for the publish it labels ([#1105], [#1106])

- **Found** by #1104's review, on the same preview run: its first attempt deployed the site labeled
  `0.2.0-preview.1172` while nuget.org's latest was `0.2.0-preview.1164`. The `osx-arm64` leg went without a runner,
  which skipped `collect`, `linux`, `notes` and `publish`. But `docs` refused only a failed or cancelled need, and
  the `native` call's result with an abandoned leg is neither.
- **Fixed**: when the plan's mode publishes, `docs` requires the publish job to have succeeded. The same clause
  replaces the push condition, since the publish job never runs on a push.
- `docs.yml` writes the artifact's name once, in a job variable, as #1104's review suggested.

## 2026-12-22 — A re-run that rebuilds the site deploys it ([#1103], [#1104])

- **Found** on the preview the maintainer had dispatched to push the first container image. Its `osx-arm64` leg went
  without a runner, and `native-retry.yml` asked for attempt 2. `docs` re-ran with `native`, which it needs, and
  `deploy-pages` refused: two artifacts in the run were named `github-pages`, since every attempt's artifacts stay with
  the run. The retry workflow read that failure as a job other than macOS failing, and asked for no third attempt.
  The macOS leg had again gone without a runner.
- **Fixed**: `docs.yml` names the artifact `github-pages-<run_attempt>` and passes the name to the deployment as the
  build job's output. A re-run of the deployment alone thus reads the name of the attempt that last built.
- Nothing else in the run depended on the deployment, so the image push waited only on the macOS leg. The third
  attempt, the one the retry workflow would have asked for, was asked by hand.

## 2026-12-22 — Native AOT's main thread on musl, reported upstream ([#1083], [#1102])

- **Decided** (the maintainer, 2026-12-22): the draft [#1083] held is filed. A cloud session could not do it, since
  the Claude GitHub App is not on dotnet/runtime and the maintainer's computer offered it no folder; the maintainer
  filed it with `gh issue create`, as
  [dotnet/runtime#139732](https://github.com/dotnet/runtime/issues/139732).
- `limit.nesting-depth`'s remarks link it where they say why the main thread of a Native AOT application for
  `linux-musl` meets the stack's case. The remedy they give, a thread started with an explicit stack size, stays.
- What could reopen it: the runtime fixing that thread's bounds, after which the remarks and *Read or refuse a
  document that reaches a limit* drop the `linux-musl` case for the versions that carry the fix.

## 2026-12-22 — native-retry.yml's loop ends as it should, and has its scenarios ([#1098], [#1101])

- **What #1095's third review round left** (ADR 54 forbade fixing it unreviewed after the loop had stopped), and one
  case it misread:
  - a person's re-run right after attempt N+1 ended moved the run to N+2, which the wait for N+1 never matched: the
    job polled thirty minutes and ended red. A wait now ends on a run past the attempt it waits for, and the job
    leaves the run to whoever re-ran it, green;
  - a reply lost after GitHub took the re-run made its retries refused, and the job red. A refusal is now checked
    against the run: if the next attempt exists, the re-run went through;
  - a failed listing of the macOS leg did not stop the job, as the issue said: `read` took an empty line, and the
    job ended green saying the leg "got a runner and ended". The listing read is now the one that said the leg ended;
  - after the third attempt's leg went without a runner, the job waited for that attempt to end, then decided what
    it already knew. It now ends there.
- **The loop's scenarios.** `native-scenarios.sh` reads the step from the workflow, as it reads `DECIDE`, and runs
  it against a fake `gh` that plays a run's attempts on a fake clock, `sleep` moving the clock: 14 scenarios, seven of
  which fail on the workflow before this change. The fake applies the step's own `--jq` filters, writes an error's
  body to its standard output as gh does, and ends an attempt between two of the step's polls.
- **Review round 1**: no blocker, no major. Its minor was older than the issue: gh writes an error's body to its
  standard output, so a try that failed before one that succeeded left `{"message":…}` in front of the value read,
  and the job could take attempt 2 for a person's re-run and stop retrying. `call` now prints only a try that
  succeeded; a scenario fails one reading of the run once.
- **Not done.** A person cancelling the queued macOS leg still looks like GitHub abandoning it (ADR 67).

## 2026-12-22 — adpdf comes as a container image ([#1089], [#1100])

- **Decided** (the maintainer, 2026-12-22): `latest` moves only on a stable release; a preview's image carries its
  version's tag alone.
- **The image.** `ghcr.io/adcodicem/adpdf:<version>`, `linux/amd64`: the linux-musl-x64 executable and the four
  notices, byte for byte, on Alpine 3.24 pinned by digest, the release the executable is linked on, with `libssl3` and
  `apk upgrade` from Alpine's mirrors; entry point `/usr/bin/adpdf`, user 10001, working directory `/work`, OCI labels
  naming the repository, version, commit and commit time. The executable links only musl: run with Alpine 3.24's
  loader and `libssl.so.3` here, it prints its version, repairs and validates, and the repair fails without libssl.
- **The check, before any push.** The archive is loaded and run without network: its configuration, the executable
  the release's, the notices, `--version`, a rebuild repair in a mounted directory as the runner's user, its result
  validated as the image's user. Then Grype, pinned by digest, reads the archive for a high or a critical
  vulnerability with a fix the image lacks: it fails the image job, and warns in `ci.yml`.
- **Where it runs.** `ci.yml`'s `packages` job, on every pull request that runs the native legs; in `preview.yml` and
  `release.yml`, an `image` job with a read-only token, then an `image-push` job, the one job of each workflow with
  `packages: write`, after nuget.org has the version. It checks the archive against the digest the image job wrote,
  copies it with skopeo, and attests the digest in the registry (`actions/attest`, `push-to-registry`). Nothing waits
  on the image: a vulnerability holds back the image, not the preview or the release.
- **Tags.** `latest` and `<major>.<minor>` move only when no higher stable version is in the registry, so re-running an
  older release moves neither back; checked here with a fake skopeo over six tag sets.
- **Review round 1**: one major. Grype also matches Alpine's packages against NVD, where a high finding can wait weeks
  for a fix that may never come, and would have held `gate`: the scan now counts only what has a fix, and warns on a
  pull request. The push no longer pushes a version the registry has. CI's first build found the notices' directory
  0644, made by `COPY --chmod`, which the image's user could not enter; it is made in the `RUN` step. Round 2: no
  blocker, no major; a scan that cannot read the image fails in either mode, and the push takes only a "not found"
  for an absent version.
- **Checked here.** shellcheck, actionlint, zizmor, the documentation site. Docker has no daemon here: the build, the
  run and the scan are CI's.
- **Left.** The maintainer makes the package public after its first push. [#1089] then waits on winget alone.

## 2026-12-22 — adpdf comes as a .deb and an .rpm ([#1089], [#1099])

- **Decided** (the maintainer, 2026-12-22): the packages name `AdCodicem <15627943+AdCodicem@users.noreply.github.com>`
  as their maintainer, an address that receives nothing, rather than the one `CODE_OF_CONDUCT.md` gives; the
  container image, which comes next, moves `latest` only on a stable release.
- **The packages.** nFPM builds them from the linux-x64 executable and the four notices, byte for byte:
  `/usr/bin/adpdf` and `/usr/share/doc/adpdf/`, depending on `libc6 (>= 2.28)` and
  `libssl4 | libssl3t64 | libssl3 | libssl1.1`, or on `glibc >= 2.28` and libssl's soname, 4, 3 or 1.1, whatever
  package provides it. The executable links only glibc (2.25 symbols at most) and needs no ICU. X.Y.Z-preview.N becomes
  X.Y.Z~preview.N, which sorts before X.Y.Z. Two builds are the same bytes: the packed commit's time as
  `SOURCE_DATE_EPOCH`, and a fixed rpm build host, since nFPM records the machine's name otherwise. nFPM's `type: doc`
  leaves a file out of a `.deb`, so the notices are plain files.
- **The check.** Each package is read for its five files, their modes and owners, and no script or trigger, then
  installed by apt or dnf, which resolves its dependencies, on Debian 12 (libssl3), Debian 13 (libssl3t64), AlmaLinux 8
  (glibc 2.28, OpenSSL 1.1) and Fedora 45; `adpdf --version` must name the version, a rebuild repair loads libssl and
  its result validates, the installed executable is the release's, the notices are where they should be, and removing
  the package removes it. The images are pinned by digest; Renovate refreshes the digests, never a distribution's line.
- **Where it runs.** `ci.yml`'s `packages` job, on every pull request that runs the native legs; in `preview.yml` and
  `release.yml`, a `linux` job with a read-only token, which the push waits for. The publish job (the provenance job in
  a stable release) checks the packages against the digests the `linux` job wrote, attests them with the executables,
  and attaches them. The preview notes and the stable release's body name them when there is a linux-x64 executable.
- **Checked here.** Built with nFPM 2.49.2 (`go install`), the `.deb` installed, run and removed on this container
  through the check's own script, and a wrong version refused; the container runs are CI's, Docker having no daemon
  here.
- **Review round 1**: no blocker, no major. The check now reads modes, owners and rpm file triggers too; the rpm owns
  its notices' directory and asks for libssl's soname; the preview names the packages of its own version only.
- **Left.** [#1089]'s container image, on GHCR.

## 2026-12-22 — adpdf installs with Scoop ([#1089], [#1097])

- **The bucket.** The maintainer created the public repository
  [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket) through the form this session offered, as for the
  tap, and asked for its first commit on `main`, with no pull request.
- **Its design is the tap's, on Windows.** `select-release.sh` follows the same release; the render job checks the
  `win-x64` executable and the four notices with `gh attestation verify`; `render-manifest.sh` writes
  `bucket/adpdf.json`, each URL pinned to its SHA-256, the executable saved as `adpdf.exe` by the URL's `#/` fragment
  and made the command by `bin`. The test job, on `windows-2025`, installs Scoop with its own installer
  (`get.scoop.sh`; Scoop, unpinned, never runs in a step that holds the token), installs the manifest from its file, checks that the executable and
  the notices are there, matches `adpdf --version`, rebuilds `test/blank.pdf` (a 352-byte PDF made for it, which the
  release's Linux executable validated first; `.gitattributes` keeps it binary, so a Windows checkout leaves its
  offsets alone), validates the result, and checks the installed file against the attestation. Only then does the
  publish job commit.
- **Its first run** (dispatched): every step green, the five hashes checked by Scoop, and `0.2.0-preview.1164`
  committed. actionlint and zizmor are clean, the publish job's persisted credentials suppressed where zizmor flags
  them, with the reason.
- **Review round 1**: no blocker, no major. The attestation step built its path with `scoop prefix` under the token;
  it now builds Scoop's path itself (`ea4c33c`), and the bucket and the tap commit from `main` only (`6e794c2`).
- **The documentation.** *Install the tool* gets a Scoop section, and `SECURITY.md`, `GOVERNANCE.md`,
  `ARCHITECTURE.md`, `docs/security-assessment.md` (an entry point; the residual risk now names both channels) and
  `docs/releasing.md` describe the bucket.
- **Left.** [#1089]'s container image and `.deb` and `.rpm` packages; winget ([#1085]) after the first stable release.

## 2026-12-22 — The native legs run when a pull request changes what they read ([#1094], [#1095])

- **What happened.** On 2026-12-21 GitHub abandoned `native / osx-arm64` three times, in [#1092] and in the
  documentation-only [#1093]: "The job was not acquired by Runner of type hosted even after multiple attempts". The
  job had no runner and no step, and `gate`, which required every leg, held both pull requests.
- **Decided** (the maintainer, 2026-12-22, ADR 67). The scope is the native legs alone. A conservative list of paths
  with no effect decides on a pull request. A macOS leg that never got a runner is tolerated on a pull request and
  nothing else is. macOS stays required on `main` and in releases, with automatic retries there. The rejected
  alternatives are in the ADR.
- **Done.** `ci.yml`'s `changes` job runs `native-inputs.sh` over the pull request's paths. Each listed path was
  checked: `README.md` stays an input as every package's readme, `NOTICE`, `assets/` and `tools/` are packed, and
  `tests/corpus/` is read by the comparison. `gate` runs `ci-gate.sh`, which reads the run's jobs (`actions: read`)
  only when the macOS tolerance is the one way left to pass. `native-retry.yml`, on `workflow_run`, re-runs failed
  jobs up to twice, fifteen minutes apart. It has no checkout and only `actions: write`. Its decision is a jq program
  that the scenarios read from the workflow. `native-scenarios.sh` adds 109 scenarios to `release-scripts`.
- **Shown.** [#1096], which changes only `docs/releasing.md`, ran with `native` and `packages` skipped and `gate`
  green. Its base was this branch plus a commit that let `ci.yml` run on a pull request into it. It was closed
  unmerged.
- **Review.** Three rounds (ADR 54). Round 1 found that a `.gitattributes` under a listed path changes what the legs
  check out, and that a re-run asked with the workflow's token may start no `workflow_run`, so the retry now loops in
  one job. Round 2 found that a re-run of `release.yml` waits for its reviewer, so the loop waits for the macOS leg,
  not the attempt. Round 3 found no blocker or major. Its minors, which would change the loop's behavior, are filed as
  [#1098] under M23, with the loop's missing committed test; the loop was checked once with a fake `gh`.
- **Known limit.** The jobs cannot tell GitHub's abandonment from a person cancelling a run while only the macOS leg
  waited. Cancelling `native-retry.yml`'s run during its wait stops the re-run.

## 2026-12-21 — adpdf installs with Homebrew ([#1084], [#1093])

- **The preview.** Once [#1092] merged, the maintainer chose to dispatch `preview.yml` rather than wait for the next
  Monday: `0.2.0-preview.1164` reached nuget.org at 22:19 UTC, and its prerelease, published at 22:45, is the first to
  attach the four executables and their notices.
- **The tap.** Its `update` workflow, dispatched then, checked the `osx-arm64` and `linux-x64` executables and the
  four notices against the preview's attestation, installed the formula on macOS 15 Arm64 and Ubuntu 24.04, ran
  `brew test` and `adpdf --version` on both, found the macOS executable without `com.apple.quarantine` and its ad hoc
  signature valid (`codesign --verify`), and committed `Formula/adpdf.rb`. What [#1084] left to be confirmed on a Mac,
  a formula's download installed without quarantine, holds.
- **`brew audit`'s findings, advice by design.** Five: the formula's header over 118 characters, which the tap's
  renderer now wraps (its commit `0ccfe3f`, effective from the next release), and `url` and `sha256` within
  `on_macos` and `on_linux`. Homebrew's `ComponentsOrder` cop allows those within a block only for a resource: its
  rule serves homebrew/core, which builds from source with one URL. The formula installs a different executable on
  each system, so the finding stays, and the tap's workflow says why.
- **The documentation.** *Install the tool* gets a Homebrew section; `SECURITY.md` (verifying the file installed),
  `GOVERNANCE.md` (the tap's access), `ARCHITECTURE.md` (an actor and an interface), `docs/security-assessment.md` (an
  entry point, and the residual risk that the formula is code Homebrew runs, from a `main` with no ruleset) and
  `docs/releasing.md` (a routine) describe the tap. The tap's test job now verifies the installed file's attestation.
- **Left.** [#1089]'s other channels: the Scoop bucket waits on the maintainer creating its repository; the container
  image and the Linux packages follow; winget ([#1085]) waits on the first stable release. GitHub abandoned this pull
  request's `native / osx-arm64` twice, for want of a macOS Arm64 runner: [#1094] (debt, M23) would skip the native legs
  on a pull request that changes nothing they build.

## 2026-12-21 — The first preview with the executables stopped twice before publishing ([#1084], [#1092])

- **What happened.** The Monday preview ran at 14:59 UTC, almost nine hours late, packed every package and every
  executable, and published nothing: two jobs failed, and the push waits for both.
- **The notes.** Their table of packages refused any ID with a character outside letters, digits and dots, and the
  platform packages [#1075] added, `AdCodicem.Pdf.Tool.linux-musl-x64` the first, have a hyphen. The block moved from
  the workflow into `.github/scripts/preview-notes-assets.sh`, which checks every value before it prints anything,
  and `notes-scenarios.sh`, which `ci.yml` runs on every pull request, now holds it to the IDs `package-ids.sh`
  prints for this repository: with the old pattern, eight of its scenarios fail.
- **The tests.** `preview.yml` and `release.yml` ran the whole unit suite in one process, the timing collection
  with it. Its theories' rows, enumerated at discovery, stay live and make every forced collection slower, as
  `ci.yml`'s `timing` job has said since 2026-12-13. One ratio of two timings went past its bound: 10.15 for 10,
  168 ms against 17. Both workflows now run the timing collection alone, with `--pre-enumerate-theories off`, as
  `ci.yml` does, and give the job 45 minutes, not 30.
- **Not done.** The preview itself: the next Monday's run publishes it, or a dispatch of `preview.yml` before then.

## 2026-12-19 — adpdf's executables stay unsigned; its distribution channels planned ([#1074], [#1089], [#1090])

- **The question.** Before opening the Store account of [#1088], the maintainer asked whether comparable tools sign
  their executables.
- **What they do** (their official files' Authenticode signatures, read on 2026-12-19; `nuget.exe`, signed by
  Microsoft, as the check's control). Not signed: qpdf 12.4.3, its installer and `qpdf.exe`; MuPDF 1.28.5,
  `mutool.exe`, though Artifex is a company; PDFsharp 6.5.1 and PdfPig 0.1.16, their DLLs. pdfcpu 0.16.4 has no
  signing step in its release configuration; its binary, on GitHub, was out of this session's reach. pdftk-java and
  poppler publish no Windows binary. Signed: iText 9.8.2, dual-licensed (AGPL or commercial) and sold by Apryse, which
  signs it.
- **Decided** (the maintainer's choice). The executables stay unsigned, and `adpdf` is not offered on the Microsoft
  Store; SignPath and the Store are set aside. [#1074] closes with this pull request, and says what would reopen it:
  users blocked by SmartScreen or Smart App Control where a package manager does not help.
- **The channels**, planned in [#1089]. Shipped: the .NET tool. Merged in [#1075] and due with the next preview: the
  attested executables attached to each release. Next: the Homebrew tap ([#1084]); winget through a manifest in
  winget-pkgs, which takes an unsigned portable executable ([#1085], retitled, no longer waiting on the Store); a
  Scoop bucket of the project's own; a container image on GHCR; `.deb` and `.rpm` packages. Chocolatey and the AUR
  wait for a user to ask; homebrew/core, Scoop's main bucket, nixpkgs and Alpine for their acceptance criteria. Every
  channel installs the attested files, pulls where it can, so that this repository holds no secret, and is tested
  before it publishes.

## 2026-12-19 — adpdf on Windows through the Microsoft Store, rather than SignPath ([#1074], [#1085], [#1088])

- **The question.** Before applying to SignPath Foundation, the maintainer asked whether a signature was needed at
  all, and whether a free and lighter way existed. SignPath's [terms](https://signpath.org/terms) ask for a manual
  approval, by one of the project's approvers, of every release it signs, an executable already released, and a
  reputation it checks; its certificate names the foundation, not the project, as publisher.
- **What the alternatives say** (checked on 2026-12-19). The Microsoft Store signs the MSIX packages it distributes,
  and an individual developer account has been free since September 2025, opened from
  [storedeveloper.microsoft.com](https://storedeveloper.microsoft.com) with an identity check. An MSIX declares a
  console command with an `AppExecutionAlias`. Winget installs Store apps through its `msstore` source. A .NET tool
  needs no Authenticode signature: nuget.org signs the package, and its installed files carry no Mark of the Web, so
  only an application control policy would stop it: AppLocker or App Control for Business (WDAC) in an organization,
  or Smart App Control on a Windows 11 home device, which checks every unsigned executable whatever its origin.
- **Decided** (the maintainer's choice). Windows: the Store, from the maintainer's individual account. CI is to build
  the MSIX for each stable release and attach it, unsigned; the maintainer uploads it to Partner Center, so no Store
  credential enters this repository. The release's `.exe` and the .NET tool stay unsigned. Winget: through `msstore`
  once the Store lists `adpdf`, with no manifest of its own in winget-pkgs ([#1085]). SignPath: set aside. macOS:
  unchanged, the tap of [#1084].
- **Not done.** The MSIX itself: it needs the package identity Partner Center gives once the maintainer has reserved
  the app's name. [#1074] lists the pull request's parts: `makeappx` on the Windows leg, an install test with a
  throwaway certificate, the install guide's Windows section, the certification notes, and the OpenSSF evidence.

## 2026-12-19 — How adpdf's executables are signed and distributed, decided ([#1074], [#1084], [#1085], [#1086])

- **The question.** [#1074]: the Windows and macOS executables that every release attaches from the first after
  [#1075] carry a provenance attestation, but no signature naming a publisher the system trusts (Authenticode on
  Windows, Developer ID and notarization on macOS). Each way to get one costs money or an identity, so the maintainer
  chose.
- **What the policies say** (checked on 2026-12-19). Winget does not require a signature: its
  [submission process](https://learn.microsoft.com/en-us/windows/package-manager/package/repository) runs a submission
  through antivirus programs, Defender's dynamic test and a moderator's review. homebrew/core builds from source
  ([Acceptable Formulae](https://docs.brew.sh/Acceptable-Formulae)) and wants, for a self-submission, 90 forks,
  90 watchers or 225 stars ([Package Acceptance Policy](https://docs.brew.sh/Package-Acceptance-Policy)). homebrew/cask
  requires what Gatekeeper can assess to pass it ([Acceptable Casks](https://docs.brew.sh/Acceptable-Casks)), and
  [Homebrew 5.0.0](https://brew.sh/2025/11/12/homebrew-5.0.0/) announced that casks failing it would be disabled in
  September 2026. Homebrew applies quarantine only in its casks' download code (`Cask::Quarantine`); no page says that
  a formula's install escapes it, so the tap's first install on a Mac is to confirm it.
- **Decided.**
  - Windows: signed through SignPath Foundation's offer for open-source projects, whose certificate names the
    foundation as publisher. SignPath asks for an executable already released and a verifiable reputation, so the
    application waits on the first preview that carries the executables, and may be refused; then [#1074] goes back to
    the maintainer. Once accepted, a pull request wires it in `pack-native.yml`'s `win-x64` leg.
  - macOS: not signed. It is offered through a tap of the project's own, [#1084], once the maintainer has created it
    and its deploy key, a preview carries the executables, and an install on a Mac runs without `xattr`.
  - Winget: once the signature is wired, [#1085].
- **Not done.** No wiring, since each part waits on an account or a repository the maintainer creates. [#1074] and
  [#1084] say what each step needs.
- **Later that day.** The maintainer created [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap). It
  updates itself instead of receiving pushes from this repository, so no deploy key or secret is needed here. Its daily
  `update` workflow checks the release's executables and notices against the attestation, renders the formula,
  installs and tests it on macOS Arm64 and Linux x64, checks for quarantine on macOS, and commits it. Its first run
  found no release with the executables yet.

## 2026-12-19 — A thread with a larger stack, said where a caller reads ([#1076], [#1082])

- **The question.** [#1076], found in [#1075]'s review: under Native AOT on musl the runtime takes the main thread's
  stack to be the part musl reports mapped, about 128 KB, so `TryEnsureSufficientExecutionStack` fails at the first array
  or dictionary, and every document read on that thread reads as nested too deep. `adpdf` runs its commands on a thread of 8 MiB since
  [#1075]; a library caller was not told.
- **The documentation.** `PdfDiagnosticCode.LimitNestingDepth` says, once, that the stack's case names itself in the
  message, that no limit lifts it — nor the one `PdfLimitExceededException.LimitName` names, whose remarks now say
  so —, and that a Native AOT application for `linux-musl` meets it on its main thread. *Read or refuse a document that reaches
  a limit* gains *Read on a thread with a larger stack*: the thread to start, what it throws handled on it.
- **Upstream.** None found for Native AOT's main thread: dotnet/runtime#72920, closed by dotnet/runtime#92465, gives the
  threads musl starts for a Native AOT program 1.5 MiB; CoreCLR touches its main thread's stack at startup
  (`ENSURE_PRIMARY_STACK_SIZE`), and Mono took the same fix. This session cannot open an issue there: [#1083] carries the
  draft for the maintainer.
- **Not done.** A message of its own for a cut at the first level: tried, and the reader's own test of nested loads
  showed a load with none in flight deep in the stack, inside object streams' decodes, so the first level cannot tell a
  thread short of stack from the start from a long chain. The message names the stack and its remedy either way.

## 2026-12-19 — PDFsharp's license corrected in the feature comparison ([#1068], [#1081])

- **The question.** [#1068]: the comparison, gathered on 2026-09-26, gave PDFsharp as MIT; the 6.5 the comparison
  benchmarks reference is AGPL-3.0, and refuses to work until a license is loaded.
- **The facts**, from two independent passes over nuget.org's registration and nuspecs, docs.pdfsharp.net, pdfsharp.com
  and the repository: every 6.x up to 6.2.4, and 7.0 Preview 1, MIT; 6.5.0 and 7.0 Preview 2 (2026-10-14) onward, and
  MigraDoc with them, `AGPL-3.0-only` on nuget.org, a dual license with a commercial one in empira's own words.
  `PdfSharpLicense.SetAgplLicense()` or `LoadLicense()` must run first: the `PdfDocument`, `PdfReader` and `PdfWriter`
  constructors throw `PdfSharpLicenseException` otherwise. The commercial license is perpetual, covers the 6.5 and 7.0
  lines, for unlimited developers and deployments, sold to businesses only; support plans and PsX add-ons are sold apart. Latest: 6.5.1 and 7.0 Preview 3,
  2026-12-14.
- **The change.** PDFsharp's entry gets its license, pricing model, maintenance, best use and sources, without a price,
  as the page asks; *When to choose something else* no longer calls it permissive; *How this page is kept honest* says
  when its entry was brought up to date; the tables are regenerated. The other products' facts keep their date.
- **Review.** One round, no blocker nor major: the commercial license's cover of two release lines was missing, which
  the code enforces; the support plans lacked their source; the page's opening sentence still dated every claim to
  September. All corrected, with three wording nits.

## 2026-12-19 — A repair's analysis may leave the content rules out ([#1069], [#1080])

- **The question.** [#1069]: the damaged Word document's repair took 20 ms against iText's 13.7, most of it in the
  analysis's content rules, which decode every stream and give the repair no remedy. The maintainer first chose to skip
  them by default; told that `stream.data-lost` feeds the report's lost streams, chose to keep them by default, with an
  option to leave them out, the report saying so.
- **The option.** `PdfRepairOptions.IncludeContentRules`, true by default, bound from configuration like the others;
  `adpdf repair --no-content`. The analysis passes it to the structural validation, so the plan's `Validation` names the
  rules left out, and `PdfRepairReport.SkippedRuleIds` carries them into the report: the tool's text ends with a line
  saying the content was not checked, and its JSON gains `skippedRules`, optional in the schema.
- **What changes.** No content rule has a remedy, so the plan answers the findings it keeps as it would. A stream the file
  cuts short is a fault of its structure, reported as lost either way; one the file holds whole whose data does not
  decode is reported only by the content rules, as are the changes made after a signature. Left out, both go unreported,
  and the exit code can be 0 where the default gives 1.
- **The report's constructor** refuses a skipped rule that is not a content rule, or that a finding applied or left alone
  names, as the validation report does.
- **Measured** (short job, confirmed by the default job, one machine): the Word document 20.1 to 2.39 ms, the CFR 3.05 to
  0.88, the two other damaged files 21 to 28 % faster; allocations down by up to a quarter. On the Word document the
  content rules only add five warnings of malformed data, left alone: same remedies, same losses. Checked, the repair
  stays behind iText until [#810].
- **Review.** One round, no blocker nor major: the documentation said "the same remedies", true only within the
  validator's finding capacity, and named the streams alone; both corrected. Mutation over the report's new checks: see
  the pull request.

## 2026-12-19 — The lexer's hot calls made direct under Native AOT ([#1072], [#1079])

- **The question.** [#1072]: once warm, Native AOT ran the library up to 1.7 times slower than the JIT, mostly for want
  of dynamic PGO. The maintainer chose the code first, then static PGO measured; once measured, the code and a binary
  compiled for speed in this change, static PGO left as debt.
- **The profile.** `perf` over a Native AOT driver of the comparison scenarios, against the JIT with and without its
  profile. Most of the gap was in the lexer: `SearchValues<byte>.Contains` per byte stayed a virtual call behind a check
  that `PdfCharacters` was initialized, and `IsRegular` was not inlined; the loops read and wrote the lexer's fields
  through `this` at every byte; `PdfNumberParser.TryParse`, `Accumulate` and `SkipWhitespaceAndComments` stayed calls.
  Without a profile, ILC left these a call; marked, it inlines them.
- **The code.** `PdfCharacters` classifies a byte in a 256-entry table, its three tests marked `AggressiveInlining`;
  `Whitespace` stays a `SearchValues<byte>` for span searches, and the two sets only per-byte tests used are gone.
  The lexer's loops walk locals and write the position once; the number parser, its accumulator and the comment skipper
  are inlined. `PdfCharactersTests` holds every byte's classes to ISO 32000's sets. The rebuild's scan still inlines
  `PdfLexer.Read` (the inlining check of [#374]).
- **Measured** (short job, one machine, allocations unchanged). Native AOT against the JIT, before 1.05 to 1.67, after
  1.01 to 1.33, opening the form 1.46; Native AOT up to 40 % faster, the JIT up to 21 %. Opening the journal under Native
  AOT comes level with iText, by an estimate from the report's figures. `adpdf` is compiled for speed (`OptimizationPreference=Speed`), 0 to 4 % on its own for
  6 % more size: with the code, 14 to 19 % faster on the command line.
- **Static PGO.** `dotnet-pgo` is published neither on nuget.org nor on the .NET tools feed; built from the runtime's
  `release/11.0`, a profile over the corpus brought Native AOT level with the JIT or ahead except on the decoding. Left
  with its recipe and figures in [#1078], under M23, until the tool ships.
- **Coverage.** The one line the patch leaves uncovered is the lexer's defensive branch for a run that consumes nothing,
  which no input reaches and which stays.

## 2026-12-19 — adpdf Native AOT per platform, its executables on every release ([#1071], [#1036], [#1075])

- **The question.** [#1071]: `dotnet tool install` gave every machine the framework-dependent tool, which pays the JIT,
  100 to 250 ms, on every command; [#1036]: the Native AOT executables CI built were attached to no release. The
  maintainer chose Native AOT per platform with a framework-dependent fallback, and both in one change (ADR 66).
- **The packages.** `ToolPackageRuntimeIdentifiers` makes `AdCodicem.Pdf.Tool` a pointer to `linux-x64`,
  `linux-musl-x64`, `win-x64`, `osx-arm64`, Native AOT, and `any`, framework-dependent. `PublishAot` is set for a real
  platform only: unconditionally, every restore would fetch the AOT packs. Two SDK traps, each answered in the project:
  left to its default, the pointer's pack packs every platform, whose restore it leaves out (NETSDK1047), and
  `--no-build` cannot pack `any`.
- **Where each is packed.** `pack-native.yml`, one runner per platform the packed commit lists, so that a repair of an
  older commit packs what it packed; called by `ci.yml`, `preview.yml` and `release.yml`. Two install regressions found
  on the way and closed: linked on `ubuntu-latest` the executable needed glibc 2.34, so it is linked on AlmaLinux 8
  (2.28); and without a musl package the SDK's graph handed Alpine the glibc executable, so `linux-musl-x64` is packed
  in the SDK's Alpine image for Native AOT, its tag following the SDK's patch within `global.json`'s band. Windows and
  macOS lack `unzip -Z1` and `grep -P`: a leg checks only its file's name, and the set is checked whole on Linux.
- **The musl executable misread every document.** Under Native AOT on musl the main thread's stack is taken to be the
  pages it has touched, so the runtime's check of the room left failed at once and every object read as nested too
  deep; CI ran the binary and checked its exit code only. The tool now runs on a thread of its own with 8 MiB; in CI
  every leg holds its executable to the .NET tool over the corpus (`native-check.sh`), and where the executable ships,
  checks that it reads a contract as written. A library caller on that main thread meets the same ([#1076]).
- **Checked.** Installed from a local feed: the pointer gives Ubuntu the glibc executable and Alpine the musl one, and
  `AdCodicem.Pdf.Tool.any` installs by name. `ci.yml`'s new `packages` job does the same on every pull request.
  `push-packages.sh` pushes a pointer after its platforms, which `push-scenarios.sh` now holds.
- **Releases.** `release-binaries.sh` copies the executables out of their packages by what the pointer names, never by
  MSBuild, which the attesting jobs lack, with their notices beside them; they are attested with the packages, and
  attached as `adpdf-<version>-<rid>`. On Linux they need OpenSSL's `libssl`, which the guide says.
- **Licenses.** The executables compile in the .NET runtime and AdCodicem.Pdf's Arlington-derived tables, and a tool
  package carries its dependencies: every tool package but the pointer now carries `NOTICE` and the model's license, the
  Native AOT ones .NET's license and notices too — the framework-dependent tool shipped without them before.
- **Left.** The Windows and macOS executables are not code-signed ([#1074]); the glibc executable's compiler comes from
  AlmaLinux's mirrors, by branch, and a .NET servicing fix reaches the executables only when they are packed again
  (`docs/security-assessment.md`, *Residual risks*).

## 2026-12-18 — How the library compares: libraries, command-line tools, JIT and Native AOT ([#1066], [#1070])

- **The question.** The maintainer asked for a comparison of what is comparable, managed against Native AOT, and for axes
  of improvement where the library is behind; competitors PdfPig, PDFsharp, iText and the native command-line tools, all
  four scenario families, the merge both by default and on equal work, both levels of Native AOT, one local run with the
  workflow as the source of published figures, and the largest gap fixed at once in a pull request of its own.
- **The harness.** Each scenario is written once per library (`Libraries/`) and called by the benchmarks, the Native AOT
  run and `--export`; `cli/compare.py` times `adpdf` three ways against the five tools, one process a job, peak memory
  read by GNU time (a child of Python carries Python's peak as a floor), and reads every output with pikepdf. The
  workflow gains `Medium`, a Native AOT step and a `cli` job.
- **What one local run says** ([the report](research/2026-12-performance-comparison.md)): in process, AdCodicem.Pdf is
  faster than the three libraries in every case but splitting the one-page invoice (PDFsharp, 0.78×) and repairing the
  damaged Word file (iText, 0.61×), and allocates the least everywhere; it alone keeps a merged form. Native AOT is up to
  1.7 times slower than the JIT once warm, and a run without the JIT's dynamic PGO lands near Native AOT: most of the gap
  is the profile. Under Native AOT it stays ahead of the others under the JIT in 34 cases of 40, behind on splitting the
  three short documents, opening the journal and the Word repair. On the command line the Native AOT binary is level
  with qpdf and pdfcpu, `mutool` is 1.4 to 5 times faster and keeps the least, and the dotnet tool pays the JIT on every
  command, behind pdftk on the merges and the repairs.
- **Deviation.** BenchmarkDotNet's `Medium` job was shortened (6 warm-ups of 250 ms, 2 × 15 iterations) after the full
  job took 65 s a case; the 99.9 % margin is within 5 % for 99 of 131 cases.
- **Fixed at once**, as asked: [#1067] in [#1073], the structural keys' canonical form hashed a buffer at a time —
  same keys, the default merges 10 to 14 % faster, the invoice's split from 1.12 to 0.97 ms.
- **Filed** under M23: [#1069] (a repair's analysis decodes content for rules it never remedies,
  beside [#810]), [#1071] (the dotnet tool under the JIT), [#1072] (Native AOT without dynamic PGO); and [#1068], the
  feature comparison's PDFsharp license.
- **Reviewed** (ADR 54), two lenses, figures and fairness, workflow and supply chain. Two majors, both fixed: the dotnet
  tool said ahead of pdftk where it is behind on the merges and the repairs, and the in-process job's 90 minutes, which
  `Medium` with Native AOT could not meet — the Native AOT run now has a job of its own, each under six hours, uploading
  what it measured even when it stops. With them the minors and nits: figures of the report corrected, each command of
  `compare.py` bounded at five minutes, the outside hosts named in `ARCHITECTURE.md`, pdfcpu and pikepdf followed by
  Renovate.

## 2026-12-18 — M06 closed ([#1063])

- **Closed.** Every issue filed under the [M06 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/7) is
  closed, 74 of 74; M06 is `done` in the roadmap and its own file, and the `pages`, `merge-fidelity`, `attachments` and
  `cli` features are `available`, the feature tables regenerated (`FeatureTablesTests`).
- **What stood in the way.** The last green `Remote corpus` runs were 253 and 254 (2026-12-16), before the
  review's issues; runs 255 to 257 failed, and none had met the tests [#1054] and [#1060] added. Three causes, none in
  `src/`:
  - `adpdf attachments remove 1` exits 4 on the corpus's one PDF/A-4f invoice, whose only embedded file the library
    refuses to remove since [#1021] (ISO 19005-4, 6.9): the tool test now expects the refusal, and no output, where the
    document claims PDF/A-4f and the file is the last its name tree lists;
  - the orphan rule judges more openings since [#992], and finds in the truncated PDFBOX-3950 file the five pages whose
    `/Parent`, lost to the cut, no kid lists: the finding is right, and its manifest entry declares it;
  - `RepairHostileTests`' ratio for pages sharing one array of content streams past the cap measured 10.2 to 10.6 against
    its bound of 10, in three nights of six, run after the whole suite in one process; 3.9 to 5.3 in a process of its
    own, where CI's `timing` job runs it ([#914]). The job now runs the timing collection the same way, in a step of its
    own, and keeps both CTRF reports; no bound is changed, the job's 80 minutes included.
- **Evidence**: `Remote corpus` run 258 on [#1063]'s branch at `8234303`, the tree `main` holds at `525aeef` once it merged,
  green with all 242 remote documents: 31,101 acceptance tests (31,080 passed, 21 skipped) in 8 minutes and 143 timing
  tests in 6, against 19 for both before; 10,121 referee checks (9,923 passed, 198 skipped). Run 259, on `main` at
  `525aeef`, passed its tests and was cut by the referee step's 50-minute bound, its runner a quarter slower; that step
  took 30 to 50 minutes over fourteen runs. The maintainer chose, on 2026-12-18, to close on run 258 and to raise the
  referee step's bound from 50 to 60 minutes, the job's 80 kept; [#1064], under M23, would shard the referees as CI's
  are since [#950].
- **Corpus**: 198 committed documents and 242 remote, 440 in the manifest; `status.md` said 436.
- **Next**: M07 — case-file completion, not started.

## 2026-12-18 — Pages of another document inserted in place: the tool, the corpus and the documentation ([#1038], [#1060])

- **The last of four pull requests** of [#1038], after the core ([#1041]), the forms ([#1047]) and the structure ([#1049]).
- **The tool.** `adpdf pages IN -o OUT insert PAGES --from FILE --to N` inserts the pages of `FILE` named, in the order
  named, before page N, through `PdfPageCollection.Insert` under its default policies. `--allow-invalidating-signatures`,
  which already let a full rewrite void a signature, also lets a certified file's pages in (`Insist`); without it they
  are refused with exit code 4. The ranges are resolved against `FILE`'s count and their errors name it; a `FILE` with no
  page ends with code 3, as in `merge`; a tree the insertion cannot change ends with code 3 naming the repair, as the
  other edits; an output that is `FILE` is written beside it, `FILE` being read until the save. The schema gains the
  action within version 1.
- **The corpus case.** The German PDF/UA-1 chapter edited in place — Kraxi's invoice before its eleventh page, the
  InDesign form after its last —, in either save mode: every marked-content identifier the three trees reach reached
  once from the element the parent tree names, each document under a `Part` naming its language between the content of
  the pages around it, nothing pruned, the claim kept. veraPDF's PDF/UA-1 profile finds nothing no input failed (run
  locally, both modes); pikepdf's walk is new to CI, its container not starting in this sandbox.
- **Through the tool**, Word's tagged invoice goes after the first page of each of the 180 committed documents the reader
  opens; only the three damaged files with no page tree end with code 3. The remote documents are left out: their
  structure and form reads would weigh on the nightly job's bound. The chapter's insertion writes the API's bytes.
- **Documentation**: an edit-pages section, the pages and merge-fidelity concepts, the tool's reference and guide, the
  threat model's command-line rows, M06's acceptance rows and its first exit criterion ticked again.
- **Found on the way**: an edit of `pages` or `attachments`, or a conservative `repair`, on an input that names the last
  object number but one crashed the tool; it ends with exit code 3, the remedy a full rewrite, or a rebuild where the
  insertion's own copies need the numbers. A default repair leaves a catalog that names no page tree, which a rebuild
  derives: the `pages` verb names the rebuild. Filed under M23: [#1062] (a tree listing a page through a bare reference,
  which neither repair clears).
- **Review** (ADR 54), three rounds, and **mutation** (ADR 53): in the pull request's body.
- **Left**: a green `Remote corpus` run, before M06 closes.

## 2026-12-18 — The caller's metadata and dates, the second of two pull requests of [#1037] ([#1054])

- **The shape.** The maintainer chose a typed record and an optional packet: `PdfAssemblyOptions.Information`, a
  `PdfDocumentInformation` (the six text entries and the two dates, none the clock's), replaces the base's `/Info` whole;
  `PdfAssemblyOptions.Metadata`, an XMP packet parsed once when the assembler is built, stands in for the base's packet.
- **One rule for both forms.** `MetadataPlanner.Settle`, split out of the save's `Plan`, settles them in an assembly as a
  save does: the base's forms stand for the file's, the caller's for the edits, the packet authoritative where they
  disagree. It runs when an option is given, and in PDF 2.0 also without one; never in place, where the save settles.
  The claims of the caller's packet go through the claim rule, a base claim it drops reported as not carried. Under a
  PDF/A-4 claim in PDF 2.0, `/Info` waits until every part is written: trimmed to `/ModDate` beside `/PieceInfo` where
  the claim holds (veraPDF failed the first output on ISO 19005-4, 6.1.3), whole where it fell.
- **The tool.** `adpdf merge --plan` takes `information` and `metadata`, a packet file of 16 MiB at most; an impossible
  date, a leap second, an offset past ±14:00 and a character XML cannot hold end with exit code 2.
- **Review** (ADR 54), six rounds, a correctness and a hostile lens each, then a final pass. Round 1, four blockers;
  round 2, four (a title search quadratic in its places, an unread title, an unread base entry, an entry given as the
  base's `/Info` held it); round 3, two (an empty default with a translation, two unread forms read as alike); round 4,
  one (a change in another language unseen); round 5, one (an empty default left the two forms disagreeing, which
  veraPDF failed); round 6, no blocker, no major. The rule that came out: the base's packet holds an entry where it
  holds any text of it, in any place or language; the caller's packet changes one where it holds text the base's does
  not hold alike; a PDF/UA claim falls where the settling takes the title out without giving one.
- **Merge with main.** [#1049] brought the reason a part counts as untagged into `MetadataMerge`'s checks; both kept.
- **Mutation** (ADR 53): 89 mutants over the settling's switch, the PDF/A-4 hold and trim, the packet's release and carry,
  the title rule, the claims not carried, what the base's packet holds and what the caller's changes, the languages
  compared, the record's text checks, the assembler's packet and the tool's dates, packet file and messages: 88 killed,
  9 of them by tests written for them (an insertion into a PDF 2.0 document, a PDF/A-4 claim before PDF 2.0, the held
  dictionary carried by the base's copy alone, a claim fallen before the copy writing it as an assembly with no claim
  does, an edited packet written once, a packet given over one that does not parse, a translation of one character, a
  high surrogate before a letter, a path the file system refuses); two first written so the build refused them were
  rewritten; one equivalent, checked by a second agent: the title search skipped where nothing settled. The second
  agent refuted the other equivalence offered: the held dictionary is carried as a value, the one written at once copied
  as a page's object, a custom `/Parent` left out ([#1061]).
- **Debt**: [#1053] under M28 (a PDF 2.0 save of a PDF/A-4 document writes dates into `/Info`); [#1055] and [#1061]
  under M23 (the guard reports of the base's packet decoding dropped; `/Info` written two ways); [#1056], [#1058] and
  [#1059] under M07 (XMP properties that declare their own namespace read as unread; translations an entry given or
  cleared leaves in the packet).
- **Left**: the fourth pull request of [#1038], then a green `Remote corpus` run.

## 2026-12-18 — The structure of the pages inserted in place, the third of four pull requests ([#1038], [#1049])

- **The plan grew by one.** ADR 54's size split the structure from the acceptance: this pull request carries the pages'
  structure into the document's tree; the fourth brings the corpus case and its referee, the tool's `pages` verb and the
  user documentation, and closes [#1038].
- **The change.** An insertion no longer refuses a tagged source: `StructureMerge`, the assembler's own structure merge,
  learned the part in place, and `InPlaceStructureMerge` is gone. The document's structure is read only once the pages
  bring one the policy keeps (`PdfPageInsertOptions.Structure`, Nest by default): its root and the element the pages'
  elements go under are written again under their numbers, entries kept; its parent tree is read, each key once, and
  written again with the pages' keys past every key it, its next key and its pages hold, a key past `int.MaxValue`
  refused before anything is recorded; its role map, class map and identifiers are what the pages' are renamed against.
- **Placement.** First written as "after the last content of the page before them", which sent the pages to the end on
  real producers that wrap everything in one section. Now in the reading order: the paths down to the content read last
  of the page before them and first of the page after them that hold any, found through the parent tree and `/P`, then
  down the grouping elements both share, then past the kids holding content of a page before them. A probe over the
  tagged corpus finds no added step back but the accepted shapes: a paragraph, list or table that spans the insertion,
  a whole-document wrapper typed as a heading.
- **Review** (ADR 54), four rounds, a correctness and a hostile lens each. Round 1: the placement above, a shared parent
  tree array rescanned per page, the identifier tree read without the walk guard, a key at `long.MaxValue`. Round 2: the
  accessibility claims kept under Drop, an untagged source reported as a dropped catalog entry, content kids ignored, a
  shared kids array quadratic down a chain. Round 3: a role-map chain followed again per element (now memoized per
  name), no skip where no page after holds content. Round 4: no blocker, no major; a minor filed, a nit fixed.
- **Merge with main.** [#1048] reshaped `MetadataMerge` for parts before the base; a part's reason for counting as
  untagged now travels with its claims, the in-place Drop reason included.
- **Mutation** (ADR 53): 70 mutants over the keys' bounds and clamp, the refusal, the dedupe, the numbers written again,
  the container's choice, the role map's walk and memo, the descent's and the skip's bounds, the climbs' guards, the
  memos of entries, arrays and kids arrays, the monitor's checks, the identifier guards and the claims' reasons: 64
  killed, 18 of them by tests written for them (a check a page, a level and a kid at a time, a timed climb, the claims
  under Drop among them); three first written so the build refused them were rewritten; six equivalent, checked by a
  second agent: the page numbers past 0 (three), the key past `int.MaxValue` clamped, the climb's set of elements
  leading nowhere read after the map of parents, the identifiers renamed before they are written.
- **Debt**, under M23: [#1057] (a structure object that is also a form field, written twice in place).
- **Left**: the fourth pull request of [#1038]; then the second of [#1037] and a green `Remote corpus` run.

## 2026-12-18 — The base part and deduplication off, the first of two pull requests of [#1037] ([#1048])

- **The split.** [#1037] in two pull requests: this one, the base part, deduplication off and the plan's members
  (`basePart`, `deduplicate`, `openAction`, which [#1032] left); the second, the caller's metadata and dates, in the
  shape the maintainer chooses, which closes the issue.
- **The base part.** `PdfAssemblyOptions.BasePart`, 0 by default, checked by `Write` against the plan's parts before
  anything is read. The writer opens a base other than the first once more as the write begins, for the version and the
  cross-reference format its file decides, and marks it `CatalogSource.IsBase`. Every merge was audited for the first
  part standing for the base: those that settle at `Collect`, after every part's `Analyze`, needed nothing; two decided
  in plan order. `MetadataMerge` holds the claims of the parts before the base as values — a part's claims, whether it is
  tagged, its number and name — and checks them once the base's packet is read; `OutputIntentsMerge` learns the base's
  subtypes at `Analyze` and holds the intents of earlier parts under those subtypes until the base's are collected, a
  conflict reported under the earliest part that loses. The trailer's `/Info` is the base's.
- **Deduplication off.** `PdfObjectCopier.Deduplicate`, false skipping the shared index: each part's objects copied as
  its own, a part of a document given twice too. A PDF/A claim may then fall, two intents naming one profile now two.
- **The plan.** `openAction` takes a `pageIndex` counted from 0, as `startIndex` counts, a fit and the numbers it takes,
  any other refused rather than dropped; the schema says the same with `if`/`then` per fit. The tool refuses an opening
  past the last page and a base past the last part with exit code 2, before writing.
- **Corpus.** veraPDF's PDF/A-1b and PDF/A-2b files, the second the base: its intent, information and claim decide; the
  contract and a Distiller report given twice, their fonts doubled with deduplication off.
- **Review** (ADR 54). Round 1, four lenses and a refuter: three blockers kept — what the parts before a later base held
  grew with what a hostile file wrote (a conformance level now kept to 16 characters; an intent held once, two of a
  subtype at most a part, a condition identifier past 128 characters as its start, length and digest), and the base's
  `/PrintPageRange` stayed in its own page numbers (it now names the pages its pages are written as, wherever the parts
  of its document put them, an insertion's too) —, one refuted (names keep the first part's keys, as the texts now
  say), a minor (the open action of a piece of the base's document reported dropped) and about fifteen nits. Round 2:
  no blocker, no major; its two minors lay in code this pull request adds — held intents told apart by an identifier
  the comparison ignores, a shortened identifier another could write as it is — and were fixed in the final pass.
- **Mutation** (ADR 53): 63 mutants over the base part's checks in code and in the tool, the opening's checks, the
  conformance level's cut, the intents' hold and their identifier's form, the print range's remap, the copier's switch
  and the open action's report: 61 killed, 8 of them by tests written for them (a level of 17 characters, an
  identifier of 129, each part's own hold, the first conflicting part named, pairs joined); two equivalent, checked by a
  second agent — the clearing of what `Settle`, which runs once, held. Five first written as branches the build refuses
  as unreachable were rewritten.
- **Debt**, under M23: [#1050] (pieces of the base's document reported as dropped by the document actions and the
  remaining keys), [#1051] (named-destination keys held once a part), [#1052] (the base's unparsed packet reported
  without its part).
- **Left**: the second pull request of [#1037], the caller's metadata and dates, in the shape the maintainer chooses.

## 2026-12-18 — Form fields of the pages inserted in place, the second of three pull requests ([#1038], [#1047])

- **The change.** An insertion no longer refuses a source whose form has fields: `AcroFormMerge`, the assembler's own
  form merge, learned the part in place, and `InPlaceFormMerge` is gone. The document's fields are the first part, each
  its own target: nothing of its form is pruned, renamed or written again unless a join changes it — kids put under a
  field, a widget-field parted, whose widget keeps the number. Its `/Fields` and `/CO` are kept as it holds them, its
  `/SigFlags` keep their bits, its form is written again under its number where that number is a dictionary of its own.
  `PdfPageInsertOptions.FieldCollisions` (Rename by default) decides collisions; Nest groups only the pages inserted,
  named apart from the document's fields. Where no field of the pages is kept, the form stays as it is, unread.
- **Review** (ADR 54), one round of two lenses: no blocker, no major. Minors fixed: the document's field tree read on
  every insertion (now only once a field of the pages is kept, measured by the operation's checks); a field a join
  rewrites losing kids the walk did not enter under it (its `/Kids` and `/Parent` now kept as it holds them); the
  form's number reused where it named the catalog, a page, a node or a stream; messages naming parts; documentation
  that every field keeps its number and silent on the XFA form removed.
- **Mutation** (ADR 53): 34 mutants over the form number's guard, the reports kept from the document, the entries kept,
  the join's changes, the skips in place, the flags, the laziness, the group naming and the copier's signature values:
  32 killed, 7 of them by tests written for them; the one on the skip of `/Parent` found a bug the review's fix had
  brought, a field under a group losing its link up, fixed (29f9fdc). One equivalent, checked by a second agent: the
  copier's path without replaced entries, which no merge takes in place. One condition removed, which no input reached
  once the tree is read lazily. The second agent refuted two equivalences first claimed — the form walk's own cut check,
  which a refused collision outruns, and the skip before a reservation, whose reads again a streamed form spends its
  guard on —: tests kill both.
- **Left as it is**, by choice: under `Join`, a field of the pages may join a signed field of the document, whose
  signature bytes and `/V` stay; a validator lists the widget added as it lists the pages.
- **Left**: the third pull request of [#1038], then [#1037] and a green `Remote corpus` run.

## 2026-12-18 — Pages of another document inserted in place, the first of three pull requests ([#1038], [#1041])

- **The plan.** [#1038] in three pull requests, each under ADR 54's thousand lines of `src/`: this one, the core and the
  catalog's simple families, refusing a tagged source and a source whose form has fields (`NotSupportedException`); the
  second, forms in place; the third, structure in place, the corpus acceptance case and its referee, the tool's `pages`
  verb and the user documentation, which closes the issue.
- **The design.** `IPdfPageCollection.Insert(index, source, part, options)` is a two-part assembly into the change set:
  part 0 the document itself, through an identity copier (`PdfObjectCopier.InPlace`), its catalog keys kept where the
  assembler would merge them; part 1 the source, copied, deduplicated and put through every policy. `ChangeSetOutput`,
  an `IObjectOutput` beside `PdfWriter`, holds the writes and records them only once the insertion succeeded; the page
  tree takes the pages in one shift (`PageTreeEditor.PutIn`); the report names real positions (`IOutputPages`). The
  source's streams are read at the save, which refuses once a source is disposed or over a source's own file.
- **Review** (ADR 54). Round 1, four lenses: four blockers — the change set grew as the square of repeated insertions
  (`PdfChangeSet.ForgetUnreached` forgets what an earlier insertion wrote and nothing reaches), the catalog's `/Dests`
  rewritten, a portfolio's members dropped in place, a source's `/StructParents` kept into an untagged document — and
  nine minors (the version raised now says why, an edit from a callback refuses the insertion, sources held
  transitively), each fix checked by reverting it. Round 2, two lenses: one blocker, a caller's value that holds itself
  walked in 2^depth steps by the depth-bounded walk, now walked once per container by identity. Round 3: nothing.
- **Debt**, under M23: [#1043] (an insertion held in memory until the save), [#1044] (no cancellation, no progress),
  [#1045] (a source whose inserted pages all left still binds the save and the version), [#1046] (a direct thread
  dictionary dropped unreported in place).
- **Mutation** (ADR 53): 42 mutants over the change set's walk and removal, the output's number bounds and frames, the
  sources' checks, the version required, the cut and disposal guards, the in-place copier's signature values and the
  2 GB bound on a signed source's original: 34 killed, 10 of them by tests written for them (the last number reserved, a
  signature value the document's own values hold, a null label plan, the version's highest need and its first cause,
  a sparse source past 2 GB, and the three the second agent refuted: an object whose value names itself, a source
  inserted from twice, a source list cut inside the insertion's walk after a callback edited it); seven equivalent,
  checked by that agent; one not compilable, the catalog guard's pattern binding what follows.
- **Left**: the second and third pull requests of [#1038], then [#1037] and a green `Remote corpus` run.
## 2026-12-18 — M06's open action ([#1032])

- **The issue.** The review found `PdfOpenAction` specified and absent: an assembly carried the base's open action, and
  nothing read one or set one. Paid alone ([#1042]); [#1037] follows in this thread.
- **Reading.** `IPdfDocument.OpenAction` reads the catalog's `/OpenAction` at each call (`OpenActionReader`): an explicit
  destination as a `PdfDestination` — a page index, a `PdfDestinationFit`, the numbers it takes —, or an action as the
  document holds it, with its `/S`, a go-to's `/D` giving its destination too. A page is found among those the page tree
  lists, by its object or by its index. A named destination is looked up as `DestinationMap` lands it: by its bytes among
  the keys of its kind, then of the other kind, then by its text, a string's key before a name's and the smallest bytes
  first; the `/Dests` tree is walked once a lookup, for a name only where `/Dests` lacks its bytes.
- **As pdf.js opens it.** A destination is read only where pdf.js's `isValidExplicitDest` would open it: one of the eight
  fits, which `PdfDestinationFit` now holds alone, and the operands each takes, numbers or null, a FitR's four numbers.
  The real-damage lens found a reference that lost its `R` (`[7 0 /XYZ …]`) opening the page whose index is the object
  number; it reads as none, as in pdf.js.
- **Setting.** `PdfAssemblyOptions.OpenAction` takes a destination of the document written; an action is refused, one
  read being the first part's to carry, and so is a FitR that lacks a number. `Write` and `WriteAsync` refuse a page past
  the last the plan writes before anything is written. `DestinationsMerge` writes the destination with the numbers its
  fit takes, and no part's open action is read or reported. `adpdf merge --plan` gains `openAction` with [#1037].
- **Referee.** The pdf.js referee's `openaction` command: 8 corpus documents, 19 hand-made shapes (7 that neither opens,
  a named action), 4 volumes; 26 shapes checked by hand against pdf.js 6.5 besides.
- **Review** (ADR 54), one round of four lenses: no blocker, no major. Minors fixed: the tolerant read of shapes pdf.js
  refuses, the lost `R` among them; the tie between keys of one text taken in walk order rather than as an assembly
  takes it; the page check moved from the merge to `Write` (`ArgumentOutOfRangeException` on the plan); the open
  action's equality and sharing with an action held. The damage lens read 198 corpus files, 3,606 damaged reads and
  13,500 fuzzed ones: no exception, no hang, nothing quadratic.
- **Mutation** (ADR 53): 93 mutants over the read's shape checks, page lookup, numbers, named lookup and tie order, the
  option's refusals, `Write`'s page check, the merge's two branches, the destination's and fit's validation: 91 killed,
  two by tests written for them (a key held by its bytes over one whose bytes come first, the smallest key
  given first); two equivalent, checked by a second agent.
- **Left**: [#1037] and [#1038] under M06, then a green `Remote corpus` run.

## 2026-12-18 — M06's review issues on the tool, the profiles, the registration and the acceptance ([#1029], [#1030], [#1031], [#1033], [#1034])

- **The lots.** Five of the eight issues the review filed under M06, in one pull request ([#1040]); [#1032] and [#1037]
  follow in this thread, [#1038] in a thread of its own.
- **#1031.** `AddAdCodicemPdf` registers `IPdfAssembler` beside the reader, the validator and the repairer;
  `AddPdfAssembler`, `ConfigureAssembler` and an `Assembler` section, the binder reading the policies by name and the
  reader options the parts open under. The guide says those are the assembler's own, not the `Reader` section's.
- **#1029, the maintainer's choice of `--no-limits`.** A `PdfException` a verb lets out ends the run with exit code 3
  and one line, a write failure with 7; every verb takes `--no-limits` (`PdfReaderLimits.Unbounded`), and a guard's
  message, thrown or reported, names it — or says that nothing lifts it — instead of a property the tool does not take.
- **#1030, the maintainer's choice of a guard per document.** The 4 MB cap on a profile is gone. A lone Flate profile
  with a plain zlib header is inflated 64 KB at a time and hashed as it decodes, accepted only where its Adler-32
  agrees; anything else decodes through the pipeline, its repairs included, under the same bound. A new guard,
  `MaxProfileDecodeLength` (256 MB a document, `limit.profile-decode`, `Unbounded` lifts it), weighs what every filter
  produces, the larger of an inflation given up on and the pipeline's decoding after it; past it a profile not yet
  decoded is compared as encoded, reported once under its part. The review's pair, 1.2 MB raw and Flate, now keeps its
  intent and its claim.
- **#1033.** The size row runs over its three sets: inputs less what deduplication saves, plus 4 % and 16 KB for the
  rebuilt trees (report 290,904 / 115,084 saved / 97,081 written; invoice 161,203 / 51,393 / 67,614; journal
  3,118,038 / 0 / 3,094,485, which names the standard fonts and holds the allowance alone).
- **#1034.** An FsCheck property draws 24 assembly plans from the corpus's merge sets, every option included, and
  writes each twice: the bytes, or the refusal and its message, match (about 6.5 s).
- **Review** (ADR 54), one round of four lenses — correctness, real damage, documentation and API, tests: no blocker,
  no major. Two minors fixed: a profile the stream decoder gave up on was charged twice and its second decoding bounded
  by what the first left, so one that fits could be cut; the tool's pages promised exit code 3 for every guard. The
  real-damage lens keyed 77 corpus profiles and 1,586 damaged ones both ways: the same digests as before.
- **Mutation** (ADR 53): 49 mutants over the profiles' bounds, reports, memo, loop exits and checksum, the guard's
  four arms, the limit's setter and default, and the tool's two catches: 48 killed, 7 of them by tests written for them
  (a hidden end, a throwing read, a fallback charged the larger, a header check, a checksum across pieces or cut, output
  the decoder holds when its input runs out); one equivalent, the inner loop's `!span.IsEmpty`, which a second agent
  checked against zlib-ng (`NeedMoreData` only with every byte taken). Two claimed equivalents it refuted were killed.
- **Left**: [#1032], [#1037] and [#1038] under M06, then a green `Remote corpus` run.

## 2026-12-17 — M06's adversarial review ([#892], `docs/reviews/M06.md`)

- **How.** A fresh session (ADR 46), extent `f37508c`..`ecc1c53` (66 pull requests, [#893] to [#1027]), once every debt
  filed under M06 was paid; the review stopped on 2026-12-16 was not read before pass 1. Pass 1, blind, wrote 18
  candidates, ran `adpdf` over hostile shapes at 2,000 to 32,000 objects (linear, 3.1 s at most) and built two valid
  files that reach a bound. Pass 2 justified one candidate and raised one; three refuters settled 19 findings: none
  refuted, 11 narrowed.
- **Reproduced on valid files.** A 45 KB file whose content streams' `/Length` sit in two 17 MB object streams makes
  `merge`, `pages` and `attachments add` end on an unhandled `PdfLimitExceededException`, exit code 134 ([#1029]). One
  1.2 MB ICC profile, raw in one PDF/A-2b part and Flate in the other, is taken for two: a conflict, the claim removed
  ([#1030]); its bounds are internal constants a valid file reaches.
- **The maintainer's decisions**, one question at a time: the documents follow the code for the plan (page counts; a
  refusal throws from `Analyze`; the merges' analysis inside `Write`, one part open at a time) and for the `Writing`
  stage — ADR 61, ADR 63, M03's and M06's specifications and `architecture.md` amended; the base part, the caller's
  metadata and dates and a deduplication switch ([#1037]), and pages from another document inserted in place ([#1038]),
  are delivered in M06, as ADR 63 decided.
- **Fixed in the review's pull request**: the threat model gives M06 a section, two trust boundaries and three known
  gaps; the roadmap and the feature tables show M06 in progress; ADR 9 records ADR 64's and 65's amendments; the package
  descriptions; the specification's merge verb, profile bound, size row and integration criterion; this file's stale
  lines; the guide's advice on CI artifacts; a comment on the tool's JSON writer.
- **Filed under M06** (8): [#1029], [#1030], [#1031] (the assembler missing from the registration for dependency
  injection), [#1032] (`PdfOpenAction`), [#1033] (the size row on one set of three), [#1034] (the determinism property),
  [#1037], [#1038]. **Under M23**: [#1035] (fuzzing the `/DA` tokenizer, the name tree and page label readers),
  [#1036] (attested Native AOT binaries on releases).
- **Left**: the eight issues under M06, three exit criteria the review reopened, then the closing on a green
  `Remote corpus` run.

## 2026-12-17 — M06's last page debts: caches kept by the change set's state, pages removed together in one pass ([#1000], [#1017])

- **#1000.** `RestoreChanges` puts `ChangeVersion` back to the mark's count, which the caches of the page list, the page
  labels and the attachments were keyed by: as many edits after the restore met the count again, and a list made for the
  edits taken back was served. A test holding the sequence (mark, page removed, file attached, lists made, restore, as many
  edits of the catalog) served two pages for three. `PdfDocument.ChangeState` is given anew by every edit from a count that
  only rises and put back to the mark's by a restore, so that a list made before a mark still serves the document the
  restore leaves; the plans keep comparing `ChangeVersion` (ADR 62). A repair's own sequence did not serve a stale list.
- **#1017.** `RemoveAt` with many pages took each out on its own: a scan of its node's kids to check and to find it, the
  kids after it moved, an array of kids of its own copied each time, and the page list moved. `PageTreeEditor` now checks
  each node's kids once (refusing the first page in page order it cannot find, as before), takes the pages out of each node
  in one pass, and lowers each count once, the losses climbed from the deepest node; `PageList.RemoveSlots` compacts once.
  Every other page of 64,000 that one node lists: 20.7 s before with an array of its own, 0.18 s after.
- **Review** (ADR 54), one round (semantics with real files, bounds, tests): no blocker, no major. 198 corpus files, 13
  removal sets each, saved both ways, were identical to `main` byte for byte. Its minors were filed: [#1025] (a `/Kids`
  chained through references passes the check and is half edited) and [#1026] (a `/Count` at the ends of `long` wraps),
  both M23. The final pass fixed the tests and texts it named: the timing test keeps the least of three runs over a
  wider spread, a list kept across a mark is held by its identity, the enumerator, the refusals of the batch, counts above
  a node without an integer count, and a shared annotation's content reported at the first page removed (a change).
- **Mutation** (ADR 53): 40 mutants over the defenses and cache keys changed. 3 survivors killed by 3 tests (a deep chain
  of nodes timed, a mark taken after a restore and edits, rotating every page past the cache); 5 equivalent, each reason
  checked by a second agent (an early exit of a scan, a refusal's filter on distinct pages, two conditions of the page
  list's compaction).
- **Tests.** `PageEditTests` (the restore sequences, the enumerator, the refusals, the counts, an FsCheck property over
  trees of up to six nodes and twenty pages against a model, read budgets, and two timing tests over two sizes in
  `LongArrays`), `RepairTests` (the public sequence through a repair).

## 2026-12-17 — M06's attachment debts ([#932], [#957], [#958])

- **Found** (slice 8's follow-up review). An incremental update held a file attached whole in memory until committed
  ([#932]: 48 MB attached, 127 MB peak); a file attached to a PDF/A document broke its claim unreported ([#957]); an
  update wrote a file attached, then removed or replaced, in the same session ([#958]).
- **[#958].** After each Remove or Replace, `OrphanedAdditions` takes out of the change set the objects the collection
  added (never the caller's) that what the edit let go reaches and nothing else the change set or the listing holds. An
  annotation the collection changed last, the file's or the caller's, taken off its page, keeps its change, the caller's
  edits in it included; only the files withdrawn leave it: its arrays of associated files lose them, and a file a
  Replace gave gives its place back to the one it replaced, with the text it wrote. The tree the collection writes is
  its own: each edit of it withdraws the nodes it wrote before.
- **[#957], Clément's choice: refuse.** An edit whose file the claim does not admit throws `PdfConformanceException`
  (new, in the abstractions) before anything changes: PDF/A-1 none, PDF/A-2 a PDF/A file (`PdfAttachmentSpec.IsPdfA`,
  the tool's `--pdfa`), PDF/A-3 and 4 a media type and a relationship, PDF/A-3 an association, PDF/A-4 but e and f a
  PDF/A file. A removal is refused where it breaks the claim (the last file of a 4f document; a PDF/A-3 file left
  listed and associated nowhere); the pin refusal throws it too; the tool exits 4. The claim is read once per metadata
  stream, parsed only for PDF/A-4, its guards the caller's.
- **[#932], Clément's choice: spill to disk by default.** `PdfSaveOptions.IncrementalMemoryLimit` (4 MB) and
  `TemporaryDirectory`: past the limit, the revision's bytes go to a temporary file beside the target of `Save(path)`,
  or in the directory named; `Save(Stream)` without one still holds it in memory, so the library makes no file it was
  not given. The file is its owner's alone, unlinked at once outside Windows, deleted on close on Windows; the
  signature guard reads the revision through it (`HeldRevision`). 48 MB attached: under 12 MB allocated.
- **Review** (ADR 54, five rounds). 1: a blocker (an edited annotation removed kept the session's file), minors.
  2: two blockers (a quadratic walk of what stays; the PDF/A-3 rule judged one holder), minors. 3: a blocker (an emptied
  shared `/AF` forgotten while a page still named it), minors. 4: two blockers and a major, all from putting a released
  object back as an earlier value — dropped for taking out only the session's files. 5: no blocker nor major; its two
  minors (the caller's text, a written annotation's array) fixed. Left as a nit: a file put back that the caller had
  removed by number.
- **Mutation** (ADR 53): 110 mutants over the spool, the claims and the withdrawal. 26 tests written for survivors,
  one of which found a gap, closed: an annotation the caller added and the session changed last was not released, so an
  update wrote the file it was given. Three conditions shown redundant were removed. Seven mutants are equivalent, as a
  second agent confirmed; it refuted five others, since killed. Three only a 2 GB revision or an append-only directory
  tells apart ([#1019]).
- **Debts filed.** [#1004] (an XMP packet parsed holds nine times its size, M14), [#1005] (many adds cost quadratic
  work, M07), [#1019] (those three mutants, M23), [#1020] (a file specification written in its array reports its
  related files again after an edit, M07).

## 2026-12-17 — M06's page cleaner debts: shared arrays once, the parent tree walked, every shared object read once ([#1007], [#1008], [#1009])

- **#1007.** A structure element written directly in a `/K` array that its own `/K` names again looped for ever. The
  walk knows elements and arrays by the object their chain of references ends at (`ChainEnds`), and walks each once.
- **#1008.** A `/K` many elements share, a `/Kids` many fields share, a name tree's shared `/Kids` or `/Names`, a value
  of the parent tree and a bead ring many articles reach were walked once per owner. Each array is now entered once by
  its chain end and edited there; fields are judged in post-order, a shared array by the field that walked it, even when
  that field went; beads are walked once across articles. A batch removal takes its entries out in one pass.
- **#1009.** The in-place removal never read `/ParentTree`: LiveCycle's widget `Form` elements kept OBJRs to the removed
  page's widgets. The structure is walked from its root, then from the elements the parent tree and the ID tree name that
  the root misses, and up through `/P`; the 1040 form, page 0 removed and rewritten, holds 53 widgets.
- **Shared objects read once.** Destinations and go-to actions are held by chain end, a name they hold given an id; name
  tree keys, number tree nodes and keys, annotations of a page removed, articles and the `/Type`, `/Subtype` or `/S` an
  owner holds as a reference are read once, so owners sharing one cost what the file holds whatever its length.
- **Review** (ADR 54, seven rounds; semantics and real files, bounds, tests). Round 1: two predating blockers (quadratic
  removals, re-reads past the cache), three minors. Rounds 2 to 6: bounds blockers each round on hostile chain heads and
  long shared names (memos keyed by the reference instead of the chain end, names hashed per owner), semantics minors on
  walkers that went and arrays listed as items, nits. Round 7: none. Accepted: a reference into a chain another already
  followed to its cut is not reported cut again.
- **Mutation** (ADR 53): 57 mutants over the defenses changed (`ChainEnds`' left out, `main`'s being kept). 14
  survivors killed by 10 tests; 6 equivalent, each reason checked by a second agent, which sent a seventh back (content
  re-resolved past its chain end reports a cut twice), now killed.
- **Merged `main`**: its `ChainEnds` (#1018) kept; it remembers each link as this branch did.
- **Tests.** `PageEditTests` (read budgets at a cache of 64, allocation and timing over sizes), `NumberTreeTests`,
  `NameTreeTests`, `ChainEndsTests`, `CorpusPageTests` (the 1040 form).
- **Left.** [#1017] (removing many pages from one node costs pages times kids, M06); [#1022] (a reference under another
  generation reads its object again past the cache) and [#1023] (the cleanup's object-stream reads are outside the
  decode-pass guard), both M23.

## 2026-12-16 — M06 debts #931, #933, #945: name-tree keys are text ([#931], [#933], [#945])

- **Found.** A merge compared name-tree keys by their bytes: `(chapter)` and `<FEFF0063…>`, one key to every viewer, were
  two, a later part's link could open an earlier part's destination (#933); trees were sorted by bytes, which qpdf calls
  unsorted and pdfium searches wrongly once Acrobat's UTF-16BE keys sit beside ASCII ones (#931); and the catalog merges
  threw away what a name tree's walk left out (#945).
- **Decided** (Clément, 2026-12-16, of three: bytes, text, or a new key in the tree's encoding). The order is the text's,
  keys of one text by their bytes. `/IDS` and `/URLS`, digests and URLs, stay compared and sorted by bytes.
- **Done.** `NameKeys` gives keys per text, the suffix in the key's own encoding; `DestinationMap` finds a name no key
  holds by its bytes through a key of the same text, as pdf.js does, with no table where every key reads as its bytes;
  `NameTreeWriter.Compare` orders by scalar value with fast paths for two PDFDocEncoding or two UTF-16BE keys, nothing
  allocated; `NameTreeReader.Report` records `names.tree-entries-ignored` once a document and a tree, for every reader a
  merge makes, attachments keeping their own code. A key that reads as its bytes is its own text.
- **Cost** (`NameTreeOrderBenchmarks`, 10,000 keys): 2.3 ms against 2.1 by bytes in PDFDocEncoding, about 2× in
  UTF-16BE, 5 to 7.5 ms for mixed encodings or keys starting with Ü; nothing allocated.
- **Review** (ADR 54, three rounds). Round 1: a blocker (an attachment replaced or removed in a tree sorted by bytes
  threw: every edit now sorts), a major (`/IDS` digests sorted as text, on a remote Web Capture file), a minor (a text
  string per destination held through the analysis) and nits. Round 2: a caller's name past Latin-1 written as `?` but
  held under its own text. Round 3: one nit, 9F read as itself.
- **Mutation** (ADR 53): 60 mutants over the suffix search, the comparison's bounds and fast paths, the reports, the
  text lookup and the sorts. 11 survivors killed by tests added (an escape the keys share the opening of, an ID tree
  given out of order, the suffix search's cost measured as allocation), 6 classed equivalent, checked by a second agent.
- **Tests.** `NameKeysTests`, `NameTreeTests` (a property against the decoder), `NamesMergeTests`, `DestinationCopyTests`,
  `AttachmentTests`, `AttachmentMergeTests`; pdf.js opens each part's own destination (`DestinationPdfJsRefereeTests`).
- **Left.** [#996] (M23), the validator still finds a name by its bytes.

## 2026-12-16 — M06 debts #1010, #1011 and #1012: absurd counts in the catalog merges ([#1010], [#1011], [#1012])

- **Found** (in M06's review, stopped before its triage). A portfolio's members were counted by a walk of its own that
  pushed a shared `/Kids` array once per node (quadratic, 541 MB at 8,000 nodes) and counted a shared `/Names` array
  once per leaf ([#1010]); `OptionalContentMerge` concatenated one string per `/Category` name and searched a list for
  each `/Intent` name (14 s at 200,000 names, [#1011]); a color profile was decoded whole each time a key or an output
  intent named it, under the reader's 256 MB guard alone (1.6 MB of input gave 2 GB, [#1012]).
- **Done.** The member count reads the tree through `NameTreeReader`, each object of its own entered once. The usage key
  is built in one pass, the intents tested through a set, both loops checking the operation's monitor. Profiles decode
  through `ProfileDecoding`, one per operation shared by the copiers: each encoding (filters, parameters, data) once,
  a profile to 8 MB decoded (`MaxDecodedLength`), every filter's output to 64 MB in all (`Budget`), a guard
  `PdfLimitGuard.Within` lowering the decoded bound; the keys keep a profile's SHA-256 rather than its bytes. An encoding
  met again keeps its digest past the budget, so the profile case files repeat compares equal; both bounds are internal
  constants (ADR 34).
- **Review.** Round 1: the last filter's output alone was charged (a two-filter chain decoded megabytes for free), and
  memoizing by document let a long case file exhaust the budget and report equal output intents as conflicting; both fixed. Round 2:
  describing the filter parameters walked a shared graph once per path; a description now holds 256 values at most, and
  an encoding it cannot hold, or data a guard cut, is keyed as encoded without decoding. Rounds 3 and 4: values
  many paths reach were still hashed once per path; a description now holds 1,024 in all, 8 a value plus each text,
  a dictionary's keys charged before they are sorted (round 5).
- **Tests.** `HostileCatalogCountsTests`: allocation budgets for the two portfolio shapes, the category array, one
  profile 300 intents name in two parts, and 40 distinct 8 MB profiles; the budget's accounting; a timing ratio for the
  intent array in the `timing` collection.

## 2026-12-16 — M06 debts of slices 6, 9 and 10: signed widgets, deep resources, keys into the parent tree ([#928], [#930], [#939], [#951])

- **#928.** A signature widget a part's pages hold that the form does not reach kept its value. The pages a part copies
  are now searched for such widgets before a byte is written (`PartSignatures.OnPages`): a widget whose `/FT`, its own or
  one a field above it gives, is `/Sig` and that holds a value, its own or one such a field hands down as an object of its
  own, is left out, reported, refused and attached as a field is. The copier writes any dictionary whose own `/FT` is
  `/Sig` without `/V`, a nested one too (`IPdfReferenceMap.Replacing`, the serializer's new hook). Most of [#925] goes with
  it: a field reached through a chain of references is rebuilt where the chain ends.
- **#930.** Each category of the merged `/DR`, and any other container entry, is written as an object of its own.
- **#939.** A `/StructParent(s)` key a dictionary written direct holds is mapped like an object's; a value holding one is
  never shared between parts.
- **#951.** Parent-tree entries, their items and `/P` are followed to where their chains end (`ChainEnds`); entries naming
  an old tree's elements are counted and reported under `assembly.structure-repaired`.
- **Cost.** Everything the widget search reads is read once a document by chain end, in memos the caller holds for the
  search alone (`PartSignatures.Reads`), never a plan; a document given as several parts has its form searched once, in
  its analysis as in its write; field climbs are iterative and memoized; quoted names are cut past 32 levels and 1 KB
  (`FieldNameLink.ToQualifiedName(int, int)`, also paying a pre-existing walk of every link). The copy restarts its walk
  after the search, so it does not inherit the search's object-stream budget. `ChainEnds` now reads each link once in a
  cut chain too: the search followed every page's annotations through it, and a chain cut past a large link — a reference
  padded with white space — was read again for each page (two destination tests caught it).
- **Review** (ADR 54, five rounds). Round 1: a blocker (names and values not deduplicated) and five minors. Round 2: two
  blockers (shared objects reloaded per widget once the cache let them go; qualified names walking every link) and a
  minor (a kid widget inheriting its field's value). Round 3: two blockers (memos per part; parsed objects kept) and four
  minors or nits. Round 4: a blocker (the analysis searched each part apart, and the plan kept the memos), two minors.
  Round 5: no blocker nor major; three nits fixed, one declined (the analysis holds each held document's memos until it
  returns).
- **Mutation** (ADR 53): 119 first-order mutants over the defenses changed, the fixes below included: 97 killed, 22 of
  them by tests written for survivors; 8 refused by the build, each replaced by a variant that compiles, killed; 10
  equivalent, each reason checked by a second agent. The second agent refuted 8 of the first 16 equivalents, which showed
  two defects, now fixed: the end of a long name kept from bytes that look like a byte order mark read as UTF-16
  (`FieldNameLink.Last` drops such a first byte; a UTF-16 name one odd byte past the bound is kept whole), and the dictionary every stand-in page shares, writable by any caller
  (`PdfPage.NoEntries`, now read-only, invariant 8). A survivor's test found the climb's token checks made on a copy of
  the operation's monitor, uncounted, now passed by reference. Two checks before a direct `/Parent`, which ISO 32000
  forbids, and a flag no input sets were removed, their counts pinned; an entry of the parent tree now follows its chain
  always, which reads nothing more.
- **Left.** [#1014] (M07): a signature field reached only by an action's `/Fields`, or above a widget written direct, is
  copied with its value; [#925]'s remainder, a direct kid that inherits `/FT /Sig` and holds a direct value.

## 2026-12-16 — M06 debts of the tool, the repair and a flaky test ([#895], [#967], [#952], [#963], [#1013])
- **[#895].** `IPdfRepairer.Apply(plan, path)` said the path may be the document's own file, which the save it writes
  through refuses: the document holds it open until disposed. The documentation now says it must not be; `Apply`
  cannot dispose a document its caller owns, so the behavior stays. `RepairTests` holds the refusal.
- **[#967].** `adpdf merge --json` left out the report's diagnostics. They are added within `adpdf-merge-1.json`, beside
  `report` as `pages` and `attachments` lay theirs out, in `PdfOperationReport.WriteTo`'s shape, with
  `suppressedDiagnostics`; the text counts their codes after the entries'. A `-2` schema writing `report` through
  `WriteTo` was rejected: it breaks version 1 for a layout unlike the other verbs'. The tests hold the tool's JSON to
  `ToJson` as compact text, so that the order of members counts.
- **[#952].** The holder test compared allocations of two walks of about 54 MB, within 800 KB over 50 holders. Measured:
  alone and beside the issue's ten classes the values are stable; under a small gen0 budget every measure is paused and
  single measures of the same work vary by up to 1.2 MB, which the least of paused measures does not remove. It now
  counts the bytes the walk reads — 26 and 27 KB a holder at 16 and 64 steps, the same on every run —, between one read
  window and sixteen.
- **Review of these three** (ADR 54, one round, two lenses): no blocker nor major; the nits fixed. A mutant dropping
  #315's kept outcomes survives the holder test, old measure and new, the nests' links of #181 keeping that shape flat
  alone; `ObjectRuleTests` kills it.
- **[#963].** The maintainer chose to write `merge --plan` now and to move what `info` lacks to the milestones whose
  read APIs it waits on: the outline to M07 ([#1001]), the conformance claims to M15 ([#1002]), the form fields to M16
  ([#1003]). The plan, `adpdf-merge-plan-1.json`, names each member as `PdfAssemblyOptions` and
  `PdfAssemblyPartOptions` name their properties, in camel case; it gives the parts with theirs, or the options alone.
  A member it does not name is refused rather than ignored, so a misspelled policy is never dropped; it is read whole,
  1 MB at most — a pipe a chunk at a time —, eight levels deep, a member given twice refused, UTF-8 with or without
  a byte order mark. `ToolMergePlanTests` holds a plan's output to the assembler's, byte for byte, and each policy's
  schema name to its value. **Review**, five rounds, the fifth with no blocker nor major: two crashes — explicit labels
  past the last page, which the assembler refuses only as it writes, and a string escaping a lone surrogate, which JSON
  reads only as text —, a piped plan finding its parts from `/dev/fd`, and, older, an empty argument or `-o /` crashing
  every verb that writes since [#947]: the parser refuses an empty value but free text's (`--description`). **Mutation**
  over the plan's and the parser's defenses: 38 mutants, three survivors each killed by a test added.
- **[#1013]**, added by the maintainer during the batch: `info` printed an encrypted file's `/Info` strings, ciphertext,
  as its title and producer. It withholds them now, as it does the pages and files.
## 2026-12-16 — M06's page debts ([#935], [#936], [#937], [#984])
- **Labels numbered before the edit** ([#935]). `RemoveAt`, `Move` and `InsertBlank` plan the label tree they write
  back (`PageLabelEditor.Prepare`, a dry run that counts the objects it needs) and take every number, all or none
  (`PdfDocument.NumberObjects`), before the page tree changes: no number left, or the scan for the numbers the file names
  cut by its guard, refuses the edit with nothing changed. A removal whose cleanup throws on a guard under
  `ThrowOnLimit` still removes the pages' objects and writes their labels back, in a `finally`.
- **Shared `/Annots` once** ([#936]). `PageReferenceCleaner` reads an indirect array once, where its chain of references
  ends (`ChainEnds`), and edits it there — a chain used to be left unedited while its link was reported removed —; a
  link is judged once by its chain end, a widget once by its reference.
- **Inherited values kept** ([#937]). `PageList` keeps, for each inheritable key, the values the nodes above the page
  made last gave, let go of once the pages made in order are past their node (the walk now notes where each node's
  subtree ends): a node whose `/Kids` names every page is read once, however its pages and the nodes it lists take
  turns. A key keeps a quarter of the reader's cache at most, the values nearest the root let go of first, half at a
  time: past that, a known gap, a path reads its upper nodes again once for every half of that count it passes.
- **Lists read through a cut** ([#984]). A page list walked while the walks' guard cut a read serves that walk alone,
  and a value read through a cut is not kept; `_version` is set once the walk returns.
- **Review** (ADR 54, three rounds). Round 1 (four lenses): a blocker — a one-value memo beaten by pages that alternate
  with nodes giving their own —, two minors — a widget keyed by number skipped behind a stale generation, numbers left
  unused when a guard stopped the cleanup —, nits. Round 2: a blocker — values of nodes from earlier subtrees piled up
  to the bound and pushed the root's out —, nits on the exception texts. Round 3: none above a nit. Declined: building
  the label tree twice in the dry run, which counting with the same builder keeps exact.
- **Mutation** (ADR 53): 38 mutants over the cut checks, the memo's hit, trim and bound, the subtree ends, the numbering,
  the plan's count, the removal's `finally` and the annotation sets. Four survived: three killed by tests added — a
  subtree's end one past its last node, an annotation judged again for each array naming it, a widget met again —, one
  classed equivalent, checked by a second agent: `Recall` letting go of what `TryRecall` just let go of for its node.
- **Tests.** `PageTests`, `PageEditTests`, `PageLabelEditTests`, `CatalogAssemblyTests`, `DanglingNumberTests`,
  `NamedNumberBoundTests`.
- **Left.** [#1000], a cache keyed by the change count that a restored mark can meet again (found reading, not
  reproduced).
## 2026-12-16 — M06 debt #972: the outline and the structure's trees written in steps ([#972])
- **Found** (#972, in #971's review). Under `WriteAsync`, two merges wrote a large tree in one step, which the deferred
  writer held whole before its next flush: a part's outline (`DestinationsMerge.Collect`, 514 KB for 10,982 bookmarks)
  and the output's parent tree and identifier tree (`StructureMerge.Write`, 449 KB on one corpus file).
- **Done.** `CatalogMerge` gains `Collecting` and `Writing`, stepped forms of `Collect` and `Write` that run them in one
  step by default; `CatalogAssembly` walks their steps, where the writer settles and flushes. `DestinationsMerge`
  collects through `Collecting`, `OutlineAssembly.Write` yielding every 64 items (`ItemsAStep`). `StructureMerge` writes
  through `Writing`: `NumberTree.Build` and `NameTreeWriter.Writing` yield after each node placed, their one-step forms
  draining the same steps, so both writes give the same bytes.
- **Tests.** Two asynchronous writes in `StructureMergeTests`, each failing before: 8,000 bookmarks (883 KB in one
  write before), and 3,000 pages of eight identified spans (720 KB before); each now under three buffers, and equal
  to the synchronous write's bytes.
## 2026-12-16 — M06 debts #977 and #976: a document given as several parts, read once ([#977], [#976])
- **Found** (#977 while paying #944, #976 in #975's review). A document given as P parts still paid P times over its N
  pages: the copy built the set of its pages and page tree nodes per part, the form merge read its field tree's
  exclusions and every page's annotations per part, and later parts reported the field removed or the open action
  left out that another part of the same document kept.
- **Done.** `PageAssemblyWriter.Sets` builds the page and node sets once per document, at its first part, and lets them
  go at its last. `AcroFormMerge` shares per document what is no field (`FormFieldTree.Excluded`), the pages' indexes
  and where the annotations lie (`Placements`, each `/Annots` array read once); each part still walks its own field
  tree, the kept marks being its own. A field no part of the document keeps is reported removed once, at its first part;
  a non-dictionary `/AcroForm` and the open action left out are reported once too. Repairs of the tree stay per part.
- **The shared outline.** An item goes to the part holding the first copy of its page, whatever that part's `Outline`
  option, the walk running regardless; the guide says to order the parts so the wanted one copies the page first.
- **Measured.** Six hundred one-page parts of a 600-page document allocate 4.3 MB where 150 allocate 1.08 MB (8.1 MB
  and 120 MB before); with a form on every page, the ratio stays under the test's six. Tests hold both ratios.
## 2026-12-16 — M06 debt #983: the assembly report's counts and the plan's fingerprint ([#983])
- **Found** (#983, in #982's review): minors left. The writer's own suppressed diagnostics were not counted; the same
  file or stream given as several parts reported its diagnostics under each of them; the plan kept each file's `/ID` in
  full hex; an assembler with other `ReaderOptions` than the analyzing one could read a part differently and disagree on
  its fingerprint.
- **Done.** `PdfOperationReport.SuppressedCount` adds the writer's. A file or a stream given as several parts shares one
  record of its readings, kept with the first part's and reported once under it, as a held document already was. The
  fingerprint keeps a SHA-256 of the `/ID` entries, cut to 128 bits, each entry's length hashed before its bytes. The
  plan holds the reader options it was analyzed under, and the write opens its file and stream parts under them.
- **Kept.** A part read again takes the most one of its readings did not keep: readings repeat each other's repairs, so
  a sum would count them again; the report's documentation calls it a lower bound.
- **A test moved.** The test of a cut in a reopened part's collection relied on a writing assembler with other options;
  it now cuts a catalog entry no merge owns, read in the copy's walk alone.
## 2026-12-16 — M06 debt #815: the tables a rebuild's scan found, read again ([#815])

- **Found** (#815, in #814's review). Where the chain gave no index, the rebuild read again only the cross-reference
  streams its scan found for what later updates deleted: the scan did not note where a classic table starts, so a
  table's free rows freed nothing, and an object a later table deleted was served as its last definition.
- **Done.** The scan notes each table's `xref` keyword in a rebuild too, as the memo already told it — a token a load
  lexes, outside an attached file's data — and keeps the newest `MaxXRefSectionCount` and one more, twice as many at
  most, the older let go in halves (`ScannedTrailers.Tables`): 32 KB at most at the default bound, however many keywords.
  `FreeWhatLaterSectionsFreed` reads tables and streams together, newest first in the order of the file, under the same
  section count, each table up to the newer section at most; a word after `xref` is no table (`TableRead.NoTable`). A
  scanned table frees only where the chain would mark nothing: every row in its 20 bytes, none in use past generation
  65,535 (`RowSink.JudgesRowForm`, sharing the chain's `FormOf`), its `trailer` keyword followed by a dictionary with no
  `/XRefStm`, read within `MaxTrailerLength`, and no trailer of the file hybrid. A table or a trailer a guard cuts is
  reported (`limit.xref-section-length`, `limit.trailer`) and ends the reading.
- **The orphan rule.** `FreeingIncomplete` now also says when a deletion was withheld, and, without the chain, when a
  section does not read whole or a `trailer` keyword ends no table read whole — past one revision only, a hybrid file's
  streams counted with its tables and a linearized file's first-page section with its main one. The rule relies on it
  alone: on the damaged corpus (198 files, 13 damages) it now judges 447 openings where it stayed silent, and is silent
  in 20 where it judged, files of two revisions cut in the update's table; no finding of main's is lost.
- **Cost.** A rebuild's scan sweeps ahead to each `xref` keyword as the memo's scan did: one hostile test's bound moved
  from 6 to 7 times the file (`HostileInputTests`, a 1 MB comment). Tables taken in raw data shared their rows and
  lexed them once each (11 s for 2 MB); bounded by the newer section, that shape reads the file about four times.
- **Review** (ADR 54, three rounds). Round 1: a blocker (that quadratic lexing), a major (a single-revision file cut
  in its table silenced the rule), minors and nits. Round 2: a major (linearized and hybrid files counted as two
  revisions), a minor (stray words after `xref`). Round 3: no blocker nor major, three nits — the token after
  `/Linearized` now takes its turn in the walk, and two shapes got their tests; a lone stream a later table names by
  `/XRefStm`, which no writer is known to write, stays one revision. Declined: counting a free row under another
  generation as a withheld deletion silenced 113 damaged openings of real hybrid files.
- **Mutation** (ADR 53): 131 mutants over the kept tables, the scan's notes, the reading, the trailer's soundness, the
  count of revisions and the stray words. 31 survived: 20 killed by tests added (the memo's and an attached file's
  tables, a table at the file's first byte, the linearization walk's edges, a table cut by its newer section), 3 by a
  trailer the newer section closes off exactly at `MaxTrailerLength`, no longer reported as the guard's, and 8 classed
  equivalent, checked by a second agent. That agent found the chain's sections read again, and a cut table matched, as
  many bytes off as precede the header — the first a slip older than this change —: both now take the section's offset
  as the position it is.
- **Tests.** `RebuiltFreeRowsTests`, `RevisionDefinitionTests`, `PageTreeRuleTests`, `HostileInputTests`;
  `RevisionHistoryTests`' throwing case now ends the free-row reading early.
- **Left.** [#993], a free row under another generation than the definition's and an update cut before its table.

## 2026-12-16 — A save that writes no page says so ([#869])

- **Found** (#869, while paying #865). `pdfmaker707-word-va-esig-developer-guide-zeroed-block.pdf` loses its page tree's
  root and nodes to the zeroed block; a repair gathers the 49 pages under a new root, but a plain save writes what the
  reader reads, a catalog whose `/Pages` names nothing, and three referee tests skipped the file.
- **Decided** (Clément, 2026-12-16): report and require a repair, rather than serve the pages a repair would gather or
  refuse the save. M05 made repair explicit (`IPdfRepairer`).
- **Done.** A full rewrite and an incremental update report `write.pages-lost` (a warning) where the catalog's `/Pages`
  names no page tree — no entry, an object the index lost, or no dictionary. The manifest marks the file `pagesLost`
  instead of unsupported, and the three referee tests hold its saves to the loss: the code reported, and no page
  poppler finds. Mutation: the two calls and the condition, each killed.

## 2026-12-16 — M06's documentation pages ([#989])

- **Found** (#989, before the review #892). The milestone's list named a tutorial and an explanation the site did not
  have, and a guide under another name than the one it has; the introduction still called assembly and the tool ahead.
- **Done.** `tutorials/first-case-file.md`: two received documents made one case file, a bookmark for each, every page
  keeping its label, checked by opening what was written. Its program is `samples/FirstCaseFile`; its two inputs,
  `contract.pdf` (labels `i`, `1` to `3`, three bookmarks) and `annex.pdf` (`A-1`, `A-2`), are written by
  `received.py` with ReportLab 5.0.1, the corpus build's pin, in its invariant mode, so that a rebuild gives the same
  bytes. The library has no outline API yet ([#963], M07): the tutorial walks `/First` and `/Next` of the document it
  wrote, and says so. `dotnet run` runs in the sample's folder (`RunWorkingDirectory`), and the case file it writes there
  is ignored by git.
- **Tests.** `FirstStepsTutorialTests` became `TutorialTests`, which both tutorials' classes derive from: a tutorial's
  name, its sample's and the files its reader saves, copied into a folder of the test's own where the sample runs. A
  block changed in the tutorial alone, or an output, fails both facts.
- **Explained.** `concepts/merge-fidelity.md`: carried or reported, never silent; what travels with a page; the
  catalog's policies by kind — rebuilt, merged by name and renamed, unioned, the base's, left out —; forms; conformance
  claims; signed and certified parts; the structure; what M07, M09, M11, M16, M23 and M26 add.
- **Aligned.** The milestone's list names `guides/assemble-documents.md`; the introduction and `architecture.md`
  (section 3.3, copying between documents, and the tool) say what M06 built. `releasing.md` and `corpus.md` already
  did. The feature tables, generated from `docs/features/`, stay as they were: `FeatureTablesTests` lets an M06 feature
  be available only once `roadmap.md` marks M06 begun, and it still marks it to do.
- **Note.** Preview 1110, the latest on nuget.org, predates `PdfAssemblyPartOptions.Title` ([#965]): the tutorial
  compiles against the package from the next weekly preview on.
- **Left.** No new debt.

## 2026-12-16 — M06 slice 11 closed ([#890], [#985])

- **Found** (#985, the review of #934's change). The inspection `PdfAssembler.Analyze` runs on each part took the
  part's version need with no check of the walk's cuts; a part opened again for each pass does not take it again, so a
  cut read there alone could write a header version below what the written `/Extensions` ask.
- **Done.** `PageAssemblyWriter.Inspect` refuses a cut read before its walk ends (`limit.object-stream-decodes`), at
  the analysis, before a byte is written. The test of a cut in the collection now takes its plan from an assembler
  whose reads are not cut.
- **State.** The remote rows passed on a green `Remote corpus` run of `main` (2026-12-16); the M06 row on the acceptance
  conditions is ticked. Every pull request of the slice is merged: #940, #965, #968, #970, #971, #973, #975, #978,
  #979, #981, #982, #986, #987. Slice 11 is closed; what is left of M06 is its debt and its review (#892).

## 2026-12-16 — M06 slice 11: the join of form fields ([#929])

- **Found** (#929, written when slice 6 kept `Join` internal). A kid a join moved under an earlier part's group lost
  what it inherited from its own group (`/FT`, `/Ff`, `/V`, `/DV`, `/MaxLen`, `/DA`, `/Q`); a third part matched only the
  earlier group's own kids, not those a second part gave it; a join compared every kid with every kid and tested a
  field for being terminal again each time; a widget joined kept the field triggers of its `/AA`; a join or a refusal
  acted on every name of one first piece, beyond what the milestone's rule says collides.
- **Done.** `AcroFormMerge.Join` matches through a table of each group's named kids, built once, fed by the joins
  that put kids under it, and keyed again by the string that holds a name (`KidTable`); it caches the terminal test on
  `FormField` and checks the token for each root, pair and kid. What a kid inherited is resolved in its own tree, each
  node once (`Chain`), and written where the new parent resolves another, onto the field a later join parts too: a
  shared `/DA` rewritten once, a value carried once, two values compared up to 64 bytes, a longer one, an array or a
  dictionary alike only to itself and written once. A joined widget loses `/K`, `/F`, `/V`, `/C`, keeps the `/DA` and
  `/Q` it resolved, and `assembly.field-joined` says the triggers were lost; actions are parted once for each object
  (`Triggers`), the field's half written only where a field keeps it. `NameSet` answers the exact rule where a join or
  a refusal asks it: each start of a name looked up by a rolling hash (a base of 61 bits drawn at random once a
  process, a character counting one more than its code), the names it starts by one search of the dotted names in
  ordinal order.
- **Measured.** Each budget test takes under a second; on the code before its fix, 16 to 17 s of CPU (long shared
  names, many dotted names, values inherited alike) or 20 to 40 MB written from inputs of 1 MB (a shared `/DA`, `/V` or
  `/AA` copied for each kid). Leading NULs in names: 2.3 s against 0.3 s before the fix (`NameStarts`, timing).
- **Review** (three rounds). Round 1: five blockers, each an amplification on a hand-made input (a shared `/AA`, `/V`
  or `/DA` written per kid, a long `/T` hashed per kid, dotted names tested in names × names) and one minor (a name
  and a slash counted as starting it). Round 2: two blockers (leading NULs hashed as nothing; values compared pair by
  pair, K² × size) and two nits (the lost field triggers written unreferenced; a field read as no dictionary refused as
  a cast). Round 3: one nit, a test.
- **Mutation.** 42 mutants: 29 killed, 9 killed by tests written for them (the token's checks, the terminal test's
  cache and its kept kids, the kid table's cache, the chain's memo, a field's half of an `/AA` written once), 3
  equivalent, which a second agent confirmed. One is out of the catalog: it drops the check of a hash hit's text, the
  rule's exactness rather than a defense, and no names a test can build tell it apart. That agent found the base drawn
  from `HashCode`'s seed, of 32 bits, which a file could aim names at: it is now drawn from the system's source.
- **Left.** No new debt.

## 2026-12-16 — M06 debt #934: a walk cut during the catalog's merges refuses the assembly ([#934])

- **Done.** The catalog's merges read each part outside its copier, which alone refused the save at a read the walk's
  guard cut (`MaxObjectStreamDecodePasses`): a merge reading in `Analyze`, before any copier, or in `Collect`, after the
  copier's last read, went on with null where the file holds an object. `CatalogAssembly` now refuses the save after each
  part's analysis, preparation and collection once a read was cut since the part's walk began, by a merge or before it.
- **Baseline.** `PdfFileReader.WalkCutsAtBegin`: the cuts counted when the outermost walk in progress began, so that
  work running within a walk it did not begin compares against the walk's own start; a part opened again for each pass
  has a walk, and a baseline, for each. `Write` and `Finish` read no part: each is released first.
- **Tests.** `CatalogAssemblyTests`: a merge reading two object streams of 17 MB in turn, past what their first
  decodings weighed, is refused in each phase; so are the table's `PageLabelsMerge`, through `Extract` and through
  `PdfAssembler` with a part opened again, whose analysis walk alone reads the labels, `ExtensionsMerge` collecting such
  a part, and a cut in the reads `Extract` makes before the merges; a cut counted by an earlier walk refuses no later
  save; a walk begun within another counts from the outermost's start. The refusals fail on the code before the change.
- **Mutation.** 8 mutants, all killed: the preparation's check, which a second agent showed is not redundant (a page of
  direct values reads nothing through the copier, so the part's pages were copied and reported before the collection's
  check), is held by the save stopping in the phase whose read was cut.
- **Debt.** [#984] (a page list walked past a cut is kept for a later save, which writes those pages blank), [#985]
  (the assembly's inspection takes a part's version need with no cut check). `Pages.Extract` and `IPdfAssembler.Write`
  now document the refusal.

## 2026-12-15 — M06 slice 11: a plan held to what it analyzed ([#966], [#969])

- **Found.** A plan trusted its parts between `Analyze` and `Write`: a file rewritten with as many pages, or a document
  edited, was written from what the analysis found of another; a plan analyzed under `PdfCertifiedPartPolicy.Insist`
  was written by an assembler that refuses certified parts. The report missed what the analysis raised for a document
  given, and said nothing of a part whose reading raised past its record's capacity (`IsEmpty` with a thousand repairs).
- **Done.** The plan keeps, for each part, what its analysis read (`PdfAssemblyPlan.Analyzed`): for a file or a stream,
  its fingerprint — length, last `startxref`, trailer `/ID` — and the diagnostics its reading raised; for a document
  held, where its diagnostics stood and the version of its edits (`ChangeVersion`, as a repair plan does, ADR 62). A
  part opened again whose fingerprint differs, or a document edited since, is refused as a changed part. The writing
  assembler's policies apply again to the plan's signatures (`PartSignaturePolicy.Of`), before the header. A diagnostic
  a reading raises again is kept once, as many times as one reading raised it, where a set kept it once.
  `PdfOperationReport.SuppressedCount` (public, in its JSON as `suppressed`) counts what the parts' records counted
  without keeping; `IsEmpty` asks it to be 0. `Write` says a failed write leaves a partial output.
- **Tests.** Analysis diagnostics carried for a document and a stream; a record of no capacity reported as suppressed;
  a file grown by a comment refused; a document edited refused; a certified part analyzed by an insisting assembler
  refused by a refusing one, nothing written. The tests that changed a part under the plan now keep its length, so
  each still reaches the check it holds.
- **Left.** [#929] and [#934], in a parallel thread, block [#890] with the remote rows.

## 2026-12-15 — M06 slice 11: a document's structure tree read once ([#944])

- **Found.** A document given as many parts walked its whole structure tree once per part, twice: which elements
  live, then writing them. Six hundred one-page parts of a tagged 600-page document took 43.7 s, 300 took 2.1 s.
- **Done.** `StructureIndex` walks a document's tree once per assembly — built by its first tagged part, shared by
  those after through `CatalogSource.Origin` ([#926]), let go by `StructureMerge.Release` after its last. It keeps
  numbers only: each element entered, in that order, its first parent and its place among that parent's kids; each
  piece of content with its page; the elements that list nothing; the parent tree's first entry for each key. Each
  part (`StructurePart`) takes the content on its own pages, climbs to the elements above, groups them by parent in
  the index's order and writes them, reading each from its own instance of the document; the parent tree it writes
  holds the keys its copy met. The copier leaves out what the walk entered and the part does not keep
  (`PdfObjectCopier.UseExclusion`, replacing `Exclude`).
- **Measured.** 600 parts: 0.2 s. `StructureAssemblyBenchmarks` (short job, nested against dropped): 150 parts 16 and
  6 ms, 300 39 and 24, 600 207 and 90, 1,200 827 and 427. Past the reader's cache (8,192 objects) a structure
  element is parsed again when copied, which makes the step from 300 to 600; the structure's own phases grow 2.2
  times from 1,200 to 2,400 parts. A part whose page the document's top element lists rereads that element's kids
  once the cache let it go: about once in 120 parts.
- **Tests.** Each shape a document can give — elements over two pages, an element the parent tree alone names, content
  on what is no page — written alike for the same instance and for three instances, under `Nest` and `Keep`; three
  hundred one-page parts read the watched structure fewer than four times (600 before); veraPDF and pikepdf (run
  locally) over the tagged volume given a page a part.
- **Review** (two rounds). A blocker: a part's walk read a parent's array of kids again for each kid written directly,
  once the cache let it go (81 reads for 40 sections under a cache of 64); the kids are now held on the path. Minors
  fixed: an object the tree names again — an element, content, an annotation, what a `/Pg` names — read once; a
  parent-tree array keyed by the number its entry names; a document changed between openings refused as such; the
  write's last copier no longer keeps the index (CI's memory budget caught it). Mutation: 57 mutants, the survivors
  killed by eight tests, two equivalent; the check of the candidates the parent tree names now comes after the
  visited test, and `Release` lost a guard that only told an ill-behaved source apart.
- **Left.** [#977]: `Drop` grows with parts × pages, each part listing every page of its document.

## 2026-12-15 — M06 slice 11, sixth pull request: a document given as several parts ([#926])

- **Done.** Parts that name one document — the same instance, file path or stream factory — are one document given in
  pieces: each part carries the first part of its document (`CatalogSource.Origin`, `CatalogLayout`). Its named
  destinations and its outline are read once, through that part, and land on the first copy any part makes of their
  page; one is reported left out only where no part copies its page. The document's parts share one map of its pages and
  names (`DestinationMap.Document`), and a copier writes a reference to a page another part of its document copies as
  that copy (`PdfObjectCopier.Elsewhere`), so a link between two parts of one document lands.
- **Tests.** Two parts of one document keeping what either copies; three hundred single-page parts of a document of
  three thousand named destinations, its `/Dests` or name-tree leaf read once under a 64-object cache; one file or stream
  given twice through `PdfAssembler`, and two factories counted as two documents.
- **Left.** [#944], the structure tree read once per document, in a parallel thread on the same seam.

## 2026-12-15 — M06 slice 11, the acceptance rows left ([#890], [#973])

- **Rows written.** `CorpusAssemblyTests`: `Extracted_pages_keep_what_they_inherited` (five documents, each page
  extracted alone, the last moved first, the first turned, saved both ways),
  `Extracting_and_rejoining_every_page_changes_nothing_visible` (every committed document, each page extracted alone
  then joined back, one part a page),
  `Annotations_keep_their_popups_and_active_content_is_carried`, `Only_the_latest_revision_is_carried`, and the two
  remote rows, `Extracting_from_the_largest_document_holds_its_budget` (timing collection) and
  `Hostile_field_trees_end_in_a_report`. `CorpusToolTests.Info_matches_the_manifest` (renamed) and
  `Merge_matches_the_api`; `compare-tool.sh` holds the AOT binary's merge to the .NET tool's.
- **Referees.** `InheritedPageRefereeTests` (pikepdf's page list, a new `pages-of` command, one run for every edit;
  added to `PYTHON_CLASSES`), `PageCopyRefereeTests` judging the one-by-one round trip as it judged the halves, and
  `LatestRevisionRefereeTests` (pdftotext shows no line only an earlier revision shows).
- **Three rows proved the library short, fixed.** A popup lost its `/Parent`, as every copied object does: now kept
  where its markup was given its number by then, which the copier looks up as it writes the popup, reading nothing.
  Rich media went unreported: the copier counts the `/Screen`, `/Movie`, `/Sound`, `/RichMedia` and `/3D` annotations
  it writes, reported as `assembly.active-content-carried`. A widget that is its own parent was rewritten silently:
  `FormFieldTree` counts every link it repairs, reported under the new `assembly.field-tree-repaired`. A first version
  read each page's annotations again for the first two: `HostileDestinationTests` caught the reads of a large shared
  object, and the cancellation it delayed.
- **Measured.** The United States Code's Title 42: the retained heap stands 11.6 MB above its start for four, twenty
  or two hundred pages, bound at 24 MB. A comparison of two such measures is not asserted: the shared pools let go of
  memory at any time, which can only lower a measure (#307). Extracting the journal's 1,000 pages one by one and
  joining them takes 2 s; the remote documents are left out of that row, the nightly job's 80 minutes being kept.
- **Mutation (ADR 53).** 18 mutants over the repair counts, the popup's parent and the multimedia count: all killed,
  one by a caller's edit setting a topmost field's `/Parent` to null, which no file carries (the parser drops it).
- **Paid on the way, [#948].** The rebuild over 2,200,000 repeated headers went over its 10 s of processor time twice
  on this pull request's runs (10.2 and 12.3 s): the collections the rest of the suite causes ran on its thread. It
  runs in the timing collection now, alone, under the same budget.
- **Left.** A popup written before its markup — its markup on a later page only — keeps no `/Parent` ([#974], M11).

## 2026-12-15 — M06 slice 11, fifth pull request: `WriteAsync` ([#890])

- **Done.** `IPdfAssembler.WriteAsync`, refused at the call as `Write` is, the same bytes and report. The writer is
  deferred; the copier no longer writes a stream's data where it meets the stream but queues it, and the writer settles
  the queue — each stream's data a piece at a time, then what its dictionary leads to — after a part's preparation,
  after each page and after its catalog, in both writes: the synchronous write's object order changed with it. An
  attached signed original goes to the stream a buffer at a time. Merges let go of a part after the last settle.
- **Review.** One major: the deferred buffer held a part's whole structure, then the whole output catalog (2.4 MB in one
  write for a tagged Word export). The catalog's merges now take steps — a merge's collection, each structure element,
  each parent-tree entry, each page-tree node, each merge's writing — where the writer settles and flushes; the same
  steps in both writes. The largest write of that export is one object, 220 KB. A stream the structure alone leads to
  is settled before the parent tree is read, so the forms it draws keep their keys.
- **Tests.** Nine acceptance merges written by both give the same bytes and entries to a stream that takes only
  asynchronous writes, its largest write within three buffers; refusals at the call, a part changed under the plan, a
  cancellation before the start. `HostileDestinationTests`' canceled extract now stops at the stream's copy, which
  comes after the part's names.

## 2026-12-15 — M06 slice 11, fourth pull request: the memory budget and determinism ([#890])

- **Found.** The memory test showed one hundred documents leaving 65 KB each held after the write: a part's
  destination map kept its reader, page list and copier once the part was copied, and the writer kept each closed
  part's document in its sources. The map now lets go once the part's copier wrote its last object (a merge phase,
  `Release`, after `Complete`: the review found a first version letting go at the end of its own `Collect`, which the
  merges after it still write through), or after the analysis of a part opened again; a closed part's source holds no
  document. A part left 13.5 KB held, the plan's metadata.
- **Tests.** `CorpusAssemblyTests.Budgets` (timing collection): 10, 50, 100 committed documents, checkpoints at every
  tenth of the output, peak under 10 MB (4.6 MB measured), 20 KB a document held at the end.
  `Assembly_is_deterministic`: nine merges of the acceptance table, each written twice by two assemblers, same bytes.
- **Benchmarks.** `AssemblyBenchmarks`: merging held documents against files opened again for each pass (2.5 times
  the time, the price of one part at a time), and twenty pages of the journal extracted.
- **Left.** `WriteAsync`, the read caches ([#926], [#944]); the acceptance rows without a test go to a parallel
  thread.

## 2026-12-15 — M06 slice 11, third pull request: the report's diagnostics and JSON ([#890])

- **Done.** `PdfOperationReport` carries `Diagnostics` (`PdfOperationDiagnostic`: a `PdfDiagnostic` and the part whose
  reading raised it), as M06's assembly API asks: "a reader diagnostic raised while a part is read is carried into the
  report under that part". `PdfAssembler.Write` takes each document's diagnostics from where they stood when it took the
  part (none for a part it opens), a document given as several parts once, under the first; then the writer's — the
  version raised, which the report lost until now. `IsEmpty` now means no entry and no diagnostic.
- **JSON**: `WriteTo(Utf8JsonWriter)` and `ToJson()` write `{ entries, diagnostics }` in the order met, the tool's
  entry shape, severities in camel case; no dependency, `System.Text.Json`'s writer being the runtime's.
- **One part open at a time** (Clément chose it on a card, 2026-12-15, over keeping every part open with its cache
  emptied, or as is; measured on 100 corpus documents: ~15 MB held open, ~1.3 ms an open). `PageAssemblyWriter.Part`
  takes an opener: the writer opens such a part for the merges' analysis and closes it, then again for its copy; a
  document the caller gives is held throughout. An audit found what kept a part's objects across phases:
  `AcroFormMerge` keeps the form's flags and reads `/AcroForm` again, `AttachmentsMerge` and `DestinationsMerge` read
  their trees' values again, `DestinationMap.Rebind` takes the new reader and page list, `PartSignaturePolicy` keys by
  the part's identity, and the plan finds the signatures (refusing there, before a byte) and each part's
  `VersionNeed`. Parts opened again write the same bytes as parts held (`CorpusAssemblyTests`, four sets). The diagnostics
  of a part opened again are kept from each pass, once each. `adpdf merge` maps a refusal from the plan to its exit code.
- **Review** (one round, no blocker, no major): a single part's diagnostics carry part 0; docs tightened. Debt: [#966]
  (what `Analyze` raised for a `FromDocument` part, and a record at capacity) and [#967] (`adpdf merge --json` leaves the
  diagnostics out). No mutation: the pull request adds no defense against a file.

## 2026-12-14 — M06 slice 11, second pull request: the assembly's options ([#890], [#962])

- **Done.** The policies slices 4 to 10 left internal become `PdfAssemblyOptions`' and `PdfAssemblyPartOptions`'
  members, which `PdfAssembler` turns into the catalog merges' settings: `PageLabels`, `FieldCollisions` (the policy made
  public), `Structure`, `SignedParts`, `CertifiedParts` (`Insist` too when `SaveOptions.AllowInvalidatingSignatures`),
  `PageMode`, `PageLayout`, `ViewerPreferences`; a part's `Title`, `Outline` (`PdfOutlinePlacement`, moved to the
  abstractions and made public), `LabelPrefix` and `FieldGroupName`.
- **Defaults for a case file**: it opens on its bookmarks (`PageMode.UseOutlines`) and shows its title
  (`DisplayDocTitle`), as slice 7 asked; null keeps the first part's. A part's outline nests under a bookmark of its
  title; a part with no title keeps its outline at the top level, having no bookmark to go under.
- **The part's title** is the `/T` of the `Part` element its structure goes under (slice 9's hook).
- **[#962]**: `CatalogAssembly.Collect` skips `/Version` as it skips `/Type` and `/Pages`: the writer honors it and the
  report names the part that raised the version, so it is no longer reported dropped.
- **Checks as set**: every policy outside its enum, a null label plan and a value object's default (`PageMode`,
  `PageLayout`, whose `Value` is empty) throw from the setter, naming the property.
- **Next**: one part open at a time while writing, per-part reader diagnostics, `WriteAsync`, the report's JSON, the
  per-document read caches ([#926], [#944]), then the benchmarks, the memory test and the acceptance table.
## 2026-12-14 — M06 slice 12 closed: `adpdf info` reads what M06 delivered ([#891])

- **Done.** `info` gives the page count, the `/PageLabels` ranges (start, style, prefix, first number), the page mode
  and layout as written, and the files carried with how many are associated; text and `adpdf-info-1.json`, members
  added within version 1.
- **Encrypted files.** None of these is given: a page tree in encrypted object streams reads as no page, and labels
  and file names are encrypted strings. M16 brings them.
- **Left as debt** ([#963]): the outline summary, the form fields and the conformance claims, which the library reads
  only internally, and `merge --plan`, which waits for the policies in `PdfAssemblyOptions`. The tool reads through the
  public API only.
- Slice 12 closes with its six verbs merged.

## 2026-12-14 — M06 slice 12: `adpdf attachments` ([#891])

- **Done.** `adpdf attachments FILE list|extract|add|remove` over slice 8's `PdfDocument.Attachments`: `list` numbers
  every file at every level in the collection's order, `extract [N...] -o DIR` writes them out, `add PATH... -o OUT`
  attaches files to the document (`--key`, `--rename`, `--mime`, `--description`, `--relationship`) or to a page
  (`--page`), `remove N... -o OUT` takes them out; edits save as a full rewrite or with `--incremental`, and
  `--allow-invalidating-signatures` as `pages` has it. JSON `adpdf-attachments-1.json`, one schema for the four actions.
- **Numbers, not keys.** A key belongs to the name tree alone; a page's or an annotation's file has none, and two keys
  may name one file. The numbers `list` gives are the one selector every level shares.
- **Hostile names.** `extract` writes under the last segment of the file's name, every character a file system refuses
  replaced, a Windows device name prefixed, cut to 240 bytes in UTF-8; two files of one name get `name~2.ext`; a name the
  directory holds already stops the run before any file is written (exit 7). The JSON gives the name written, not a
  path, so that no output depends on where it ran. A threat-model row holds it.
- **No guess.** The tool sets no media type nor date of its own: `--mime` gives the type, and the same inputs give the
  same bytes.
- **Left for slice 12:** `info`'s M06 members and `merge --plan`,
  which waits for `PdfAssemblyOptions` to carry the policies.

## 2026-12-14 — M06 slice 7, last: `/URI` through a merge ([#886])

- **Done.** `UriMerge`, last of the slice's rows, on slice 4's copy rewriters: the base's `/URI` kept; a later part's
  `/Base`, which the output does not keep, applied to its relative URI actions (`UriBaseRewriter`): each made absolute as
  RFC 3986 5.2 resolves a reference (`UriReference`, dot segments removed, nothing else changed), reported
  `assembly.uri-base-resolved`. A later part with no usable base under the base's has its relative actions counted and
  reported (`assembly.uri-base-changed`); its `/URI` that resolves nothing is dropped and reported. Relative means not
  empty, no scheme, no byte order mark; a base needs a scheme of two characters or more and no control byte or backslash.
- **Corpus.** LibreOffice's exhibits list with relative links (`ExportLinksRelativeFsys`) and its variant given a base
  through pikepdf (`build_corpus.py --links`); `CorpusAssemblyTests` resolves its four relative links after the contract.
- **Review (ADR 54).** Four rounds, the last with no blocker or major. Round 1: output amplification (a long base times
  many links) and a base inherited silently. Round 2: the bound charged what was written, not the work: each resolution
  is now counted before it is made at the most it may write — base, reference and two — within `MaxObjectLength`, past
  which the part's actions are carried as written and `limit.object` reported. Round 3: an indirect `/URI` or `/S` judged
  once a part by number, looked up before reading (the reader's cache trap); a visited set by identity in the walk.
- **Mutation (ADR 53).** 43 mutants: 41 killed, 2 equivalent, checked by a second agent (a dictionary `Add` after a
  missed `TryGetValue`; a loop bound that `Math.Max` clamps). A third claimed equivalent, keeping a large walk's set, was
  refuted: clearing it on every later walk costs the large walk's time each; a test of the walk's memory kills it.
- **Found on main.** Slice 4's `DestinationMap.Walk` had no visited set: a value a caller made hold itself looped until
  `OutOfMemoryException`. `ContainerWalk` now backs both rewriters (identity set, memory let go past 1,024 containers);
  its 12 mutants are all killed, one (a walk the search ends early left unended) by a test written for it.
- **Tests moved.** Two of slice 4's tests used `/URI` as the key no merge carried; every key the table names now has its
  merge but `/Version`, so one checks each key's single owner, the other a form that is no dictionary.

## 2026-12-14 — M06 slice 4: links and bookmarks through a merge ([#883])

- **Done.** `DestinationsMerge`, in the catalog table before the remaining keys: explicit destinations through each part's page
  map (an index made the page it named), the named destinations of every part in one string name tree, a colliding key
  renamed with the smallest free `~n` and what names it following, outlines placed `Keep`, `Nest` or `Drop`, the base's
  open action remapped. A name or page the document written does not hold goes nowhere and is reported: a link is
  removed, an outline item loses its destination (or goes, when nothing below it stays), a go-to's `/D` is null.
- **Seam.** `ICopyRewriter` and `PdfObjectCopier.Rewriters`: a merge rewrites the values a part's copier writes, never
  a shared one; `WriteOnce` queues an object the copier drains. Slice 7's `/URI` base plugs into it.
- **Review (ADR 54).** Seven rounds, the last with no blocker, major or minor; the hostile shapes all hand-made. Round 1: a
  destination naming a page the tree does not list, a name looked up among the other kind's keys as viewers do, and what
  many values share looked up and written once. Round 2: memos keyed by the object a chain of references reaches, a
  `/Dests` value written a level deeper bounded. Rounds 3 to 6 each found one way a large object the reader's cache let
  go of was parsed again for each referrer (20 GB read for an 18 MB file; 104 s for a 38 MB one): the held object read
  before every lookup, a `/D` and an outline `/Count` looked up per referrer, a chain's middle objects followed again,
  and the reader describing a cut chain again for each start. `ReferenceChain` now keeps, per part, the link each
  object read holds: a chain is followed through what was read, a cut one described to the document from those links
  (`IPdfReferenceChainObserver.ChainCut(start, loopsBackTo)`). `HostileDestinationTests` and `ReferenceChainTests` hold
  each shape, counting reads of the large object, each test failing on the code before it.
- **Mutation (ADR 53).** 51 mutants over the defenses: 49 killed, 2 equivalent, checked by a second agent (a record the
  links already give, a bound whose cut copies the same elements). The survivors asked for tests of cancellation among
  thousands of items, links and names and while a name's stream is copied, of memos under a small cache, of page indexes
  out of range and of a destination's bound with a direct stream; an allocation test whose budget sat at the JIT's cold
  cost was made reliable.
- **Acceptance.** `CorpusAssemblyTests` on the three volumes; pikepdf and pdf.js (a `navigation` command added to slice
  7's referee: `getOutline`, `getDestination`, `getPageIndex`) resolve every link and bookmark as we do.
- **Left.** Named destinations held in two text encodings are two keys a viewer reads as one ([#933]); a document given
  as several parts is analyzed per part ([#926]); `GoToR` waits for M07; a reader allocation test that failed now and
  then beside other classes during the mutation runs ([#952]).
- **After slice 9.** `/SD` and `/SE` stay where the structure merge writes their element (`IStructureKeys.Writes`), so
  that they never draw a part's tree in through `/P`, and go where it is dropped, pruned or absent.

## 2026-12-14 — M06 slice 8, after the cards: a stream as content, a file pinned on a page ([#887])

- **Clément's answers.** Both cards answered "both": the callback stays, and a `Stream` joins it; associating a file with an
  existing annotation stays, and pinning one on a page joins it.
- **A stream given.** `PdfAttachmentSpec(string, Stream)` lends it: read from the position it stood at when given,
  behind a view whose disposal leaves it open, sought back there for each read; one that does not seek is read once, a
  second read refused naming the callback, and a disposed stream refused as such. The save path is the callback's.
- **A file pinned.** `Add(page, area, spec)` makes a `FileAttachment` annotation over the area, `/Contents` the
  description or the name, without `/AP` until M11, in the page's own `/Annots` (a shared array is copied). PDF/A asks
  every annotation for an appearance, PDF/UA a place in the structure, PDF 2.0 an appearance for one over an area: such a
  document refuses the pin before anything changes (invariant 7), the message pointing to the page's `/AF`. Listed at the
  page's level, not associated; `Replace` updates `/Contents` where it held the old file's text, never an author's;
  `Remove` takes the annotation away. pikepdf and pdfdetach read a file pinned from a stream back byte for byte.
- **Review** (ADR 54): round 1, one major (the pin on PDF 2.0) and minors fixed; round 2, no blocker nor major, its minors
  fixed. No mutation: no defense against a file's input was added. Debts: [#956] (a save raising the output to 2.0 after
  a pin), [#957] (an attachment on a PDF/A-1 or PDF/A-2 document, unreported), [#958] (an incremental save writes a file
  added and removed), [#959] (a pin on a tagged document stays outside its structure).

## 2026-12-14 — M06 slice 5: page labels ([#884])

- **Done.** `PdfDocument.Pages.Labels` reads the catalog's `/PageLabels` number tree into `PdfPageLabels`: ranges of
  `PdfPageLabelRange` (first page, `PdfPageLabelStyle`, prefix, start), and `GetLabel(page)` formats a page's label as
  ISO 32000-1 12.4.2 says — letters past Z doubling, roman numerals past 3,999 repeating M as pdf.js writes them.
- **Read.** The tree's walk (`NumberTree`, shared with slice 9) keeps an explicit stack and enters each object once — a
  node, an array of kids or entries —, by the object its reference chain ends at; a prefix is decoded once for each object
  it is read from, its ranges sharing the text; a key outside the pages is passed over, the last value for a key wins, a value that is no
  dictionary or names no style labels its pages with no number, a `/St` below 1 counts from 1; a tree without key 0
  leaves the pages before its first key unlabeled. A label longer than the new guard `MaxPageLabelLength` (4,096
  characters, `limit.page-label`) is cut there, the first range reaching it reported.
- **Edits.** `RemoveAt`, `Move` and `InsertBlank` keep each page's label with the page: the ranges are rebuilt from the
  labels in their new order (a run of pages continuing one another stays one range), an inserted page continues the
  label before it, the first page inserted gets none. A tree left labeling no page is removed; a catalog an edit could not
  write the labels back in refuses the edit before any change. Edits and merges carry ranges unweighed by the guard,
  compare prefixes by instance, and write a long prefix several ranges give once. `Extract` keeps the pages' labels.
- **Merged.** `PageLabelsMerge`, after `ExtensionsMerge` in `CatalogAssembly.Table`, labels a document made of parts by its
  `PdfPageLabelPlan` (`AssemblySettings.PageLabels`, filled by slice 11 from `PdfAssemblyOptions`): `Keep` gives a part
  without labels its output page numbers and writes no tree when no part had any; `Continuous` writes one decimal range;
  `PerPart` restarts at 1 a part with `PageLabelPrefixes`' prefix; `Explicit` writes the ranges given, the pages before
  the first unlabeled, and refuses at analysis a range past the last page. The tree is written balanced, 64 a leaf.
- **Corpus.** `build_corpus.py` records qpdf's labels (`--json`, `pages[].label`) as `expect.pageLabels` for the 32
  committed documents that carry some; `CorpusPageLabelTests` reads each as qpdf does, before and after edits.
- **Referees.** `PageLabelRefereeTests` holds qpdf to the manifest, to edited documents and to merged sets under each
  plan; `PageLabelPdfJsRefereeTests`, on slice 7's pdf.js referee ([#923]), holds pdf.js to the manifest and to the
  same merged sets, so the two agree on them.
- **Held.** `PageLabelTests`, `PageLabelEditTests` (an FsCheck property over edit sequences against a model of its own),
  `PageLabelMergeTests`, `CorpusAssemblyTests.Page_labels_follow_their_pages` and
  `Continuous_pagination_shows_the_labels_asked_for` over the four documents M06 names; `NumberTreeTests` over shared
  and looping nodes. Three review rounds (two blockers fixed: a walk quadratic in shared kids, prefix memory following
  ranges times length); 50 mutants over the defenses, 48 killed, 2 equivalent (the roman window has slack).
- **Left.** Splitting a range in the middle of a page's run (M07, as the milestone says); an edit failing at
  `AddObject` after the page tree changed ([#935]).

## 2026-12-14 — The integration tests in two shards

- **Why.** The `Integration tests` step reached its 15-minute bound on `main` and on several M06 pull requests (4,841
  tests in 14 min 11 s on #919; two timeouts on #943), every slice adding referee tests. The bound is kept.
- **Done.** `ci.yml`'s `integration` job is a matrix of two shards on two runners, each under the same bounds: `python`
  runs the classes of the Python referees' collection (pikepdf, pyHanko), named in `PYTHON_CLASSES`; `others` runs every
  other class (`--filter-not-class`), so that a class added runs in a shard whatever its collection. The two lists hold
  2,518 and 7,356 test cases, together every one. `gate` needs the matrix as it needed the job;
  `IntegrationShardTests` holds the list to `PythonRefereeCollection`'s classes. First run: 8 min 08 s and 6 min 14 s.

## 2026-12-14 — M06 slice 9: the logical structure of a merge ([#888])

- **Done.** `StructureMerge`, a `CatalogMerge` owning `/StructTreeRoot`, `/MarkInfo` and `/Lang`, first in the catalog
  table, and `StructurePart`, one per tagged part. `PdfStructurePolicy` (`Nest`, `Keep`, `Drop`) is public in the
  abstractions, the shape the maintainer chose, set through the internal `AssemblySettings` until slice 11's options.
- **Shape.** Several parts: a `Document` element over a `Part` per tagged part (its `/Lang` where it differs from the
  first part's), or over their top-level elements under `Keep`. One part, as an extraction: its tree's shape. The
  catalog's `/Lang` is the first part's; a part with no element written to carry its own is reported.
- **Two walks.** Before the pages, which elements live, each given its number ahead so that `/StructParent` references
  remap; after the pages, the writing. Explicit stacks and visited sets; a kid met again, a page, the root or a value that
  is neither element nor content is left out and counted. Elements the parent tree names that the tree does not reach
  (LiveCycle's `Form` elements over widgets) are walked from their topmost unreached ancestor and written outside the
  tree; those whose `/P` chain ends at an old `/StructTreeRoot` an earlier save left behind (the I-9 form) are not.
- **Keys and collisions.** The copier asks the part for each `/StructParents` and `/StructParent` it copies, keys given in
  the order met; the structure is written in a new last phase of each part, `CatalogMerge.Complete`, so that a field's
  widget the form's merge writes keeps its key. Role map, class map and identifiers renamed where they collide, each reported; a type mapped to itself
  and a standard type whose mappings loop back mean themselves; classes compared as the part writes them.
- **Measured.** veraPDF's PDF/UA-1 profile passes the volume of the three PDF/UA-1 documents, slice 7's catalog included
  ([#921] closed); the IRS 1040 copied fails no rule its source passes. pikepdf reaches the volume's 1,605 marked-content
  identifiers once each, but one a source's orphan figure held.
- **Review** (ADR 54): seven rounds. Rounds 4 to 6 found the identity role maps of OpenOffice and Mustang files, classes
  compared before their headers were renamed, the parent tree's detached elements, a shared array reread per key, and an
  old tree's elements written; round 7 had no blocker and no major, its three minors filed as [#951].
- **Mutation** (ADR 53): 103 mutants over the walks, the climbs, the finder, renames and the copier's keys. 61 killed
  first; 23 tests then killed 39 more, cancellation checks counted per key, climb step, role-map entry and class. Three
  equivalent, which a second agent agreed; it refuted a fourth (an object listed twice read again), which a test kills.
- **Debt.** [#939] (keys of dictionaries nested direct in a copied value), [#944] (a document given as many parts walks
  its tree once per part, for slice 11), [#951].

## 2026-12-14 — M06 slice 8: attachments and associated files ([#887])

- **Done.** `PdfDocument.Attachments` (`IPdfAttachmentCollection`, in Abstractions) lists the files a document carries —
  the `/EmbeddedFiles` tree's keys, then catalog `/AF` entries the tree does not hold, then page by page a page's `/AF`,
  its `FileAttachment` annotations and annotations' `/AF` — and adds, replaces and removes them at each level as
  pending changes, written at `Save` in either mode.
- **Streamed.** A file added is a `Func<Stream>` opened once, at save, copied forward with an indirect `/Length`; its
  `/Params /Size` and `/CheckSum` are filled after, from a managed MD5 (`Md5`, RFC 1321 vectors): browser WebAssembly
  has no MD5, and an output must not depend on its platform. Reading gives a stored file, or a lone Flate filter with a
  plain zlib header, through one 64 KB buffer, faults reported once a file; other chains decode whole under the
  reader's guards. `AttachmentBenchmarks` measures both against the BCL and a whole decoding.
- **Decisions** (cards to Clément, recommended options taken while they wait): the content is a `Func<Stream>` factory;
  an annotation-level file is the `/AF` of an existing annotation. `PdfAssociatedFileRelationship.SchemaFile` stands for
  `/Schema`, since the value-object generator owns the name `Schema`.
- **Read as readers do.** Every key of the tree is listed, two keys to one file two attachments; a key met again keeps
  its first value, as a search finds it, and what the walk leaves out is reported once a document
  (`attachment.tree-entries-ignored`) — pikepdf keeps the last and pdfdetach both, so no choice agrees with every reader.
- **Merged.** `AttachmentsMerge`, in the catalog table: every part's tree read before a page is copied, keys given in
  part order and compared as text, as readers compare them, the files carried in the shared context (one object for a tree entry and an
  `/AF` entry, or two parts' identical files), `/AF` unioned; a `/Collection` part's tree is slice 10's to report.
  `Add` lets slice 10 put a signed part's original in the tree.
- **Held.** `AttachmentTests`, `AttachmentMergeTests`, `Md5Tests`; `CorpusAttachmentTests` asserts `expect.attachments`
  on every committed document and merges the twelve with files into one volume, every file surviving; the integration
  suite holds level, names, relationship and bytes to pikepdf, and bytes to pdfdetach.

## 2026-12-14 — M06 slice 6: interactive forms merged ([#885])

- **Done.** `AcroFormMerge`, the first `CatalogMerge` of the table, carries every part's `/AcroForm` into the output:
  the fields with a widget on a page copied, under their fully qualified names compared as decoded text, the others
  pruned and reported (`assembly.widget-removed`, `assembly.field-removed`). `PdfPageCollection.Extract` carries a form
  now too.
- **Collisions.** A name equal to an earlier part's, or one of them the other plus a period and more, collides. Four
  policies, internal until the assembly's options (slice 11): rename (default) to the smallest `_2`, `_3`… that no part's
  field takes, put on the name's first piece; nest each part under a field of its own; join equal names of one type, a
  field merged with its widget parted into the two; refuse. `assembly.field-renamed`, `assembly.field-joined`.
- **Defaults.** `/DR` is the union of the parts', an equal resource shared, a different one of the same name renamed and
  every `/DA` naming it rewritten (`DefaultAppearance`, which rewrites the font operand of `Tf` alone); a later part's
  form-level `/DA` and `/Q`, where they differ from the first's, go onto its top fields that lack them.
  `/NeedAppearances` is set when a part asks it, reported where another does not; `/SigFlags` is 1 when a signature field
  is carried, never AppendOnly; `/CO` is concatenated, fields left out dropped; `/XFA` is removed and reported.
- **Copier.** `PdfObjectCopier` gains `Reserve` and `WriteReserved` (the merge numbers a field and writes it), `Replace`
  (an entry written otherwise, `/Parent` given back where the merge gives it) and `Omit` (agreed with slice 10).
- **Hostile trees.** `FormFieldTree` walks `/Fields` and `/Kids` over a stack, each object once and each `/Kids` array
  read once, pages, page tree nodes, the catalog and the form never fields; direct entries are reported, a quoted name is
  cut to 32 levels and 256 characters, its end kept; the numbers are reserved once the policy has run.
- **Review (ADR 54).** Round 1 found a parted field losing its `/AA` triggers and `/DA`, `/Q` 0 not pushed down, and
  work that followed fields rather than file bytes: a shared `/Kids`, `/Annots`, `/T` or `/DA`, a name of many periods,
  a `/DR` of unknown categories. Each is now read and written once — names compared by first piece, a shared string
  written as one object —, held by a test. Rounds 2 and 3 found the memos keyed by the first reference of a chain, and
  the object a chain ends at read again whenever the reader's cache let it go: `ChainEnds` reads each link and each end
  once. Left as debt: the `Join` path before slice 11 exposes it ([#929]), `/DR` values nested direct to the parser's
  depth ([#930]), and two shapes outside the slice, a shared `/Annots` walked per page in page removal ([#936]) and a
  large page tree node parsed again for each page that inherits from it ([#937]).
- **Corpus.** `expect.formFields`, pikepdf's fields, on 43 committed documents (`build_corpus.py --forms`,
  `record_form_fields`); `CorpusFormTests` holds the merge's names to it, the four encrypted forms waiting for M16. The two
  fillings of the subscription form are derived by pyHanko, already pinned, rather than pypdf.
- **Held.** The two Cerfa forms merge into 426 distinct names, the four colliding renamed `_3` (`_2` is taken), `/Helv`
  shared; the two fillings keep both values (`CorpusAssemblyTests`). pikepdf lists every field of both forms with its
  type and value (`FormMergeRefereeTests`, run locally with pikepdf 10.18.4 and qpdf 11.9).

## 2026-12-14 — M06 slice 7: typed viewer preferences ([#886])

- **Done.** `PdfViewerPreferences`, an immutable record of the preferences ISO 32000 defines (`/HideToolbar` to
  `/Enforce`), and five open value objects for the names among them: `PdfPageMode`, `PdfPageLayout`,
  `PdfReadingDirection`, `PdfPrintScaling`, `PdfDuplex` — the names ISO 32000 defines known, any other a name's bytes
  up to 127, read and written as it is. `IPdfDocument` reads them: `ViewerPreferences`, `PageMode`, `PageLayout`.
- **Reading** takes each key on its own: a value of another kind reads as null; `/PrintPageRange` keeps the pairs that
  name pages, counted from 0; deprecated and unknown keys are not typed.
- **Merging.** `AssemblySettings` gives the caller's preferences, page mode and layout, which slice 11 fills from its
  options; each one set replaces the base's, the base's other keys kept and what it replaces never carried. The base's
  dictionary is carried key by key so that they can be set over it; preferences of another kind are carried as they
  are unless the caller gives some.
- **Shape.** The maintainer's card (value objects, closed enums, or setters on the document) was unanswered: this is the
  recommended option, value objects read on the document and written by the assembly.
- **Proof.** `ViewerPreferencesTests`; `CorpusAssemblyTests` reads seven real files' preferences as pikepdf lists them
  and sets a case file's over them, Word's object of its own and Chromium's `/Type` kept.
- **Review.** One round, nothing blocking: record equality compares the lists; numbers past what a page index holds
  read as nothing; `/Enforce` refuses a name that is no bytes; replaced objects are no longer written orphaned.
- **Mutation** (ADR 53): twenty-four mutants over the reader's bounds, the record's guards, the name rule and the
  merge's branches: all killed, one only by the order of reading (a pair refused before its second number resolves).

## 2026-12-14 — M06 slice 10: signed, certified and portfolio parts; the version ([#889])

- **Done.** A copy of pages carries no signature: `PartSignatures` finds a part's signatures through M04's
  `SignatureFinder` before a byte is written, `PartSignaturePolicy` applies the two policies, and the copier leaves out
  each value — `PdfObjectCopier.Omit` for one written as an object of its own, wherever it is referred to, `Replace` for a
  field holding one direct. The policies are public enums in the abstractions, `PdfSignedPartPolicy` and
  `PdfCertifiedPartPolicy`, set in the internal `AssemblySettings` until slice 11's `PdfAssemblyOptions` fills them.
- **Decided.** A certified document is refused by default, `Pages.Extract` included, and copied under
  `AllowInvalidatingSignatures`, which an extraction maps to `Insist` as a page edit's save does — the maintainer was
  asked, the recommended option followed meanwhile. A placeholder, signing no bytes, makes no part signed or certified.
- **`AttachOriginal`** writes the part's source bytes once a document, stored and never compressed, as a `/Source`
  associated file after the first page's own `/AF`, named after the file, and lists it in `/EmbeddedFiles`, since poppler
  lists no page-level `/AF`; slice 8's `AttachmentsMerge.Add` takes that listing over.
- **Catalog.** `SignatureMaterialMerge` owns `/DSS`, `/Legal` and `/Collection`: the first two dropped and reported
  (`assembly.signature-material-dropped`), a portfolio's cover carried and its members counted, its name tree walked
  with a stack and a visited set (`assembly.portfolio-cover-only`). `/Perms` is slice 7's.
- **Version.** The output's version follows the highest need of all the parts, ADR 40, and its report names the part
  and the cause; carrying it into the plan's report is slice 11's.
- **Referees.** pyHanko (`integrity`, `attached`) validates each attached original as intact — the certified GPO title,
  the twice-signed Acrobat file, the Legilux B-LTA with its time stamp, DocuSign — and finds no signature in the
  merged volume; `pdfdetach` takes each original out byte for byte, `pdfsig` finds every field unsigned.
- **Left.** A signature value written direct in a field itself written direct cannot be left out; it is reported as
  left in ([#925]); a signed widget the form does not reach keeps its value ([#928]), M06 debt found by the review.
- **Mutation.** Nineteen mutants over the defenses; four survivors were killed by tests — a source one byte short, the
  original's copy and the members' walk each checking the token, a range of an odd count — and one classed equivalent:
  a count bound of 3 instead of 4 differs at an odd count only, which the parity test refuses.

## 2026-12-14 — M06 slice 7: the remaining name trees ([#886])

- **Done.** `NamesMerge` owns the trees of `/Names` no other slice does: `/AP`, `/Templates`, `/Pages`, `/Renditions`,
  `/AlternatePresentations` and `/JavaScript` are merged by key, the base keeping its keys and a later colliding key
  taking [#919]'s smallest free suffix, reported (`assembly.name-renamed`); `/IDS` and `/URLS` are unioned, a key kept
  as the part met first gave it. A copy of pages carries its document's trees too.
- **Scripts** are carried as written and never run (ADR 37); each part that has some is reported once, counting them
  (`assembly.active-content-carried`). Only a script names these trees' entries by key, and none is rewritten.
- **Reading.** Every part's trees merged by key are read in `Analyze` through [#918]'s walk, their keys alone kept, so
  that a renamed key never lands on one a later part holds; each part's trees are read again when it is carried. An entry
  whose value names nothing (a page not copied, an object missing) is left out, its key free for a later part.
- **Proof.** `NamesMergeTests` (each tree, renames, unions, scripts, named and template pages, a balanced sorted tree);
  `CorpusAssemblyTests` merges real `/AP` and `/JavaScript` trees, the base twice, every entry kept and each collision
  reported.
- **Review.** One round, nothing blocking: the pairs held from `Analyze` to `Collect` became keys alone; report messages
  quote keys bounded; `Extract`'s documentation names what it now carries. Left: the walk's faults go unreported ([#945]).
- **Mutation** (ADR 53): eleven mutants over which trees are read and held, the ownership filter, the union's kept keys,
  an entry naming nothing, the scripts' count and an empty tree: all killed.
- **Next**: `/URI` through slice 4's rewriters, typed viewer preferences.

## 2026-12-14 — M06 slice 12: `adpdf merge` ([#891])

- **Delivered.** `merge -o OUT IN[:PAGES]...` over slice 11's `IPdfAssembler` ([#940]): each part a file, whole or the
  pages its suffix names in M06's ranges, turned into the library's `PdfPageRange` list (one range a run, so a backward
  range gives one a page). A part's file is opened for its page count only when it has a suffix, and closed before the
  next. An argument naming an existing file is that whole file, so a path holding a colon stays a path.
- **Written whole or not at all.** The output is always written beside its place and moved in once complete; a failed
  write leaves it as it was (`OutputFile`, which now deletes only what it wrote).
- **Output.** The text counts the report by code; the JSON (`adpdf-merge-1.json`) gives each part's page counts and lists
  the entries with their part. The report's writers are shared with `pages`.
- **Proven** by `ToolMergeTests` and by `CorpusToolTests`, which joins the last page and the first of every writable
  committed document (the three whose tree the reader cannot find answer 3); the AOT comparison runs `merge` too.
- **Left.** `attachments` waits for slice 8 ([#887]); `--plan` waits for the assembly options' policies.

## 2026-12-14 — The assembly service's first shape ([#890])

- **Done.** `IPdfAssembler` (abstractions) and `PdfAssembler`: `Analyze(parts)` opens each part given as a file or a stream
  under `PdfAssemblyOptions.ReaderOptions`, counts its pages, resolves `PdfAssemblyPartOptions.Pages` (ranges of
  `PdfPageRange`, in the order given) and closes it; `Write(plan, output)` opens them again, refuses a part whose page
  count changed, and writes through `PageAssemblyWriter` under `PdfAssemblyOptions.SaveOptions` (never incremental).
  Parts and pages are counted from 0 in messages; a part with no page, a page missing or named twice is refused at
  `Analyze`, a sum of ranges past the document's count before an array is sized by it.
- **Namespace.** The types live in `AdCodicem.Pdf.Documents`, beside the slices' policies: a namespace
  `AdCodicem.Pdf.Assembly` hides `System.Reflection.Assembly` from every type under `AdCodicem.Pdf`.
- **Left for the slice's next pull requests**, once slices 4 to 10 merge: their policies in the options, one part open at
  a time while writing, per-part reader diagnostics, `WriteAsync`, the report's JSON, benchmarks and the memory test.

## 2026-12-14 — M06 slice 7: articles and the conformance-claim rule ([#886])

- **Articles.** `ThreadsMerge` walks each part's article ring from `/F` along `/N`, each bead once, and writes the beads
  on pages copied in a ring of their own; an article that lost beads, or all of them, is reported
  (`assembly.thread-shortened`). `PdfObjectCopier.TryMapPage` maps a page without counting a dropped reference.
- **Claims.** `MetadataMerge` carries the base's `/Metadata`; its PDF/A and PDF/UA claims (`XmpPacket.Claims`) are kept
  when every part makes the same; for PDF/A, when the intents neither conflict nor name two parts' profiles
  (`OutputIntentsMerge.ProfilesDiffer`); when the merged layers keep the rules on optional content every part kept
  (`OptionalContentMerge.PdfABreak`, `PdfUABreak`); for PDF/UA and level `a`, when every part and the output are tagged;
  and when the version written suits them. Otherwise the claim's schema is cut out of the packet and reported
  (`assembly.conformance-claim-removed`). A packet that does not decode whole or parse breaks the claim, or, the base's,
  is left out where `PdfAClaim`'s scan (now reading `pdfuaid` too) finds a claim in it.
- **A fifth phase.** `CatalogMerge.Finish` runs once every merge has written; `CatalogOutput.Version` gives the version.
- **Memory.** A base packet that claims nothing is carried as it is; one that claims is decoded once, held with its
  parse until `Finish`, and written unfiltered, as PDF/A asks: a packet's weight beside the heaviest page.
- **Proof.** `ConformanceClaimMergeTests`, `ThreadsMergeTests`, `CorpusAssemblyTests` on the milestone's pairs;
  `ConformanceClaimRefereeTests` puts every output to veraPDF, which, run locally from its installer, upholds each claim
  kept (PDF/A-1b, 2b, 3b, 4). Until slice 9 carries the structure, a level `a` or PDF/UA claim is removed.
- **Review.** The first round found claims kept where the merge breaks PDF/A's rules on the intents' profiles and on
  optional content (major, fixed); the second found nothing blocking.
- **Mutation** (ADR 53): eighteen mutants over the articles' and beads' checks, the page map, the packet's decode flags,
  guard and parse checks: fourteen killed, tests added for references the caller wrote, a stream-length cut, cut filter
  parameters, a hidden end, a checksum fault past the diagnostics' capacity. Two survivors were real: a warning past the
  capacity went unseen (`Faulted` now counts those dropped); a walk cut could make the packet decode otherwise in
  `Finish` than in `Analyze` (now decoded once; the walk cut is [#934]). Two are equivalent: `undecoded` dropped (each
  path that sets it records a warning), the conformance loss dropped (no filter records one).
- **PR A's coverage** completed: layer entries of the wrong kind, an intent with no identifier, a caller's profile.
- **Next**: `/URI` through slice 4's rewriters, the `/Names` trees on [#918]'s and [#919]'s seams, typed viewer preferences.

## 2026-12-14 — M06 slice 7: layers, output intents, extensions and the keys no other slice owns ([#886])

- **Done.** Eight merges fill `CatalogAssembly.Table`: `ExtensionsMerge`, `OptionalContentMerge`, `OutputIntentsMerge`,
  `ViewerPreferencesMerge`, `DocumentActionsMerge`, `PermsMerge`, `RequirementsMerge` and `RemainingKeysMerge`, last,
  which owns every key no row of M06's catalog table names.
- **Layers.** Groups are never shared, so two `Watermark` layers stay two; `/D` unions `ON`, `OFF` and `Locked`, and a
  part whose `/BaseState` is `OFF` gives `OFF` every group it does not turn on, the output starting them on. Each part's
  `/Order` goes under its title (`PageAssemblyWriter.Part.Title`) where the output has several parts.
- **Output intents.** One per subtype, the base's first; a later one is left out silently when its profile's decoded
  bytes are equal — `StructuralKeys.ProfileKeyOf`, since the corpus's sRGB profiles differ by a `/Range` their intents
  never read —, or reported as a conflict. A profile left out is never carried.
- **Extensions.** `PdfDeveloperExtensions.Combine` (renamed from `Union`, and `ToDictionary` to `ToCatalogEntry`: the
  seeded-comparer scan reads those names as LINQ).
- **Usage rights** are removed and reported once per part; DocMDP is left to slice 10's policy. `/AA`, viewer
  preferences, page mode and layout are the base's.
- **pdf.js** joins the referees: `pdfjs-dist` pinned with its lock, `npm ci` without scripts under Alpine's Node, one
  script answering a JSON line per document for a whole list (`optional-content`, `pagelabels`), which slices 4 and 5
  extend. `LayerMergeRefereeTests` holds the merged layers to what pdf.js showed of each part; `ExtensionMergeRefereeTests`
  reads ADBE level 8 under 1.7 in qpdf's JSON.
- **Mutation** (ADR 53): ten mutants over the profile key's bound, its three decode flags, guard and fallback, the
  copier's source check and the groups' visited set, all killed; tests added for a profile at the bound, one a guard
  stops, one a bound cuts short, one whose filter chain a bound ends, one that is no stream, a group listed twice.
- **Next in the slice**: the conformance-claim rule (veraPDF), `/URI`, `/Threads`, the remaining `/Names` trees, typed
  viewer preferences once their shape is decided.

## 2026-12-13 — A full rewrite after page edits writes a balanced tree ([#903])

- **Done.** `DocumentRewriter` reserves a `BalancedPageTree` when the change set says a page was moved, removed or
  added (`PdfChangeSet.PagesMoved`, set by `RemoveAt`, `Move` and `InsertBlank`): each page is written under its new
  node with what it inherited made its own (`PdfObjectCopier.Flattened`, shared with the copy of pages), the catalog's
  `/Pages` names the fresh root, and a reference to any other node of the old tree names nothing. The old nodes are not
  counted as objects dropped.
- **Kept as it is.** A rotation alone, a tree the walk found cut or irregular (a kid that is no page, a page listed
  twice), and a tree a repair attaches orphaned pages to keep their shape; the incremental update is unchanged.
- **Held.** `PageEditTests` (a chain of 50 nodes edited and rewritten into 7 nodes of at most 32 under the root, the
  inherited box and rotation kept, a reference to a node written as nothing, no object reported dropped; a rotation
  keeps the shape; a tree left irregular keeps it), and `PageEditRefereeTests`, which now judges the fresh tree.

## 2026-12-14 — The slowest memory walks sampled less often ([#915])

- **Asked.** The maintainer's second step: the slowest budget tests made lighter where a measurement allows.
- **Measured.** The two walks of #312 forced a full collection every 16 reads, 2,350 and 1,058 times, for 59 and 27
  seconds on the `timing` job's last run. What they keep grows as they go and stays kept: sampled every 64 or 256
  reads, each finds the most live one every 16 finds, within half a megabyte (11.5 to 11.8 MB, 16.5 to 18.7 MB).
- **Mutants.** Each defense the two tests hold removed in turn — the dictionaries let go past the reader's cache, an
  array kept to a chain of filters' steps, parameters kept to what a step reads —: at 256 reads, as at 16, its test
  fails, holding 32, 31 and 29 MB against budgets of 16 and 20.
- **Done.** Both sample every 256 reads. Locally, the class runs in 89 seconds instead of 144, the two walks in 16 and 7
  instead of 35 and 14.5.
- **Left out.** A sample that skips its collection when what the last one found plus what was allocated since stays
  within the most found is exact, and spared 16 to 29 % of the collections at one sample every 16 reads; at 256 it
  spares under 5 % of the class's, too little for the code it adds. The Arlington walk of 1,000 pages, now the class's
  second slowest (13 seconds), samples every 4 reads; no mutant was run to space it, so it stays.

## 2026-12-14 — The timing collection in a job of its own ([#914])

- **Asked.** The maintainer asked why unit tests took so long, and chose a job of their own for the budget tests first,
  then the slowest of them made lighter where a measurement allows ([#915]).
- **Measured.** On `main` at `9eb5875`, `Build and unit tests` took 25 minutes, 20 of them the unit tests: the 19,481
  tests outside the timing collection in 5.5 minutes, in parallel, then the collection's 125 alone for some 15.
- **Done.** `TimingCollection` carries the trait `Category=timing`, which xUnit hands down to every test of the
  collection; `build` leaves those tests out, and a job of its own, `timing`, runs them beside it, under the same
  coverage. Codecov merges the two reports and waits for both (`after_n_builds: 2`). The job is in the gate; its bound,
  30 minutes, is below the 45 the collection ran under.
- **Found on the way.** Run alone, the collection overran its 30 minutes: `RepairHostileTests`' page of a million
  entries left its keys interned, three million objects every forced collection after it walked, so that a walk
  sampling memory every sixteen reads took seven minutes instead of one. Inside the suite the class had run after the
  memory walks. Its keys are taken out once the test is done (`ForgottenNames`, #691). The job also enumerates a
  theory's rows as it runs (`--pre-enumerate-theories off`): enumerated at discovery, the whole suite's 19,600 test
  cases stayed live, and a full collection cost 15 ms instead of 5.
- **Result.** `build` 9 minutes, `timing` 9.5 (its tests 7), on the pull request's last run; the longest job is now
  `Integration tests`, some 12.

## 2026-12-13 — M06: the catalog of a merge, assembled by merges ([#886])

- **Done.** The structure slices 4 to 10 carry their catalog keys through, agreed with their threads before any of them
  wrote its own: `CatalogAssembly` assembles the output's catalog from `CatalogMerge`s, one per family of keys of the
  milestone's table, built for one write (`CatalogAssembly.Table(AssemblySettings)`, empty until the slices land).
- **Phases.** `Analyze` for every part before a page is copied, every part open (renaming tables, numbers reserved ahead);
  then, part by part, `Prepare` once its copier is built and `Collect` once its pages are copied, its copier still open;
  `Write` once, after the last part. A part is a `CatalogSource` — index, reported part, base, document, catalog, pages,
  first page in the output — and a `CatalogPart` adds its copier and buffer; `CatalogOutput` holds the writer, the tree,
  the catalog and `/Names` being built, the settings and the report.
- **Carrying.** `PdfObjectCopier.Carry(value, buffer, shared)` gives a part's value as the output holds it: references
  mapped (written by the time it returns), direct containers rebuilt with a stack of their own, a reference to nothing
  left out of a dictionary and null elsewhere, a direct stream an object of its own; in the shared context an object
  with a structural key is written once for the whole output.
- **Reported.** A key no merge owns is left out and reported as before; a `/Names` dictionary is reported key by key
  (`/Names /JavaScript`), since slices 4, 7 and 8 each carry some of its trees.
- **Held.** `CatalogAssemblyTests`: the phases' order and what each part says; a value carried holds only references to
  the output (pages copied and not, missing objects, the catalog, nested arrays and dictionaries, a direct stream); the
  shared context writes an equal object once across parts; every key and `/Names` key no merge owns is reported.

## 2026-12-13 — M06 slice 8, first step: name trees read and written ([#887])

- **Done.** `NameTreeReader` reads a name tree (ISO 32000-1, 7.9.6) into its pairs in the tree's order — kids before a
  node's own pairs, an explicit stack, each indirect object — a node, an array of kids or names, a link of a chain — entered
  once by number, never by identity, which the reader's cache does not keep, `/Limits` never trusted —, leaving out a pair whose key is no string, a dangling key and a key met again, each counted in
  `NameTreeFaults`. `NameTreeWriter` writes one balanced from pairs sorted by bytes: 32 pairs a leaf and 32 kids a node,
  `/Limits` on all but the root, into a `PdfWriter` or through a callback that adds each node to a document's changes.
- **Why first.** Slices 4 (named destinations) and 8 (embedded files) both merge name trees, in parallel threads: the
  helpers land on their own so that neither writes its own.
- **Held.** `NameTreeTests`: order across levels, a node with kids and names, cycles and repeated kids, direct and
  missing kids, keys that are no strings, a repeated key, cancellation, and trees of 0 to 1,100 pairs written and read
  back balanced and limited.

## 2026-12-13 — M06 slice 3: pages copied into a new document ([#882])

- **Done.** `PdfPageCollection.Extract(output, indexes, options, progress, token)` writes the pages named into a new
  document and returns a `PdfSaveResult` whose `Report` names what was left out. The internal `PageAssemblyWriter` takes
  several parts — a document and its pages — and is what the assembly service (slice 11) grows from.
- **Shape.** Numbers are reserved ahead: catalog, a balanced page tree (`BalancedPageTree`, 32 kids a node, levels from
  the top), then the pages, so a link to a later page needs no second pass. Each part is copied a page at a time through
  its own `PdfObjectCopier` (`IPdfReferenceMap`): a remap table, a queue instead of recursion, streams through the save's
  `StreamCopy`. A page takes what it inherited as entries of its own; `/Parent` and a page's `/B` are never followed; a
  reference to a page goes through the page map or to nothing (`assembly.page-reference-dropped`), one to a node or the
  catalog to nothing; a kid the file lacks is a blank Letter page (`assembly.blank-page-written`).
- **Deduplication.** What a page's `/Resources` and an annotation's `/AP` reach is mapped in a shared context and looked
  up by `StructuralKeys`: SHA-256 of the canonical form (types exact, names sorted, `/Length` left out, references by key),
  color profiles keyed on decoded bytes when they decode, cycles and anything carrying `/StructParent(s)` by identity.
  The first occurrence keeps its number. A stream is read twice at most: hashed, then copied.
- **Decided here.** Extraction is a document's operation on itself (no service); copying pages into an open document
  waits for slice 11, which shares the copier. The output's version is the highest the parts need, the caller's raised
  to it and reported.
- **Held.** `PageCopyTests` (cycles, self-reference, missing objects, 10,000 nested arrays, lying `/Length`, fonts equal
  through two numbers and differing by one byte, `/StructParents`, content never shared, profiles under two encodings),
  `CorpusPageCopyTests` (every document halved and joined back; the three reports merged in under half their bytes,
  each font program once), `PageCopyRefereeTests` (qpdf `--check` and pdftotext over the 172 committed documents, judged
  in one container run so the integration step stays inside its 15 minutes).

## 2026-12-13 — Validation rule identifiers as value objects ([#904], ADR 65)

- **Done, last of #904.** `PdfValidationRuleId` replaces the string a finding, a profile and a report carry:
  `PdfValidationFinding.RuleId` and its constructor, `ValidationProfile.RuleIds` and `ContentRuleIds`,
  `PdfValidationReport.Contains`, `SkippedRuleIds` and the constructor a caller's test builds a report with. The 85 rules
  are its named values, which carry the documentation; `PdfValidationRuleIds` stays as internal constants, held to the
  named values by `StableCodeTests`. An identifier takes a code's shape, `StableCode` checking it.
- **Wire unchanged.** The validation report's JSON, the repair plan's and `adpdf`'s output write the identifier's value,
  as before; the remedy catalog and the repair's accounting switch on the constants.
- **Tests.** About 1,100 uses moved, by the same compiler-driven script and the same temporary `Should()` guard. A
  collection's `BeEquivalentTo`, generic over what it expects, compiles against strings where the guard cannot see:
  seven such assertions, and the corpus test of the rules each document reports, now compare rule identifiers, or their
  values, by type. The guard is not committed. `ValidationRuleIdTests` and the corpus tests read the named values. The
  rules of a profile the library did not make are refused whatever its rule set holds, a test now says so.

## 2026-12-13 — Diagnostic and operation codes as value objects ([#904], ADR 65)

- **Done, as the maintainer chose.** `PdfDiagnosticCode` and `PdfOperationCode` replace the strings: a diagnostic, a limit
  exception, an operation entry and the `Add`, `Warn`, `Repair`, `Contains` and `Count` that take a code take one of
  them. The 67 diagnostic codes and 8 operation codes are their named values, which carry the documentation that was on
  the constants, written once; `PdfDiagnosticCodes` and `PdfOperationCodes` stay as internal constants, for a switch's
  labels and a test's attributes, which take no value object. A test holds each named value to its constant.
- **Shape.** A code is segments separated by periods, each lowercase letters and digits joined by single hyphens, at most
  64 characters: the library's own have a family and a name; a caller collecting its own diagnostics may build one with
  a single segment, which none of the library's can be. `StableCode` checks it, and will check the rule identifiers.
- **No cost where it is reported.** The library reports through the named values, read once from a static field, never
  built and validated where an anomaly is met; `IsLimit` stands for the `limit.` prefix the diagnostics counted on.
- **Tests.** About 2,700 uses moved to the named values, the attributes and labels keeping the constants. A temporary
  `Should()` over each value object refused, at compile time, an assertion comparing one to a string, which would have
  compiled and passed or failed for the wrong reason; none is left. `CorpusManifestSchemaTests` and `ValidationRuleIdTests`
  read the named values, as a reflection over public constants would now find none.
- **Next.** The rule identifiers, last of #904.

## 2026-12-13 — Page rotation, page index and PDF version as value objects ([#904], ADR 65)

- **Decided.** The maintainer allowed `AdCodicem.ValueObjects` everywhere, the core included, and chose the scope: page
  rotation, page index, PDF version, diagnostic codes, operation codes and rule identifiers. ADR 65 amends invariant 1:
  the core depends on the library's runtime contracts, `AdCodicem.ValueObjects.Abstractions` (95 KB, no dependency),
  and on nothing else; the generator is a private asset. CLAUDE.md, `ARCHITECTURE.md`, the architecture, releasing and
  security documents, the README and the feature tables say so.
- **Done in this pull request.** `PdfPageRotation` (normalized to 0, 90, 180 or 270, a multiple of 90 or refused),
  `PdfPageIndex` (from 0, implicit to `int`, explicit from it) and `PdfVersion` (`digit.digit`, with the nine known
  versions named). `PdfPage.Rotate`, `PdfPage.Index`, `IPdfDocument.Version`, `PdfSaveResult.Version`, the page index of
  an operation entry, a repair loss and a validation location take them. `IPdfPageCollection`'s only indexer takes a
  `PdfPageIndex`, as the maintainer chose, so it is an `IReadOnlyCollection<PdfPage>`; its edits take indexes and turns
  as value objects, so the negative index and the odd rotation are refused where the value is built.
- **Held.** Open value sets with known values, never a closed one: a closed set generates a `FrozenSet`, which
  `SeededComparerTests` refuses (ADR 52). `ci.yml`'s invariant 1 step now expects the contracts in both nuspecs, at the
  version `Directory.Packages.props` pins; Renovate groups the two packages and merges no minor or major alone.
- **Measured.** `adpdf` published with Native AOT: no warning, 9,927,688 bytes against 9,807,416 on `main` (+1.2 %), the
  generated JSON and type converters included.
- **Next.** The diagnostic and operation codes, then the rule identifiers, each a pull request; their constant catalogs
  become internal and the value objects carry the known values, documented once.

## 2026-12-13 — M06 slice 12: `adpdf pages` ([#891])

- **Delivered.** The verb `pages IN -o OUT ACTION PAGES` over slice 2's `PdfDocument.Pages` ([#893]): `select`,
  `remove`, `rotate` (`--degrees`), `move` (`--to`), `insert-blank` (`--size`, by default the size of the page it goes
  before), saved as a full rewrite or, with `--incremental`, as an update that leaves a signature standing. M06's page
  ranges, `1-3,7,z`, read by `PageRanges`. JSON under `adpdf-pages-1.json`; the text counts the save's report by code.
- **Shared.** `OutputFile` writes beside an output that is the input and moves it into place, for `repair` and `pages`.
- **Proven** by `ToolPagesTests` (each action, the ranges, every refusal, a signed file, a tree an edit cannot change)
  and by `CorpusToolTests`, which keeps the last page then the first of every writable committed document, the JSON
  held to its schema; the AOT comparison runs `pages` too.
- **Left.** `merge` and `attachments` wait for slices 11 and 8 ([#890], [#887]).

## 2026-12-13 — The abstractions in a package of their own, and documents opened through `PdfReader` ([#901], [#897])

- **Done, as ADR 64 decided.** `AdCodicem.Pdf.Abstractions` holds the contracts: the service interfaces, the new
  `IPdfDocument`, `IPdfRevision`, `IPdfRevisionHistory`, `IPdfPageCollection` and `IPdfRepairPlan`, the object model, the
  options, results, reports, diagnostics and exceptions, `PdfFileSource`, `PdfProgress`, and `ValidationProfile` as a
  descriptor naming its rules by identifier. `AdCodicem.Pdf` keeps the reader, writer, filters, rules, repair, services
  and registration. Namespaces are unchanged; M06's slice 1 and 2 types (`PdfPage`, `PdfRectangle`, the operation
  report) went to the abstractions, `PageTreeEditor` and the other internals stayed.
- **Shape.** The concrete classes keep their concrete members (`PdfReader.Open` gives a `PdfDocument`) and implement the
  interfaces explicitly where the type differs, so a caller of the implementation loses nothing. A real service given a
  document or a plan it did not make refuses it with an `ArgumentException` (`PdfDocument.Of`, `PdfRepairPlan.Of`); a
  history refuses a revision it does not hold, a substitute included.
- **Bound tightly.** The abstractions show their internals to the implementation, which depends on exactly their
  version: NuGet writes a project reference as a floor (NuGet/Home#5556), so a target of `AdCodicem.Pdf.csproj` brackets
  the version of a reference marked `ExactVersion`. `ci.yml`'s invariant 1 check now reads both nuspecs: the abstractions
  declare nothing, the implementation the abstractions alone at `[version]`. CLAUDE.md's invariant 1 says so.
- **Withdrawn.** `PdfDocument.Open` and `OpenAsync`, every overload: 4,191 calls in the tests, samples and integration
  tests were rewritten by a script to `new PdfReader(options).Open(...)`, one by hand where an `out` variable fed the
  options; the benchmarks keep a static reader, so a measured call allocates nothing more. The tool's opener gives an
  `IPdfDocument`.
- **Validation.** The structural profile's 85 identifiers are written in the abstractions and its rules in
  `ValidationProfileRules`; a test holds the two lists to each other, order and content rules included.
- **Held.** `PublicApiTests` has a baseline per package, `SeededComparerTests` reads both assemblies, the inlining check
  keeps the lexer inlined in every optimized tier.

## 2026-12-12 — Nightly fuzzing: the three targets side by side

- **Measured.** The campaign's fuzzing step took 7 to 26 minutes up to night 87, then 43 to 47 on nights 88 and 90, and
  night 89 met the job's 60-minute bound. On the same seeds, with 1,000 mutations each, `de8cf69` (night 87) took 73 s and
  `main` 148 s; a probe over three seeds bisected the jump to #799: the Flate line-ending search, which every mutant whose
  zlib data decodes whole against a checksum that disagrees pays up to `SearchFactor` (64) times its decoding, made opening
  a mutant three to four times dearer. The seeds #795 added cost 30 s more.
- **Not chosen.** A `SearchFactor` of 32 cut a mutant's cost by about a third and lost 4 of the committed corpus's 16
  repairs (16 lost at 8); fewer iterations would fuzz less. The search's own fix, a resumable inflater, is #810 (M08). The
  60-minute bound is kept (the maintainer's rule: a bound is a performance signal).
- **Done, the maintainer's choice.** The three targets were one class, which xUnit runs one test after another: the
  nightly ran on one of the runner's four cores. The validator's target is now `FuzzingValidationTests` and the parser's
  `FuzzingParserTests` (with its header scan and its 512-header cap), sharing `FuzzingTests`' mutations and budgets; the
  same 171 tests run on night 89's share in 1 min 44 s instead of 3 min 06 at 1,000 mutations, some 35 minutes of the
  nightly's 20,000 where it needed about 62.
- **Threat model.** The campaign's paragraph names the three classes and its counts as they are: 128 seeds on a commit,
  39 reader structures, every seed within six nights.

## 2026-12-12 — Nightly fuzzing: a field list naming a field under another generation

- **Found.** Fuzzing night 90 (`f37508c`, rotation 90) failed on two mutants of signed seeds,
  `pyhanko-contract-locked-field-changed.pdf` seed 3151 and `pyhanko-contract-shadow-replace-field.pdf` seed 4351: validating
  them threw `ArgumentOutOfRangeException` from `ChangeClassifier.CompareField`, through `SignatureForbiddenChangeRule`. An E1
  (invariant 4), on a one-byte damage: `/Fields [ 7 5 R …]` for `7 0 R`.
- **Cause.** A reference under a generation its object does not carry reads as null (ISO 32000-2, 7.3.10). `ChangeRoles`
  records the number the form's `/Fields` names as a field's role before resolving it, with the index of the field above it,
  −1 at the top; the field dictionary never read, the role keeps −1. `GetObject(int)` reads the object whatever its
  generation, so the classification of that object redefined compared it as a field, index −1.
- **Fix.** `CompareField` takes a field role with no field as another change, as `ClassOfFieldObject` does for one added:
  conservative, never a fill. `ChangeClassificationTests` holds it on a hand-made file whose form names the text field
  `6 1 R`, under a certification that allows fills.
- **Mutation** (ADR 53): the guard's condition dropped, negated and shifted by one: every mutant killed, by the new test,
  `A_field_filled_in_is_a_fill_…` and `CorpusSignatureTests`.
- **Left.** Night 89 was canceled by the job's 60-minute bound, and nights 88 to 90 took 43 to 47 minutes where nights 61
  to 87 took 7 to 26, the campaign growing from 156 tests to 171 with the seeds #795 added. Investigated apart; the bound
  is not raised.

## 2026-12-12 — M06 slice 12, first half: `adpdf` with `info`, `validate` and `repair` ([#891])

- **Delivered.** `src/AdCodicem.Pdf.Tool`, the package `AdCodicem.Pdf.Tool` (a .NET tool installing `adpdf`), packed
  with the core through `AdCodicem.Pdf.Packages.slnf`. Three verbs over the public API alone: `info` (version,
  encryption, document information, revisions, signatures and their coverage, what the reader met), `validate` (M02's
  report, its JSON the validation report's own), `repair` (M05's repairer, conservative or rebuild, in place allowed).
  Every verb has `--json`, with two new schemas published by the site, `adpdf-info-1.json` and `adpdf-repair-1.json`.
- **Services.** Each verb an `IToolCommand`, the file opened through `IDocumentOpener`; `ToolApplication` dispatches
  and maps what stopped a run to the exit-code table. Namespace `AdCodicem.Pdf.Cli`: `AdCodicem.Pdf.Tool` is the
  Arlington generator's, which the tests reference beside it.
- **The parser, measured.** Our own (`ToolArguments`): the AOT binary weighs 9,645,776 bytes with it, 704 KB more with
  System.CommandLine 3.0.1, 700 KB more with 2.0.16; none warns. The binary with the three verbs: 9,790,616 bytes.
- **Exit codes.** The milestone's table, plus 7: the input was read and the output could not be written, so that 3
  keeps meaning an unreadable input. `repair` answers 1 when it leaves an error it counts as a fault.
- **Defaults.** `validate` runs the content rules, as the library does; `--no-content` leaves them out. An encrypted
  file is described and validated without decryption; `repair` refuses it (3) until M16.
- **Hostile text.** A control character a file's text holds is written `\uXXXX` in text output: a title cannot drive
  the terminal (`docs/threat-model.md`, *The command line*).
- **CI.** A `tool` job publishes the AOT binary for `linux-x64`, `win-x64` and `osx-arm64`, keeps them as artifacts, and
  on Linux runs it beside the .NET tool over every committed document (`compare-tool.sh`): 582 runs, identical bytes and
  codes, in a sandbox. `gate` needs it. No release attaches the binaries yet.
- **Tests.** `ToolArgumentsTests`, `ToolApplicationTests`, `ToolCommandTests` in-process, and `CorpusToolTests` over the
  corpus: each verb's JSON against its schema, `info` against the manifest's encryption, revisions and signatures,
  `validate` against the library's report, `repair` writing a file the reader opens.
- **Left.** `merge`, `pages` and `attachments` wait for slices 2, 8 and 11 ([#881], [#887], [#890]); `info` gains pages,
  labels, outline, fields, attachments and claims as their slices land. The slice stays open.

## 2026-12-12 — The services registered for dependency injection (#899)

- **Where.** In `AdCodicem.Pdf`, namespace `Microsoft.Extensions.DependencyInjection`: .NET 11's shared framework holds
  `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Options` and
  `Microsoft.Extensions.Configuration.Abstractions`, so the nuspec still declares no dependency (invariant 1).
- **Three forms**, all asked for: `AddAdCodicemPdf(pdf => …)`, whose builder changes each service's options with a
  function over the immutable record; `AddPdfReader`, `AddPdfValidator`, `AddPdfRepairer`, with options or without;
  and a configuration section, `Reader`, `Validator` and `Repairer` under the one given. Each service a singleton, built
  with what `IOptions<T>` gives; a service registered before is kept.
- **The options pattern, immutably.** A factory of the library's builds each record from its defaults through the
  steps registered, in order, then runs the caller's validations. `Configure` and `PostConfigure`, which change options
  in place, are refused when the options are built rather than ignored.
- **The binder is the library's own**, no reflection: the framework's generator skips init-only properties, and its
  reflection binder is a package and mutated `PdfReaderLimits.Default` through the options' shared initial value, which
  now is an instance of its own. A key the options lack, a value of the wrong kind or one the option refuses throws with
  the key's path; `PdfRepairOptions.DocumentId` is not configurable.
- **Tests** hold the binder to every init-only property of the records, read by reflection, so that an option added
  later and not bound fails, and the guide's `appsettings.json` to what it says. A how-to guide, *Register the services
  for dependency injection*.
- **`SeededComparerTests`** refuses any member of `Microsoft.Extensions.Options` reached over a type parameter: the
  generic factory calls each validation through a delegate the registration writes over the options' own type.

## 2026-12-12 — The services' results built by a caller's test (#898)

- **Why.** A caller that depends on `IPdfValidator` or `IPdfRepairer` substitutes it in its tests, and the substitute has
  to return a report: until now only the library could build one (ADR 64).
- **Public constructors**, each checking what the library's own results hold: `PdfValidationFinding` and the three
  factories of `PdfValidationLocation`; `PdfValidationReport`, which counts errors, warnings and information from the
  findings and refuses a rule outside the profile, or a skipped rule that reported; `PdfRepairRemedy`,
  `PdfRepairExclusion`, `PdfRepairLoss` and `PdfRepairReport`, whose collections are copied. `PdfRepairPlan` stays made
  by `Analyze` alone, since `Apply` consumes it.
- **Documented** in a how-to guide, *Substitute the services in tests*, linked from the validation reference.

## 2026-12-12 — Every service an interface and an implementation (ADR 64)

- **The rule.** Accepting ADR 63, the maintainer (Clément) made it a rule for the whole library: every service is an
  interface and an implementation, never a static class, for dependency injection and for the tests of the library's
  callers; the services already written are brought to it. An inventory of the public API found two that were not:
  opening, the static `PdfDocument.Open` and `OpenAsync`, and `PdfValidator`, with no interface. `IPdfRepairer` was.
- **The maintainer's answers**, each the recommended option unless said: the rule covers the public API's operations
  only — values and their factories, constants and internal helpers stay; reading becomes `IPdfReader` and
  `PdfReader(PdfReaderOptions?)`, and `PdfDocument.Open` is withdrawn, its callers moved in a pull request of their own;
  a document's operations on itself stay methods of the document; the data results become constructible in a pull
  request of their own; the rule is ADR 64. Not the recommended options: extension methods are outside the rule (said in
  words); the registration ships now, not with M12's `AdCodicem.Pdf.AspNetCore`, and offers all three forms put to him
  — one call for every service, one method per service, options bound from configuration.
- **Revised the same day.** .NET 11's shared framework holds the `Microsoft.Extensions` abstractions the registration
  needs (checked by building with no package), so the satellite first chosen for it would have had no dependency of its
  own: the registration goes into `AdCodicem.Pdf`, with the library's own configuration binder (the framework's skips
  init-only properties, or reflects and mutates a shared default). The maintainer then asked for the abstractions in a
  package of their own, and allowed `IPdfDocument`: since the three service interfaces expose 61 of 82 public types,
  `AdCodicem.Pdf.Abstractions` will hold the interfaces — `IPdfDocument`, `IPdfRevision`, `IPdfRevisionHistory`,
  `IPdfRepairPlan` included —, the object model as concrete types, options, results and diagnostics, its internals shown
  to `AdCodicem.Pdf`, which pins its exact version. The move is one pull request after M06's slice 2, with the withdrawal
  of `PdfDocument.Open`. He also allowed `AdCodicem.ValueObjects` as a dependency, the core's included (ADR 65, to come).
- **Done here** ([#896](https://github.com/AdCodicem/AdCodicem.Pdf/issues/896)): `IPdfValidator`, `IPdfReader` and `PdfReader`, ADR 64 proposed, the convention in
  `CLAUDE.md`. `PdfReader` carries the opening's documentation; `PdfDocument.Open` keeps its own until its withdrawal.
- **Filed under M06**: [#897](https://github.com/AdCodicem/AdCodicem.Pdf/issues/897) (the withdrawal, timed with M06's slice 2, which touches `Documents/`),
  [#898](https://github.com/AdCodicem/AdCodicem.Pdf/issues/898) (the results), [#899](https://github.com/AdCodicem/AdCodicem.Pdf/issues/899) (the registration),
  [#901](https://github.com/AdCodicem/AdCodicem.Pdf/issues/901) (the abstractions package).

## 2026-12-12 — M06 slice 2: page edits in place ([#881])

- ADR 63 accepted. The maintainer, accepting it, made every service an interface and an implementation, never a static
  class; a thread of its own brings the existing services to that shape (its ADR is 64).
- `PdfPageCollection` gains `Rotate`, `RemoveAt`, `Move`, `InsertBlank` and `AddBlank`. Each edit is expressed as
  `SetObject`, `AddObject` and `RemoveObject` on the change set (ADR 59), so that both save modes and M04's write
  guard apply unchanged; the certified US Code refuses a rotation, and takes it as an update under
  `AllowInvalidatingSignatures`.
- Edits change the tree in place (`PageTreeEditor`): the kid leaves or joins its node's `/Kids` — an array of its own
  edited there —, every `/Count` on the path walked down moves by one. Only a regular tree is edited: every page and
  node an object of its own, listed once, no stand-in. Any other is refused with a message naming `PdfRepairer`: an
  in-place change of a tree listing a node twice cannot give the pages a reader expects.
- A page moved under another node takes what it inherited as its own entries, a default where it had none and its new
  ancestors give one. A rotation is relative and writes the page's own `/Rotate`.
- A page removed leaves the document: an update would otherwise keep a page no tree lists, which the validation
  reports (`page-tree.page-orphaned`, found by the incremental round trip).
- `PageReferenceCleaner` drops every reference to a page removed: links on pages that stay (direct or through a named
  destination removed), outline destinations (the item stays), `/Dests` and the name tree (leaf `/Limits` written
  again), the open action, structure content (MCIDs, MCRs, OBJRs; one entry per page), widgets and the fields they
  empty (`/CO` too), article beads relinked or the article removed. Each walk keeps a visited set by object number.
- `PdfOperationReport`, `PdfOperationEntry`, `PdfOperationCodes`: the report ADR 63 names, carried by
  `PdfSaveResult.Report` for page edits; the assembly will return it.
- Proof: `PageEditTests` per owner and per save mode; `PageEditRefereeTests` edits every committed document of three
  pages or more, saves it both ways and compares qpdf's pages (pikepdf) with the reader's — 82 of 82 run locally.
- One review round (no blocker, one major): an emptied name-tree leaf keeps its `/Limits` (pdf.js reads them on
  every kid); every kid is found before the first change, so a refusal changes nothing; a partial walk refuses edits;
  a blank page writes its own crop box and rotation; a removed link's OBJR leaves the structure. `PdfOperationReport`
  gets a public constructor (the maintainer's rule: a service's results are constructible by a caller's test).
- Left: a full rewrite keeps the tree's shape rather than writing a fresh balanced tree ([#903]).

## 2026-12-12 — M06 opened, ADR 63 proposed, slice 1: pages and inheritance ([#880])

- M05 closed with no issue open; M06 opens. Its slices are issues [#880] to [#891], the adversarial review [#892] last,
  blocked by every slice and by [#815] and [#869].
- The maintainer's decisions, through questions, each the recommended option: the assembly is a service,
  `IPdfAssembler` and `PdfAssembler`, as repair is (ADR 62), recorded in ADR 63, proposed; page edits go through
  `PdfDocument.Pages`, waiting in the change set for the save; slices 1 to 3 in order, then 4 to 10 in parallel
  threads, the tool from the start in a thread of its own.
- Slice 1: `PdfPage`, `PdfPageCollection`, `PdfRectangle`. The page list rides on M02's `PageTreeWalk`, which takes an
  optional `PageList` and records each page as it counts it, so the API lists exactly the pages the validation and the
  manifest count; a node keeps only which inheritable keys it gives, and a page reads its values again when asked for.
- A repeat is copied from where the node was first listed, bounded by the object count, an internal bound no valid tree
  reaches; a tree of sixty nodes each naming the next twice stops there and reports `pages.repeats-cut`.
- The effective boxes follow what viewers do: a media box that is no rectangle is US Letter; the crop box is cut to the
  media box, the bleed, trim and art boxes to the crop box; a rotation that is no quarter turn is 0.
- pikepdf, which pushes inherited attributes down when it lists pages, agrees page by page on every committed document
  it reads, once a page without resources is taken as qpdf's repaired empty dictionary; it lists no page for
  `handwritten-dict-is-stream.pdf`, whose page is a stream, which the test holds as a named disagreement.

## 2026-12-10 to 2026-12-12 — M05 closed: the review's issues and their debts paid

- **Closed.** Every issue filed under the [M05 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/6) is
  closed, 56 of 56; M05 is `done` in the roadmap and its own file, and the `repair` feature is `available`.
- **The review's twelve** ([#817] to [#828]): the API's three in [#831] (`Without` in rebuild mode, `Analyze` refusing
  pending changes, `LeavesFaults` and `LossDescription`) with the loss accounting; the reader's silent guard in [#834];
  unproducible objects dropped, dropped kids reported, an unsigned history kept, orphans past the validator's cap in
  [#836]; the acceptance rows asserted whole and qpdf on the remote damaged documents in [#843]; the hostile shapes held
  to time and allocation budgets in [#845].
- **The debts their reviews and the referees found** ([#832] to [#872]), each paid in its pull request: the history's cut
  at the section count ([#842]); four bugs qpdf and poppler found, a wrong generation kept, shifted object-stream
  entries, null written into `/Contents`, a blank page's loss tied to no page ([#847]); whole-document remedies past the
  cap ([#850]); reattached pages held by number ([#852]); exact header offsets, no null in stored content arrays, a
  signed revision's imprecise rows ([#854]); the members of an object stream read in part written again ([#857]);
  attached pages' dangling contents, heavy inherited values shared ([#860]); nothing written a remedy does not ask for,
  nor a guard's cut, and a zeroed object-stream variant committed for the qpdf referee ([#867]); content arrays past the
  cap ([#868]); pages a broken index hid from the tree ([#871]); an orphan's dangling contents, and a shared content
  array walked once ([#874]).
- **The maintainer's decisions** (Clément), recorded in ADR 62's two amendments and in the issues: `Analyze` refuses a
  document with pending changes ([#818]); in rebuild mode `Without` refuses a remedy the rewrite always applies ([#817]);
  `LeavesFaults` added, `Loss` renamed `LossDescription` ([#819]); whole-document remedies planned from the validation's
  per-rule counts, no new option ([#832]); `PdfRepairLossKind.Page` for a dropped page ([#847]); the page-tree rules run
  over the rebuilt index where a broken index hides pages ([#865]).
- **The remote corpus.** Run 242 failed four remote damaged documents, which the review's debts mended; runs 243 and 244
  failed qpdf on PDFBox's zeroed object stream, paid in [#857]; 245 and 246 were green; 247 found the orphaned page of
  four iPRES documents that the rebuilt index now shows, declared in the manifest by [#875], no code changed; 248 was
  canceled by the job's 80-minute bound while its referee step ran, which [#876] raised to 100 minutes before the maintainer kept it at 80 (run 249 took 52), its one acceptance failure the quadratic walk [#874] removed. The closing run: 249, green on `main` at `f90d8b5` ([#876] merged), with all 242 remote documents.
- **Corpus**: 194 committed documents (10 generated, 36 derived, 148 contributed) and 242 remote, 436 in the manifest.
- **Left, elsewhere**: [#810] under M08; [#815], [#869], [#65] and [#66] under M06; [#829] and [#873] under M23.
- **Next**: M06 — pages and case-file assembly, not started.

[#831]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/831
[#832]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/832
[#834]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/834
[#836]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/836
[#842]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/842
[#843]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/843
[#845]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/845
[#847]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/847
[#850]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/850
[#852]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/852
[#854]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/854
[#857]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/857
[#860]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/860
[#865]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/865
[#867]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/867
[#868]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/868
[#869]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/869
[#871]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/871
[#872]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/872
[#873]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/873
[#874]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/874
[#875]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/875
[#876]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/876

## 2026-12-10 — M05's adversarial review ([#793], `docs/reviews/M05.md`)

- **How.** A fresh session (ADR 46), extent `43d2566`..`a9478ab` (10 pull requests, [#794] to [#814]). Four blind critics
  wrote 55 candidates before any justification was read; pass 2 dropped six as justified, narrowed two and raised four;
  six refuters settled 39 findings: none refuted, 22 narrowed, 17 kept.
- **The maintainer's decisions**, one question at a time, each the recommended option: `Analyze` refuses a document with
  pending changes, so ADR 62's "the plan is the whole of what `Apply` may change" holds ([#818]); in rebuild mode
  `Without` refuses a remedy the full rewrite always applies ([#817]); `PdfRepairReport.LeavesFaults` is added, and
  `PdfRepairRemedy.Loss` is renamed `LossDescription` ([#819]).
- **Fixed in the review's pull request** (10): the concept page's stale pyHanko paragraph and its copy of the section
  rules; the repairer in the layer map and the OpenSSF evidence; the roadmap's static `PdfRepair`; M05's no-op row worded
  as ADR 62 words it; the analysis's progress stages; `NeedsRebuild`'s signed case; one culture-less message; the corpus
  count in this file (193 committed documents).
- **Filed under M05** (12, [#817] to [#828]), the majors: `Without` in rebuild mode ([#817]); findings past the
  validator's cap of 1,000, orphaned pages past it neither attached nor reported ([#820]); an object the reader cannot
  produce kept by a conservative repair, not idempotent ([#821]); the hostile tests M05 requires ([#823]); qpdf never
  run on the remote damaged documents ([#824]). The others: losses the page tree's derivation drops ([#822]), tests that
  assert less than their rows ([#825]), a missing `/ID` cutting an unsigned history ([#826]), the loss accounting
  ([#827]), a silent guard and a triple Flate search in the reader ([#828]).
- **Elsewhere**: [#829] under M23 (tighter isolation tests, an FsCheck property, the save options' internal reader);
  the line-ending search's 64× amplification on a high-ratio stream noted on [#810] (M08), its unchecked stretch on [#620].
- **Left**: [#817] to [#828], then the closing on a green `Remote corpus` run.

[#794]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/794
[#817]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/817
[#818]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/818
[#819]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/819
[#820]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/820
[#821]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/821
[#822]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/822
[#823]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/823
[#824]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/824
[#825]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/825
[#826]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/826
[#827]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/827
[#828]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/828
[#829]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/829

## 2026-12-10 — M05: slices 1 to 7 and every debt merged ([#795] to [#814])

- **Done.** The corpus ([#795]): eleven damaged copies beside their originals, two of them the signed twin damaged after
  its signed revision. The reader's debts: [#635] ([#797]), [#142] and [#143] ([#799]). The repair core, slices 1 to 3
  ([#796]): `IPdfRepairer`/`PdfRepairer`, `Analyze` and `Apply`, the plan narrowed by `Without`. Slices 4 and 5
  ([#803]): signed revisions kept through `/Prev`, `PdfRepairLoss.PageIndex`, cancellation at every check, the budgets
  on the 1000-page journal. Slice 6 ([#802]): qpdf, poppler, `pdfsig` and pyHanko on the 29 damaged committed
  documents; `concepts/repair.md`, `guides/repairing-a-document.md`. Debt in [#809], [#811] and [#814].
- **The maintainer's decisions**, applied as decided when M05 opened: a service rather than the draft's static class;
  dedicated, immutable `PdfRepairOptions` given at construction; an immutable plan the caller narrows with `Without`;
  three severities ([#109]); orphaned pages attached again only beside a page tree the damage broke. Then, on [#801]:
  fix it rather than accept pyHanko's verdict as a disagreement, and amend ADR 62 to match.
- **Found: pyHanko's placement rule.** pyHanko places a signature in the newest revision whose section has a row for
  its dictionary. A conservative repair that wrote the index again listed every object, the signature's dictionary
  among them, so pyHanko moved the signature into the repair's revision (`CONTIGUOUS_BLOCK_FROM_START`, then
  `SUSPICIOUS`). After a signed revision, the section now lists only the rows that differ from that revision's own
  index ([#811]), and pyHanko gives `ENTIRE_REVISION` and `LTA_UPDATES`. [#806] closed on evidence: a shifted entry
  inside a signed revision cannot be mended conservatively, so `RequiresRebuild` stays.
- **Found: `startxref 0`.** With an unreliable history, the section named the signed revision's own `startxref` as
  `/Prev` even when it gave 0, the header, and the repaired file was rebuilt again on opening. Only an offset past 0
  is named ([#803]), and only where the view reads a section at that offset ([#807], in [#811]).
- **Found: a soundness gap in [#814].** A simplification between review rounds dropped `MayFree`'s soundness terms,
  which the mutation step caught (a table refusing a row freed object 1); then the scanned-stream path judged no
  soundness at all. Both fixed before merging: a scanned stream that gives a refused or reserved row, or a file whose
  trailer names an `/XRefStm`, frees nothing.
- **Measured** ([#809]): settling free rows from about 425 µs to 59 µs on the Distiller bibliography; `SearchFactor`
  stays 64, since one corpus stream needs 116 and the search is quadratic ([#810], under M08).
- **Moved**: [#810] to M08, [#815] to M06, `help wanted` [#65] and [#66] to M06.
- **Left**: slice 8, the adversarial review [#793], in a fresh session; then the remote corpus run at the closing.

## 2026-12-10 — M05 opened: the repair model ([#786] to [#793], ADR 62)

- M04 closed with no issue left open; nothing M05 needs waits.
- The maintainer's decisions, through questions, each the recommended option: a repair entry point (`Analyze` →
  `PdfRepairPlan`, `Apply` → `PdfRepairReport`), made a service, `IPdfRepairer` and `PdfRepairer`, when the maintainer
  read the draft; a dedicated immutable `PdfRepairOptions` given at construction (`Conservative` by default, or
  `Rebuild`; `AllowInvalidatingSignatures`, `DocumentId`); a plan the caller narrows with `Without` and never changes;
  three severities for [#109]; an ADR for the model; an orphaned page attached again only beside a broken page tree.
- ADR 62, accepted: every remedy justified by a finding of the structural profile, or the finding left alone with its
  reason; conservative mode an incremental update that never rewrites a signed revision, a remedy needing bytes moved
  left alone; Rebuild a full rewrite refused on a signed document unless the caller insists; loss never implicit;
  no-op and idempotence guaranteed; the caller's document left as it was; a new progress stage, `Repairing`.
- A probe before any code: the five damaged invoices already come out of a full rewrite with no finding left —
  silently, the dropped objects and the truncated stream reported nowhere a caller looks. That silence is what M05
  turns into a plan and a report.
- The slices are issues [#786] to [#793]; the reader's debts [#635], [#142] and [#143] are placed in slice 2.

## 2026-12-10 — M04 closed ([#784])

- **Closed.** Every issue filed under the [M04 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/5) is
  closed, 48 of 48 — the slices [#695] to [#706] and the corpus work among them:
  - the five that M04's review filed: [#757] and [#758] paid in [#766], [#759] in [#765], [#760] in [#770], [#761] in
    [#769];
  - the debts those pull requests' reviews filed: [#767] ([#771]), [#768] ([#774]), [#772], [#773] and [#777] ([#778]),
    [#775] and [#776] ([#781]).
- **Convergence rule** (the orchestrator's, 2026-12-09, following the maintainer-approved triage of M04's review, which
  sent [#762] to M23): a review or mutation finding that is pre-existing, minor under ADR 54 and shown on hand-made
  input alone is filed under M23, not M04; what a pull request introduces is fixed in it. [#779], [#780], [#782] and [#783]
  went to M23 that way.
- **Exit criteria** (`docs/milestones/M04.md`): the one the review reopened, the acceptance conditions on the corpus, is
  ticked again on [#769]'s proofs and the final runs; every criterion now names its evidence: slices, test classes,
  referees, the review's issues and the pull requests that paid them.
- **Evidence**: CI run 2171 and `Remote corpus` run 241, both green at `0d3a2ee`, the head of `main` after [#781].
  - Run 241: 23,050 acceptance tests, 23,041 passed and 9 skipped; 8,651 referee checks, 8,485 passed and 166
    skipped where the referee cannot judge the original.
  - Run 240 at `a2bd2b4`, after [#778], was the pre-check.
- **Roadmap and features**: M04 is `done`, in the roadmap and in its own file; `revisions` is `available`, its name now
  saying what M04 ships — what each signature covers and permits, the changes after it classified, the save that would
  break it refused —, and the tables are regenerated.
- **Status**: M05 is the current milestone, not started. The introduction's package row no longer says revisions are
  published: `0.2.0-preview.991`, of 2026-12-07, predates M04; they come with the next preview.
- **Review** (ADR 54): one round, no blocker or major; its two minors (the comparison note's future tense, "each
  paid in its own pull request" where [#757] and [#758] share [#766]) and three nits fixed.
- **Mutation** (ADR 53): none to run, since the change is documentation only.

## 2026-12-09 — M04: the lock check's prefixes charged, and its bound named in a refusal ([#775], [#776])

- Both found by #774's review rounds, under M04 at the orchestrator's call.
- [#776], pre-existing: `ChangeRestrictions.Named` hashes the whole prefix at each period whose length a lock gives, so a
  name of many periods under a lock of many lengths cost far more than the name's bytes the bound charged.
  `ChangeRestrictions.LookupCost` finds those lengths in one pass a lock, hashing nothing, and `NameCheck` charges them
  before the lookup; past the bound, reported and locked as before.
- [#775], from #774: the write guard classifies before and after the update, and each spends the bound in object order
  over its own changes, so the cut can move and a field the update never touched read as newly broken. The refusal and
  `write.signature-invalidated` now say that the lock check reached `PdfReaderLimits.MaxObjectLength` and took the fields
  past it as locked, this update's or not (`PdfSignatureChanges.NameBoundReached`, internal).
- Tests: a lock of 100 odd lengths against names of 99 periods reaches the bound; the guard's shape — 64 kids judged to
  the byte, field 6 filled first — refuses naming object 207 and the property. Both fail without the change.
- Review (ADR 54): one round, no blocker or major. Its minors are fixed: only the classification after the update carries
  the note, which goes with a field lock break alone. Filed under M23: [#782] (a break past the bound before the update
  hiding the update's real break of the same object). Mutation (ADR 53): 17 mutants, all killed, five by tests added for
  them — a whole name looked up, a certification broken alone past the bound, the bound spent to the byte.

## 2026-12-09 — M04: field parts, shared values and moved fields under a lock ([#772], [#773], [#777])

- **[#772]**: a field's part rewritten in place — an indirect `/V`, a font or resource its appearance names — was `Other`, so a fill that rewrote one broke a DocMDP 2 certification. `ClassOfFieldPart` makes it a fill; a
  signature field's parts (`/Lock`, `/SV`) stay `Other`, and page content still wins.
- **[#773]**: a field's `/V`, `/Lock` and `/SV` now keep their container as appearances do, so the locked parts walk of
  [#771] follows a value two fields share, or a form a locked value names that another field draws.
- **[#777]**: a field object the classification gave no field index — moved, or put to a new use — is named and locked by
  its index in the newest form: a field moved under a locked name breaks the lock on itself.
- Review round 1, two blockers: a field part anything else reached too — a link's action, a name tree — became a fill,
  and so did an XFA template. A field part is now a fill only where the signed revision reached it through its form alone
  (`IsReachedOutsideTheFormBefore`), and a part of no field — `/DR`, XFA — stays `Other`. Round 2: that walk enters
  signature fields, so a part a signed signature's appearance shares stays `Other` too.
- Tests: the value, the font and a signature field's lock rewritten under P=2, a link's action and a page's font named
  by an appearance, an XFA template; a value both fields name and a form a locked value draws; a field moved under `Group`
  locked as `Group.Name`, and an object put to use as a field under a locked name.
- Round 3 stopped the loop; #779 and #780 went to M23 under the convergence rule (pre-existing, minor, hand-made
  input only). Mutation (ADR 53): 58 mutants, 57 killed (13 tests added), 1 equivalent checked by a second agent; the
  XFA form first defined through a dangling `/XFA` it pinned is pre-existing and filed under M23 as [#783].

## 2026-12-09 — M04: the names a lock check makes, bounded in all ([#768])

- Found by #766's first review round, pre-existing: the classification made each changed field's qualified name to match
  it against the signed revision's locks, in both revisions since #759, even where no lock names fields. Many fields
  under one long partial name made that name once each: a megabyte parent and 64 filled kids made 128 names of a
  megabyte; a 16 MB parent and 125,000 kids, terabytes.
- `ChangeClassifier`'s `NameCheck` makes a name only where a lock that includes or excludes names is in force
  (`ChangeRestrictions.NamesFields`), and what the names one classification makes cost — their bytes and their links,
  in both revisions, once for each lock — is no more than `MaxObjectLength`. Past it, `limit.object` is reported once, naming the property, and each changed field matched from then on is
  taken as locked: the bound fails closed, as the lock unions' does, and a valid file reaching it lifts it.
- Tests: the bound under a lowered `MaxObjectLength` for an include lock, an exclude lock, a lock on every field and no
  lock; `HostileInputMemoryTests` holds the megabyte parent under an include lock within 96 MB allocated (66 measured).
- `limit.object`'s reference, `reference/diagnostics.md` and the threat model's names row say so; the row's known gap
  is gone.
- Review (ADR 54): three rounds. Round 1's blocker, a chain of fields whose `/T` is no string walked whole at no weight,
  made a name cost its links too, once a lock; round 2's, the product overflowing, made the check divide. Filed: [#775]
  (the write guard's two classifications cut apart) and [#776] (a lock's prefixes hashed whole). Mutation (ADR 53): 21
  mutants, 17 killed — four by test rows added for them —, 4 rejected by the compiler.

## 2026-12-09 — M04: a lock reaches an appearance its field shares ([#767])

- Found by the review of [#765] (round 3): the change walk entered each object once, crediting it to the first field that
  reached it, so an appearance stream a locked checkbox shared with an unlocked one met first could be rewritten as a fill
  of the unlocked one, `AllowedChanges`.
- `ChangeRoles` now keeps, for every reference an appearance or a part of one is reached through, its container
  (`ContainersOf`): the first reach and the later ones, as many as the references read. `ChangeClassifier.LockedParts`
  walks those containers up from the changed objects to the fields their appearances serve, makes the names of those
  fields alone, and walks back down from the locked ones, each object once each way; a change it reaches is the lock's.
- Review round 1: the first design re-walked a shared part for each field and, past a bound, counted every appearance as
  shared — six checkboxes sharing streams reached it, and any fill under any lock became forbidden; its re-walk was
  quadratic on a hostile file. Both blockers went with the redesign, which also catches a part an annotation reaches first.
- Tests: the shared stream and a form it draws, under a lock on either field or on neither; a part five fields share,
  under a lock on one of them or on an unrelated field; a form a stamp reaches first.

## 2026-12-09 — M04 review finding: revisions' ends, gaps and early rows ([#760])

- **R-13, an added object a row places a few bytes early.** `RevisionComparer.Compare` took an object whose row pointed
  just before the older revision's end for Word's layout and left it out of `Added`. The object is now read before it is
  judged, its entry giving where the reader found its header, and the older revision's bytes end at its `%%EOF` marker,
  not past the white space after it, which the reader reads through to a header. Rows 1 to 3 bytes early or late leave
  the object added.
- **R-14, the 1,024-byte tail.** `TailWindow` was an internal constant a valid file exceeds: ISO 32000 allows comments
  wherever white space is. A tail is now read a window at a time through any white space and comments, a token or a
  marker a window's edge parts read again in the next; the white space after the marker, NUL padding included, is the
  revision's. The only bound is internal: the tails together read at most the file's length, which a valid file's
  disjoint tails cannot exceed (invariant 12). No `PdfReaderLimits` property and no `limit.*` code.
- **R-16, a skipped update.** A later save whose `/Prev` names an older section leaves the update between in no revision.
  Each revision's own sections are read again for the first byte it wrote (`RevisionDefinitions.FirstPlacedFrom`), and
  the gap before it up to its first written byte; one no section of the history indexes is reported as the new
  `revision.unattributed-bytes`, a Warning, `IsReliable` unchanged since each end stands. The first cut flagged 18 gaps in
  the corpus, all false: PDFMaker writes an object stream only a later revision's `/XRefStm` indexes before an update's
  own objects, and Ghostscript's row names the line end before a header; both are now told apart, and the corpus reports
  none.
- **Decided by the maintainer** (2026-12-09): the new diagnostic code rather than `IsReliable = false`; R-13 and R-14 with
  no API change. Recorded in M04's decisions.

## 2026-12-09 — M04 review: the guard's names and the metadata a version raise hid ([#757], [#758])

- [#757]: the guard's refusal and `write.signature-invalidated` quoted a signature's field name, a string of the file of
  up to 16 MB, and each `PdfObjectChange` kept its field's qualified name as a string. Messages now name the signature
  by its dictionary's object and the change by its object and class; a change keeps the shared `FieldNameLink` and
  makes `FieldName` when asked. No public signature changed. `HostileInputMemoryTests` holds 64 fields under a 1 MB
  parent name: under 8 MB kept (134 MB before), every message under 1 KB.
- [#758]: a catalog's `/Version` or `/Extensions` change, a security store's class, counted as accompanying a metadata
  change, so the GPO's certification let an `/Info` edit through once saved under 2.0. That change now keeps its class
  and accompanies nothing; `Other` and the forbidden classes do accompany, so the forbidden change, not the metadata,
  is the one reported as breaking. The guard's shortcut for an update with no edit went: under 2.0 it writes `/Info`
  and the catalog, and is now refused under P=1.
- `M04.md`'s catalog sentence, `concepts/writing.md`, `ClassifyChanges` and the diagnostic's documentation, and the
  threat model's classification and guard tables say so.
- Review (ADR 54): two rounds, no blocker or major; round 1 filed [#768], the name made for the lock check. Mutation
  (ADR 53): 18 mutants, 17 killed — four by three tests added for them —, 1 equivalent (the catalog's class check
  before `VersionOnly`, which only a change of no key, `Unchanged`, could reach).

## 2026-12-09 — M04: a field lock follows the field the signed revision named ([#759])

- Found by M04's review (R-04 major, R-06 minor). A lock was checked against a changed field's name in the newest
  revision: renaming a locked field, moving it under another, or taking it out of `/Fields` passed as `AllowedChanges`,
  reproduced on `pyhanko-contract-locked-field-changed.pdf`.
- `ChangeClassifier.Judge` now also names a changed field as the signed revision named it, and a locked field the newest
  form no longer holds makes the change that took it out — the field above it, its `/Kids`, or the catalog, the form and
  its `/Fields` — the lock's. Older names are made once a field, under the same `MaxObjectLength` bound as the newest.
- `ChangeRestrictions.For` skips a placeholder: a signature never made declares no level and no lock in force (ISO
  32000-2, Table 233). A malformed or partial signature was made, and stays in force.
- A field above a locked one is locked too: renaming, moving or removing `Client` changes `Client.Name` (review round 1,
  major); a change of a locked field's parts — its `/Kids`, its appearances — is judged by its older name as well.
- Tests: the rename, the fill under a new name, the move, the removal with and without freeing, the same of a parent, a
  widget taken out of a locked field's `/Kids`, a lock naming another field, the placeholder; the corpus fixture's rename
  and removal refused by the save guard.
- Review (ADR 54): three rounds. Round 2's blocker, the fields above a lock's names made as prefixes, quadratic in a long
  name, is fixed by an ordinal binary search over the lock's names. Round 3 found an appearance two fields share given to
  the first alone, which predates this work: [#767]. Mutation (ADR 53): 104 mutants, 96 killed, 8 equivalent.

## 2026-12-09 — M04: the acceptance proofs behind the ticked boxes ([#761])

- The review of M04 found the copy and diff checks leaving out the 17 committed documents with a recorded password, and
  skipping in silence. `RevisionCopies` now takes every committed document but
  `pdfmaker9-word-distiller-aes128-unknown-open-password`; pikepdf and qpdf open an encrypted copy with the manifest's
  password. `RevisionCopyRefereeTests`, `RevisionCopyQpdfTests` and `RevisionDiffRefereeTests` are one test each over
  the corpus: what they leave out is written to the test's output with its reason, and each asserts a floor of what it
  judged — 248 copies, 249, 60 pairs — and the diff test every pair of acceptance row 2's documents a referee reads.
- `PdfsigRefereeTests.Signed_ranges_are_the_ones_pdfsig_reads` runs on the 14 `documents/signed/` fixtures too: all agree.
- pyHanko's `signed_revision` and `evaluate_signature_coverage()` are run live (`pyhanko_referee.py signatures`) and held to
  the manifest on the 22 signed committed documents; `WriteGuardRefereeTests` holds pyHanko's `LTA_UPDATES` on the
  insisted `/Info` edit, the disagreement M04 records.
- Unit shapes: a gap over the `/Contents` and the next object is malformed; 10,000 contiguous pairs whose only gap is the
  `/Contents` are whole-file, the bytes read bounded; lower-case `/Contents` before the range and a field packed in an
  object stream give no signature finding. White space inside `/Contents` stays malformed, as M04's coverage section says.
- The sandbox ran the referee containers itself: `dockerd` starts here, the containers reaching the network through the
  session's proxy with a local change to their start that is not committed.

## 2026-12-09 — M04's adversarial review ([#706])

- Run by a session that worked on none of M04, as `docs/milestone-review.md` describes, over `852c5d8`..`2347550` (25
  pull requests). Report: `docs/reviews/M04.md`.
- Pass 1, blind, by five critics and the session: 60 candidates. Pass 2 dropped 3 as justified, raised 3 (a debt,
  [#738], closed on a synthetic proof; [#734] paid one level deep; `status.md` describing the replaced guard) and merged
  10 more. Five refuters settled 45: none refuted whole, 26 narrowed. One refuter measured R-22 into a blocker and found
  R-46. 46 kept.
- The worst: the write guard quotes field names raw and the classification keeps one per changed field, with no total
  bound — 1 GB of diagnostics, 1.8 GB of names, from a 15 MB hand-made file ([#757]); a version raise to PDF 2.0 lets an
  `/Info` edit through the GPO's P=1 certification, `/Version` counting as accompanying the metadata ([#758]); a lock
  lost when the locked field is renamed or removed ([#759]); `Compare` dropping an added object indexed a few bytes
  early, and `TailWindow`, an internal constant a valid file exceeds ([#760]).
- The maintainer's triage of 2026-12-09, through the orchestrating session: approved as proposed — 22 fixed in the
  review's pull request, 17 filed under M04 in [#757] to [#761], 7 under M23 in [#762] and [#763]. R-32: the code kept,
  `signature.unexplained-change` after any signature, the specification aligned.
- Fixed here: the specification (nine rules, grouping by position, `Compare`'s Word rule and memory, `Undecidable`, the
  time stamp's "or", the internal guard call), the threat model's Fuzzed column and two false claims, ADR 50 and the
  validation concept page on #741's exception, progress stages, content rules, counts, M27, the guide's comparison on
  one revision, `UsageRights`' lifetime, and `features.json` in progress.
- M04 now waits on [#757] to [#761].

## 2026-12-09 — M04 slice 10 closed: the last acceptance rows, the budgets, the remote run ([#705])

- New corpus tests: `CorpusSignatureTests.Placeholders_and_usage_rights_are_described_not_trusted` and
  `Malformed_signatures_are_reported_never_trusted` (DSS-1872 and Foxit's three, remote), `CorpusRevisionTests.
  A_section_the_chain_leaves_out_is_reported_as_trailing_bytes`; the attack fixtures' coverage asserted; `pdfsig`'s
  whole-document verdict held to `WholeFile`.
- The wrapped fixture's referee note said "partial"; the library returns and documents malformed for a gap holding more
  than its `/Contents`: corrected in `build_corpus.py` and the manifest. EU DSS's sheet is 50 revisions, 49 updates —
  "48" corrected in M04, M24, M27 and `corpus-contributions.md`.
- Budgets in `docs/status.md`, about twice `RevisionBenchmarks`' ShortRun at `16561df`; the laziness test's byte bounds
  stay the hard ones. Listing and classifying EU DSS's 25 signatures: 260 ms and 73 MB, a revision compared each.
- `concepts/validation.md` and `introduction.md` name signatures; `concepts/revisions-and-signatures.md` no longer claims
  #713's gap, and says findings describe the file, never the signer.
- `Remote corpus` run 236 on `main` at `16561df` failed on DSS-1872's manifest entry alone, which did not declare the
  `signature.byte-range-malformed` slice 8 reports on it: corrected. Run 238, on this pull request's head `30133b2`,
  passed. M04's twelve exit criteria are ticked.
- The reentry test #751 bounded still timed out on this pull request: its reporter blocked the very thread that called
  `SaveAsync`, the save copying on while a write it had not awaited resumed on the pool, so the caller, started once
  `SaveAsync` returned, never came. The caller now starts before the save ([#746]).

## 2026-12-09 — M04: #713's debt — moved, early-indexed and comment-headed signatures ([#752])

- **[#744]**: a signature dictionary a later revision moved into an object stream is placed where the revision its range
  ends with wrote it. The object-stream fixture now closes its signed revision (`WholeRevision`, level `LTA_UPDATES`),
  recorded as a disagreement with pyHanko through a new `coverage` field of the manifest's signature disagreement.
  Slice 8's `signature.dictionary-in-object-stream` still reports it, from the newest definition's place (`PlaceDefect`),
  as the orchestrator chose.
- **[#749]**: a later definition is told by where its dictionary was lexed, or where its object stream's header is, past
  the white space the reader passes over; a row a byte early no longer leaves the signature `Malformed`.
- **[#750]**: a cross-reference stream's header is lexed as the chain's probe lexes it, up to `MaxTrailerLength`; a stream
  a guard left encoded loses the rows it declares instead of failing its section.
- The patch coverage #747 left at 92.1% is filled in by direct tests of `RevisionDefinitions` and `RevisionBoundaries`.
- **Review** (ADR 54): one round, no blocker or major; its minors and nits fixed. **Mutation** (ADR 53): 100 mutants,
  49 killed, 49 equivalent, 2 survivors that showed the object-stream row one byte early, fixed.
- The concept page's limits are left to slice 10, which rewrites them; the PR body says what remains true.

## 2026-12-09 — M04: slice 8's debt — classification cost, guard and content budget ([#734], [#740], [#741])

- **[#734]**: when the search for what refers to an added object misses, a second limited search starts from the newest
  catalog and each page's resources and contents, each number resolved once, before the whole-revision walk.
  `ClassificationBenchmarks`: `shadow-replace-font` 1.34 → 0.67 ms.
- **[#741]**: `MaxSignatureClassifications` counts only classifications that compare two revisions — not the newest, an
  encrypted document, an unreliable history, nor one a call kept, which serves every signature of its revision —, and
  spends itself on the oldest revisions first. `signature.checked-in-part` (Information, a content rule: the maintainer's
  choice of 2026-12-09) gives the count of signatures left.
- **[#740]**: `ContentBudget` shares `MaxContentCheckLength` between the stream rules and the classifications; a
  rewritten pair is weighed before it is decoded, its verdict kept by where and how much each view read, where neither
  `/Filter` nor `/DecodeParms` refers to anything and no end is hidden; a classification the bound stops is not judged,
  never read as a change.
- **Review**: three rounds. Round 1's major: the second search walked a dictionary many pages share once per page.
  Round 2's: a kept verdict reused for another revision's view where an indirect `/Filter` read otherwise. Round 3 found
  no blocker nor major; its minors — a verdict keyed on what each view read — fixed in the pull request.
- **Mutation**: 21 mutants; 16 killed, 6 by tests written for them — a verdict read at another length, or with an end one view hides, among them; 5 equivalent, checked by a second agent.

## 2026-12-09 — M04 slice 8: the signature rules ([#703])

- The eight rules of the `signature` family join the structural profile, each documented in its XML docs and in
  `validation-rules.md`: byte range malformed, gap not `/Contents`, revision partially covered, dictionary in an object
  stream, placeholder, permissions malformed, forbidden change, unexplained change. Identifiers and the two change rules
  as content rules: the maintainer's decision of 2026-12-09.
- They read nothing the listing and the classification do not: `SignatureCoverage.Decide` keeps why a coverage is
  malformed or partial (`SignatureCoverageDefect`), the permission reader whether a certification's terms read and whether
  a signature declares DocMDP; `PdfDocument.ListSignaturesWithin` and `ClassifyChangesWithin` run inside the validation,
  under its token, reporting no progress of their own. An unsigned document's validation reads no revision history.
- Messages name a signature by its kind: a field's name is a string of the file, which a message never quotes.
- A certification no readable field holds is not judged in an encrypted document, whose fields may lie in object
  streams read only once decrypted: the two LiveCycle certified forms of the remote corpus.
- **Review**: two rounds. Round 1's blocker: every validation classified every signature and kept every change on the
  document — a few hundred kilobytes made 175 MB and seconds. Fixed by classifying each signed revision once, keeping a
  summary per signature, and the guard `MaxSignatureClassifications` (100), the maintainer's option A. Its major: the
  listing's field walk and history reading corrupted the validation's progress. Round 2 found no blocker and no major.
- **Corpus**: every signed entry declares its signature findings — the crafted attacks by construction in
  `build_corpus.py`, the eBOE decree's unexplained change where pyHanko says suspicious, node-signpdf's placeholder.
  `Well_formed_documents_have_no_errors` leaves out the clean documents that declare an error finding.
- **Debt**: [#740] (decodings not weighed against `MaxContentCheckLength`), [#741] (the guard's counting and order).

## 2026-12-09 — M04 debt: the write guard judges the file it leaves ([#738])

- **The redesign**: slice 9's guard set the change set against the newest revision, which missed four edges a review
  filed — an object an earlier update had already broken a permission with, freed again; a metadata edit judged alone
  beside an earlier allowed fill; the metadata a plan writes of its own, never judged; containers set against the wrong
  revision — and a fifth found on the issue, a reporter editing the document while the guard classified. The update now
  builds its revision whole (`PdfWriter.FinishedRevision`, the held output's bytes), reads the file followed by it
  (`UpdatedSource`) as a read-only document, and classifies each signature twice, the signed revision against the newest
  before the update and against that file; a change breaking an (object, permission) pair not broken before is the
  update's (`SignatureGuard.NewlyBroken`). One classifier, the revision judged the one written.
- **Review round 1** found one major: a signed file whose index is repaired after opening writes a whole section with no
  `/Prev`, which read alone holds one revision, so a check on the updated history's count skipped the judgment silently.
  The signed revisions are now opened from the history read before the update, never from the file written's. Minors:
  the classification moved inside the save (`Before` only lists, so no reporter runs outside an operation); the internal
  `WouldBreakSignatures` takes the save's options, so the check judges the revision a save under PDF 2.0 writes; positive
  controls beside each test whose save is not refused; the docs say the cost (two classifications a signature), that a
  further change to an object already broken is not told apart, and that a version raised alone is never judged.
- **Chosen without asking**: item 4 of the issue (a forbidden change hidden behind an earlier break of the same object
  and permission) is accepted and documented — the verdict is already `ForbiddenChanges`, and only the caller's own edit
  reaches it. ADR 60's sentence on the guard is corrected as the maintainer approved on 2026-12-09, recorded in M04's decisions.

## 2026-12-09 — A reentry test that hung the suite ([#746])

- `ReentryTests.A_read_made_while_an_asynchronous_save_runs_on_another_thread_…` held the save's reporter on a pool
  thread until the caller, also on the pool, read and released it. The caller's `Task.Run(WaitAny)` was queued from the
  very thread the save then resumed on, into that thread's local queue: once the reporter held it, only a steal could run
  the item, and a saturated pool steals nothing. Reproduced at 3 hangs in 640 concurrent runs; the CI's 45-minute timeouts
  on #743 and #745 were this.
- The caller now runs on a thread of its own, and both sides wait under a two-minute deadline: 0 hangs in 1,280. The
  library already awaits with `ConfigureAwait(false)`; nothing in `src/` changes. No other test blocks a thread on a save.

## 2026-12-09 — M04: a rewritten signature placed in the revision it signed ([#713])

- Batch A tried revision views and backed out: R×K. `RevisionDefinitions` looks an object number up in a revision's
  own cross-reference sections, then older ones', newest first, without opening a view.
- Two phases: the walk asks for each signature whose newest in-file definition (of the signature, or of the object
  holding it direct) lies past the end of the revision its range ends with. `DescribingSink.Finish` then reads each
  section once for all of them, streaming rows and keeping only those asked for, and decides those signatures again.
- A table is lexed in a window growing ×8 up to `MaxXRefSectionLength`. A stream is read at its section as the chain
  read it (`ReadWhereChainPlaces`) and decoded whole. A hybrid table's rows stand. A broken section keeps its rows and
  settles the rest not found; rows a stream's data lacks are lost. A definition that cannot be lexed leaves the
  newest's description.
- Left: a signature a later revision moved into an object stream stays `Malformed`, as the crafted fixture of [#701]
  records ([#744]).
- **Review**: four rounds, stopped at round 4. The blockers were an unbounded row cache (OOM at 14 xref-stream
  revisions), shapes left out, and a quadratic `Fail`; all fixed.
- **Mutation** (ADR 53): 248 mutants, 45 claimed equivalent; the second agent disagreed on 10, which showed a count the
  window cut read as unreadable and a guard-cut stream refused — both fixed — and two narrower gaps filed as [#750]; a
  revisit placed by the row offset, not the header, is [#749].

## 2026-12-09 — M04 slice 10, signatures half: a classifying benchmark and the site ([#705])

- `RevisionBenchmarks.ClassifyEach` opens the document, lists its signatures and classifies the changes after each, on a
  fresh document each time since a classification is kept. ShortRun in a sandbox: EU DSS's 25 signatures 318 ms and
  73 MB against 0.46 ms to open it, each signature comparing its signed revision with the newest; the United States
  Code's one signature 16 ms and 1.4 MB; the unsigned journal measures the listing alone.
- `concepts/revisions-and-signatures.md`: what a signature covers — the byte range read as hostile, the coverage table,
  the revision it closes —, how permissions are read, and what the library does not claim (covered is not valid, no
  rendering, no decryption, [#713]'s gap), linking validation and writing for slices 8 and 9.
- `guides/revisions.md`: listing signatures, their coverage and their permissions.
- `corpus.md` and the schema already said what M04 asks of `revisions`, `signatures`, `derivedFrom`, the referee and the
  usage-rights exception; the manifest example gains a real signed, derived entry.

## 2026-12-09 — M04 slice 9: the write guard ([#704])

- **`SignatureGuard`**: before an incremental update, from `DocumentRewriter.Rewrite` ahead of the save's operation (the
  history and the signatures are operations of their own, which a save refuses inside it), the change set is set against
  each signature closing a revision — a number the signed view lacks added, one it defines changed or rewritten
  unchanged, one removed freed, an `/Info` taken out of the trailer freeing the dictionary it named — and classified by
  slice 7's internal `ChangeClassifier.Classify(signature, older, newer, diff)`, the document itself the newer side.
  Signatures are read first; the history only where one closes a revision.
- **Refusal**: `PdfSignatureInvalidationException` with `FieldName` and `Permission` (nullable, null for a full rewrite;
  a second public constructor) — confirmed by the maintainer. Insisted: one `write.signature-invalidated` a signature and
  permission, recorded first in the save's diagnostics. Not judged, so not refused: an encrypted document (the save then
  refuses for encryption), an unreliable history, an undecidable coverage; no report, M04's guard and traps saying none.
- **ADR 60** amended, *The write guard*, text drafted here and approved by the maintainer on 2026-12-09.
- **pyHanko**: an `/Info` edit under the GPO certification is refused by the guard and allowed by pyHanko (`LTA_UPDATES`,
  `DocInfoRule`/`MetadataUpdateRule`), slice 7's recorded `Metadata` disagreement; the integration proof uses a page's
  `/Rotate` (refused; insisted, pyHanko `SUSPICIOUS`) and a DSS update (allowed; pyHanko `LTA_UPDATES`). M04.md amended.
- **M03's tests**: `CorpusIncrementalTests` insist (byte preservation, not permission), and hold that no report is made on
  a file without a certification; an update's progress now opens with the guard's `Enumerating` reports; a cancellation
  test reads the signatures first so that its cancel lands in the scan.
- **Review**: round 1 kept a major — the guard read the document before the save's busy check, so a save from a save's
  reporter or beside a pending `SaveAsync` read and classified before being refused — fixed (busy check and option check
  first, the guard's exceptions delivered in an asynchronous save's task); minors fixed (a guard the signed view reaches
  reported in the document's diagnostics, the public overloads' exception docs, the save's progress stages, a false cost
  claim), and three edges filed as [#738] (an earlier update's change to a touched object counted, metadata judged over
  the change set alone, the update's own PDF 2.0 metadata unjudged).
- **Mutation**: 30 mutants over the guard and its wiring — 19 killed by the tests, 5 by tests written for them, 6
  equivalent (a signature's revision implies a reliable history, a decidable coverage and a known end; an empty diff is
  intact; an `/Info` replaced is a metadata change either way).

## 2026-12-09 — M04 debt batch A: the signature listing's keys and windows

- [#714]: a direct signature value is known by the indirect object it is written in — where its chain of references
  ends — and the keys and indexes that lead to it there, the same whichever instance the reader's cache gives; a node
  holds one step of the path, made into a string only for a value handed. Identity stays the fallback.
- [#717]: a key on the way to a direct dictionary written twice gives no location (`DuplicateKey`); the holder's keys are
  read to its `>>`, an `endobj` or the input's end. A reference to a reference is keyed, and handed, by the object its
  chain ends at, found once a number.
- [#716]: the lexing window grows past `MaxObjectLength` by the white space and comments before the header, capped at
  the guard, as the reader allows ([#428]). [#723]: the distance to a revision's end is bounded as a long before its cast.
- [#715]: `PdfSignatureInfo.ByteRange` keeps the first 64 integers, `ByteRangeCount` how many; the maintainer chose it.
- [#713] withdrawn: placing a rewritten dictionary through the signed revision's view cost that revision's whole index
  per signature (round 1, 7.4 s against 0.25 s), then per revision kept alive (round 2, 4.3 GB for a 2.3 MB file). One
  view at a time still costs revisions × index; a cap would be a new guard. The known gap stays; the issue says why.
- **Review**: three rounds; round 3 had no blocker nor major, its minors fixed in the final pass (a path built lazily,
  a chain's last object handed). **Mutation** (ADR 53): see the pull request.
- No corpus document changes its listing; the full unit suite is green.

## 2026-12-09 — M04: every lock a signature declares ([#725], [#736], [#728], [#729])

- **[#725], [#736]**: a field that reaches a signature dictionary handed at another field (a kid inheriting `/V`, or
  a second field naming it) passes its `/Lock` to the sink (`SignatureSink.TakeLock`). The describing sink adds it with
  `SignaturePermissionReader.AddLock`: `Lock` is the union of every field's lock, and what is in force follows.
- **[#729]**: every `/FieldMDP` transform of a `/Reference` is united into `ReferenceLock`.
- **[#728]**: the unions' bound weighs 8 bytes a name, the reference a union keeps, against `MaxObjectLength`.
- A union equal to one of its locks gives that lock back (`Kept`), so a lock reached again is a known pair, weighed
  once. Two locks of one action over one shared `/Fields` unite weighing nothing.
- **Review**: two rounds, stopped at round 2. Round 1's blocker was the bound charged again for a lock shared by
  1,100 kids, or by a repeated FieldMDP entry, which made a 106 KB file report `limit.object`. Round 2 found a minor
  (locks written apart over one list) and nits, all fixed.

## 2026-12-09 — M04 slice 6: what each signature lets change after it ([#700])

- `PdfSignatureInfo.Permissions` → `PdfSignaturePermissions` (`DocMdp`, `Lock`, `ReferenceLock`, `FieldLock` as their
  union, `LockDisagrees`, `UsageRights`, `LegacyDigestMethod`), with `PdfFieldLock` and `PdfFieldLockAction`: the shape
  the maintainer decided on 2026-12-08.
- Readings: DocMDP `/P` is 2 when absent or null. A value that cannot be read is the most restrictive: 1 for an
  access permission; All for a lock with an unknown action, a `/Fields` that is no array, an `/Include` name that is
  no string, FieldMDP parameters or a `/Lock` that are no dictionary, or an encrypted `/Include`. Usage rights come
  from a transform of their own kind first.
- `SignaturePermissionReader` serves a whole listing and reads what the file shares once, by object id. It caches
  indirect `/Reference` arrays and entries (kind and digest only), FieldMDP locks, locks, `/Fields` arrays and names.
  Names are kept once and compared by identity; unions are memoized per pair and bounded listing-wide by
  `MaxObjectLength` names under `limit.object`.
- **Review**: eight rounds, the cap. Each round's blocker was a hand-made shape whose time or memory grew past the
  file: a shared lock decoded per signature, a long shared name hashed per element, per-signature unions, reference
  entries reparsed after eviction, reference dictionaries kept by the caches. The spec findings were a null `/P`,
  usage rights read from any signature, and an encrypted inclusion read as locking nothing.
- **Corpus**: `CorpusSignaturePermissionTests` holds the committed signed documents to pyHanko's `docMdp` and
  `fieldMdp`.
- **Debt**: [#724] (M16), [#725], [#728], [#729].

## 2026-12-09 — M04 slice 10, revisions half: budgets, laziness on remote documents, the site

- **`RevisionBenchmarks`** (`MemoryDiagnoser`): open, open and enumerate, open revision 0, compare the last two — over EU
  DSS's sheet of 50 revisions and the United States Code where `fetch_remote.py` fetched them (a `ParamsSource` leaves them out
  otherwise, so the manual benchmarks workflow never fails on a missing file), and over the committed 1000-page journal after
  an incremental update the setup writes. Classifying the changes after each signature joins as a fourth benchmark once
  slice 7 lands.
- **`CorpusRevisionTests.Opening_a_revision_reads_only_its_own_index`**: a recording source counts every range read.
  Opening revision 0 reads nothing past its end, and outside its header window, its tail window and its own index (from its
  first-written section, a hybrid stream included, to its end) at most one object window, its catalog; enumerating reads
  nothing outside each revision's sections and a trailer window past its end, 8 KB a revision at most. It runs in the remote
  suite's acceptance step, skipping a remote file not fetched; the journal always runs. A first bound, "no more than
  opening the whole document", failed on the journal, whose update is smaller than the catalog's window: the ranges are
  the condition, not the totals. The review then found the catalog allowance wide enough to pass EU DSS wherever its reads
  fell, and enumeration checked by totals alone: both are now held by the ranges read; and corrected the page's figures
  (the United States Code's revision 0 reads under a megabyte, enumeration a few kilobytes a revision) and its account
  of what a comparison leaves out (an object the older revision lacks or frees, pointed back into its bytes).
- **Site**: `concepts/revisions-and-signatures.md` (explanation; its signatures section marked for slices 8 and 9),
  the guide linked to it, `introduction.md`, `docs/architecture.md` §3.1 (views and the comparison). The diagnostics
  reference already listed the two `revision.*` codes.
- Figures in `status.md`; the budgets themselves wait for the whole slice.
- **The remote corpus run locally** for the first time since the revision history landed: one remote file, WordPerfect's
  linearized NUREG report, failed the revision count. Every offset in it is one byte off, so the library rebuilds its
  index and takes each trailer as a revision, as pyHanko does: 6, not the linearized pair's 5 the manifest recorded.
  `build_corpus.py` now joins a linearized pair only where the newest `startxref` names a section, and the entry's
  disagreement is removed — the one change among the 97 disagreements it recomputes.

## 2026-12-09 — M04 slice 5: signatures and their coverage ([#699], [#625])

- `PdfDocument.GetSignatures(progress, token)` → `PdfSignatureInfo` (`FieldName`, `Kind`, `Filter`, `SubFilter`,
  `SigningTime`, `ByteRange`, `Contents` as a `PdfFileRange`, `Coverage`, `Revision`), under ADR 61, cached once a call
  completes and kept only when no walk guard cut it; the members, `Enumerating` and the listing of placeholders are the
  maintainer's decisions of 2026-12-08.
- The walk is M03's, generalized: `/FT` and `/V` both inherited ([#625]), a node entered again only when an entry
  brings what none did, three entries at most; each signature dictionary handed to a sink as found, nothing kept by
  the walk. M03's full-rewrite refusal runs on it; ADR 60 got the minimal amendment the maintainer chose.
- `/Contents` is found by lexing the dictionary's own bytes with the M01 lexer, in a window growing eightfold up to
  `MaxObjectLength`, stopping at any object or section keyword; a direct `/UR3` (LiveCycle's cerfa 14880) is lexed in
  its holder along the keys that lead to it.
- Coverage weighs every range value against the file's length before use and holds the gap to exactly `/Contents`;
  the end is placed against slice 2's history, a revision covered by an end anywhere from just past its `%%EOF` to its
  end (white space and NUL included).
- **Review**: five rounds, stopped at round 5. The blockers were a direct `/UR3` in a real file, a lexing run past
  `endobj`, retention, a qualified name blown up by a shared `/T` (now bounded under `limit.object`) and a quadratic
  name weight.
- **Mutation**: 101 mutants. All killed or equivalent (checked by a second agent), except C22, which only a file over
  2 GB tells apart: [#723].
- **Corpus**: `CorpusSignatureTests` holds every committed signed document to pyHanko's byte range, coverage and
  revision. `PdfsigRefereeTests` holds the ranges to `pdfsig`'s.
- **Debt**: [#713] to [#717], [#723], all under M04.

## 2026-12-09 — M04: revision views with no `startxref` of their own (#721)

- **The stale `startxref`**: the reader now looks for the tail's `startxref` even where a revision's view reads its
  chain from its newest section, and records where the chain started (`FileStructure.ChainReadFrom`).
  `file.startxref-wrong` reports a `startxref` naming another section than that one — the previous revision's, in
  Word's table-then-empty-table update — where `file.startxref-missing` used to say none was there. A view whose
  tail holds none at all still reports it missing.
- **A rebuilt history**: a revision the rebuild's scan found by its trailer has no known section start; its view
  rebuilt its index from nothing only by chance, and otherwise read the older revision's `startxref` and its chain —
  object 4 null instead of the update's. It is now rebuilt (`PdfFileReader.RebuildIndex`), `xref.rebuilt` reported.
  Opening it from a found `xref` keyword was the alternative, left: the rebuild already reads the view's bytes and
  keeps the last definition.
- **Proof**: three tests in `RevisionOpenTests`; the two that hold the fix fail without it.

## 2026-12-09 — M04 slice 7: classifying the changes after a signature

- **`PdfDocument.ClassifyChanges(signature, progress, token)`** → `PdfSignatureChanges` (`Verdict`, `NotAnalyzedReason`,
  `Changes`, each a `PdfObjectChange`: `Id`, `Kind`, `Class`, `BrokenPermission`, `FieldName`) — the shape put to the
  maintainer through the orchestrating session, kept until an answer. The signed revision and the newest open as views
  and are compared as `Compare` compares them, an object the signed revision does not define counted as added whatever
  bytes it points to (slice 4's undelete case). `ChangeRoles` walks each view's structures — field tree, pages'
  `/Annots`, DSS, `/Perms`, `/Info`, XMP — iteratively, each number once; containers are compared key by key.
- **Decided without asking** (PR body): permissions are read from the signed revision, never the newest — a test showed
  an update re-pointing `/Perms /DocMDP` passing as allowed otherwise; `Metadata` is allowed beside another change and
  breaks a certification alone (slice 9's `/Info` edit refused); a time stamp's appearance and a visible time stamp are
  `NewSignature`, as pyHanko qualifies them; a signature that closes no revision is `NotAnalyzed`
  (`NoRevisionClosed`, #720, written in `M04.md`).
- **Proof**: `ChangeClassificationTests` (each class, each attack, locks, the reasons not to classify, cancellation at
  every check); `CorpusSignatureTests` — every committed signed document classified at pyHanko's recorded level, the
  crafted fixtures of #701 forbidden where pyHanko is suspicious or past the permission; the integration suite runs
  pyHanko's `evaluate_modifications` in its container. 19 of the 27 remote signed files fetched here agree too.
- **Review**: five rounds. Round 1 kept a major (page content reached through the DSS, `/Info`, `/Metadata` or an
  appearance kept their class) and three blockers (names and lock matching quadratic, shared locks copied per field,
  a newest revision without `%%EOF` threw); rounds 2 to 4 kept regressions of those fixes (a store renewed in place
  forbidden, a store entry the catalog also reaches allowed, a `/Data` back to the catalog); round 5 none.
- **Mutation**: 69 mutants over the defenses, 30 killed by the existing tests, 28 by new ones, 7 equivalent; the
  second agent refused 4 equivalences, whose tests found the search for what refers to a new object starting from the
  trailer alone — fixed, reviewed twice; its last minor, a full walk where a redefined resource refers, is [#734](https://github.com/AdCodicem/AdCodicem.Pdf/issues/734).
- **Corpus**: `build_corpus.py` reruns pyHanko with its `/VRI` check relaxed where that check alone calls a revision
  suspicious (EU DSS's sheet, NeoOffice, PostSignum, the Czech plugtest), recording the level it then gives; Legilux's
  seal, whose store reuses number 48, joins `REFEREE_LIMITS`.

## 2026-12-09 — M04 slice 4: comparing revisions

- **`PdfRevisionHistory.Compare(older, newer, progress, token)`** → `PdfRevisionDiff`: `Added`, `Changed`,
  `RewrittenUnchanged`, `Freed` by identifier (the shape proposed to the orchestrating session), under the new stage
  `PdfProgressStage.Comparing`. Both revisions open as their views, under the comparison's token and reporter; only the
  numbers whose entries differ between the two indexes are read, then compared by the internal `PdfObjectComparer`:
  direct content in depth with an explicit stack, references by identifier, streams by dictionary and encoded bytes,
  then decoded bytes under the document's limits. Containers are compared by what they hold. An object the older view
  does not index but whose bytes lie inside the older revision (Word's stream named only by the next revision) is not
  added. A guard the views reach is recorded in the document's diagnostics.
- **Proof**: `RevisionCompareTests` (57); on the corpus, PDFMaker's updates differ by their metadata alone,
  Illustrator's last by a page's content stream, Word's empty update by nothing; the integration suite holds each
  consecutive pair to a pikepdf script over the two copies (34 pairs agree locally, Word's hidden-object pairs and
  repaired copies not judged).
- **Review**: two rounds — round 1 kept a major (one object placed apart by two views that recover their indexes
  differently, listed rewritten) and two blockers by the scale on hand-made valid files (a freed container listed, a
  stream a guard cut vouched identical), all fixed; round 2 two minors (the views' checks not counted, a decoding guard
  not reported), fixed.
- **Mutation**: 99 mutants, 44 killed, 45 survivors killed by new tests but the equivalents (null entries the parser
  never stores, singletons compared by reference, positions no two objects share).

## 2026-12-09 — M04 slice 3: opening and extracting a revision

- **`PdfRevision.Open()`** gives the document as it was at the revision: a `PdfDocument` with a public `IsReadOnly`
  (the maintainer's decision of 2026-12-08), opened over `RevisionSource`, the document's source cut at the revision's
  end, with the document's options (encryption left to the view's `IsEncrypted`). Its chain is read from the
  `startxref` in its tail, or, where the tail holds none (Word's table then empty table), from its newest section
  (`PdfFileReader.StartXRefOverride`), its structure recording no `startxref`, which a validation of the view reports.
  `SetObject`, `AddObject`, `RemoveObject` and `SetInfo` throw on it; a save over the file it reads is refused.
- **`CopyTo(Stream)`** writes the first `End` bytes through one pooled buffer.
- **Proof**: `RevisionOpenTests` (a source that records every read: nothing past the end, no stream data), and the
  integration suite hands each revision's copy to qpdf (`--check`, `--show-npages`) and pikepdf (pages and object
  numbers), skipping copies of an unreliable history, without a `startxref`, or that qpdf must repair.
- **Review**: two rounds — round 1 (two lenses, the corpus's 248 views) found no blocker or major: a view saved over
  the parent's file, the missing `startxref` unreported, and qpdf's check of a linearized original's copy warning of
  the producer's hint tables (exit 3) were fixed; round 2 a minor, filed.
- **Mutation**: 44 mutants, 28 killed by the tests, 8 survivors killed by new tests, 5 equivalent; one survivor shows a
  view of a rebuilt history reading an older chain, filed with the stale-`startxref` report as [#721].

## 2026-12-08 — M04 slices 1 and 2: the revision history

- **Slice 1** ([#695]): the chain already recorded each section's place, kind and trailer; opening now keeps where a
  cross-reference stream's data ends (`XRefSectionRecord.DataEnd`) and the trailer keywords a rebuild's scan met.
  M01's laziness test is unchanged.
- **Slice 2** ([#696]): `PdfDocument.GetRevisions(progress, token)` → `PdfRevisionHistory` (`Revisions`, `IsReliable`,
  `TrailingBytes`), `PdfRevision` (`Index`, `End`, `StartXRef`, `Sections`, `Trailer`), `PdfXRefSection` and
  `PdfXRefSectionKind` — the shape the maintainer decided on 2026-12-08 —, under ADR 61, cached once a call completes,
  reported under the new `PdfProgressStage.Enumerating` (also the maintainer's decision, shared with slice 5).
  - A section written past the newer one whose `/Prev` names it is that one's save: a linearized pair is one revision.
    pyHanko counts the first-page section apart: 59 committed files differ by exactly one, recorded by [#694].
  - An end is found in a window after the last-written section, the trailer read again with the lexer; where no
    marker follows but the next save's `xref` or object header does (Word's table then empty table,
    `handwritten-dual-startxref`), the revision ends there.
  - A rebuilt history is reconstructed from the scan's trailers, the newest `MaxXRefSectionCount`, unreliable.
- **Review**: three rounds. Round 1 (four lenses) kept 2 blockers — a rebuilt history allocating for every trailer the
  scan met, and a chain other guards ended still called reliable —, 1 major — a rebuilt table's offset, now documented
  as its trailer keyword's —, and minors and nits, all fixed; round 2 a minor; round 3 reviewed the end taking in the
  white space after `%%EOF`, which the signatures session asked for (`MarkerEnd` kept internally for coverage).
- **Mutation**: 123 mutants, 59 killed by the tests, 41 survivors killed by new tests, 18 equivalent; it found a trailer
  whose `<<` the window parts and a cut `obj` keyword, both fixed. [#718] (a trailer past 2 GB) filed under M23.
- **Corpus**: `CorpusRevisionTests` holds the 158 local documents to pyHanko's count, the linearized 59 to the recorded
  disagreement.

## 2026-12-08 — The remote verdicts from GitHub's runners, and schema tests that prove their rule ([#708], [#710])

- **[#708]**: `Remote corpus` gains a `workflow_dispatch` input, *record-referee-verdicts*, and a job of its own that
  holds no secret: it fetches the remote corpus, runs `build_corpus.py --remote` in `alpine:3.21` — the integration
  referees' container — and keeps the manifest as an artifact. Run 48185627503 reached all 242 documents; only the seven
  entries this sandbox could not fetch took new expectations, every other verdict agreeing with the committed one.
- `tests/corpus/build/requirements.txt` now pins all 26 packages, installed without resolution; `--remote` exits 3 when
  a document is missing, which the job tells from a failure; the OpenSSF evidence (`docs/security-assessment.md`,
  `ARCHITECTURE.md`'s actors and dependency policy) says what the job reaches.
- **[#710]**: `CorpusManifestSchemaTests.Problems` walks only the subschemas that refuse — no `if`, no `not`, no branch of
  an `anyOf` or a `oneOf` that holds — and leaves out the keywords that only gather; one mistake gives one problem.
- **Review** (ADR 54): round 1 found two majors — a branch of a holding `anyOf` still listed, and "pinned" claimed of a
  file that pinned only the top level — fixed; round 2 none.

## 2026-12-08 — The signed twin and the crafted fixtures ([#701])

- **Fourteen files** under `documents/signed/`, each a function of `build_corpus.py` named by its `derivedFrom`: the
  signed twin; P=2 then a fill and a countersignature; P=1 then a DSS and a document time stamp; a comment under P=2 and
  under P=3; a locked field changed beside an unlocked one; shadow *hide*, *replace* by font (a `/Differences` that
  draws 9 for 1) and by a field's appearance, *hide-and-replace*; an incremental saving attack; signature wrapping (the
  second range moved to a copy of the signed bytes); universal signature forgery (a zero `/ByteRange`); the signature
  dictionary redefined in an object stream.
- **No key committed**: the test PKI's RSA keys come from primes drawn from a seeded generator, since the pre-commit
  hooks (`detect-private-key`, `gitleaks`) rightly refuse private keys.
- **Reproducible**: pyHanko's clock, `tzlocal`, `os.urandom` and `uuid4` are fixed per transformation; pyHanko's
  messages list sets in hash order, so the script sorts those lists (the review of #694 had foreseen it). `--signed`
  rebuilds the same bytes under other seeds, zones and locales.
- **pyHanko's verdicts**: the allowed changes are `FORM_FILLING` and `LTA_UPDATES`; the attacks `SUSPICIOUS` or
  `UNCLEAR`; the appearance *replace* a `FORM_FILLING`, as the milestone's trap says. pyHanko has no rule for
  annotations and calls both comments suspicious: `REFEREE_LIMITS` records `ANNOTATIONS` as the library's level, a
  signature `disagreement` that may now carry a level.
- **Findings**: three fixtures carry `file.size-wrong` — pyHanko's writer leaves `/Size` one high when an update defines
  no new object — read from qpdf's own warning; the shadow variants `page-tree.page-orphaned`, by construction.
- **Review** (ADR 54): round 1 found two majors — the crafted signatures' revision and level read as the library's
  answer, and a wrapping unlike the published one — fixed: `REFEREE_LIMITS` records `closesNone` and `notAnalyzed`
  beside pyHanko's answer, and the `/ByteRange` is rewritten in place (Mladenov et al. 2019). Round 2 found none.
- **Debt**: [#720] — `NotAnalyzed` for a coverage that closes no revision, which the fixtures expect and the milestone
  does not list yet (slice 7).

## 2026-12-08 — pyHanko's expectations in the manifest ([#694])

- **Schema** (`tests/corpus/manifest.schema.json`): `expect.revisions` (pyHanko's `total_revisions`) or
  `revisionsNotCounted` (its error); `expect.signatures` — field, kind, `signed_revision`, byte range, coverage,
  DocMDP and FieldMDP, the modification level under the default diff policy (`SUSPICIOUS` with pyHanko's message) —
  or `signaturesNotListed`; `revisionsDisagreement` and a signature's `disagreement` where the library numbers
  otherwise; `derivedFrom` (source and the function of `build_corpus.py`), replacing "derived from …" producers.
- **Script**: `build_corpus.py --committed-only` (now every committed entry, its own included) and `--remote` run
  pyHanko 0.38.2, pinned as the integration referee pins it, never our reader. Two runs give the same bytes.
- **One disagreement only**: pyHanko counts a linearized file's first-page section as a revision (59 committed files,
  +1 each, as slice 2's session measured). A "one save, one revision" rule for sections no `%%EOF` separates was
  written, then dropped: the milestone counts each section ("six updates" over Russian Publication 1's hybrid index),
  and so does slice 2.
- **Usage rights**: coverage from the file's `%%EOF` positions, decided as pyHanko decides it; the revision, for a
  `/UR3` held directly, the one its range reaches; pyHanko's diff analysis from there. pyHanko calls the Canadian
  forms' `/UR3` added after their certification a suspicious modification, recorded as such.
- **Model**: `CorpusSignature`, `CorpusRevisionsDisagreement`, `CorpusDerivation`, with `ExpectedRevisions` and
  `ExpectedRevision` for slices 2 and 5; schema tests for each new rule, and cross-entry checks.
- **Review** (ADR 54): round 1 found one blocker (a file pyHanko cannot read read as holding no signature) and three
  majors (usage rights held directly, a direct `/V` crashing the run, the `--remote` docker command), fixed.
- **Debt**: [#708] (seven remote files unreachable here: web.archive.org reset, GitHub attachments 403), [#710] (the
  schema tests' refused cases match a keyword anywhere).

## 2026-12-08 — M04 opened

- **Opened.** M04's slices are issues [#695] to [#706], the adversarial review last, each with the `Blocked by` lines
  the `Tracking` workflow mirrors. The corpus work has two issues of its own, so that it runs beside the reader's
  slices: [#694], pyHanko's expectations in the manifest (`expect.revisions`, `expect.signatures`, `derivedFrom`),
  which slices 2 and 5 are proved against, and [#701], the signed twin of our contract and the crafted fixtures, which
  slice 7 is proved against. [#625] names slice 5, which pays it. [#65] (`help wanted`) moved to M05, the first
  milestone it unblocks that has not started. The roadmap marks M04 in progress.
- **The maintainer's decisions**, put through questions at the session's start and recorded in `M04.md`, each the
  recommended option:
  - revisions and signatures through `GetRevisions` and `GetSignatures`, methods taking a reporter and a token
    (ADR 61), cached once a call completes;
  - `ClassifyChanges(signature, progress, token)`, a call of its own, so that `PdfSignatureInfo` costs no comparison;
  - a revision opened as a read-only `PdfDocument`, with a public `IsReadOnly`;
  - `PdfSignatureInvalidationException` gains `FieldName` and `Permission`.

  Every other question of M04 is settled by the maintainer's standing instruction of 2026-12-08: the recommended option.
- **T25** was fixed by M02 (`3efb5e6`, #31) and the QMF manual is supported: the first exit criterion is ticked, and
  slice 1 records the sections only.
- **Order.** Slice 1 and [#694] first, in parallel sessions; slices 3 and 4 beside 5 and 6 once slice 2 is merged;
  [#701] before slice 7; slices 8 and 9 in parallel; then slice 10 and the review.
- **Review and mutation**: none to run, since the change is documentation and tracking only.

## 2026-12-08 — M03 closed ([#688])

- **Closed.** Every issue filed under the [M03 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/4) is
  closed, 39 of 39:
  - the five that M03's review filed, [#666] to [#670], each paid in its own pull request;
  - [#689], which the closing's own review filed and [#690] paid. M03's corpus theories left out any document with an
    `unsupported` reason, even one limited to other tests, so the two [#47] remote documents never met them.
- **Exit criteria** (`docs/milestones/M03.md`): the four left unticked are now ticked, each with its evidence:
  - no signature and no conformance claim broken in silence: ADR 60 as amended, the refusal and the insisted path, and
    veraPDF after a rewrite and after an update;
  - the acceptance conditions pass on the corpus in CI and on `Remote corpus` run 229;
  - the unit test classes for each behavior;
  - the referees and their round trips ([#618], completed by [#669]).
- **Evidence**: CI run 1986 and `Remote corpus` run 229, both green at `b4213f4`, the head of `main`.
  - Run 229: 20,985 acceptance tests, 20,982 passed and 3 skipped (the [#47] laziness test twice, the private
    manifest); 8,104 referee checks, 7,949 passed and 155 skipped where the referee cannot judge the original.
  - Run 228 had given the same counts at `950be49`, but CI run 1976 there ran its unit job past the 30-minute timeout
    twice, its one re-run included. [#691], filed under M23, was paid first, in [#692], which changed tests, so the
    closing waited for a new remote run on its merge.
- **Roadmap and features**:
  - M03 is `done`, in the roadmap and in its own file.
  - `streaming-writer`, `output-version`, `determinism` and `cancellation` are `available`, and the tables are
    regenerated.
  - `output-version` is now worded "when what is written needs it": merging is M06's.
- **Status**: M04 is the current milestone, not started. The introduction's package row now names saving, which preview
  `0.2.0-preview.991` ships.
- **Decisions**: the maintainer answered [#670]'s two public API questions on 2026-12-08, taking the recommended option
  each time:
  - `PdfString.FromText` refuses a lone surrogate;
  - reads are refused during a pending save.

  Every other M03 question was settled by the maintainer's standing instruction, with its recommended option.
- **Review** (ADR 54): two rounds.
  - Round 1, one reviewer, one major: [#689], filed under M03 and paid before the closing. It also raised nits, which
    were fixed.
  - Round 2 found no blocker and no major. Its four nits were fixed: the evidence named and the signed remote document
    that pyHanko cannot judge.
- **Mutation** (ADR 53): none to run, since the change is documentation only.

## 2026-12-08 — CI's unit job sized from measurement ([#691])

- **Symptom.** `Build and unit tests` went from about 11 to 21–30 minutes and timed out twice on 2026-12-08, once on
  `main` (CI run 1976). The unit step jumped from 709 to 1,215 s at a single commit, [#674]'s `ce11c2b`.
- **Cause.** `PdfName` interns every name for the life of the process ([#37]). [#674]'s
  `A_dictionary_of_a_million_entries_is_written_whole` interned a million keys, about three million live objects. Every
  full collection after it walks them, and the `timing` collection runs last, alone, and forces thousands. Its heaviest
  test took 84 s alone and 367 s behind the million keys. A heap dump at the start of `timing` then found 200,000 more
  names: `HostileInputTests`' null-keys test interns `K0` to `K199999`. It runs beside the million-entry test, which
  therefore found those names already there and left them.
- **Fix, tests only.** A helper, `ForgottenNames`, takes a test's numbered range back out of the intern table, by
  reflection, whoever interned it. The library compares names by value. The two test comparers that compare names by
  reference meet no name of the range. No test was skipped or loosened.
- **Measured.** Locally (4 cores, with coverage) the suite went from 2,172 to 1,099 s, and `timing` from 1,899 to 822 s.
  In CI the unit step took 751 s on run 1980 (the first fix) and 840 s on run 1983's re-run (the whole change), the job
  18 to 21 minutes. The timeout is now 45 minutes, more than twice that. The slowest tests that remain take minutes each:
  the memory walks that sample every sixteen reads. Fewer samples would test less, so they stay.
- **An overrun left unexplained.** Run 1983's first attempt, on the same code, ran its unit tests 36 minutes before
  the job's timeout cancelled it, as main's had at 30. Nothing in the log said why: `dotnet test` does not relay the
  test application's progress. The step now runs the application itself, with the same arguments, so the next
  overrun shows the tests still active. The step's log also lists its twenty slowest tests.
- **Filed.** [#693] under M23: a processor-time guard in `HostileInputTests` counts the collections the rest of the
  suite triggers on its thread. It fails on a 4-core container (28–39 s against 20 s) and passes in CI. Evidence went
  on [#37].
- **Review** (ADR 54): round 1, one fresh reviewer, found no blocker and no major. Its minor is fixed: the helper's
  remarks now name the two comparers that compare names by reference. Round 2 found no blocker and no major either, so
  the loop stopped there. Its minor is fixed too: the CI figures had been measured before the whole change. Round 3,
  on the later commit that runs the test application itself, found no blocker and no major. Its minors were in the
  wording, now fixed, and the timeout went from 40 to 45 minutes so that it stays more than twice the slowest run.
- **Mutation** (ADR 53): none, since no defense in `src/` changed.

## 2026-12-08 — A corpus document skipped only where its reason says, in M03's theories ([#689])

- **Delivered.** M03's corpus theories selected documents with `Expect.Unsupported is null`, in the unit round-trip,
  update and version classes, the referee classes and `Corpus.RemoteSigned`. A document whose `unsupportedTests` limits
  its reason to other tests was missing from all of them, against `docs/corpus.md`'s *five fields*. They now take it in
  and skip it with `IsUnsupportedIn(nameof(...))`, as M02's reading and validation tests do. The large-stream budget
  theory gets the same check. No committed document has a reason, so their data sets are unchanged.
- **Real files.** The two [#47] remote documents are a signed web capture, linearized then updated, and a PDFMaker 7
  handbook. Run locally with only them fetched, they passed the 16 M03 unit cases, then every M03 theory on the nightly
  job. No defect, no new `unsupported` reason. pyHanko skips the signed one, as it skips every `/adbe.x509.rsa_sha1` file.
- **Review** (ADR 54): round 1, one fresh reviewer, found no blocker and no major. Two nits were fixed: the budget
  theory's check and the class summaries. A minor on M03.md's acceptance wording is left to [#688], which owns that
  file.
- **Mutation** (ADR 53): none to run, since no defense in `src/` changed.
- **Proved.** `Remote corpus` run 227 on the branch, recorded in `docs/status.md`.

## 2026-12-08 — The edges of a save ([#670])

[#670] gathered four findings of M03's review (R-50, R-56, R-57, R-58), paid in [#684]. [#683] carried the same tree
first; commit messages too long for commitlint closed it, its history rewritten on a new branch rather than force-pushed.

- **R-57.** The same-file check of `Save(path)` no longer guesses case by OS: two spellings that differ by case alone,
  both there, are one file unless the directory where they first differ lists both, every entry compared, the root
  passed over; a directory it cannot list refuses the path. The message says what the refusal protects.
- **R-58.** A temporary file the file system refuses to delete no longer replaces the save's exception.
- **R-50** and **R-56** settle a public API, put to the maintainer, who took the recommended options on 2026-12-08:
  `PdfString.FromText` refuses a lone surrogate as `PdfName.FromText` does (a preview's behavior changed, ADR 30); a read
  during a pending save throws `InvalidOperationException`, and `Dispose` is documented as the caller's to avoid.

R-56 took four review rounds to shape. An execution-context flag alone failed a save whose caller suppressed flow
(round 1); a flag on the output stream's waits alone let a read race the save once a wait resumed it on the thread pool,
and a probe saw the save fail (round 2); the save's thread alone missed frames that resume elsewhere under a context that
posts (round 3). The check now refuses a read while the save waits on a write (`SaveOutputStream`), or from a thread
other than the save's outside the execution context the save named, one identity per save. Round 4 found no blocker and
no major. Its minor, a read on the thread that completes a write inline, is [#686]; stream data read during a save, [#685].

Mutation, once, over the defenses the pull request adds or changes: 40 mutants. Six survived the first pass. Two of them,
a read from another thread once a save ended and a directory that cannot be listed above one that can, were holes in the
tests. A second agent refuted the equivalence or debt class of three more, and each got a killing test. The last survivor,
`ListsBoth`'s `&&`, which only a volume that ignores case tells apart, is [#687]. The unlistable-directory test runs only
as an unprivileged user, as CI's runner is; it was run so here.

## 2026-12-08 — M03's acceptance rows held as the table says ([#669])

- **Delivered.** The ten findings of the review's acceptance debt, each with its test, named in M03's acceptance table:
  poppler and pikepdf over the 2.0 rewrite (pikepdf without `/Info` and `/Metadata`), veraPDF over a 1.7 update, poppler
  over every update; pyHanko's and `pdfsig`'s answers on each update held to their answers on its own original, which
  `Corpus.RemoteSigned` brings to the US Code, EU DSS and the DIIA files, as the update's byte ranges do; one
  `write.signature-invalidated` per signature, pinned on the committed files, counted on the remote ones; the update's
  `/ID` hashed exactly; a million-entry dictionary saved; `PdfAClaim`'s deepest path in linear time; equal allocation
  under a token for `SaveAsync`, `Update` and `UpdateAsync`, with three benchmarks; the update shapes' newest section read
  from `startxref`; the expected version taking the catalog's when the header names none.
- **No defect in `src/`.** Nothing in `src/` changed; the allocation, hash and million-entry tests passed first time.
- **Referees and real files.** Poppler meets the faults an update keeps as often as its reading makes it: an update is
  held to no repair where poppler read the original with none, to no structural repair where it made none, and, for a
  file whose index the library rebuilt, which poppler recovers in silence, to its pages and text. pyHanko ignores two
  legacy subfilters and `pdfsig` a self-parented field: such a remote document is skipped, a committed one fails. DSS's
  damaged file names a byte range past its own end (`byterange-past-eof`), excepted from lying in the bytes copied. The
  nightly referee step gets 50 minutes, the job 80; CI's integration step 15, its job 25.
- **Review** (ADR 54): round 1, two reviewers, no blocker or major by the scale but three nightly failures, fixed; round
  2 found a theory with no data failing the PR job and nine remote documents poppler recovers silently, fixed; round 3
  no blocker, no major, one minor (the rebuilt-file skip wider than its failures), answered in the comment.
- **Mutation** (ADR 53): none to run — no defense in `src/` and no test that reads the library's code.
- **Proved.** The unit suite over committed and remote corpus, 20,711 tests, 0 failed; CI's integration job; the
  `Remote corpus` run on the branch (recorded in `docs/status.md`).

## 2026-12-08 — The change set and the signature search after M03's review ([#667])

- **Delivered.** Five review findings, one pull request ([#675]):
  - R-24: `SetInfo` replaces the object `/Info` names only when it has no other object's shape — a name `/Type`, a
    dictionary `/Parent`, array `/Kids`, or the catalog —, and otherwise adds a new information dictionary, the object
    left as it is.
  - R-26: a named-number scan that `MaxObjectStreamDecodePasses` cut gives no number, whatever `ThrowOnLimit` says
    (`NamedNumbers.CutBy`), keeps nothing and reports nothing, as a save refuses at a cut. `AddObject` keeps its next
    number only once one is given, which the test for it found.
  - R-33: the numbers left out past the window are kept one by one, sorted, up to `MaxIndexEntries`, the least: new
    numbers skip each and give the numbers between. Past the bound they skip whole, said in the warning: an internal
    bound drawn from the guard (ADR 34).
  - R-37: the trailer's read-only refusal names `SetInfo`.
  - R-23: a `/ByteRange` of integers, an even count of four or more, is a signature; ADR 60 amended under the
    maintainer's standing instruction.
- **Decided.** Keeping each number left out, the issue's preference, over a rescan per window: rescans cost a file
  read each, and a dense hostile file would cost one per thousand names. A cut scan is not cached, as one a guard threw
  out of is not.
- **Review** (ADR 54): round 1, three reviewers. One major from the real-damage lens: ten Acrobat PDFMaker and
  Distiller files of the corpus write a custom `/Type (…)` text into `/Info`, which the first rule treated as another
  object; fixed by counting a name only, held on two of them. Round 2 over the fix: no blocker, no major. Minors that
  would change behavior filed under M23: [#676] (the shape rule, not reachability) and [#677] (a free entry defined at a
  huge number still exhausts `AddObject`). Texts fixed in the final pass.
- **Mutation** (ADR 53): 59 mutants over the defenses; 39 killed, 2 stillborn, 18 survivors. Nine are killed by seven
  tests added for them, and nine are equivalent. The second agent found that three of the first agent's twelve
  equivalents were not: sorting at every number (time), growing past repeats (memory), and `>=` dropping 2147483647.
- **Proved.** `NamedNumberBoundTests`, `ChangeSetTests`, `SaveTests`; the unit suite green, 15,377 tests.

## 2026-12-08 — An update's edges, from M03's review ([#666])

- **Delivered.** Four findings of the review (R-01, R-05, R-11, R-13). The held revision's ceiling, `Array.MaxLength`,
  is refused as `PdfWriteException` before the buffer is rented again (`PdfOutputBuffer.ThrowIfPastArray`), as the
  object-stream group refuses an object no array holds; `Save`, `SaveAsync` and `PdfWriteException` say so. A stream an
  invalid file holds directly in its trailer — an entry's, or inside a direct array or dictionary — is written as an
  object of its own before the section, as a full rewrite writes it (`UpdateWriter.WriteTrailerStreams`, the trailer
  then written through a map), never under a key the writer gives itself (`PdfWriter.ReplacesInRevision`). A removal's
  free row takes one above the later of the caller's generation and the one the index gives the object in use, 65,535
  at most. An empty change set copied with `Version` null now reports `write.version-unknown` as the copy under a
  version does, and no raise it does not write.
- **Decided.** The trailer walk keeps no visited set: the trailer's values are the file's parsed tree, the change set's
  `/Info` a reference. A free number's own generation is not known to the index, whose free entries carry 0.
- **Review** (ADR 54): round 1, two reviewers (correctness; hostile input and documentation): no blocker, no major. One
  minor, the copy path's message saying an undeclared version was "written as a new document is", filed as [#681]; the
  nits fixed — the Writing stage ended after the trailer's streams, the cap documented, a trailer stream holding another
  and every key the writer gives itself tested.
- **Mutation** (ADR 53): 26 mutants over the ceiling, the trailer walk and its key filter, the map in both sections,
  the free generation and the version report; 25 killed, five of them by the test written for each skipped key; one
  equivalent — the free generation's check of an in-use entry, every other entry carrying generation 0 —, checked by a
  second agent.
- **Proved.** `UpdateTests`, `OutputBufferTests`; the full unit suite green. No integration test: the inputs are an
  invalid file's trailer and a 2 GB revision, which no referee is needed to judge.
- **Left.** [#681] under M23.

## 2026-12-08 — The metadata planner's review findings ([#668])

- **Delivered.** R-41: a packet decoding's `limit.*` reports move into the save's diagnostics (`KeepGuardReports`), the
  file's own replaced packet's too. R-42: an empty XMP value — empty `rdf:li`, array or element — reads as no value: it
  never conflicts with, displaces or is given to `/Info`, whose value takes its place. R-43: the untouched conflict in 2.0
  reports the `/Info` value superseded, the wording no longer naming the caller. R-44: a value `/Info` gives a language
  alternative keeps the other languages (`XmpPacket.OtherLanguagesOf`), and `dc:creator` held as more than one item is
  written item by item, split at `"; "` as the reader joins them (`ItemCountOf`); one item stays one, so a PDF/A-1
  single-item creator is not split.
- **Decided without asking.** Keeping `dc:creator`'s items, as the coordinator preferred; an entry cleared or removed
  still takes the whole property out, its other languages with it, which would otherwise read as its value.
- **Review** (ADR 54): round 1, two reviewers. One major: the old title survived in a language's copy of `x-default`
  (what Adobe's toolkit and exiftool write) or in the item read as the value; fixed as XMPCore's `SetLocalizedText` does,
  an item holding the replaced value taking the new one, `x-default` compared without case. Minors and nits on the texts
  fixed. Round 2: no blocker, no major; one nit, fixed. Over the 83 corpus packets: every edited packet well-formed, the
  empty items replaced, no false conflict.
- **Mutation** (ADR 53): ten mutants over the forwarding and the file packet's refusal; eight killed, two — the
  dropped-code predicate — told apart only past the decoding's 1,000-entry capacity, filed as [#678].
- **Proved.** `Pdf20MetadataTests` (guards, empty values in 2.0 and 1.7, superseded wording, multilingual title, creator
  items); `Pdf20MetadataRefereeTests` asks pikepdf to read the edited title and creator.

## 2026-12-07 — M03's adversarial review ([#609])

A session that worked on none of M03 reviewed it under `docs/milestone-review.md`, over `4e07bd8^`..`c4bc77f` (23 commits,
22 pull requests). The report is `docs/reviews/M03.md`.

- **Pass 1, blind**: six critics, one per area (writer; rewrite and change set; update and version; metadata and text;
  cancellation and reader; API, documentation, tests and supply chain), plus three candidates of the session's own — 82.
- **Pass 2, informed**: the journal, every issue and pull request of M03, the commit bodies and ADRs 58 to 61 dropped 5,
  merged duplicates, and raised 7 findings of their own; 73 went to five refuters, which refuted 3 and narrowed 41.
- **Kept, 70**: 34 fixed here (the specification brought in line in nine places, ADR 59's numbering, the threat model's
  cancellation and surfaces, the dangling reference's five descriptions, `features.json` in progress); 27 filed under M03
  in [#666] to [#670]; 5 under M23 ([#671]), 3 under M14 ([#672]); one recorded on [#658].
- **Questions**: the triage and three challenges (R-23 on ADR 60, R-25 on ADR 61, R-68 on ADR 34) were asked; the worker
  restarted unanswered, and the parent session relayed the maintainer's standing instruction for M03 — no question but
  on a public API, the recommended option otherwise. Taken under it, not answered live: ADR 61 exempts the edits from the
  token, with the reason; ADR 34 records a save's refusal at a walk cut; [#667] amends ADR 60 to count a `/ByteRange` of
  any even length of four or more.
- **What stood out**: no test holds poppler or pikepdf on 2.0 output, veraPDF on a 1.7 update or poppler after an update
  ([#669]); the metadata planner can lose an `/Info` value to an empty XMP item and drop a title's other languages
  ([#668]); a guard reached under the packet loses its report; #626 and #643 closed with part undone.
- **Remote corpus**: run 223, the last recorded, predates [#653], [#662] and [#665]; #662's entry's eight remote failures
  were fixed by [#665]. The closing records a run at the head.

M03 now waits on [#666] to [#670].

## 2026-12-07 — A huge named number no longer exhausts new numbers ([#662])

- **Delivered.** `ReferencedNumbers` counts a number the file names toward where new numbers start only within
  `Ceiling`: the tighter of `MaxIndexEntries` above the highest number the index defines and a third of the file's
  length. A number past it is reported once (`object.number-past-index`, warning, new in `PdfDiagnosticCodes`) and kept
  as a range, its least and highest (`NamedNumbers`): `AddObject` and `PdfWriter.Reserve` for a revision skip from the
  least to past the highest, so no number the file names is given, whatever the window.
- **Decided by the coordinator.** The issue's window from `MaxIndexEntries`; with #653's review, tightened by qpdf's
  rule (`QPDF_objects.cc`: an object id of a third of the file's length or more is "impossibly large" and ignored),
  so that an update's objects stay readable by qpdf — run 222's packet numbered 297299 was not.
- **Review** (ADR 54): round 1, three reviewers, one blocker found by all three — a counted number at the window's top
  and a left-out one just past it let the first new number take the left-out one, the #654 defect again; fixed by the
  skipped range, which makes the window only choose where numbering starts. Round 2: no blocker, no major; two nits on
  the texts, fixed.
- **Mutation** (ADR 53): 26 mutants over the window, the range, the skip and the report; 25 killed — three by tests
  added for them (a number the index defines past the window, the least name kept, a number above the range) —, one
  equivalent, the range's default start, checked by a second agent.
- **Corpus.** 403 documents scanned, none refused: two remote jhove-hul-157 scans name a number past the window, their
  trailer's `/Prev N 0 R`, which #653 stops counting; the largest gap still inside it is 245.
- **Proved.** `NamedNumberBoundTests` (each huge source, update and rewrite reopened, the window's edges, the adjacent
  pair, the skip, the qpdf bound, the report), `DanglingNumberRefereeTests` (qpdf reads the added object and the dangling
  one as null; checked by hand with qpdf 11.9).
- **Merged with #653.** Its skip of a trailer's `/Prev` and `/XRefStm` kept, and extended to a cross-reference
  stream's dictionary, walked again as an indexed object; the gap it leaves, in the threat model. Round 3: no blocker, no major; one minor, the reason given for the
  skip, reworded. Seven mutants over the merge's conditions, all killed, two by a test added.
- **Left.** Eight remote-corpus tests fail on `main` as on
  this branch (the iPRES file without a catalog, two 2.0 files' metadata), reported to the coordinator.

## 2026-12-07 — M03 slice 10: budgets, remote corpus, documentation ([#608], [#632])

- **#632, measured first.** `[AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]` changed nothing: the
  build compiles async methods for the runtime's own suspension (ADR 56), and reflection shows the attribute ignored.
  Measured on one thread, with a stream that completes its writes on the caller, a wait cost about 107 bytes — one
  continuation per async frame on the stack. `WriteOne` is no longer asynchronous and the flush moved to
  `WritePending`: about 63 bytes a wait, 3.6 → 2.5 KB over the journal's 24 waits. `WriterBenchmarks.RewriteAsync`
  holds it, over `YieldingStream`, which allocates nothing and runs without the thread pool's noise.
- **Benchmarks.** `Rewrite` and `Update` over the journal are the milestone's `RewriteTheJournal` and `UpdateTheJournal`:
  3 ms and 596 KB, 0.1 ms and 4.1 KB.
- **Budgets.** `CorpusRoundTripTests.Budgets`, nested so that it runs in the timing collection, measures the retained heap
  inside the save at 10, 50 and 100 % of the output — the progress reports, a thousand objects apart without a total,
  are too coarse for 2,006 objects: 181 KB over the open document, flat within 80 bytes; the update 2 KB; the fastest
  of five saves 10 to 17 ms against a 60 ms guard; the remote map and scan within 31 and 253 KB.
- **Acceptance rows found missing.** `Encrypted_documents_are_refused_until_m16` and
  `Documents_whose_catalog_no_reader_recovers_are_refused`, the refusal asserted on every save and nothing written.
- **The remote corpus, run here.** 235 of 242 documents fetched. Once slices 8 and 6 merged, two theories failed over
  it: the graph comparison on the two remote 2.0 documents, whose `/Info` the save moves into XMP — the comparer now
  leaves `/Info` and `/Metadata` out when a `write.metadata-*` diagnostic says so —, and the update theory on the IPRES
  file with no catalog, now filtered as the rewrite's are.
- **Documentation.** `concepts/writing.md`, the introduction, `pdf-versions.md`'s update section, architecture §3.2 as
  built and §5's memory and asynchronous waits, `docs/corpus.md`'s round-trip exclusions; M03's last three exit criteria
  ticked.
- **Review (ADR 54).** Round 1 on the rewrite half: no blocker, no major; its nine nits paid. Round 2 on the whole: one
  major, on main before this PR — a new object takes a number a dangling reference names, which is why the IPRES file's
  update failed —, filed as [#654] under M03, blocking the review; the comparer's trigger narrowed to the codes of a
  rewritten metadata; the docs' details corrected. Round 3: no blocker, no major. No defense added in `src/`: no mutation
  step (ADR 53).
- **The referees over the remote corpus.** Main's nightly stopped at the acceptance failures this PR fixes, so slices 3 to
  8's referee tests had never met the remote documents: 51 failed. qpdf ranked a rewrite's direct `null` where a kid or a
  content stream belongs as an error, where the original's dangling reference drew a warning: a reference to nothing in
  an array now names an object whose value is null, one for each object named. The rest were originals the referee
  cannot judge — pikepdf cannot open them, or qpdf or poppler rebuilt their table — under one rule in the shared helpers,
  the 2.0 metadata left out of pikepdf's isomorphism as of the unit comparer, and a `/Producer` of a space, which
  pikepdf's XML parser reads empty. Once #661 merged, a tiff2pdf scan's first trailer, `/Prev 297298 0 R`, made the
  update number its packet 297,299, past what qpdf reads: a trailer's `/Prev` and `/XRefStm` are offsets, and no longer
  count; five mutants over the condition killed, one by a test added. `Remote corpus` run 223 green at `1ee54b9`, all 242
  remote documents: 20,744 acceptance tests passed and 3 skipped; 7,093 referee checks passed and 137 skipped.
## 2026-12-07 — New numbers above every number the file names ([#654])

- **Delivered.** The first number `AddObject` gives, and an update's own objects — a direct stream, the cross-reference
  stream —, start one above the highest of the numbers the sections define and the change set holds, every number a
  trailer names and each trailer's `/Size` less one, a compressed entry's object stream, and every number a reference
  inside an object the index defines names. `ReferencedNumbers` scans, `PdfDocument.HighestNamedNumber` caches it once
  per document; `PdfWriter.ForRevision` takes the revision's `/Size` apart from its first number, so `/Size` stays one
  above the highest number defined and the gap stays undefined.
- **Decided by the coordinator.** The complete option, qpdf's `fixDanglingReferences`: the cheap one leaves the Kodak
  scan's `/First 10 0 R` under `/Size 10` wrong.
- **Cost.** The first `AddObject` on the 1000-page journal: 3.5 ms, 3.15 MB allocated by the parser; later ones 1 µs, 0 B
  (`NumberingBenchmarks`).
- **Proved.** `DanglingNumberTests`: the Kodak twin and the remote file, the iPRES `/Root` shape, references in every
  container, compressed objects, older and rebuilt trailers, `/Size` edge values, the caller's values, guards, cancellation.
- **Review** (ADR 54): round 1, no blocker, no major; three minors and three nits — the compressed entry's stream, the
  saves' refusal documented, the version-only update tested, the docs — fixed; two filed, [#658] and [#659], under M23.
- **Mutation** (ADR 53): 30 mutants; four equivalent, checked by a second agent; the one it judged not, the cache, filed
  as [#660]. The mutant on the cancellation check found that the scan checked an empty token in a synchronous save: it
  now checks the reader's monitor.
- **Left.** The iPRES file still fails `CorpusIncrementalTests` for another reason — no catalog object to carry the
  metadata —, so taking it back into `UpdatableDocuments` waits on that, beside [#653].

## 2026-12-07 — An update's metadata, as a full rewrite plans it ([#647], [#652])

- **Delivered.** `UpdateWriter` plans the metadata through `MetadataPlanner`, as `DocumentRewriter` does: an update raised
  to 2.0 carries `/Info` into XMP, and in 1.7 an edit of either form brings the other in step, with the same reports. The
  packet is written in place of the stream the catalog names, or as a new object with the catalog written again to name
  it; `/Info` as the change set's object for it — not one the caller removed, nor the catalog — or a new one, never the
  file's, which another value may share.
- **Chosen without asking.** An `/Info` left with nothing, or removed through `SetInfo(null)`, is written as an empty
  dictionary: a revision's trailer without `/Info` lets a reader take the previous trailer's, which no other means short
  of freeing a shared object prevents. A packet a `/Root` held by no object cannot name is not added, reported
  (`write.metadata-not-moved`), rather than the update refused where it was accepted before.
- **#652.** An empty `/Info` entry the caller left against a rewrite into a form not read is no disagreement; a date of a
  byte order mark alone is not held; `ReadFilePacket`'s remarks name the object's read.
- **Proved.** `UpdateMetadataTests`, one test a case; `CorpusIncrementalTests` holds every update's packet in step in 1.7
  and every update raised to 2.0 carrying `/Info` into XMP (`CorpusVersionTests.CarriesMetadataInXmp`, shared).
  Integration: pikepdf reads the update's `dc:title`; veraPDF upholds PDF/A-4 on the fixture updated in 2.0. Checked here
  by hand over the 150 updatable documents in 1.7 and 2.0: qpdf reports nothing it did not on the original, pikepdf reads
  the title in XMP.
- **Review** (ADR 54): round 1 found a major — `SetInfo(null)` let the earlier trailer's `/Info` be read, out of step with
  the packet — and three minors (a removed `/Info` number reused, `/Info` naming the catalog written over it, a direct
  `/Root` throwing) and a nit, each fixed with a test. Round 2: no blocker, no major; its three nits filed as [#656] under
  M23.
- **Mutation** (ADR 53): seven mutants over the defenses — each round-1 fix's guard, the rebuilt index's listing that
  skips the packet, the packet's declaration guard — all killed, the last by a test added for it.

## 2026-12-07 — M03 slice 6: the incremental update ([#604])

- **Delivered.** `PdfSaveMode.Incremental`, the one public addition, from the milestone's sketch. `UpdateWriter`
  copies the file byte for byte and appends the change set through `PdfWriter.ForRevision`:
  - objects under their own numbers and generations, removed ones as free entries of raised generation chained from
    object 0, a direct stream as an object above every number the file defines;
  - a section of the newest section's kind, with `/Prev` where the reader read it and `/Size` from the sections;
  - the permanent identifier kept, the changing one hashed from the previous one and the bytes appended;
  - offsets in the header's frame.

  An empty change set writes the input as it is. The version is raised through the catalog's `/Version`, the rest of
  slice 7. The revision is held whole, patchable until `Commit` (ADR 18): a refusal or a cancellation while it is built
  writes nothing. `StreamCopy` is shared with the full rewrite. ADR 60 amended: an update keeps signatures and refuses
  none, and the refusal names `PdfSaveMode.Incremental`.
- **Chosen without asking.**
  - A rebuilt index gets a complete section without `/Prev`, so the output opens without the repair the input needed.
  - `ObjectStreams = Generate`, or a `CrossReference` naming the other kind, refused with `ArgumentException`, even with
    an empty change set.
  - Nothing raised with `Version` null and no edit.
  - The raise compared with the header and the catalog the revision holds.
- **Proved.** `UpdateTests`, `RevisionWriterTests`, and `CorpusIncrementalTests` over the 150 committed documents
  neither encrypted nor unsupported. Integration: `IncrementalRefereeTests` (qpdf), pyHanko and `pdfsig` after an
  update, and pikepdf reading the edit. Run by hand here first, then green in CI: qpdf reports nothing new,
  every signature is `ENTIRE_REVISION`, `pdfsig` gives the same verdicts and ranges.
- **Review** (ADR 54), one round, with no blocker and no major. Three minors and a nit, each fixed with a test:
  - a rebuilt index holding compressed objects is now listed in a stream, whatever section was read;
  - a catalog the caller set without the file's `/Version` no longer lowers the version;
  - a raise is reported once;
  - the section kind the options name is checked before an empty change set.
- **Mutation** (ADR 53). 37 mutants over the defenses added:
  - 29 killed as the tests stood;
  - 5 killed by tests added: a source one byte short, a placed row written, a patch past the flushed bytes, and two the
    second agent refused as equivalents, a cut chain's row 0 in use and its row at −1 carried into a rebuilt index;
  - 3 classed equivalent, accepted by the second agent: the hybrid stream and the relocated state of the first section,
    which a file not rebuilt never has, and an empty source, which `Open` refuses.
- **Filed.** [#647] under M03: an update raised to 2.0 does not carry `/Info` into XMP, nor keep the two in step in
  1.7, as slice 8's full rewrite does — found merging with it.

## 2026-12-07 — The per-entry metadata rule's debt ([#648])

- **Delivered.** `MetadataPlanner` reports where the caller's two edits disagree: a packet property rewritten into a form
  the library does not read, an `/Info` entry emptied or removed against a packet value changed (in 2.0, a deprecated
  entry removed is no disagreement, the save removing it anyway); a 2.0 value the packet's superseded is said so, not
  "carried"; an empty date is not held, its removal clearing nothing.
- **The file reads.** Each catches a guard around its own read only, after the trailer or the catalog; the file packet
  read refuses data left encoded, cut by a guard or faulted, as the save's own read does.
- **Review** (ADR 54): one round with no blocker and no major; its findings fixed — a test that exercised nothing
  replaced by one row per flag, two diagnostics, two texts.
- **Mutation** (ADR 53): eight mutants over the defenses changed — the refusal whole and each of its three flags, the two
  catches, the empty date — all killed, the refusal's flags each by its own row.

## 2026-12-07 — M03 slice 8's debt: the two forms of metadata led entry by entry ([#643])

- **Delivered.** `MetadataPlanner` settles each of the nine entries against the file's own values, read with the change
  set aside, whichever forms the caller touched: an `/Info` entry given another value than the file's leads the packet; a
  packet property given another value than the file's packet's leads `/Info`; XMP leads an entry changed in both,
  reported (`write.metadata-conflict`). A date rewritten as the same moment is no change; `/Trapped` compares trimmed.
- **Removals.** An `/Info` entry the file held with a value and the caller removed takes the packet's value out, as the
  coordinator decided on 2026-12-07 — `/Info` removed whole takes its nine values out of the packet, documented. An empty
  entry removed clears nothing. A property left out of a packet the caller wrote is given back from `/Info`: a new
  packet rarely means to drop the title (chosen without asking, after review).
- **Hardening.** The packet is decoded once for the PDF/A claim; a guard the file's replaced packet reaches under
  `ThrowOnLimit` does not fail the save; the file read ignores an `/Info` naming the catalog; a test reaches a packet whose
  data a guard cut with no warning, killing the slice's surviving mutant.
- **Review** (ADR 54): two rounds. Round 1: two majors (an unreadable entry's removal undone; per-entry leading off when
  both forms were touched) and a design point (a new packet erasing `/Info` values), fixed; round 2 none.
- **Mutation** (ADR 53): four mutants over the defenses added (the file read's guard catch, its catalog exclusion, the
  empty entry's removal, and slice 8's cut-by-guard refusal), all killed.
- **Filed.** [#648] under M03: round 2's minors, which would change behavior.

## 2026-12-07 — M03 slice 8: PDF 2.0 output, the metadata in XMP ([#606])

- **Delivered, for the full rewrite.** In 2.0 output `/Title`, `/Author`, `/Subject`, `/Keywords`, `/Creator`,
  `/Producer` and `/Trapped` go into the catalog's XMP packet and leave `/Info` (`write.metadata-moved-to-xmp`); the
  dates stay, the packet given those it lacks; XMP wins a conflict (`write.metadata-conflict`); a packet that does not
  parse, declares a document type or does not decode whole leaves `/Info` whole (`write.metadata-not-moved`); a PDF/A-1,
  2 or 3 claim in 2.0 is `write.conformance-lost`, read through slice 4's `PdfAClaim`. In 1.7 output the two forms are
  brought in step when the change set touches one (`write.metadata-synchronized`).
- **How.** `MetadataPlanner` works out the plan before the first object; `XmpPacketReader` (`XmlReader`, no document
  type, no resolver) records each property's value and place by offsets from the reader's lines and columns;
  `XmpPacketWriter` edits the packet in place — places cut out, one description inserted before `</rdf:RDF>`, in its own
  encoding — or writes a new one with 2 KB of padding and nothing invented. The packet added to a catalog takes the number
  a re-save gives it, so a 2.0 save is a fixed point.
- **Chosen without asking.** In 2.0, an `/Info` entry the caller changed — another value than the file's — over a
  packet they did not touch leads it; an empty text is never carried, and clears the packet's value only where the caller
  emptied the entry; an `/Info` left with nothing is not written; a replaced `/Info` is an object of its own, so an `/Info`
  naming a page leaves the page whole; an entry one form lacks is given to it, none removed.
- **Proved.** `Pdf20MetadataTests` (each property and conflict, the hostile packets, date edges, producer shapes:
  LibreOffice's `Z'`, FOP's simple-text title, Quartz's indirect values), `CorpusVersionTests` (every rewritable document
  in 2.0, a fixed point); referees `Pdf20MetadataRefereeTests` (pikepdf), `Pdf20RewriteRefereeTests` (`qpdf --check`),
  `Pdf20VeraPdfRefereeTests` (the PDF/A-4 fixture, 2.0 to 2.0).
- **Review** (ADR 54): five rounds. Round 1: two blockers (quadratic time on a hostile packet; `DateTime` overflow in a
  date comparison), a major (LibreOffice dates refused); rounds 2 to 4 each a major in the empty-entry and leading rules,
  settled per entry against the file's values; round 5 none. Main merged twice (slices 9 and 4).
- **Mutation** (ADR 53): 108 mutants over the defenses added (XML settings, strict decoders, the walk's loops and
  scans, `IsRepresentable`, the dates' ranges, the decode refusal): 40 killed as the tests stood, 44 by tests added, 19
  equivalent — each reason checked by a second agent —, 4 not compiled and replaced, 1 surviving (the guard-cut flag of
  the decode refusal), filed in [#643].
- **Filed.** [#643] under M03: the packet side's per-entry rule, a removal given back in 1.7 (a question for the
  maintainer), dates compared as text, one decode of the packet.
## 2026-12-07 — M03 debt: the referees' repairs read, veraPDF's image under Renovate ([#619], [#645])

- **Delivered.** `PopplerReferee` and `MutoolReferee` return a `RefereeAnswer<T>`: the answer and the lines poppler
  (`Syntax Error`, `Syntax Warning`, `Internal Error`) or `mutool` (`warning:`, any `error:`) printed on standard error
  about the file, read by `RefereeRepairs`, which `RefereeRepairsTests` holds without Docker. `RewriteRefereeTests`
  holds a rewrite's repairs to its original's — no more lines, none about a table, a trailer or a rebuild, so none
  where the original read clean — for `pdfinfo`, `pdftotext` and `mutool info`, and a synthetic rewrite to none at
  all. `PopplerRefereeTests` and `MutoolRefereeTests` keep their answers on the originals and write a repair to the
  test's output.
- **Renovate.** A regex manager in `renovate.json` reads `verapdf/cli:<tag>@<digest>` in `VeraPdfContainer.cs`,
  `ci.yml` and `remote-corpus.yml`, release tags only, under one group out of the GitHub Actions group so the three
  move together; `RenovateTests` holds its file patterns and match string to each place, and Renovate 41's validator
  and a local extraction found the three.
- **Chosen without asking.** Content-stream faults copied as they are come back at other offsets: the repairs are
  counted, not compared line by line.

## 2026-12-07 — Operations started from inside another refused ([#634])

- **Delivered.** A document knows which operation runs on it: `DocumentRewriter.Rewrite` and `PdfValidator` mark a
  save or a validation from its first check to its `finally`, and `PdfFileReader` counts the finishes of an unfinished
  rebuild beside its loads. A save or a validation started while one runs, while the document reads its file alone
  (the settle of a first change) or while a load or such a finish is under way throws `InvalidOperationException` at
  the call — a `SaveAsync` before its task is returned, a save to a path before its temporary file is made —, naming
  what runs and where the call came from. `SetObject`, `AddObject`, `RemoveObject` and `SetInfo` throw the same, so a
  save writes what the change set held when it began and a validation judges the file it began on.
- **Why refuse rather than serialize.** A document belongs to one thread at a time (invariant 8); what reaches it
  mid-operation is the caller's own callback — a progress reporter, the output stream, the caller's source or a
  `SaveAsync` not awaited. Such a call would read the document half settled, its change set set aside (ADR 59), and
  take the running operation's token and reporter. No lock is taken: the check reads the document's own fields, on
  whichever thread calls, and allocates nothing.
- **Review (ADR 54).** Round 1 found one major: a change made from a validation's reporter was recorded and judged
  by nothing; edits are now refused under every operation and every read, and the `??=` tolerance in `StartEdit`
  went. Round 2 found two tests of `ChangeSetTests` that asserted the old tolerance, removed, and a rebuild counter
  kept in two places, now one around the finish of an unfinished rebuild — the one rebuild that runs outside any load
  and any operation (`IsFinishingRebuild`). Round 3 found nothing above a nit: the loop stopped there.
- **Mutation (ADR 53).** 22 mutants over the defenses — each term of `IsBusy`, the operation's begin and end in the
  rewriter and the validator, the check in `StartEdit` and before a temporary file, the finish counter —: all killed.
- **Tests.** `ReentryTests`: each source of re-entry — reporter, output stream, source read, a pending `SaveAsync` —
  and each flag the refusal reads — an operation, a file read, a load, a rebuild run outside any operation — held by
  a test only it makes pass; a document whose save failed saves and changes again.
- **Docs.** `reference/saving.md` and `reference/validation.md` list the refusal; `concepts/cancellation-and-progress.md`
  says it is no lock and links them.

## 2026-12-07 — M03 slice 4: cross-reference streams and object streams ([#602])

- **Delivered.** `PdfSaveOptions.CrossReference` (`PdfCrossReferenceFormat`: `Auto`, `Table`, `Stream`) and
  `ObjectStreams` (`PdfObjectStreamMode`: `Auto`, `Never`, `Generate`), the API the maintainer settled. `PdfWriter` writes
  a cross-reference stream — Flate, `/W` as narrow as its values, its dictionary the trailer — and gathers objects into
  `ObjectStreamGroup`s of at most 100 objects and 64 KB decoded, an object larger than a group on its own, a stream or a
  signature dictionary never in one. `CrossReferencePlan` follows the input's newest section — a table after a table, a
  stream after a stream or a hybrid file, after a rebuild what the scan found — and keeps a document claiming PDF/A-1 on a
  table; asked otherwise, `write.conformance-lost`. The plan feeds slice 7's raise to 1.5, and goes through slice 9's
  deferred writer on the asynchronous path.
- **Chosen without asking.** `Generate` with `Table` refused, `ArgumentException`; `Generate` makes `Auto` write a stream;
  row 0 of the stream `0 0 0`, as qpdf writes it; the PDF/A claim read by a scan of the XMP packet's bytes, not an XML
  parser.
- **Proved.** `CrossReferenceStreamWriterTests`, `ObjectStreamGroupTests`, `CrossReferenceOutputTests`,
  `CrossReferenceAsyncTests`; `CorpusRoundTripTests` in both formats, deterministic and a fixed point in each;
  `SaveCancellationTests` on a file saved with object streams; `PikepdfRoundTripTests` and `VeraPdfRoundTripTests`
  (CI), the first run here by hand over the 150 rewritable documents.
- **Review** (ADR 54), five rounds. Round 1: one major — the claim read through `XmlReader` cost several times the
  decoded packet, 2 GB from a 200 KB file — and one minor, malformed XMP read as no claim; both fixed by the byte scan.
  Round 2: a blocker, the scan quadratic in its bindings (36 s); round 3: a blocker, a value window that missed an
  indented claim; each fixed. Round 4: nits. Round 5, over the merges of slices 7 and 9: nits. Nits fixed in a final pass.
- **Mutation** (ADR 53). 231 mutants: 155 killed as the tests stood, 43 by tests added, 32 classed equivalent and checked
  by a second agent, 1 filed. The second agent refused three equivalents: a name with a colon took one of the sixteen
  binding places (a test now holds it), and a save asked for a table decoded the metadata for a claim it could not use —
  now no claim is read under `Table`, which a test of the allocation holds.
- **Filed.** [#635] under M05: a cut hybrid file read through its pre-1.5 table, whose free rows hide its object streams'
  members. [#639] under M23: the group's refusal at an array's length, off by one only with 2 GB.

## 2026-12-07 — M03 slice 9, the save half: cancellation, progress and SaveAsync ([#607])

- **Delivered.** `Save(Stream|string, PdfSaveOptions?, IProgress<PdfProgress>?, CancellationToken)` in place of the
  two-parameter overloads, and `SaveAsync` on both, as settled on 2026-12-06. `DocumentRewriter` is one traversal for
  both ways of saving, written as `async ValueTask` methods under a `bool async`: synchronous, it never awaits and its
  task is complete; asynchronous, `PdfWriter` and `PdfOutputBuffer` are *deferred* — the buffer grows rather than
  calling the stream's `Write`, and is given to it through `WriteAsync` between objects and between the pieces of a
  stream's data once it holds 64 KB, the table a buffer at a time (`FinishAsync`).
- **The convention (ADR 61).** The save is one reader operation: the token checked before each object and each 1 MB
  piece of a stream's data past the first, and through a rebuild settling the index; `Writing` reported one unit an
  object, and within it `Copying`, one unit a byte, for data past 1 MB. `PdfStreamData.CopyTo` became `ReadPiece`.
  The temporary file of a save to a path is deleted on cancellation.
- **Chosen without asking.** `Writing`'s total unknown until the last object (the pending list grows); `Copying` only for
  data past one piece, so that small streams cost no reports; an unwritable stream refused at the call.
- **Proved.** `SaveCancellationTests` cancels each save, synchronous and asynchronous, at each of its checks in turn over
  seven documents — rebuilds, a stream of three pieces, an edit —, the next save writing the uninterrupted bytes;
  `SaveAsync` into a stream whose synchronous `Write` throws and whose writes complete later; equal allocations with and
  without a token and a reporter, the journal included; `WriterBenchmarks.Rewrite` and `RewriteWithTokenAndReporter`.
- **Review** (ADR 54). Round 1: no blocker, no major; the loop stops. Minors fixed: an unwritable stream refused inside
  the task after settling the index; a caller's data asked for its bytes once a piece; `SaveAsync`'s reporter thread.
- **Mutation** (ADR 53). 114 mutants over the defenses added: 75 killed as the tests stood, 25 by tests added — the
  deferred buffer's room past twice its length, a faulted deferred writer, full-buffer writes, the copy's pieces and
  checks, data of the caller's that cancels or comes short, a stream of exactly one piece, the first check, the
  opening's check count replaced, the refusals' order, a path differing by case on Linux —, 11 classed equivalent and
  checked by a second agent, 3 filed. The second agent showed fourteen first classed equivalent were not: a caller's
  `PdfStreamData` may give a position of its own, so the rewriter now tells it by an internal flag, not by `Position`.
- **Process.** #631 was replaced by #633: one commit message past commitlint's length and a worktree link committed by
  mistake needed a force push, which this session could not make; slice 3 was merged in rather than rebased onto.
- **Filed.** [#632] under M03 (the async state machines boxed at each write a stream completes later); [#638] under M23
  (three mutants only a file past 2 GB or ten million objects tells apart); the synchronous table's missing
  check added to [#620].

## 2026-12-07 — M03 slice 7: the output version and the developer extensions ([#605])

- **Delivered, for the full rewrite.** `PdfSaveOptions.Version`, a `PdfOutputVersion?` (`Pdf17`, `Pdf20`; null for the
  version the document declares), as the maintainer settled; `PdfSaveResult.Version` the version written.
  `PdfVersionRequirements`, internal, one constant a row of M03's table with its source, works out before the header —
  the first bytes of a forward-only output — the later of the version asked and the minimum: the declared version, each
  developer extension's `/BaseVersion`, 2.0 for `ISO_`, 1.5 for a cross-reference stream (a parameter slice 4 sets), 2.0
  for a UTF-8 string among the change set's values. A raise is `write.version-raised`, naming its cause; a declared
  version ISO 32000 does not define is read as the nearest one (1.8 as 1.7, above 2.0 as 2.0, none as 1.7),
  `write.version-unknown`. `PdfDeveloperExtensions` and `Union`, internal for M06.
- **Chosen without asking.** A UTF-8 string the file holds raises nothing: the file was invalid as read, and a rewrite
  repairs nothing nobody asked for. A catalog `/Version` naming an undefined later version is removed, as a lower one is
  (#240); the change set's catalog `/Version` counts as declared; a header-less file takes its catalog's version (review).
- **Left.** The catalog `/Version` raise of an update waits for slice 6, 2.0 metadata for slice 8.
- **Proved.** `OutputVersionTests` (each row, raise, unknown version, catalog case), `DeveloperExtensionsTests` (two
  prefixes, one prefix at two levels, the `ISO_` array, mixed forms), `CorpusVersionTests` (every rewritable document
  under each choice keeps its extensions and is never written below what it needs), `OutputVersionRefereeTests`
  (pikepdf's `pdf_version` and `extension_level`, skipped without Docker).
- **Review** (ADR 54). Round 1: no blocker, no major; the loop stops. Its minors fixed — a header-less file whose
  catalog said 2.0 written 1.7 with the entry removed; the UTF-8 row's over-approximation documented — and its nits.
- **Mutation** (ADR 53). 157 mutants over the defenses added: 124 killed as the tests stood, 16 by tests added, 14
  equivalent, checked by a second agent, 3 not viable.
- **Filed.** [#630] under M23: an unreachable change set object's UTF-8 string still raises the version.
## 2026-12-07 — M03 slice 3: the full rewrite ([#601], [#613]), and the change set applied ([#603])

- **Delivered.** `PdfDocument.Save(Stream)` and `Save(string)`, with `PdfSaveOptions`, `PdfSaveResult`, `PdfSaveMode`
  and `PdfDocumentId` (an immutable class, as the maintainer chose), over the slice 2 writer. `DocumentRewriter` writes
  every object reachable from `/Root` and `/Info`, renumbered in the order met, without recursion, each read again when
  its turn comes; streams copied encoded through one 1 MB buffer under the length the reader took; a direct stream
  written as an object of its own ([#613]); a reference to nothing left out of its dictionary or written `null`. It
  applies the change set: what `SetObject`, `AddObject` and `SetInfo` recorded is written, what `RemoveObject` removed
  is a reference to nothing, an added object nothing reaches is counted dropped. `Save(path)` writes a temporary file
  beside the target and moves it into place.
- **Signatures** (ADR 60): a signed document's rewrite throws `PdfSignatureInvalidationException` unless
  `AllowInvalidatingSignatures`; `SignatureFinder` walks the field tree with a stack. **Reported**:
  `write.dangling-reference`, `write.unreferenced-dropped`, `write.linearization-dropped`,
  `write.catalog-version-dropped` ([#240]), `write.signature-invalidated`.
- **Proved.** `SaveTests` (each behavior and refusal, the edits saved, determinism, a chain of 100,000 objects),
  `PdfGraphComparerTests`, `CorpusRoundTripTests` (every rewritable corpus document, graph compared, saved twice to the
  same bytes, a fixed point, a 64-object cache); `RewriteRefereeTests` under qpdf, poppler and MuPDF;
  `ChangeSetRefereeTests`: pikepdf reads the edits.
- **Review** (ADR 54), six rounds. Round 1: what was read before a save changed what it wrote (now read first).
  Round 2: the field walk looping on a shared or cyclic tree. Round 3: the field walk and the rewrite reading again
  what a reference named, quadratic past the cache (now decided by number before any read); a caller's stream holding
  itself; a reference from another document written as this one's object (now refused, [#626]). Round 4: an object
  stream decoded again per object (now one of the reader's walks under `MaxObjectStreamDecodePasses`, the save refused
  where its guard would cut a read); a field's leaf read again per field; every direct stream of the file kept until the
  end. Round 5: every direct stream kept until its holder was written (now written right after it,
  `HostileInputMemoryTests` holding the heap flat); a document with no catalog written as a file no reader opens (now
  refused before the first byte). Round 6: no blocker and no major; its minors fixed, one filed as [#628].
- **Mutation** (ADR 53). 128 mutants over the save's defenses: 92 killed, 36 survivors. Twenty-one killed by tests
  added — the nesting bound at its edge, the index settled before the walk, a file changed under the save, the walk's
  guard at each place it cuts, shared kids and signature parents, malformed catalog versions and `/ID`, a short source,
  a disposed document's stream, `WriteDictionary`'s checks. Fourteen equivalent, each reason checked by a second agent.
  One, told apart only by a save made from inside the validator's progress callback, filed as [#634].
- **Filed.** [#625] under M04: a `/V` inherited from a parent field, which no signing tool writes. [#627] under M23: a
  rewrite reads objects in the order met, not grouped by object stream, which the walk's guard bounds; [#628] under
  M23: an object a reader guard cut is written in its cut form; [#634] under M03: a save or a change made from inside a
  callback the document runs is not refused. Pull request [#636]; closes [#601], [#613], [#603] and [#626].

## 2026-12-06 — M03 slice 2: the writer ([#600])

- **Delivered.** `PdfWriter`, internal: the header and its binary marker, objects under numbers reserved ahead
  (`Reserve`, from 1 up), streams whose length is known or made on the fly — compressed with Flate or not, the latter
  given an indirect `/Length` whose object follows —, a classic table, the trailer with `/Size` and `/ID`, `startxref`
  and `%%EOF`. It is the one place that knows an offset, recorded as each object starts; `Finish` refuses a number
  reserved and never written. `PdfOutputBuffer` puts a pooled 64 KB buffer in front of the stream, counts every byte
  and hashes it for the identifier, whose second element is the first 16 bytes of a SHA-256 of the file before its
  trailer. `PdfObjectSerializer` writes a dictionary with some entries replaced, the trailer's and a stream's.
- **Chosen without asking.** The version is one digit, a point and one digit; an origin lets a revision count its
  offsets from the file's start (slice 6); an offset past ten digits is refused, which a cross-reference stream
  writes instead (slice 4).
- **Proved.** `WriterTests` (every refusal, determinism, the 100 MB stream written in under 2 MB compressed or not, each
  table row read back), `OutputBufferTests`; `WriterRefereeTests` runs `qpdf --check` over three synthetic outputs.
- **Review** (ADR 54). Round 1: no blocker, no major; the loop stops. Its minors fixed: an exception in the middle of
  an object left a writer that went on and could write a table naming the half-written object — now, once a write
  fails partway, every call but `Dispose` refuses, and an output stream that threw is given nothing more
  (`PdfOutputBuffer.Faulted`) —; a stream's arguments checked before its `/Length` is reserved; the version's form
  and the constructor's arguments checked.
- **Mutation** (ADR 53). 128 mutants over the defenses added: 108 killed as the tests stood, 11 by tests added — a
  null argument, a write refused while a stream is open, the buffer's room judged to the byte, a stream body's arguments,
  a refused depth that would have left the pooled buffer rented —, 4 classed equivalent and checked by a second agent (a
  second `Dispose`; an offset of 0, which the header rules out; the row's format check, which ten-digit offsets never
  fail; hashing no pending byte), and 5 filed.
- **Filed.** [#623] under M23: the reservation bound and the offsets' growth past 2^30, which no test can reach.

## 2026-12-06 — M03 slice 5, the object-model half: the change set and read-only objects ([#622])

- **The maintainer's decisions** (2026-12-06): `SetObject`, `AddObject`, `RemoveObject`, `SetInfo`; `IsReadOnly` and
  `Clone()` on `PdfDictionary` and `PdfArray`; a mutation of a read object throws `InvalidOperationException` naming
  `PdfDocument.SetObject`; the document's own `PdfDiagnostics` read-only to callers. Recorded in ADR 59.
- **Delivered.** The parser and the reader's trailer build read-only containers, filled through internal setters.
  `Clone()` copies the direct containers with a work list, each once by identity. The change set is a dictionary keyed by
  number (memory follows the edits); `GetObject`, every reference, `Trailer`, `Catalog` and a new `Info` read it; the
  writer gets `PdfDocument.Changes`, ordered by number. `Validate` reads the file alone; the library writes diagnostics
  through internal `Record*`. `PdfArray(IEnumerable)` refuses a null item ([#615]).
- **Choices left open, the conservative one taken.** Any valid id is accepted by `SetObject`, reading under its own
  generation only; a value cannot be a reference; values are kept, not copied; the first edit settles the index reading
  the file, so no rebuild reads an edit (found by review round 1); `SetInfo` reuses `/Info`'s number only for a dictionary
  other than the catalog.
- **Proved.** `ChangeSetTests`: every container read is read-only, each mutator's refusal, `Clone` depth, sharing, a
  self-holding container and 200,000 nested arrays; an edit surviving a 64-object cache through 10,000 reads; generation,
  numbering past free rows and `int.MaxValue`, removal of a referenced object, `SetInfo` cases; the reader's indirect
  `/Length` read from the file; a cycle set into the catalog validated with the same report; one edit allocating the same
  in the invoice and the 1000-page journal. Tests that forged caller-only shapes into read objects use the reader's
  setters, keeping the validator's defensive branches covered.
- **Review and mutation.** Two rounds (ADR 54). Round 1: tests still forging caller-only shapes into read objects (moved
  to the reader's setters), the baseline, the seeded comparer, a rebuild after an edit reading the change set (the first
  edit now settles the index), `SetInfo` over a non-dictionary or the catalog. Round 2, no blocker and no major: an object
  stream's indirect `/First` read through the change set during a load (what a load resolves now reads the file), and an
  edit a source makes while the index settles. Mutation over the defenses: 44 mutants, 38 killed as the tests stood, the
  other 6 by tests added — a rebuilt trailer read-only, a source editing or reading the document from inside a read or a
  validation, the file's `/Info` judged after `SetInfo`, and the edited trailer made again on the trailer a rebuild the
  source left unfinished ends with, which a second agent showed a re-entrant source reaches, where the first proposed it
  equivalent.
- **Left.** The full rewrite applying the change set, and pikepdf reading the edit, wait for `Save` ([#601]): [#603]
  stays open.

## 2026-12-06 — M03: text strings and the closed object model ([#36], [#483])

- **The maintainer's decision.** `PdfObject` becomes `closed` (C# 15), recorded in ADR 58; the seven internal switches
  that ended in `_ =>` name their last cases, each exactly the kinds the discard caught. The type stays `abstract` in
  metadata, marked with `IsClosedTypeAttribute`; the public API baseline records it.
- **Delivered.** `PdfString.ToText` reads a text string in the encoding its first bytes select: UTF-16BE after `FE FF`,
  UTF-16LE after `FF FE`, UTF-8 after `EF BB BF`, otherwise full PDFDocEncoding (Annex D), its 40 codes outside Latin-1
  read as Table D.2 gives them. Language escapes are removed from UTF-16 and UTF-8 text; nothing throws, an ill-formed
  part reading as U+FFFD. `PdfTextDecoder`, a `ref struct`, reads one scalar value at a time, allocating nothing;
  `ToString` counts the whole as it reads and keeps what it shows. `FromText` writes PDFDocEncoding when every character
  has a defined code and the first bytes would not read as a mark, UTF-16BE otherwise — the encoder slice 8 needs.
- **Chosen without asking.** An undefined PDFDocEncoding code reads as the character of its own number, as Latin-1 reads
  it (the table says nothing of readers); the encoder never writes one. A language escape is one to four code units
  between its two U+001B — the standard's packed codes or a character a unit —, any other U+001B text.
- **Proved.** `TextStringTests` (every code of Table D.2, each mark, ill-formed UTF-8 and UTF-16, escapes in each
  encoding, the corpus's accented `/Info` and outline titles), two FsCheck properties (the encoder's round trip; any
  bytes decode and are described as read). The committed corpus holds UTF-16 text only: PDFDocEncoding outside Latin-1,
  UTF-8 and escapes rest on unit tests, as M03.md's corpus table records. 13,336 unit tests passed, 24 skipped.
- **Review and mutation** ([#617]). One round of three lenses (ADR 54): no blocker, no major; the minor — an escape
  unbounded, which took an ANSI sequence's word with it — fixed by bounding it, and the nits in a final pass. Mutation
  over the defenses added: 23 mutants, 22 killed as the tests stood, the survivor (U+009F, undefined, encodable if the
  encoder's gate slipped) killed by a test added; the bound on `ToText`'s second pass, which only a caller rewriting its
  own array from another thread reaches, classed equivalent, checked by a second agent.
- **For callers.** `FromText` writes `é` in one byte, no longer four; a switch over `PdfObject` naming the ten types is
  exhaustive.

## 2026-12-06 — M03 slice 9, for reading: cancellation and progress ([#607], [#621])

- **The maintainer's decisions** (2026-12-06, not reopened): the parameters, last and optional, on every `Open`, a new
  `OpenAsync(Stream)` and `Validate`; `PdfProgress`, a `readonly record struct`, and `PdfProgressStage`, `Writing` and
  `Copying` included for the writer. ADR 61 records the convention from M03's section.
- **Delivered.** `OperationMonitor`, internal, held in a field of the reader for one operation: the token checked once a
  section of the chain, a megabyte of the rebuild's scan, an entry the validation settles, a rule, and each object, page,
  stream or font the walks visit; reports at a stage's start, its end, and once a percent, or every 1,000 units without a
  total. `OpenAsync` buffers through `ReadAsync` alone, a seekable stream copied as `Open(Stream)` copies it — read
  lazily, every later read would be a synchronous one, which such streams refuse. The concepts page explains it.
- **Review.** Two rounds. Round 1 found two majors: the properties passed when nothing was canceled, and a rebuild a
  validation canceled left `ObjectCount`, `ObjectNumbers` and `Trailer` describing an empty index until the next read.
  Fixed: the monitor counts its checks, and a property cancels each operation at each of them in turn, five files, a
  rebuild of two pieces among them; a canceled rebuild runs again as soon as those members are asked. A test per walk
  holds that each checks. Round 2 found no blocker and no major; its minors were fixed in a final pass — a source's
  own `OperationCanceledException` keeps #167's course, an enumeration taken before the cancel gives the rebuilt
  index, the getters that may rerun a rebuild say what it throws. Splitting the scan's method broke the inlining check
  (#374): the rebuild's stage now starts and ends around it instead.
- **Mutation.** No defense is added or changed (ADR 53): the checks bound no allocation, read or recursion; the step is
  empty, as the pull request says.
- **Choices.** xUnit1051 is off in the unit tests, with its reason in `.editorconfig`: some 3,000 calls to `Open` and
  `Validate` would otherwise pass the test's token.
- **Filed.** [#620] under M23: the scan for the memo, a rebuild's finish, the opening after the chain and one stream's
  decoding, which a cancellation still waits for.

## 2026-12-06 — M03: the referees the round trips are checked against ([#618])

- **Delivered.** Three containers beside the corpus (read-only) and the run's output directory: the command-line
  referees — qpdf, poppler's `pdfinfo`, `pdftotext` and `pdfsig` (an empty NSS database, `-nocert`), MuPDF's
  `mutool` — from Alpine 3.21's packages; pikepdf and pyHanko from PyPI at the exact versions
  `Referees/requirements.txt` pins, wheels only; veraPDF's own image by digest. Each prints its versions once ready,
  skips without Docker, fails under `ADCODICEM_REFEREE_REQUIRED`, starts within five minutes and runs each command
  within three. Typed helpers: `PikepdfReferee` (graph isomorphism from the trailer's roots, version, extension level,
  XMP, an object's value), `PyHankoReferee`, `PdfsigReferee`, `PopplerReferee`, `MutoolReferee`, `VeraPdfReferee`.
- **Pinned on the committed originals.** 161 graphs isomorphic to themselves; the seven signed documents' coverage
  and `pdfsig` verdicts and ranges, the placeholder and the UR3 rights; the versions of the extension and version
  documents — mutool and pdfinfo read the larger of header and catalog `/Version`, pikepdf the header —; page counts
  and text; veraPDF's 28 verdicts, each the manifest's.
- **The isomorphism's own check.** qpdf's rewrite of each document comes back isomorphic except where qpdf changes the
  graph (three documents, each pinned) — and its output for two damaged documents lacks `/Size`, which the warnings
  catch —; small built files hold each check to a difference it must see.
- **Review** (ADR 54). Round 1, two lenses: one blocker — qpdf rebuilds a file whose offsets are wrong into the same
  graph, in silence: the answer now carries each side's warnings —; minors on command timeouts, dangling trailer roots,
  veraPDF's claimed level, negative tests, the nightly's image pull, licenses, Renovate grouping, one public type per
  file; all fixed. No mutation step: nothing in `src/` changes.
- **For the writer slices.** Compare output with input through these helpers, and assert the output's warnings empty
  (or no worse than a damaged input's) and veraPDF's verdicts equal, claim included.
- **Filed.** [#619] under M03: poppler's and MuPDF's repairs dropped by their helpers, the veraPDF image outside Renovate.

## 2026-12-06 — M03 slice 1: serialization ([#599])

- **The maintainer's decision.** What no output holds is refused with a new public exception, `PdfWriteException`,
  sealed, deriving from `PdfException`, in the API baseline; it takes a message only, a refusal having no cause of its
  own to carry.
- **Delivered.** `PdfObjectSerializer`, internal: every COS type into an `IBufferWriter<byte>`, as the reader's parser
  reads it back — a real as the shortest decimal that reads back to its value, never with an exponent
  (`PdfReal.Format`, 327 bytes at most); a name's bytes, `#xx` outside `!` to `~`, the number sign and the delimiters;
  a string in the notation it was read in, a literal one's parentheses, backslashes and carriage returns escaped.
  Nesting is followed with a stack of its own, bounded by `MaxNestingDepth`, a container holding itself refused from
  depth 128 through a set of the containers open; the output is asked for 512 bytes at most at a time, and one that
  gives less is refused. `PdfName.FromText` builds a name from a text's UTF-8 bytes, where `Get` takes one character a
  byte.
- **Proved.** `ObjectSerializerTests`: an FsCheck property over generated objects, every indirect object of every
  corpus document written and read back with no diagnostic, the hostile values refused, typed, 300,000 nested arrays
  written without recursion, and 0 B allocated. `WriterBenchmarks.SerializeObjects` walks every object of the
  ReportLab journal and of Word's invoice: about 350 to 450 ns an object on each (ShortRun,
  two runs), 0 B.
- **Found.** The parser reads a stream wherever a dictionary is followed by `stream`, inside an array too, which only
  an invalid file holds: the serializer refuses it, and a full rewrite of such a file would fail until slice 3 decides
  ([#613], blocking [#601]). `PdfArray`'s constructor from a sequence accepts the null items its mutators refuse
  ([#615]).
- **Review and mutation** ([#614]). One round of five lenses (ADR 54): no blocker, no major; the nits fixed in a final
  pass — among them a name past U+00FF refused with the character and where it stands, an output's short room refused,
  the benchmark's walk over every object rather than the first thousand. Mutation over the defenses
  added: 87 mutants, 74 killed as the tests stood; of the 13 survivors, 5 killed by tests added here (a serializer
  lets go of what it wrote or refused; where the name refusal finds its character; `FromText`'s parameter name), 7
  equivalent, checked by a second agent — rooms larger than any token, pieces ending elsewhere with the same bytes,
  `Advance(0)` —, and 1 filed as [#616] under M23: the stack's growth under a bound past 2^30, which only some 10^9
  nested containers reach.
- **For callers.** `PdfWriteException` and `PdfName.FromText` are new; nothing public writes yet.
- **Next.** Slice 2, the writer ([#600]).

## 2026-12-06 — A source whose reads come back short ([#52], [#331], [#367])

- **The maintainer's decision**, on [#367]: `PdfFileSource.Read` states that a source's data ends at one place for
  every read. A source whose end moves — a file another process cuts while it is open, which `FromFile` does not
  prevent outside Windows — is outside that contract: the reader stays bounded, ending every read and every search,
  but what it serves is unspecified. [#367] closes with a test that its shapes, read through a source capped at 4,096
  bytes a read, give what whole reads give; the threat model names the moving end.
- **[#52].** A read that gives fewer bytes than asked is asked again for the rest, from where it stopped, until the
  buffer is full or a read gives none, which ends the data there: `PdfFileSource.Fill`, which every read of the reader
  goes through. Each read that goes on fills at least one byte, so the reads end by the buffer's length; a count below
  0 or above what was asked throws `InvalidOperationException`, naming the source's type, the count and the read.
- **[#331].** The search for a classic table's trailer past its rows takes a window shorter than asked as the end of
  the source's data, as it takes the end of the file, rather than reading it again. `StartsToken` reads a byte the
  source gives none of as declaring nothing.
- **Tests.** `ShortReadTests`: every corpus document read through a source capped at 4,093 bytes a read, and through
  one giving a third of what it holds, gives the same objects, decoded streams and diagnostics as whole reads; [#367]'s
  four shapes, each under the index bound and without, give the same memo, verdicts and findings; a count outside the
  read refused; and a source whose data ends before its length — cut at every position a read starts at, eleven cuts
  around each — ends every search, on four tables of [#331]'s shape and on the 79 corpus documents of 64 KB or less. Seen
  failing without the fix: the cut tables ran past 100,000 reads. The test sources `CappedReadSource` and
  `ShortCountSource` give nothing on the read after a short one unless asked to serve the rest, so the tests written
  for a short read that ends the data keep their meaning.
- **Review and mutation** ([#611]). One round of two lenses (ADR 54), the reader's correctness and the tests and
  documentation: no blocker, no major. One minor — `Read`'s contract said the reader reads a source whose data ends
  early as a shorter file, where it still takes the length for the file's — and some fifteen nits, fixed in a final
  pass: the trailer's position the search cut short stays the file's length, as the table's own end of data places it,
  so that the validator reads no dictionary there; the reference texts, the validator's message and the threat model
  speak of where a source's data ends; `FromFile` and `Open(path)` point to the contract; the miscount's message is
  invariant. Its three points left are [#612], under M23. Mutation over the changed defenses
  (ADR 53): twenty-one mutants over `Fill`'s exit, count check, advance and result, and the trailer search's end, edge,
  backslash, cut keyword and loop, and `StartsToken`'s empty window; twenty killed, eight of them by a run that no
  longer ends; the last, `StartsToken` never declaring a token, survived, and is killed by a guard's cut 2 bytes into
  the next table's `xref` keyword, which starts the search at that keyword (`CrossReferenceChainTests`).
- **For callers.** A `PdfFileSource` may now return fewer bytes than asked without cutting the document; one that
  returns a count outside the read is refused.
- **Next.** Slice 1, serialization ([#599]).

## 2026-12-06 — M03 opened, and its slice 0: the object model's surface and the public API baseline ([#35], [#191])

- **Opened.** M03's slices are issues [#598] to [#609], the adversarial review last; the roadmap marks M03 in
  progress. [#65], a `help wanted` row M03 no longer waits on to start, moved to M04, the first milestone it unblocks
  that has not started.
- **The maintainer's decisions**, put through questions at the session's start and recorded in `M03.md`:
  - [#191]: every reference read from a document resolves through the document. The source it carries is an internal
    object, not the document: asked again once the threat model's *Use after dispose* row surfaced, the maintainer kept
    the guarantee that a holder of a reference cannot dispose of the document. `PdfDictionary`'s indexer is get-only;
    `PdfEncryptedException` takes an inner exception, `PdfLimitExceededException` does not.
  - [#240]: a full rewrite removes a catalog `/Version` lower than the header it writes, reported as
    `write.catalog-version-dropped`; slice 3 holds it against MuPDF.
  - [#483]: `PdfObject` stays `abstract`; whether to close it is decided before M03 closes, the issue staying under
    it.
  - [#35]: PublicApiGenerator writes the baseline from the built assembly, a test-only dependency.
  - [#52], with [#331] and [#367], right after slice 0 rather than just before slice 6.
- **Slice 0** ([#598]). The reader is built unopened and opened by the document, so that the first reference parsed
  already carries the document's source; `PdfFileReader.Behind` gives the reader behind a source, for the filter
  chain's guard check. `PublicApiTests` holds `tests/AdCodicem.Pdf.Tests/PublicApi/AdCodicem.Pdf.txt` and fails on a
  package the solution packs without a baseline; `ADCODICEM_UPDATE_PUBLIC_API=1` rewrites it. Seen failing on a
  member added and one removed, each named in the message. Records are written as records, and what the compiler
  generates for one — its equality, a record struct's `Deconstruct` — is listed after the generator's output, which
  leaves it out.
- **Review and mutation** ([#610]). One round of three lenses (ADR 54): no blocker, no major, no minor; twelve nits,
  fixed in a final pass. Mutation over the changed defenses: six mutants, five killed — the reader arm of
  `PdfFileReader.Behind` by a direct test, which Codecov's two uncovered lines asked for too —; one equivalent, checked
  by a second agent: reading through `document.Reader` meets the same disposed check as `document.GetObject`.
- **For callers.** `PdfDictionary`'s indexer no longer sets: `Set` and `Remove` do. A reference's `Source` is no
  longer the reader.
- **Next.** [#52], [#331] and [#367], then slice 1, serialization ([#599]).

## 2026-12-05 — M02 closed

- **Delivered.** The structural profile, in seven slices: the engine and the report (ADR 36); the file and
  cross-reference rules under ADR 45's severities; the object, page tree and Arlington object-shape rules (ADR 44); the
  stream and font rules (ADR 57); the security, annotation, destination and date rules; the report's JSON under a
  published schema; and the adversarial review ([#137], `docs/reviews/M02.md`). 76 rules in ten families, each in the
  reference's rule table.
- **Step 4.** Fifty-two batches of reader and validation debts, filed by the reader's own work, the threat model's
  first version ([#135]), M01's review after the fact ([#136]) and the batches themselves. The last, batch 52, paid
  the four issues the review filed under M02, [#574] to [#577], and [#591], which the maintainer's answer to its R-03
  added, in [#595].
- **The closing's evidence.**
  - `Remote corpus` run 214, dispatched at `ded6a7d`, the head of `main`, all 242 remote documents fetched: green,
    15,985 acceptance tests, 3 skipped as `status.md` says, and 4,194 referee checks, 107 skipped where the referee
    cannot judge, a referee that cannot start failing the run ([#576]);
  - CI run 1793 green on `main` at `ded6a7d`;
  - M02.md's four remaining exit criteria ticked, each naming what holds it: the engine, report and profile
    (`ValidationRuleIdTests`); the acceptance conditions on the corpus, no document skipped but by the laziness test on
    the two [#47] documents; the referees, qpdf for the file, cross-reference, page tree and security rules and for
    streams at the reader's level, poppler's `pdffonts` for the font rules' two information findings; the review, and
    every issue it filed closed;
  - the GitHub milestone, 234 issues closed and none open, which the `Tracking` workflow closes once the roadmap's row
    reaches `main`.
- **State.** The roadmap's row is done, the `structural-validation` feature available and the feature tables
  regenerated; the user documentation's "being built" notes now say what the profile is.
- **Left for later.** No referee holds `font.descriptor-mismatch`, `font.metrics-missing`, the `destination` rules or
  `metadata.date-malformed` ([#39], M07, the review's R-34). The debt filed onward waits under its milestones: M23
  holds 77 open issues, M03 ten.
- **Next.** M03, writing and round-trip fidelity, not started: its slices open when it starts.

## 2026-12-05 — Batch 52: what M02's review filed under M02

- **Paid.** [#574], [#575], [#576], [#577] and [#591], in [#595].
- **#575.** The navigation walk kept every named destination as written for the whole walk. It now keeps, for each key
  of the catalog's `/Dests` and of the `/Dests` name tree, only the verdict its destination earned, judged once when
  the keys are read: a fault and the few values its message quotes, the message said when a reference names the
  destination. What each reference a destination gives leads to is resolved once, which also pays a cost `main` had for
  explicit destinations going to more large objects than the cache holds.
- **#574.** A font written in a page's own `/Resources` gives its page, as the other rules do for that object. The
  location's remarks and the reference page say which findings give a page and which do not.
- **#576.** A referee container that cannot start fails the run where `ADCODICEM_REFEREE_REQUIRED` is set: in CI, the
  preview, the release and the remote corpus runs. A sandbox without Docker still skips.
- **#577.** The width, descriptor and encoding rules each gain unusual but legal cases that stay silent; the Type 3
  case now holds the exemption.
- **#591.** An encrypted document's streams, which the content rules leave undecoded, earn one `stream.checked-in-part`
  giving their count and the first: the maintainer chose on 2026-12-05 to reuse that rule rather than add an identifier.
  ADR 57 is amended; the 23 encrypted corpus documents declare it.
- **Corpus.** The 168 local documents' findings are identical to `main`. The damage review ran 19,896 cases: no
  difference but the page a page's own font now gives.
- **Rounds.** Four (ADR 54). Round 1: one blocker (re-reading a leaf for each reference, time in references times a
  leaf's length, confirmed by a refuter), two minors, four nits. Round 2: one blocker (a destination read again costing
  its holder each time). Round 3: one blocker (judging every key resolving the object each destination goes to), one
  minor (a verdict text for each key), nits. Round 4: nits, fixed in the final pass. #591, joined after, had its own
  round: one minor (the finding had no offset) and one nit, fixed in the final pass.
- **Mutation.** 11 mutants over the walk's guards, its memo and its page checks: 8 killed, one more by a
  row added for a `/Dests` a limit cuts, one equivalent (a lacked reference reads as null, which the judging
  passes over as the guard does), one that does not compile. #591 adds no defense: a count, no bound.
- **Filed.** [#593] and [#594] under M23.
- **For callers.** A page's own font now gives its page; an encrypted document's report gains one information.

## 2026-12-05 — The maintainer's answers to M02's review

- **ADR 55** amended: the `main` ruleset requires `CodeQL` as well, so Renovate's updates wait on it (R-55).
- **`v*` tags kept** in both environments; `GOVERNANCE.md`, `releasing.md`, the threat model and `preview.yml`'s comment
  say so, and [#178] narrows to `preview.yml`'s ref check (R-48).
- **An encrypted document's unread streams** are to be reported, against ADR 57's last bullet: [#591] under M02, batch 52
  (R-03).
- **JsonSchema.Net** is to be replaced by an evaluator under an OSI license, in a pull request of its own ([#589], R-60).

## 2026-12-05 — M02's adversarial review (slice 7, [#137])

- **Run** by a fresh session, as `docs/milestone-review.md` asks, over `74ce382`..`638c0ac` (882 commits). Pass 1 was
  blind: six critics, one per area, wrote 93 candidates before any journal, issue or later ADR was read. Pass 2 dropped
  32, most of them to open debt (#37, #49, #146, #149, #251, #310) or to a decision beside the code, and raised 8 where
  records disagree. Five refuters settled the 58 findings: 3 refuted, 25 narrowed, 30 standing. Two more surfaced while
  fixing. The report is `docs/reviews/M02.md`.
- **Fixed here, 35**:
  - M02.md's Fonts and Resources rows, the hul-35 pair, the acceptance rows' tests, the twenty rules no corpus document
    triggers, and the exit boxes tests prove;
  - the roadmap, `.NET 10` in M22 and M23, and `features.json`;
  - the validation pages and XML: `limit.content-check`, the read-order dependences, the rule table's order and
    `Information`;
  - `XRefWindow` classified beside #49;
  - the security documents brought in line with the workflows and the live rulesets: CodeQL required by both rulesets,
    no code-owner review, the shared release App's key, and the dependencies' licenses.
- **Filed under M02, batch 52**: [#574] a font in a page's own resources located without its page, [#575] the
  navigation walk keeping every named destination, [#576] a referee that fails to start skipped in silence in CI, and
  [#577] three font rules without a silent case. M02 waits on them.
- **Filed elsewhere**:
  - under M23: [#578] to [#586], among them three rules judging a value a guard cut, the three ciphertext predicates, and
    the tracker numbers in the public XML documentation;
  - under no milestone: [#587] the DCO exemption, [#588] pre-commit pinned by tag, and [#589] JsonSchema.Net's EULA, for
    the maintainer;
  - recorded on #39 and #178.
- **The maintainer decided, at the triage**:
  - the four stay under M02;
  - the workflow files are authoritative on what ties `nuget` to `main`;
  - this pull request closes #41 and #439, whose settings were made on 2026-11-30;
  - the rule of 2026-12-02 for placing debt goes into the `batch` skill.
- **Left**: ADR 57's "never passes for a check it did not make" beside its silence on encrypted streams (R-03), and ADR
  55's line 17 on CodeQL (R-55). Both are for those ADRs' next amendment.

## 2026-12-04 — Batch 41: nesting cuts under ThrowOnLimit, object streams and generations in the validator's walks

- **Paid.** [#412], [#413], [#410], [#414], [#455] and [#459], all hand-made shapes, in four stages run in parallel.
- **#412.** Under `ThrowOnLimit`, a nesting cut the reader keeps is thrown and not reported, worded alike whatever room
  the diagnostics have. The rebuild's trailer merge holds its cut and throws once the index is whole, as its other
  guards do. One shape (a stack cut of an object stream's dictionary left unthrown) did not reproduce: it threw, and
  was reported as well.
- **#413.** The walk of the object streams' dependencies counts a cut where a member's holder decodes alike but its reach
  does not fit at that depth, and now finds the loop the reader meets.
- **#410.** A holder the rebuilt index places as a regular entry where the chain's does not is walked where the reader
  places it; alike there (`AlikeElsewhere`), the probe reads its objects as the reader serves them. The circular
  verdicts still judge the chain's index (#128): letting them follow broke two tests that pin it.
- **#455.** The object streams' walk, the page tree walk and the Arlington walk read a reference under a generation its
  object does not carry as one to an object the file lacks, as `ObjectGraph` does.
- **#414, #459.** Tests kill the surviving mutants of the nesting and chain-of-references defenses. One was a real
  defect: a rebuild's expansion kept each object stream decoding with the depth of the reads before it. Two (the
  main cache's replacement at another depth) are not closed, filed as [#554]; two confirmed equivalent.
- **Callers.** `ThrowOnLimit` now throws nesting cuts as it documents, with no report beside them. No public API.
- **Rounds.** Two (ADR 54). Round 1, three lenses (reader, validator, real damage over about 1,900 damaged files and the
  corpus, the objects served as on `main`): no blocker, major or minor; two nits, both on `main` already, filed. Round
  2, on the depth fix: no findings.
- **Mutation.** 93 mutants over the batch's defenses: 64 killed, 21 killed by tests written for them, 5 equivalent,
  checked by a second agent, who overturned 3 more (the choice of read in `Assess`, which only the reader's cache tells
  apart), filed as [#555]. Of #414's and #459's twelve: eight killed, two equivalent, two filed.
- **Filed.** [#552] and [#553] (review nits, on `main` already), [#554] and [#555] (mutants), under M23.

## 2026-12-04 — Batch 43: the chain and the loads at guards

- **Paid.** [#428], [#429], [#430], [#431], [#435] and [#449], hand-made shapes, in [#572].
- **#428.** White space and comments before an object's header are bounded apart from `MaxObjectLength`. A load window's
  cap starts at the bound and rises to the bound plus the lead once a window holds the header's first token, which must
  start within the bound. The validator's settling mirrors it through its memory of runs crossed.
- **#429.** A dictionary the trailer guard leaves open at an offset the chain names is the guard's section, whatever
  `/Type` it gave; one closed before the cut, typed or not, is the file's. A place the search near an offset tries,
  cut before it says what it is, keeps its `limit.trailer` and ends the search: the section stays where it was named,
  cut by the limit. `ThrowOnLimit` now throws there. The object guard's message names "the object read where a
  cross-reference section may lie".
- **#430.** The chain's own load stops at a header a row inside a number reaches, and every reading of the served
  definition decides the stop's mark again.
- **#431.** A `/Length` leading to an object whose header a guard cut, or the rebuild's scan left out, is the guard's.
- **#435.** The first section's report is withheld only where the guard's cut lost the section.
- **#449.** Kept as a decision: the chain's rows still count after a rebuild. Counting the rebuilt index alone made
  reads quadratic (round 1), and counting it only for a reading at a rebuilt place made a value depend on the read
  order (round 2). Tests hold the kept behavior, and one kills the own-row mutant.
- **Corpus.** The 403 documents' diagnostics, findings and repairs are byte-identical to `main`; about 95,000 damaged
  cases read alike at default limits.
- **Rounds.** Three (ADR 54). Round 1: one blocker (the quadratic count) and one minor (the search ending at a large
  untyped dictionary, lowered by the refuter, filed). Round 2: one major (the read order), fixed by going back to
  `main`'s count. Round 3: no blocker or major; its minors and nits fixed in the final pass or filed.
- **Mutation.** 134 mutants over the loads, the chain and the lengths: 3 stillborn, 83 killed by existing tests (7 by
  timeout), 25 by tests written for them, 21 equivalent, 2 filed. A second agent checked every equivalence and refuted
  three claims (two then killed, one filed), and killed three the first left unsettled.
- **Filed.** [#566] to [#571] under M23.
- **ADR 34.** Not amended: the batch extends its 2026-11-24 amendment to white space before a header and to open
  dictionaries and search candidates.

## 2026-12-04 — Batch 47: hybrid streams told by their tables, and copies judged from their revision's naming

- **Paid.** [#473]: `xref.hybrid-stream-stale` judges a copied stream from the oldest naming a table of its revision could
  make — one the stream starts before, or a linearized file's first-page table, whose `/Prev` points past the stream —,
  so a linearized hybrid file's copied `/XRefStm`, and a table older than the stream that names it too, are reported.
  [#472]: the search near a `/Prev` tells an older stream by a table's `/Prev` only past the stream; the trailer's links
  are read key by value, closers matched, 64 levels at most; a stream dropped for its table withdraws what it reported
  and recorded, its faults reported once when read again. [#471]: the watch for a table's own revision's stream covers
  the stream a copied `/XRefStm` names again; #330's builder gives its stream no row.
- **Decided.** [#474], with the maintainer on 2026-12-04: a farther section the search leaves untried stays so, no new
  code, the choice recorded in `TryRelocateXRefSection` and the threat model. [#475]: closed on the record `main` held.
- **Rounds.** One (ADR 54), two reviewers over three lenses, the corpus's hybrid files traced. No blocker, no major; two
  nits fixed with tests (the reports a dropped stream's reading made; a `/Prev` that led nowhere counted by the rule).
- **The differential.** The 168 corpus documents held locally identical to `main`.
- **Mutation.** Four mutants of the nesting bound and closer check: two killed by the batch's tests, two by a row written
  after a second agent disputed their classing as equivalent (a masked shift lets 64 levels closed by `]` through).
- **Filed.** [#563] under M23: #471's three hand-made paths.
- **Checks.** The batch check; CI and `Remote corpus` on the branch's head.

## 2026-12-04 — Batch 46: a header's obj at a window's edge, and the memo's mutants

- **Paid.** [#452] and [#453], hand-made shapes and test debt.
- **#452.** `TryReadIndirectObject` takes an `obj` the end of its buffer reaches for the keyword only where the file says
  it ends there (`IsWholeKeyword`): `5 0 objx` is no header at any window, and whether a place holds a header no longer
  depends on the window it was read in. A file that ends right after `N G obj` is read as before. The refusal at the
  first window's end is held for the load and for settling: a 65th placed row at that end, `obj` ending one byte past
  it, is read in the window a byte larger — the two mutants batch 38 left there are killed.
- **#453.** Of the memo's four mutants, two are killed by tests reading a place twice in one document — a
  cross-reference stream the chain reads again near a `/Prev`, and a header number held whole up to `MaxObjectLength` by
  the chain's wider window, then settled —; two (the latest window noted in place of the largest that cut, and of the
  smallest that held none) are equivalent, checked by a second agent: only bytes read could differ.
- **Corpus.** The 168 local documents' diagnostics and findings are unchanged.
- **Rounds.** One (ADR 54): no blocker, no major; one minor — settling still takes an `obj` ending the largest window
  whatever follows — and two nits, filed.
- **Mutation.** The one defense changed, the keyword's wholeness, mutated back: killed.
- **Filed.** [#561] under M23.
- **Slip.** An agent's worktree was committed as a gitlink and removed in the next commit; the squash carries neither.

## 2026-12-04 — Batch 39: the lengths a rebuild reads, and an attached PDF held as attached

- **Paid.** [#391], [#393], [#405] and [#512]. #393 and #405 were already mended by batch 35's rounds; tests hold them
  now (Ghostscript's lengths in object streams, a member a later stream's definition replaces).
- **#512.** A stream whose data starts with a file header is an attached file's: the rebuild's scan holds its data as
  attached until the `%%EOF` and `endstream` of a revision whose `startxref` names its own section, or the file's cut
  end. bfo's 2875 cut anywhere inside no longer serves the attached catalog.
- **Nesting.** `NestedFileEnd` walks the attached data counting the files nested in it, each closed where its own
  `startxref` names its section, in windows of 1 MiB, within a budget of four times the file's length shared with the
  length searches. A cut file whose last `startxref` lies before the data's walked end, or names a section of a file
  left open, is cut inside the attached file; one that names a document section before the data is the document's.
- **#391.** A marker in stream data ends a revision only where it is one (`EndsRevision`); `NoteRevisionEnds` walks back
  from the end. Its item 3, stopping the length search at a later attached file, was reverted in round 1: it served a
  nested attachment's catalog in a qpdf rewrite of bfo's file. The rest is filed.
- **Corpus.** The 168 local documents read as before; two damaged variants read better. Over the attached-file corpus
  documents' 22,610 cuts, 1,832 read better and none worse.
- **Rounds.** Three (ADR 54). Round 1: a major, the nested regression above (lowered from blocker by the refuter, the
  forced rebuild being a guard's), and three minors. Round 2: a major, a nested file's own `startxref` in the tail taken
  for the document's (as on `main`), mended with the walk's closed end and its open starts (`NestOpenStarts`, 8, an
  internal constant). Round 3: no blocker or major; one remark fixed, the rest filed.
- **Mutation.** 133 mutants over the tail read, the revision-end tests, the walk, its windows and budget, the open
  starts and the sections named: 55 killed by the batch's tests, 62 by tests written for them, 16 equivalent. A second
  agent checked them and refuted two: one is now killed, one kept under batch 36's precedent (a source that gives the
  same read other bytes later). Patch coverage of `PdfFileReader.Scan.cs`: 229 of 230 lines, the last a defensive branch.
- **Filed.** [#547] (attached ends another file's `startxref` decides, the walk's leftovers, the `DF-` search's cost),
  [#548] (#391's leftovers: lengths in object streams, a later attached file, a marker in a string), both under M23.

## 2026-12-04 — Batch 51: the Arlington walk holds what the reader keeps

- **Paid.** [#309]: `ArlingtonWalk` was breadth-first over every value, its queue keeping what was written inside each
  object until its turn — 156 MB for 1,000 pages writing 5,000 integers of resources, under a cache of 64 objects
  (invariant 2).
- **Design.** The issue's "depth first within an object", keeping the breadth-first typing order as far as levels go:
  what is written inside an object is checked with it; the objects still to check wait by number in a priority queue,
  by rank — the level a breadth-first walk of every value reaches them at, twice, one more for the model's universal
  dictionary or array — then arrival; an object is typed when its best claim comes off the queue, a reference that
  cannot claim better passed over before it is weighed; an indirect node of a name or number tree waits on a stack,
  expanded once what is written inside the object being checked is. Not a public API choice: settled by measurement.
- **Measured.** 1,000 pages: 156 MB → 0.3 MB; a 300-node name tree chain with inline kids: 36 MB → the cache; one with
  destinations written in its nodes: cache-bound. `HostileInputMemoryTests` holds four shapes.
- **Corpus.** The exact diff of every `object.*` finding, committed and remote: none lost, no rule set changed; one
  finding's place in the report moves (pikepdf's cyclic table of contents), pdfmaker707's first occurrence moves (89
  arrays either way), and OmniPage's USGS paper reports four ActionURI objects rather than one, the universal type now
  ranking after the model's own at a level, as it lost the one it had to the structure tree first.
- **Rounds.** Two (ADR 54). Round 1, two majors, each confirmed by a test that failed before its fix: deferred tree
  nodes expanded before the values written in the nodes already expanded held a whole tree (67.6 MB), and every
  reference to an object waiting in the queue weighed it again, in time the square of the file (13 s for 130 KB).
  Round 2, minors: the tree's order held by a test, a universal-choice memo no candidate set reaches removed (a model
  test holds that none does), the order across trees written down.
- **Mutation.** Thirteen mutants over the claim checks, the queue's order, the deferral and the universal rank: nine
  killed (five by tests written for them), two equivalent, checked by a second agent, and a claim condition the queue's
  order implies removed as dead.
- **Filed.** Nothing.


## 2026-12-04 — Batch 40: what a cut object holds whole, and what a transient cut leaves behind

- **Paid.** [#411] (its reader half), [#416], [#424], [#425], [#456] and [#479], all hand-made shapes.
- **#424, #425.** A value an object a guard cut still holds is whole, the parser keeping no token a guard's edge parts
  ([#262], [#279]). An object stream's `/Type`, `/N` or `/First` read through it is the guard's only where it reads as
  null. A stream's `/Length`, `/Filter`, `/DecodeParms` and step parameters are judged as read whole where the value
  is no null, array or dictionary — an integer a cut `/Length` holds is now the declared length, its faults reported,
  rather than a place to look for `endstream` at; a container the cut may have left open stays the guard's.
  `DeclaredLength.Hint` and its overlap wording went with it. Cross-reference streams' deferred lengths are unchanged.
- **#456.** A reference under a generation other than 0 to an object stream's member names no object before the member
  is read as after, whatever a guard did to its stream.
- **#411, #416, #479.** `TransientCutMark` and `CutTransientlySince`: an object stream's faults met through a cut the
  loads' nesting or the thread's stack made for the read in progress are not reported, and its member reads as null
  without being taken as unproduced; the decoding is still kept for its depth (#163). The probe's holder nulls (#313)
  are counted apart. A first try returned a member's stream as "not yet" and kept nothing, which undid #163's bound:
  the suite hung on a 70-stream chain; the rule moved to the member's read.
- **Decisions.** Taken without a question, no public API changed: #425's whole scalars the file's, containers the
  guard's; #411's validator half — the dependency walk would have to tell a stream left unlike by `MaxNestedLoads` from
  one unlike for the file's reasons — filed rather than widened.
- **Corpus.** The 168 local documents' diagnostics and findings are unchanged.
- **Rounds.** One (ADR 54): no blocker, no major; one minor and seven nits. Texts and tests fixed in the final pass (the
  docs on cut containers, what the hint left behind, rows for every value kind); behavior fixes filed.
- **Mutation.** 26 mutants over the generation check, the header values, the cut length and filter values, the
  transient-cut counts and their reports: 22 killed, one by a row written for it; four filed in [#558], one after the
  second agent showed it told apart by a regular entry a rebuild after a cut chain keeps.
- **Filed.** [#557] (#411's probe), [#558] (the transient-cut edges and four mutants), [#559] (the validator's mirrors
  and the containers' rule), all under M23.
## 2026-12-04 — Slice 5, third pull request: metadata dates, with #514

- **Rule.** `metadata.date-malformed` (warning) judges every value the Arlington model types as a date and nothing else:
  a key the model also allows any text string for is left alone. A date is what poppler reads as one (`DateSyntax`).
  - It drops a leading `D:`, then reads, as `sscanf` does, a year and the fields that follow.
  - It checks no range, so a month 42 is a date to it as to the reader.
  - It reads Distiller 3's 19100 as such.
  - It looks at most at the first 256 bytes and 64 characters.
- **Ciphertext.** Before M16 an encrypted document's dates are not judged, nor those of a document any read trailer
  says is encrypted. After a rebuild, a string with a byte outside printable ASCII and no text string's mark may be
  ciphertext and is left alone.
- **#514.** Faults of the first pull request's rules, mended:
  - a guard honored on each value of the encryption dictionary and on `/ID`;
  - Revision 2 with permissions only Revision 3 expresses;
  - AESV4 under a version below 6;
  - the newest trailer of an update dropping the `/ID` an older one gives;
  - an undecodable object stream that lists no member no longer counted as leaving references unjudged.
- **Decided.** Whether `/Info` and XMP agree moves to M20's `pdfa-metadata`, by ADR 36's amendment and M02's profile
  table: the structural profile opens no XML surface.
- **Corpus.** Three documents gain the finding: pdfkit's signing placeholder, PDFBox 3940 and the 1994 transportation
  statistics through Distiller 1.0.2.
- **Rounds.** Two (ADR 54). Round 1 found the faults of #514's first fixes and poppler's real reading, which replaced
  an ISO-only reading. Round 2 found no blocker or major. One minor was fixed there: the bytes a date is looked at
  through are now bounded.
- **Mutation.** 118 mutants: 59 killed by the existing tests, 49 by tests written for them. 10 survived:
  - 5 are equivalent, confirmed by the second agent.
  - 4 the second agent refuted, and each now has a test. Among them is the loop over the section trailers once thought
    dead: a malformed cross-reference stream keeps its `/Encrypt` only in its section's trailer.
  - The tenth is [#543].
- **Filed.** [#543] under M23: a single-section encrypted file whose `/ID` only a rebuilt orphan trailer gives.

## 2026-12-04 — Batch 48: the seeded-comparer reading swept against .NET 11's shared framework

- **Paid.** [#484], opened by the move to `net11.0` (ADR 56): `SeededComparerTests` reads as building a table the
  framework members that may build a type argument without a comparer, a list a sweep of .NET 10's shared framework
  gave.
- **Sweep.** The same sweep, written down this time and run over both frameworks: the IL of every assembly of
  `Microsoft.NETCore.App` read for `new()` constraints, calls to an instance creator on a type the generic parameters
  give, a type parameter's token handed to a member that builds a type it is given at run time, and, to a fixed point,
  a type parameter handed to a member already found. Over .NET 10 it gives the test's list exactly; .NET 11 adds the
  `Microsoft.Extensions.*` abstractions to the shared framework.
- **What the reading now refuses** over a table type: `ActivatorUtilities`; every generic member of the dependency
  injection namespaces, which registers or resolves a type for a container to build; every type of the options
  namespace, whose factory builds the options with `Activator`, the interfaces a container hands out read in the code,
  the sweep following no dispatch; and `HybridCache.GetOrCreateAsync`, which deserializes its values as JSON. One
  refused sample each, and the same members over a list let be. `Argb<T>`, `Rgba<T>`, `Interlocked.And` and `Or` go
  through `new()` constraints the reading already reads; the new JSON `GetTypeInfo<T>` and `SerializeAsyncEnumerable<T>`
  build no T. The library uses none of these types.
- **Rounds.** One (ADR 54): only nits — the options' interfaces, the container's registrations and the cache, which
  the sweep could not see, added; samples a Hashtable already refused rewritten; the comments reflowed. The sweep does
  not follow members the compiler lowered into state machines or lambdas: a pass that did found nothing more.
- **Mutation.** Twenty mutants over the conditions the test gains, in two rounds as the conditions changed: all killed,
  three by samples written for them.
- **Filed.** Nothing.

## 2026-12-04 — Batch 42: the parser at a guard's edge, settling's headers, a root a guard hid

- **Paid.** [#420], [#421], [#422], [#423], [#450] and [#451], all hand-made shapes.
- **#420.** At a guard's edge, a string the edge leaves open, a lone `<` and a lone `>` are dropped as a parted name is
  ([#279]): no value the file wrote. A string longer than `MaxObjectLength` now reads as null, `limit.object` reported,
  rather than as its prefix. `]`, `>>`, `{`, `}` and `)` are whole wherever they end (`EndsAtGuardEdge`).
- **#421.** A whole token at a guard's edge keeps its syntax report (`MayBeCut` in the report checks); a member's keyword
  that only begins `stream`, which the data ends, no longer cuts the member.
- **#422.** A sign the edge parts after an integer counts as a generation's start (`SignPartedAtGuardEdge`).
- **#423.** `TakeCatalog` leaves `trailer.root-recovered` unreported where a guard hid `/Root`.
- **#450.** Settling's `HeaderAt` answers from the loads' memo of cut headers and refuses a header the rows part as a
  load does (`AnswerFromCut`, `PartedByPlacedRows`).
- **#451.** A guard on a header the guard cut names no object (`HeaderCutSubject`): the report no longer depends on which
  of the rows sharing the place is read first.
- **Decisions.** Taken without a question, no public API changed: dropping, not keeping, what the edge leaves undecided;
  a message that names no object rather than every number the index gives there.
- **Corpus.** The 168 local documents' diagnostics and findings are unchanged; `Remote corpus` run 184 green.
- **Rounds.** One (ADR 54): no blocker, no major; two minors with one root and eight nits. Texts fixed (a comment, two
  documentation pages); the behavior fixes filed, not made, the loop having stopped.
- **Mutation.** 52 mutants over the dropped and whole tokens, the report checks, the sign, the member's cut, the hidden
  root, settling's memo and refusal and the message: 43 killed, ten by tests written for them (one after the second
  agent showed a claimed equivalent told apart by a trailer the table's window bounds); seven equivalent, checked by a
  second agent; two filed in [#544].
- **Filed.** [#544] (settling past the guard, past its allowance, another object's number, two mutants), [#545] (a whole
  token after a value, a whole `obj`, at a guard's edge) and [#546] (the hidden root's edges), all under M23.
## 2026-12-03 — Batch 50: a rebuilt index's object streams and cross-reference streams judged

- **Paid.** [#531], which batch 49 filed (a real-file shape from its real-damage review): a file cut inside an object
  stream or a cross-reference stream, its index rebuilt for want of a chain, left the cut stream without
  `stream.end-unconfirmed`, where a plain stream cut the same way had one.
- **What changed.** Once the index is rebuilt, the probe keeps what its reading found of the object streams the rebuilt
  index alone places objects in, as it does of the chain's (`CrossReferenceProbe.ReadRebuiltObjectStream`); the reader
  keeps where the cross-reference streams the rebuild's scan met start (`PdfFileReader.ScannedCrossReferenceStreams`, 8
  bytes each, set by `Rebuild`), and the validation reads the objects the rebuilt index serves there, listed once by
  where their data starts.
- **Corpus.** No document moves. On 105 damaged files the real-damage review built from the corpus, every finding added
  is `stream.end-unconfirmed` on the stream cut, or `stream.keyword-eol-wrong` on a shifted file's cross-reference
  stream; qpdf agrees where it opens the file; nothing changes when every object is read first.
- **Rounds.** One (ADR 54): no blocker, no major; a misplaced summary fixed, and a minor on a hand-made shape filed
  ([#540]: a cut inside an attached PDF's cross-reference stream named at the attachment's object).
- **Mutation.** Twelve mutants over the kept readings, the scanned list, its lookup and its dedupe: seven killed (six by
  tests written for them, one the second agent's check turned from equivalent: a file whose cross-reference stream starts
  at byte 0 matched every compressed entry), four equivalent, checked by a second agent, one told apart only by [#534]'s
  input.
- **Filed.** [#540] under M23.

## 2026-12-03 — Batch 45: filter reports of deferred and undecodable streams

- **Paid.** [#401], [#402] and [#403], all hand-made shapes filed by batch 26.
- **#401.** A deferred cross-reference stream whose length row lies past rows that spell `endstream`: once the chain is
  read, its data is decoded again at the length an `endstream` confirms, and those reports replace the ones made over
  the data as the chain took it — a load of the stream adds nothing. A Flate step whose deflate body ended gives its
  predictor and the filters after it data whose end is the file's, however the stream's end was cut or hidden.
- **#402.** The retake (`DecodeAgainAtLength`) covers the three edges. It keeps the first decoding's reports where the
  data at the length holds fewer whole rows than were read; the rows are not read again. The reports made again take
  the place of the first withdrawn, so the order is the direct twin's. A length that is no length leaves the carriage
  return to the end-of-line. Two rules: a guard's report is never withdrawn, and the decoding at the length is first
  made apart (`PdfLimitGuard.Apart`). A guard only that decoding reaches leaves its reports to a load: opening throws
  nothing under `ThrowOnLimit`.
- **#403.** An object stream whose filters decode nothing of its data is reported as "has data its filters could not
  decode", by the reader and by the validator, only where its header lists no pair or its `/First` lies past the data.
  A header that lists pairs is served as on `main`, as plain data under a wrong `/FlateDecode` label needs. This
  departs from the issue, which wanted no header read at all. The walk's test files rely on such headers, and
  round 1 showed a truncated stream of that kind losing its page tree.
- **Callers.** One changed expectation: the carriage-return retake under a guard on decoding now reports what its direct
  twin reports. No public API.
- **Corpus.** Differential identical to `main` over 403 documents (235 of 242 remote), every stream decoded, validated.
- **Rounds.** Two (ADR 54). Round 1: one major from the real-damage lens, the #403 rule above, fixed by narrowing it.
  Also nits: a length past `MaxStreamLength` now withdraws its reports too, plus texts and test gaps. Round 2: no
  findings.
- **Mutation.** 27 mutants over the retake's gate, its `MaxStreamLength` check, the apart guard, the row check, the
  guard-report loop, `RowsRead`, the `limit.*` skip and `cut &= !ended`: 20 killed, 6 killed by tests written for them,
  1 equivalent — the gate's hidden end, which no cross-reference stream's data carries, the chain parsing it with its
  lengths deferred —, checked by a second agent; the condition stays, defensive.
- **Filed.** Nothing.

## 2026-12-03 — Batch 49: object and cross-reference streams' lengths, white space after a stream keyword

- **Paid.** [#516] and [#517], the stream length slice 4 left (both real-file shapes from its real-damage review).
- **#516.** `stream.length-wrong`, `stream.endstream-missing` and `stream.end-unconfirmed` judge, besides the streams
  reachable from the trailer, the object streams the chain's index places objects in and the cross-reference streams the
  chain read, each as its own reading found it: the probe keeps what its reading of each object stream found
  (`ReadObjectStreamHeader`'s new `read`), a section what the chain's reading of its stream found
  (`CrossReferenceStreamFinding`), copied when the section is found where it was moved; listed once by where the data
  starts (`ValidationContext.JudgedStreams`). Word 2019's object stream 30 and cross-reference stream 168, Word 2010's
  object stream 46 with edited lengths, now reported; qpdf agrees.
- **#517.** As the maintainer settled on 2026-12-03: a reader repair, `stream.keyword-whitespace`, and a warning rule,
  `stream.keyword-eol-wrong`. Spaces or tabs between `stream` and its end of line start the data past that end of line
  where the declared length counted from there is confirmed — even where it is from the keyword too, a cross-reference
  stream's last zero bytes being white space —, as qpdf reads it. The LibreOffice invoice's object 121 no longer earns
  `stream.length-wrong` and `stream.data-malformed`.
- **Corpus.** One remote document moves: Distiller 6's report with a zeroed block gains `stream.end-unconfirmed` on its
  destroyed object stream 417. The thousand-tables allocation test's bound follows the section record, 248 → 256 bytes.
- **Rounds.** Two (ADR 54), no blocker and no major. Round 1's minors: a cross-reference stream found where it was moved
  lost its record (fixed), a near-hybrid stream's generation (fixed); the full suite then showed reading object streams
  again in the validation broke ADR 50 under a deep load, fixed by the probe's keeping. Round 2's: a fault paired with
  another reading's flag (fixed), the allocation bound's margin and a word (fixed).
- **Mutation.** Seventeen mutants over the scan of the white space, its conditions, the report's dedupe, the visited
  sets and the data-start checks: eight killed (seven by tests written for them, one the second agent's check turned
  from equivalent: a stream nested in the dictionary left its flag on the outer one), one condition found dead and
  removed (a guard's length, which a declared length excludes), six equivalent, checked by a second agent, two filed
  ([#532], [#534]).
- **Filed.** [#531] under M02 (a rebuilt document's object and cross-reference streams unjudged), batch 50; [#532],
  [#533] and [#534] under M23.

## 2026-12-03 — Slice 5, second pull request: annotations and destinations

- **What changed.** Three rules, warnings: `annotation.widget-field-missing`, `destination.target-invalid` (no page of the
  tree, no view Table 151 defines, too few or wrong parameters) and `destination.name-unresolved`. One analysis reads them,
  `NavigationWalk`: the outline, `/OpenAction`, `/AA`, the pages' annotations, actions and their `/Next`, the form's fields
  and the named destinations, every walk iterative, each indirect object and container once. ADR 36 gains the
  `destination` family; M02's profile table names both families.
- **The corpus.** Six documents gain a finding, each checked against qpdf's uncompressed output, and an independent walk
  in pikepdf over the 403 documents finds the same ones with the same counts: names no tree defines (two LaTeX articles),
  pages given as names (two Word theses through Quartz), a page number in a local destination (wkhtmltopdf), a page
  outside the tree (pikepdf's hand-written outline). No document has a widget outside its form.
- **Rounds.** Two (ADR 54). Round 1: two lenses, three blockers — the walk of an indirect array many objects share,
  `/Kids` or `/Annots`, in time the square of them (20 s for 8,000 fields) —, three minors on truncated real files — a lost
  page tree root, name tree or `/AcroForm` flooding findings —, and nits. Round 2, over the fixes: no blocker, no major, three
  nits on hand-made shapes, filed as [#520] under M23.
- **Mutation.** 31 mutants over the walk's defenses — its visited and opened sets, the guards on what a limit cut or the
  file lacks, the tree's wholeness —: 13 killed by the suite, two of them by a hang; 13 by tests written for them, eight
  after a second agent overturned their first classing as equivalent; 5 equivalent, the second agent agreeing; none filed.
- **Checks.** The whole unit suite, 14,680 tests, 3 skipped without seven remote documents; CI and `Remote corpus` on the
  branch.

## 2026-12-03 — Batch 44: classic tables read on past a fault, and the tally of rows not taken

- **Paid.** [#433]: past a row that is no row whose subsection has rows left, a classic table's rows are only looked at;
  where the looking ends in a fault the table is read on from its first fault with nothing past it counted — no misread
  row indexed, no misread header's range (PDFMaker's free-list head read as 65,535 rows) refused —, and where it ends
  anywhere else the rows are read from the fault on, as before. Once a window, so two readings at most; for every table.
  [#434]: the search for a faulted table's trailer skips names and literal strings, a string to the end of its line at
  most; a trailer `MaxTrailerLength` cuts keeps its `/Prev`'s guard note and `file.trailer-value-wrong`; the hybrid
  `/XRefStm` of a table read on stays unfollowed, as `HandOnPrevious` writes. [#437]: a proof during a place's reading
  sorts in the rows held before it; the rows-not-taken bound no longer hides the index's own report; a section read again
  where it starts notes none again; the held list is let go once drained.
- **Rounds.** One (ADR 54), three lenses — correctness, hostile input, real damage. No blocker, no major: the loop
  stopped. One minor on a hand-made shape whose fix changes behavior, filed; one nit, found by all three (a backslash on
  a piece's last byte), fixed with a test.
- **The differential.** The 168 corpus documents held locally identical to `main`.
- **Mutation.** 24 mutants over the defenses among the changed lines: 14 killed by the batch's tests, 5 by tests
  written for them — a timing bound for the once-a-window looking, a final backslash that hung, the rows a dropped place
  noted —, 3 equivalent, each checked by a second agent, 2 filed.
- **Filed.** [#538] and [#539] under M23: the rows a smaller window reads live past a fault and a larger one does not
  take back; the two mutants no test kills yet.
- **Checks.** The batch check; CI and `Remote corpus` on the branch's head.

## 2026-12-03 — Slice 6: the report as JSON

- **API.** `PdfValidationReport.WriteJson(Utf8JsonWriter)` and `WriteJson(Stream)`, as settled with the maintainer on
  2026-12-02: written member by member through `Utf8JsonWriter` (`ValidationReportJson`), no serializer reflecting over
  the report; the stream overload indents by two spaces and ends lines with a line feed on every platform.
- **Format.** `$schema`, `profile`, `counts`, `rules` (the rules that reported, kept or not, in the profile's order),
  `skippedRules` and `findings`; no time, path or version of the library. The schema is
  `docs/website/static/schemas/validation-report-1.json`, published with the site; a format that changes a member's
  meaning is a new schema.
- **Tests.** Every corpus report follows the schema and gives the same bytes twice; one report is held byte for byte;
  the capacity and the skipped rules are written as the report counts them.
- **Budgets.** The validation budget is warmed once before it is measured, as the reading budget beside it is (#193's
  note on #62).

## 2026-12-03 — Slice 4, second pull request: the font rules

- **Rules.** `font.subtype-invalid`, `font.metrics-missing`, `font.widths-mismatch`, `font.descriptor-mismatch` (the
  subset tag compared) and `font.encoding-invalid`, warnings; `font.not-embedded` (the exact standard 14 names spared)
  and `font.unicode-unmapped` (ISO 32000-1 9.10.2's methods, symbolic simple fonts left out, `.notdef` mapping nothing),
  information — as settled with the maintainer on 2026-12-02. No font rule is an error: qpdf does not judge fonts.
- **Census.** Every font a `/Font` resource dictionary names: pages and nodes, forms, tiling patterns, Type 3 resources,
  annotation appearances, `/AcroForm /DR`; object numbers kept, never values (#168, #309); each holder read once. The
  character names method (b) accepts are Annex D's standard Latin set and Symbol set, transcribed from pdfminer.six's
  and ReportLab's tables into `FontNames`.
- **Corpus.** 87 documents gain font findings: 74 with fonts not embedded, 18 with text mapping to no Unicode (most a
  Type 3 or Type 1 font whose `/Differences` names glyphs such as `/g7`), Acrobat's `/BaseFont /ArialMT` beside a
  descriptor's `/Arial`, Word's TrueType fonts without `/Widths`, and iPRES `t02-04-01-005` and `-006`.
- **Referee.** `pdffonts` (poppler, added to the referee container) agrees in both directions on every unencrypted file
  read as written: each font reported not embedded or unmapped that it lists, it lists so, and each font it lists not
  embedded, no Type 3 and not a standard 14 name, is reported (`FontRefereeTests`).
- **Rounds.** Four (ADR 54). Rounds 1 to 3 each found a blocker, all quadratic paths on hand-made files, each measured:
  a resource dictionary pages share read once a page and its written fonts recorded once a page; a holder read again for
  each font written in it, out of the cache; an object of the wrong type asked again at each naming. The census now reads
  each object once, asks each reference once a role, places a written font at the nearest object that holds it, and
  judges a holder's fonts from one read. Round 4 found no blocker and no major; its minor, a reference under a stale
  generation spending another's turn, was fixed in the final pass. Also fixed on the way: `/ToUnicode` that is no stream
  maps nothing; the remote corpus's symbolic link, committed by mistake, removed and ignored.
- **Mutation.** Twelve mutants over the census's visited sets, its `nested` flags, the Type 3 claim, the holder cache and
  the widths' count: ten killed (three by tests written for them), one equivalent (the holder cache's kind, a number
  being a holder in one kind only, which round 3 checked), one filed ([#527]).
- **Filed** under M23: [#525] (a container marked read under a stale generation), [#526] (the base validating heavy
  objects again at each naming, quadratic on hand-made shapes before the census), [#527].

## 2026-12-03 — Batch 37: the trailer keyword past a stray dictionary, every classic trailer bounded, tables read in part

- **Paid.** [#375]: a classic table's rows that run into a dictionary look past it, up to 64 KB, for the `trailer`
  keyword; where the keyword follows, the dictionary is no part of the table, the keyword's dictionary is the trailer,
  and the section is reported unreadable and found malformed. [#376]: a dictionary the rows run into with no keyword,
  which the reader takes for the trailer, is judged by `file.trailer-malformed` as well. [#379]: every classic trailer
  is parsed within `MaxTrailerLength`, wherever it lies; one that runs past the bound is read again through a window of
  its own that reports the guard, so what parsing it costs follows the bound, not the file. [#377]: a table a `/Prev` reads
  again is reported read in part once, and one that read no row says so. [#378]: a filter guard is counted before a
  chain is called empty, and a hybrid table read in part names its own stream; `xref` followed by a dictionary is an
  empty section whose subsection is missing.
- **Rounds.** One (ADR 54), four lenses — partial tables, the keyword's lookahead, hostile input measured, real damage
  (about 10,000 variants: no object or finding changed, 73 messages reworded as meant). No blocker, no major, no minor
  on real files: the loop stopped. Its nits fixed in texts, tests and the threat model; four hand-made edges filed.
- **The differential.** The clean corpus identical to `main`.
- **Mutation.** 48 mutants over the defenses among the changed lines: 29 killed by the tests the batch had, 15 by
  tests written for them — three after a second agent disputed their first classing as equivalent, two of them through
  a source that reads short —, 4 equivalent, each reason upheld by that agent. The patch's coverage whole.
- **Filed.** [#523] under M23: a table reported read in part twice, a guard's cut before the trailer's value taken
  for a fault, the lookahead lexing a long token whole, two stray dictionaries before the keyword, and a bound ending
  just before a `stream` keyword after the trailer, which changes what is served unreported.
- **Checks.** The batch check at the round's head and at the last; CI green, the integration suite and the inlining
  check among it; `Remote corpus` run 164 green on its branch; the site built.

## 2026-12-03 — Slice 4, first pull request: the stream rules

- **The session's frame.** A session the coordinating session started for slices 4 and 6 ([#60], [#62]), in parallel
  with the reader's step-4 batches and slice 5. The maintainer settled on 2026-12-03 the two public questions left: the
  content rules run by default, and the guard on what they decode is absolute, 1 GB (ADR 57).
- **Rules.** `stream.length-wrong`, `stream.endstream-missing` (warnings) and `stream.end-unconfirmed` (error) read no
  data: they judge what the reader recorded of each stream the object graph reached (`ObjectGraph.Streams`, ADR 50).
  `stream.decode-parms-mismatch` and `stream.image-entry-wrong` (warnings) read dictionaries. `stream.data-lost` (error),
  `stream.data-malformed` (warning) and `stream.checked-in-part` (information) decode each reachable stream once, into
  diagnostics of their own, the last Flate step's output counted rather than kept.
- **API.** `PdfValidatorOptions.IncludeContentRules` (true), `ValidationProfile.ContentRuleIds`,
  `PdfValidationReport.SkippedRuleIds`, `PdfReaderLimits.MaxContentCheckLength` (an `int`, 1 GB, `int.MaxValue` bounding
  nothing, as every other guard and `PdfLimitExceededException.Limit` are), `limit.content-check`.
- **Corpus.** 39 documents earn stream findings: Distiller's lengths two bytes off, the iPRES content-stream cases'
  edited lengths, tiff2pdf lengths naming the next image, corrupt or cut Flate data in real damage — every Error a
  document qpdf faults. A Distiller 1.0 report is no longer clean: an ASCII85 image ends in a lone digit, its JPEG
  without its end marker. No corpus document breaks the `/DecodeParms` or image rules.
- **Rounds.** Two (ADR 54). Round 1, three lenses: one blocker, found twice — the guard weighed only the last filter's
  output, so `[/FlateDecode /ASCIIHexDecode]` over megabytes of spaces decoded for minutes unweighed —, fixed by
  weighing every step; two minors filed under M02 — object and cross-reference streams' lengths unjudged ([#516]), a
  `stream` keyword followed by spaces blaming a sound `/Length` ([#517]) —, two nits left. Round 2 found no blocker and
  no major; its texts were fixed in the final pass.
- **Mutation.** Eleven mutants over the guard's check and weighing, the discarding step and the encrypted skip: four
  killed by the tests the pull request had, six by tests written for them, one filed under M23 ([#518]): the guard at
  `int.MaxValue` told apart only past 2 GiB decoded.
- **Budget.** Validating the journal allocates 7.0 MB, 2.6 MB of it the ASCII85 step's output before each Flate step:
  the budget goes from 6 to 8 MB.

## 2026-12-03 — Batch 36: the trailers a rebuild merges from cross-reference streams and attached files, and a late `/Encrypt`

- **Paid.** [#355]: a rebuild reads a cross-reference stream's dictionary as the chain does, in windows growing to
  `MaxTrailerLength`, and reports `limit.trailer` where the guard cuts it, a cut the chain reported at the same byte not
  again; where the cut hides `/Root`, the rebuild looks for no catalog in its place and `file.root-invalid` treats the
  missing `/Root` as the guard's. [#354]: an `/Encrypt` the index the document opened with did not give as a dictionary,
  which a finished rebuild resolves to one, is reported as `trailer.encrypt-late`, `IsEncrypted` staying as decided at
  opening (shape 1 was paid by [#458]); no trailer the scan takes inside an attached file's data whose length it cannot
  confirm is merged, up to where that file's bytes end it.
- **Rounds.** One (ADR 54), four lenses. One major on real damage — a file cut between an attached PDF's own `%%EOF` and
  the outer `endstream` still merging that file's trailer — was refuted to a minor: withholding the trailer gives no
  better answer, since the rebuild indexes the attached file's objects as the document's either way, an older defect a
  cut anywhere in the attached data shows (about 324,600 cut points of a corpus file), filed under M02 ([#512]) and
  placed in batch 39. No blocker, no other major: the loop stopped, its minors and nits fixed in texts and tests.
- **The differential.** 2,780 damaged variants of the committed documents identical to `main`; of 304 outer files
  embedding corpus PDFs raw, every difference an improvement (the attached file's `/Encrypt`, `/ID` and `/Info` no
  longer merged).
- **Mutation.** 95 mutants over the defenses among the changed lines: 43 killed by the tests the batch had, 31 by
  tests written for them, 20 equivalent, each reason upheld by a second agent, and one, S11, which only a test asserting
  a defect kills: a rebuild replaying a scan memo merges an attached file's trailers that a scanning rebuild leaves out
  (ADR 50), filed ([#522]). The patch's coverage whole.
- **Filed.** [#512] under M02 (the attached file a cut serves as the document), [#513] (the attached files' ends, the
  catalog search after a guard's cut, the rebuild's trailer guard reported per stream) and [#522] (a memo's replay
  merging an attached file's trailers, ADR 50) under M23.
- **Checks.** The batch check at the round's head and at the last; CI green, the integration suite and the inlining
  check among it; `Remote corpus` run 161 green on its branch; the site built.

## 2026-12-03 — Slice 5, first pull request: the encryption dictionary, the trailer's `/ID`, and [#359]

- **The frame.** Slice 5 ([#61]) in three pull requests, carried by a session the coordinating one started, with the
  public decisions the maintainer settled on 2026-12-02 (`status.md`, *Next concrete step*, item 6).
- **What changed.** Six rules: `security.encryption-invalid` (an `/Encrypt` that is no dictionary, or a value Tables 20,
  21 and 25 do not define), `security.encryption-incoherent` (values that disagree: `/R` against `/V`, a crypt filter
  `/CF` lacks, a method the algorithm does not use, `/OE`, `/UE`, `/Perms` absent from revision 5), and
  `security.permissions-invalid` (Table 22's reserved bits as written), `metadata.id-missing` (with `/Encrypt` or in PDF
  2.0) and `metadata.id-invalid`, warnings; `security.handler-unknown`, information. They judge values, the Arlington
  rules presence and types, and read only what is clear text before M16. [#359]: after a rebuild of an encrypted
  document, a reference to a number the rebuilt index lacks, which an object stream the rebuild could not decode may
  hold, is left unjudged, `xref.checked-in-part` counting such references (`PdfFileReader.RebuildLeftObjectStreamUndecoded`).
- **The corpus.** One document gains a finding: the IRS form of 1996, `/P 65516`, bits 17 to 32 clear. qpdf reads the
  same `/R` and `/P` on the 23 encrypted documents (`SecurityRefereeTests`). The 23 damaged at `startxref` no longer call
  missing what their encrypted object streams hold.
- **Rounds.** One (ADR 54): three lenses — the specification, hostile input and guards, real damage over 6,128 damaged
  variants —, no blocker and no major; 3 minors on real damage and 11 nits. The final pass fixed the texts; what changes
  behavior is filed as [#514], placed in slice 5's third pull request, which shares these files.
- **Mutation.** 20 mutants over the defenses among the changed lines: 8 killed by the suite, 9 by tests written for
  them — two after a second agent overturned their first classing as equivalent —, 3 equivalent, the second agent
  agreeing; none filed.
- **Checks.** The whole unit suite after merging `main`, 14,613 tests, 3 skipped without seven remote documents; the site; CI and `Remote
  corpus` on the branch.

## 2026-12-03 — Batch 35: the rebuild's header walk, its scan's pieces, and the object streams' expansion in rounds

- **Paid.** [#432]: a rebuild leaves out a header no load could read whole within `MaxObjectLength` and reports the
  guard once, at the first such header; a number it lacks then throws that guard under `ThrowOnLimit`. [#388]: the
  windows that look for a header start at their second byte. [#357]: a string that runs to a header at a line's start
  ends there. [#358]: a header hidden on its line is judged by its own sweep, kept apart from the main one, and a walk
  back from a piece's start is bounded by `MaxObjectLength`. [#356]: the expansion of object streams in a rebuild runs in
  rounds, four at most, each round's decodings weighed against the decode budget, a stale round withdrawing its reports.
  [#353]: near a cut row the search runs first, as on `main`, and the validator vouches for no definition a glued header
  in the row's own bytes contests.
- **Rounds.** Three (ADR 54). Round 1: three blockers, all hand-made — the sweep behind a hidden header in time the
  square of the lines, one guard report per left-out header, and later rounds decoding a large object stream again for
  each indirect `/Length` (2.4 s and 5.4 GB for 100 streams) — and one major on real damage, a shifted table letting a
  glued row serve the wrong object. Each was fixed with a timing or memory test. Round 2: one major, rows shifted by
  varying amounts (CRLF turned to LF) still served a wrong object through the glued reading; reading a glued row as
  written was dropped, `main`'s search-first kept, and [#353]'s shape paid by the validator alone. Round 3 found no
  blocker and no major.
- **The differential.** The clean corpus identical to `main`; of the damaged variants, twelve differ, each a false
  `stream.length-invalid` withdrawn.
- **Mutation.** 101 mutants over the defenses among the changed lines: 69 killed by the tests the batch had, 17 by
  tests written for them — three after a second agent disputed their first classing as equivalent —, 14 equivalent,
  one filed ([#510]); the patch's coverage whole but for six lines — one only a file of tens of megabytes reaches
  ([#510]), the others defensive branches no input takes.
- **Filed.** [#508] (the expansion's edges), [#509] (the walk's and the cut-row diagnostic's edges), [#510] (a walk
  back past 2 GiB and a stale round's report, which no test file can hold), all under M23.
- **Checks.** The batch check at each round's head and at the last; CI green, the integration suite and the inlining
  check among it; `Remote corpus` run 160 green on its branch; the site built.

## 2026-12-03 — Batch 34: the searches near a row and an offset, and where data ends without `endstream`

- **The session's frame.** The maintainer asked for the whole of M02 in one session, merging each pull request once its
  CI is green, asking only questions that bear on the public API, and the review (#137) launched in a fresh session.
  At its start, on 2026-12-02, they settled where new debt goes: a real-file shape stays under M02 and is paid here, a
  hand-made one goes under M23. They also settled slices 4 to 6's public decisions (the rule identifiers and
  severities, the content-rules option, the JSON report), recorded in *Next concrete step*, items 5 to 7.
- **Paid.** [#368]: a row that names no header bounds a lost `endstream`'s search where it points, as before, unless the
  search made past it stops at the row's own object; a row on a run of NULs limits the search where the zeros end and
  ends data no declared length fits at the row; a declared length that fits is kept where what lies before the
  object's `endobj` is what a damaged `endstream` left. [#371]: one rule, `StreamEnds.EndWithoutEndStream`, for the
  parser and the rebuild's scan, held to each other by a property test. [#369]: the search near a row asks the memo
  where a walk back is left undecided by the window's start. [#370]: the search near a section's offset ranks a section
  the scan takes between objects ahead of a nearer place it takes only as the bytes give it, a raw table keeping its
  turn where its `/Prev` names that section. [#392]: shapes 1 to 4 and 7 of the memo's kinds.
- **Rounds.** Five (ADR 54). Round 1: one major — a short block of zeros erasing the next header let the search swallow
  the erased object, found by the corpus differential and one lens alike — and seven minors. Rounds 2 to 4 each found
  majors on real damage in the stop of a lost `endstream`'s search: an erased indirect `/Length`, a damaged `endstream`
  keyword, non-zero overwrites. Each came from a passed row letting the object's `endobj` (#174's ranking) take junk
  where `main`, stopping at the stale row, had kept the right length. Round 4's fix inverted the default: a row bounds
  the search unless its own object follows. Round 5 found no blocker and no major.
- **The differential.** A dump of every committed document's objects, diagnostics and findings, and of 4,700 damaged
  variants (truncations, insertions, deletions, zero, 0xFF and space overwrites, shifted `startxref`): the clean corpus
  identical to `main`; 84 damaged variants differ, all better or the same in substance — 75 streams whose rows an
  insertion shifted now read to their own `endstream`, two object streams list every object again, six damaged
  `endstream` keywords no longer appended to their data.
- **Mutation.** 109 mutants over the defenses among the changed lines: 50 killed by the tests the batch
  had, 46 by tests written for them — seven of them after a second agent disputed their first classing as
  equivalent —, 12 equivalent, one filed ([#506]); the patch's
  coverage whole but for two branches no input takes (a `?.` on a memo every caller holds, a switch's default arm).
- **Filed.** [#503] (the memo's hand-made shapes left), [#504] (the ranking near a section past a runaway string),
  [#505] (the lost `endstream`'s search: reads at rows uncounted, a redo it need not make, two edges), all under M23.
- **Checks.** The batch check at each round's head; at the last, the whole unit suite passed, 24 skipped without the
  remote documents; CI green, the integration suite and the inlining check among it; `Remote corpus` run 159 green on its
  branch; the site built.

## 2026-11-30 — Runtime async

- **The question.** Asked whether .NET 11's runtime async would speed the library up, the answer was not yet: `src/`
  has no async method. The maintainer asked for it on from now on, so that what an I/O boundary adds later is built so
  from its first line (ADR 56, amended).
- **What changed.** `Directory.Build.props` sets `<Features>$(Features);runtime-async=on</Features>` for every
  project; on `net11.0` it needs no preview opt-in. The test assemblies no longer carry `AsyncStateMachineAttribute`
  and call `AsyncHelpers`; `AdCodicem.Pdf.dll` references neither, as before. No benchmark: the package's code is
  the same.
- **Checks.** On SDK 11.0.100: build with no warning, 11,222 unit tests passed and 24 skipped, 1,493 integration
  tests passed and 2 skipped with Docker.

## 2026-11-30 — The whole solution on .NET 11, and the island removed

- **The question.** .NET 11 shipped, SDK `11.0.100`. The brief was to move the SDK band, keep `net10.0`, and remove
  the compatibility island; asked how the package would then stay covered on a newer runtime, the maintainer chose to
  move the whole solution, packages included, to `net11.0` (ADR 56, superseding ADR 10; ADR 48 amended).
- **What changed.** `global.json` pins `11.0.100`, `rollForward: latestPatch`, `allowPrerelease: false` — the band
  stays pinned for [#374] and [#463]. `Directory.Build.props` targets `net11.0` and no longer sets `LangVersion` to
  `latest`. Every `actions/setup-dotnet` reads `global.json`. `tests/Compat` and the `compat (.NET 11)` job are gone.
  The session hook installs 11.0.1xx; Ubuntu 24.04's archive has no .NET 11 (measured on packages.ubuntu.com), so its
  `dotnet-sdk-10.0` stays only for the native libraries an SDK needs.
- **What .NET 11 raised.** One analyzer finding, CA1830 in a test. Measured on both runtimes: the inflater still asks
  for 8 KB at once (`FlateInput.ChunkLength`), and an empty `ZLibStream` is now 8 bytes, where .NET 10 wrote none, so
  the empty predicted-stream test holds both shapes.
- **Modernization.** At the maintainer's request, an inventory against C# 15 and .NET 11: the code already used
  `field`, collection expressions, `Lock` and `SearchValues`. One null-conditional assignment applied; stale ".NET 10"
  comments fixed. Left: `closed` on `PdfObject`, a public API shape, to decide before 1.0 ([#483], M03); the Flate
  filter on .NET 11's span decoders ([#482], M23); the seeded-comparer reading swept against .NET 11 ([#484], batch 48).
  No union: value-type cases box.
- **A breaking change.** An application on .NET 10 can no longer install a new version: the pull request is titled
  `build!`, a minor below 1.0. No package validation baseline is affected: `v0.1.0` was never on nuget.org.
- **Benchmarks.** BenchmarkDotNet 0.15.8 does not know .NET 11; the benchmarks take 0.16.0-preview.2, the first that
  runs on it. Against `main`, on that harness: the `comment-lines` shape of the rebuild about 14 % slower and its memo
  scan about 20 %, the synthetic lexer about 7 % ([#491]). A matrix of main built by each SDK on each runtime put it on
  the compiler, not the runtime: SDK 10's code ran as fast on .NET 11 as on .NET 10, SDK 11's slower on both. The
  11.0.1xx compiler writes `SkipWhitespaceAndComments`' comment loop without a temporary, in tighter IL that the JIT
  lays out worse. The comment is now searched with `IndexOfAny('\r', '\n')`: alternated main→branch→branch→main, the
  `comment-lines` rebuild 55 % and its memo scan 51 % faster than `main`, the synthetic lexer 15 %, every other shape of
  `LexerBenchmarks` and `ObjectScanBenchmarks` within ±5 %, allocations unchanged; `ParserBenchmarks` 3 to 26 % faster.
  The lexer stays inlined into the scan. Four mutants of the new lines: three killed, with a new test of a comment that
  runs to the end of the input; `end <= 0` equivalent, since the search starts on the `%`.
- **Checks.** On SDK 11.0.100, after the rebase on [#481]: build with no warning, format, 11,221 unit tests passed and
  24 skipped without the remote documents, 1,493 integration tests passed and 2 skipped with Docker, the inlining check
  (`PdfLexer.Read` inlined in every checked tier). The gate scenarios' synthetic repository pinned SDK 10, which cannot
  build `net11.0` (NETSDK1045): pinned to 11.
- **The banner.** At the maintainer's request, the design system's README banner and social preview name `.NET`
  without a version; the committed PNG is the old one with `.NET` moved to where the browser sets it (its `T` matches
  `MIT`'s, pixel for pixel).

## 2026-11-30 — The repository brought to the `repo:init` standard

- **The question.** An audit of the repository against the `repo:init` standard: personal open source, complete tier,
  four areas read in parallel. The audit found these gaps:
  - no single required check and no pre-commit hooks;
  - workflow-level permissions, and benchmark inputs expanded in `run:` ([#177]);
  - Dependabot auto-merging by deny-list ([#196]);
  - a stable release neither resumable nor credential-free in a dry run;
  - CodeQL optional, and no governance or security-assessment document for the OpenSSF badge.
- **Settled with the maintainer**, each as recommended unless noted:
  - Renovate grouped by ecosystem, keeping ADR 48's seven days (ADR 55);
  - DCO sign-off on every commit;
  - the badge at passing plus OSPS Baseline level 2;
  - zero approvals, with the administrators' bypass by pull request only.

  Against the recommendation, or against a recorded choice:
  - CodeQL as an advanced setup, reversing T35;
  - the release made resumable;
  - `AnalysisModeSecurity` at `All`;
  - `build(pack)` and `docs(readme)` releasing a patch (ADR 48 amended).

  Two items were left out:
  - The actions lockfile, because it requires tag refs and full-SHA pins stay.
  - The .NET 11 SDK and the end of the compatibility island, which go to a task of their own; `compat` stays out of
    `gate`.
- **What changed.** Hygiene files, governance and issue forms, CI (`gate`, `DCO`, `pr-title`, `pre-commit`, zizmor,
  least privilege), `codeql.yml`, `renovate.json`, the release workflow, and the documents that describe them. In
  `src/` nothing.
- **What is left to the maintainer.** The repository settings (`github_settings.py --apply`), the Renovate App on the
  repository, CodeQL's default setup turned off, and the project on bestpractices.dev.
- **Found.** `AnalysisModeSecurity` does nothing under `AnalysisLevel` `latest-recommended`, whose suffix wins;
  `AnalysisLevelSecurity` is set too. Two rules fired, both in tests: CA5394 on seeded generators (exempted by path)
  and CA5392 on the P/Invokes (fixed).

## 2026-11-30 — Batch 32: the tests' own debt ([#480])

- **The question.** Measured on `main` at `2704566`. The parser fuzz target parsed one value at a mutant's byte 0: 2 of
  6,240 mutations per commit changed what it read ([#158]). The text property drew ASCII only; the header generators
  never yielded `:` after digits nor a `1` before a `0`. The page-cycle test never walked the tree. Nothing failed
  without `Open`'s release of an owned source on its late refusals, without the inherited-key memo, or without the
  refused-range halving. Five manifest entries declared structures their files lack ([#223]). The seeded-comparer scan
  read the IL a profiler rewrote ([#336]). Stopwatch and stack bounds failed under load ([#342]), and the stack-cut test
  ran short once in CI ([#426]).
- **Settled with the maintainer** on 2026-11-30, each as recommended: the parser target parses each object header of a
  mutant; single-threaded time bounds read the thread's processor time; the five entries are corrected and held to their
  bytes by a test, the build script computing them. After the mutation step: the image reading is held in CI under
  dynamic code coverage.
- **What changed.** Tests, test support, a benchmark, the manifest and its build script, one CI step; nothing in `src/`.
  The parser target reads 4,628 of 6,240 mutations differently from their seeds (2 before), at about 2.5 s a commit.
  Each re-aimed test fails a mutant of the defense it names. The stack sweep looks 64 bytes at a time below the first
  uncut frame; the stale-size allocation budgets are the least of three measures, 5 % over; the stack-cut test nests 200
  levels, its small read now cut by the parser rather than at depth 0, as it had been since 2026-11-24.
- **Review** (ADR 54): one round, three lenses, no blocker, no major, no minor; 15 nits, all fixed in the final pass —
  among them a helper that allocated on each read, the tightest hostile test given its own 20 s budget, a third late
  refusal held.
- **Mutation** (ADR 53 amended): over the conditions the image reading adds, the one test that reads the library's code.
  12 mutants, 10 killed; the two survivors — the scan reading what the runtime compiled, a fallback for a method with no
  body — are killed by a test that compiles every library method before the scan, run again in CI under dynamic
  coverage, and an emitted abstract method.
- **Filed** under M02: [#479], the reports a read the stack cut leaves, in batch 40.
- **Checks.** The batch check (14,098 unit with 235 of the 242 remote documents, at `00cd395`; 11,244 at `26135f3`
  without them); the 72 timing and memory tests alone; the site; `Remote corpus` run 154 green; CI green; every changed
  line Codecov counts covered.
- **For callers.** Nothing changes in the library. The suite holds under load, and its claims hold what they say.

## 2026-11-29 — Batch 31, third pull request: stale hybrid streams, and a stream told by its table ([#476])

- **The question.** Measured on `main` at `0c9509b`, twice, every issue's shape as its body says. A stream a newer
  table names again two revisions late read silently ([#321]). Near a hybrid table's `/Prev`, an older revision's
  stream nearer than its own table was taken, so that table was never read ([#333]). A table's stale `/Prev` reaching
  its own revision's stream was blamed on the `/XRefStm` and lost the older revisions ([#466]). Three paths read a
  stream again without the positional test ([#467]). One `xref.offset-imprecise` was missed ([#468]), and one loop
  reported past a guard ([#469]).
- **Settled with the maintainer.** On 2026-11-28: `xref.hybrid-stream-stale`, a warning, with a copy one revision late
  earning nothing; the older stream told by its table. On 2026-11-29: [#466] by the search, with a row tell: the
  table gives the stream's number a row, free or at the stream. Seven options were prototyped; this one reads 128
  variants whole, and 63 blame the `/Prev` with the same objects. Word's copy layout and a row-less appended update stay
  as `main` reads them.
- **What changed.** The reader watches the rows of the table read right after the one whose `/XRefStm` read a stream,
  and passes that stream over near the table's stale `/Prev`. The search near a `/Prev` lexes, in its window, a classic
  table that tells an older stream, and tries it in the stream's place. `StartsBefore` holds on the three paths. The
  stale rule judges a stream from the oldest naming that the stream starts before.
- **Review** (ADR 54): one round, four lenses, no blocker and no major. Four minors:
  - a copied `/XRefStm` escapes the row tell (real files, not a regression);
  - a linearized first-page table hides a stale copy (real files);
  - the table tell ignores its side;
  - the trailer's lexing takes `]` and a name value.

  Ten nits and lens C's test gaps. The final pass fixed texts and tests; the four behavior changes are filed.
- **Mutation** (ADR 53 amended): 236 mutants over the row watch, the pass-over, the table tell and its lexing, the stale
  rule and the header-number reach. 161 killed by the suite; 48 by tests the step added, four of them once the second
  agent refuted their equivalence — a naming tied 64 signs or more into a header's run, a source cut short once open,
  an end-of-file marker glued to a header —; 27 equivalent, confirmed by that agent.
- **Filed** under M02, in a new batch 47: [#471], [#472], [#473], [#474], and [#475] from the mutation step.
- **Checks.** The batch check at `36c635d`, with 235 of the 242 remote documents: 14,087 unit, 3 skipped. The 72
  timing and memory tests alone; the corpus differential against `main` byte-identical over 403 documents; `Remote
  corpus` run 153 green on the library code; the site; CI green; every changed line Codecov counts covered.
  `ChainOpenBenchmarks` and `IndexBenchmarks` against `main`, twice, alternated: within noise either way, allocations
  identical.
- **For callers.** In a damaged hybrid file, more revisions read at opening, and fewer rebuilds. `/Prev` faults are
  reported where the `/XRefStm` was blamed. The new warning is `xref.hybrid-stream-stale`, and
  `xref.offset-imprecise` counts one more shape. Other codes are unchanged.

## 2026-11-28 — Batch 31, second pull request: a stream an older table's `/Prev` reaches, and sections told by their data ([#470])

- **The question.** Measured on `main` at `012fcdc`, twice: a hybrid file whose newest table's `/XRefStm` names a stream
  an older table's `/Prev` names too ended the chain in a loop, the older revisions lost ([#330]); the search near a
  `/Prev` never took a stream a newer table's `/XRefStm` read, so three shapes rebuilt as the document opened ([#332]);
  several checks told a section by the byte its reading started at, so a link naming another byte of the same header
  read otherwise ([#332]'s comments).
- **Settled with the maintainer** on 2026-11-28, each as recommended: the `/XRefStm` is at fault, and the stream is read
  again as the older table's previous section; a section is told by its data, from its header's token start to the end
  of its object number; [#321] and [#333] split into a third pull request. After round 2, the blame is restricted to a
  stream that starts before the table whose `/Prev` reaches it — one past it is newer, and the `/Prev` loops as on
  `main` —, and the search's two fixes are included.
- **What changed.** The reader keeps each section's number end; the loop check, the record of an `/XRefStm` naming
  again what the chain read, the search's reached test and the place comparisons go through it. The search near a
  `/Prev` passes over, as a newer revision's, a stream read only through a newer `/XRefStm` that starts past the table,
  gives no `/Prev`, or whose `/Prev` reaches what the chain reached; the verdict from its `/Prev` is kept on its record.
  Reports say "reaches too" where the two links reach one section by different offsets.
- **Review** (ADR 54): three rounds. Round 1: one major (the search took a newer revision's own stream near a stale
  `/Prev`, PDFMaker, Word and InDesign files), four minors, nine nits. Round 2: one major (a `/Prev` reaching a newer
  stream blamed the `/XRefStm`, 108 damaged variants — the positional test), one minor, four nits. Round 3: no blocker,
  no major, three nits. Accepted: a `/Prev` inside a stream's number reads as `main` reads the exact offset (some 450
  sweep variants, three InDesign ones reading 14 objects instead of 144).
- **Mutation** (ADR 53 amended): 182 mutants over the loop check, the read-again flag, the number-end map, the search's
  candidate loop and count, and the probes. 113 killed; 47 by tests the step added, seven of them classed equivalent
  until the second agent refuted them (numbers of 64 digits or more, a header placed by its leading zeros, three reads
  more or fewer); 22 equivalent, confirmed by that agent.
- **Filed** under M02, in the batch's third pull request with [#321] and [#333]: [#466] (a revision's own stream, read
  through a copied `/XRefStm`, blamed rather than the `/Prev`'s loop — real-file shapes, objects right), [#467] (three
  paths without the positional test), [#468] (an `xref.offset-imprecise` missed), [#469] (a loop reported past a guard).
- **Checks.** The batch check at the head; the 72 timing and memory tests alone; the corpus differential against
  `main` byte-identical over 403 documents; the sweeps over 26,860 damaged variants of hybrid files differing only as
  the decisions say; reads per file-backed opening equal to `main`'s; `Remote corpus` run 151 green on the library code;
  CI green; the site; 197 of the patch's 199 coverable lines whole, as Codecov counts them, the other two defenses no
  input takes. `ChainOpenBenchmarks` and `IndexBenchmarks` against `main`, twice, alternated: a chain of 1,024 streams
  6 % slower and 1.5 % more allocated, one more look per link once a stream is reached; the rest within noise.
- **For callers.** In a damaged hybrid file, a stream an older table's `/Prev` reaches is read again rather than looped
  on, the newer `/XRefStm` reported; three shapes read whole rather than rebuild; a link inside a header's number reads
  that section. The diagnostic codes and rule identifiers are unchanged; some messages say "reaches too".

## 2026-11-28 — Dependabot's open pull requests taken in one

- **The question.** Nine Dependabot pull requests were open. The maintainer asked for them to be handled in one pull
  request.
- **What was left.** Seven brought nothing `main` lacks: the 2026-11-25 backlog update had taken their versions, or
  newer (#153, #233, #242, #269, #272, #285), and #445's NuGet group was taken by that update and #461 together.
  Dependabot had not closed them, so this session did. Two carried new versions: #460 (`actions/create-github-app-token`
  3.4.0, `ossf/scorecard-action` 2.6.0, `github/codeql-action/upload-sarif` 4.39.4) and #461 (Testcontainers 4.17.0,
  itext 9.8.1.1).
- **What changed.** Those five updates, in `Directory.Packages.props` and two workflows. Each action's pinned hash was
  checked against its tag with `git ls-remote`. #460 and #461 stay open until this merges: their branches then
  conflict with `main`, and Dependabot closes a pull request whose update it finds already there.
- **#444**, the first grouped security pull request, was merged by the maintainer on 2026-11-27, not by the bypass:
  #439 still waits on a merge Dependabot makes itself.
- **Checks.** Release build without warnings; `dotnet list package --vulnerable --include-transitive` finds nothing;
  the unit suite. The integration suite, which Testcontainers drives, skipped without Docker here and runs in CI.

## 2026-11-28 — Batch 31, first pull request: rows not in the 20-byte form, a catalog written in the trailer, and what `file.root-invalid` says after a rebuild ([#464])

- **The question.** Measured on `main` at `be09587`: a classic table's row out of ISO 32000-1's 20-byte form (7.5.4) —
  iPRES t03-008's eight-digit offset, two JHOVE posters' line feeds alone — passed in silence ([#107]); so did a trailer
  whose `/Root` is the catalog written in place, which the reader takes as it is ([#111]). Once a rebuild changed what
  `/Root` leads to, `file.root-invalid` described what the rebuilt index serves rather than what the chain read, and
  could say no object is a catalog where the reader took one as the document opened ([#381]).
- **Settled with the maintainer** on 2026-11-27, each as recommended: `xref.entry-width-wrong` and `file.root-direct`,
  both warnings (ADR 45); a `/Root` in a dictionary the end of the file leaves unclosed documented, not judged.
- **What changed.** The reader notes, per table, how many rows miss the form and the first one, judging a row's end of
  line as a run: a third end-of-line byte counts where another row of the subsection follows, not before the trailer,
  where many writers put a blank line. A row in the form takes an inlined check; the rest, a classifier out of the loop.
  `file.root-invalid` says what the chain read where a rebuild serves another definition since, and names the catalog
  taken at opening when the index rebuilt since serves that number as none — a fact the reader records during the
  rebuild's search, so the rule loads nothing. The test builder writes 20-byte rows.
- **Review** (ADR 54): one round, four lenses, no blocker, no major. Two minors fixed: a relocated table lost its count;
  an end of line judged by two bytes missed Windows text mode's ` \r\r\n`. Seventeen nits fixed, among them a regression
  under `ThrowOnLimit` (the rule's load rethrew a kept limit), a guard-cut direct catalog neither rule reported, and
  classic tables opening 10 to 25 % slower, the row's tokens kept out of registers across the loop. Real damage: the
  reader's output identical over 403 documents and 13,423 damaged variants.
- **Mutation** (ADR 53 amended): 64 mutants over the row-form check, its per-window reset and relocation copy, the two
  rules' conditions, the comparison of the chain's entry with the rebuilt one, and the opening catalog's flag. 41
  killed, one of them only once compiled with warnings lifted; 12 by tests the step added — rows in 20 bytes whose
  fields are not in the form, a row a first window ends within, a `/Root` the chain read elsewhere, an in-use object 0,
  a catalog the walks' guard cuts; 11 equivalent, confirmed by a second agent.
- **The issues.** Closes [#107], [#111] and [#381]. Batch 31's second pull request holds [#321], [#330], [#332] and
  [#333].
- **Checks.** The batch check at the head; the 72 timing and memory tests alone; the corpus differential against `main`:
  the reader's output identical, findings differing by `xref.entry-width-wrong` on the three documents, and over the
  damaged variants by the two new rules alone, ten reports at the cap moving one finding to the suppressed count;
  `Remote corpus` run 149 green on the library code; CI green; the site. Every changed and coverable line covered, as
  Codecov counts them. `IndexBenchmarks` against `main`, twice, alternated: a classic table 4 % slower, an update 7 %, a
  hybrid file 4 %, spread numbers and streams unchanged, allocations unchanged.
- **For callers.** Two new warnings, `xref.entry-width-wrong` and `file.root-direct`; `file.root-invalid`'s words change
  where a rebuild ran. Objects and the reader's diagnostics are unchanged.

## 2026-11-27 — Batch 30: LZW and strings without needless arrays, and the rebuild's scan keeping its lexer ([#462])

- **The question.** Measured on `main` at `626e73c`: LZW allocated an array for nearly every code, 10.8 MB to decode a
  megabyte of text, 38 MB for one of random bytes, 42 KB before the first code; an escaped or hexadecimal string
  allocated two arrays ([#192]). The rebuild's scan, built by the session's 10.0.1xx SDK, inlined `PdfLexer.Read` in its
  optimized compiles again, but nothing would keep it so ([#374]).
- **Settled with the maintainer** on 2026-11-27, each as recommended: the LZW table rented from the shared pool; a
  string decoded into a working buffer on the stack up to 256 bytes, rented beyond, and copied once; for [#374], a check
  in `tests/` that reads the runtime's inlining events, run by CI and the batch check, held to `PdfLexer.Read`.
- **What changed.** An LZW entry is kept as where it lies in the output written and its length, and a code naming it
  copies that part (`PdfBoundedOutput.TryRepeat`): a decode allocates its output, and decodes text about twice, random
  bytes and a scanned page's rows two to three times as fast as on `main`. A string allocates one array of its exact
  length, but past 64 KB, where its buffer is an array of its own, as on `main`, so that the pool keeps no large one.
  The check's first push failed in CI: the 10.0.4xx SDK, which CI and the releases build with, writes the scan otherwise,
  and the binaries shipped from `main` left the lexer out of two of its three optimized compiles. The trailer keyword's
  handling now stays out of the loop, and every such compile inlines the lexer under both SDKs. The maintainer chose to
  pay [#463] here, filed for that gap: `global.json` pins the 10.0.4xx band (`latestPatch`), every workflow installs it,
  and the session's hook installs it from `builds.dotnet.microsoft.com` beside the archive's 10.0.1xx.
- **Review** (ADR 54): two rounds, no blocker, no major, no minor. Round 1's nits: the first rewrite, which spelled an
  entry back through its prefix codes, decoded long entries two to four times slower than `main`, and was replaced by
  the copy; the check's failure in CI, above; a minimally optimized compile taken for the last; the end-of-data code
  the test and benchmark encoders wrote at the wrong width; the strings' size mutants and pool retention. Round 2's:
  texts, and a buffer not given back that the string test did not see. Real damage: no difference over 403 documents,
  about 7,700 damaged variants, 36,000 LZW decodes in memory and 8,000 documents of strings; differential fuzzing,
  2.7 M LZW and 4.4 M string cases, none differing.
- **Mutation** (ADR 53 amended): 55 mutants over the table's and the copy's bounds, the code width, the pool returns,
  the strings' sizes and the check's tiers, decisions and event filters. 46 killed, 4 by tests the step added; one
  settled by the code, the instrumented optimized tier of a ReadyToRun build no longer held; 8 equivalent, confirmed by
  a second agent, which also caught their first classing, made with the widening backwards.
- **The issues.** Closes [#192], [#374] and [#463], which the batch filed and the maintainer chose to pay in it.
- **Checks.** The batch check at the head; the 72 timing and memory tests alone; the corpus differential against
  `main` identical over 806 reads, the forced rebuilds included; `Remote corpus` run 148 green; CI green, the inlining
  check, the integration suite and the .NET 11 compatibility island among it; the site. Every changed and coverable line
  covered, as Codecov counts them. Benchmarks against `main`, with the 10.0.4xx SDK, alternating: as above for LZW;
  1,368 → 1,173 KB to parse a thousand dictionaries of strings; the rebuild of lines a comment parts 6 to 10 % faster.
- **For callers.** Nothing reads otherwise; LZW streams and strings allocate less, LZW decodes faster.

## 2026-11-27 — Batch 29: a chain of references read through 32, and reported where it reaches no value ([#458])

- **The question.** Measured on `main` at `8341583`: a loop of references, or a chain past the bound, read as null with
  no diagnostic, the bound one short — 30 intermediate objects resolved, 31 read null, while ADR 34 and the docs said 32
  —, `Resolve` loaded an object past the last whose value it took, so a guard cutting it reported `limit.object` for
  nothing, and the Arlington walk took any object whose value is a reference for null: `/Pages` behind even a resolving
  chain was `object.key-missing` ([#173]). Over the corpus — 381 documents opened, 340,672 objects — no object's value
  is a reference.
- **Settled with the maintainer** on 2026-11-27, each as recommended: a new reader code, `object.reference-chain-cut`
  (Warning), once per object a cut chain starts from; the bound an internal constant of 32 references, the 32nd
  object's value examined and none read past it, a `/Length`, `/Prev` or `/XRefStm` counting the object it names, as
  ISO 32000-1 (7.3.1, 7.3.10) makes an indirect object's value one of the eight basic types, never a reference; a new
  rule, `object.reference-chain-unresolved` (Error), at the holder; a chain that reaches a value judged by it. The rule
  was named apart from the code, as `ValidationRuleIdTests` requires, on the same day.
- **What changed.** `PdfReference.ResolveThrough` reports a cut chain to the reader (`IPdfReferenceChainObserver`),
  which describes it — where it loops back to, or that it is too long — and notes it in the reports mark; every read
  that follows a chain in a resolution's stead reads as far, the chain reading's own included; a `/Length` cut so says
  its chain reaches no value. The validator counts references to a cut chain at each holder, links aside, and the
  Arlington walk judges a chain by its target and a cut one by no rule; `/Encrypt` resolves through a chain, and the
  catalog search takes no link for a catalog.
- **Review** (ADR 54): two rounds. One blocker, E1 on a hand-made shape, confirmed by a refuter and fixed: a name or
  number tree node expanded once per chain leading to it, in the square of the file. No major. Two minors, fixed (the
  catalog search, `/Encrypt` one object deep); about twenty nits. The real-damage lens compared `main` and the branch
  over 18,740 variant pairs of 403 documents: no difference but the decided ones.
- **Mutation** (ADR 53 amended): 51 mutants over the resolution's bound, report and source check, the reader's report and
  its room, the chain's description, the reads that stand for a resolution, `/Encrypt`, the reports mark, the catalog
  search, and the validator's counting, search, cut chains and tree keys. 44 killed, 7 by tests the step added; one
  settled by the code, a read its mutant showed needless; 2 equivalent, confirmed by a second agent; 4 filed in [#459].
- **The issues.** Closes [#173]. Filed under M02: [#459] (batch 41).
- **Checks.** The batch check at `5dc8ad7`: 13,731 unit tests, with 235 of the 242 remote documents, 13,728 passed and
  3 skipped; the 72 timing and memory tests alone; the corpus differential against `main` identical over 806 reads, the
  forced rebuilds included, at `5fea24d` and at the head; the integration suite and the .NET 11 compatibility island
  green in CI; `Remote corpus` run 146 green; the site. Patch coverage 98.97 %, 193 of 195 lines whole: the two partial
  arms are `?.` on a table `ObjectGraph` always holds where they run. Benchmarks against `main`, alternating: time
  within noise; allocation up 0.08 to 0.35 KB on 1,000 pages.
- **For callers.** A chain of 31 references to references now reads its value; a longer one, or a loop, reads as null
  and is reported. No committed or fetched document reads otherwise.

## 2026-11-26 — Batch 28: a reference under a generation its object does not carry ([#457])

- **The question.** Measured on `main` at `1792237`: lookups compared the object number only, so `5 1 R` and `5 7 R`
  read `5 0 obj`, `7 0 R` read `7 2 obj` and `8 3 R` an object stream's member, with no diagnostic and no finding
  ([#185]). Over the corpus — 381 documents opened, 844,676 references walked — no reference names a generation other
  than its object's header, nor a member under a non-zero one.
- **Settled with the maintainer** on 2026-11-26, each as recommended: such a reference reads as null (ISO 32000-1,
  7.3.10); the reader reports it under a new `object.generation-mismatch` (Warning), once per distinct reference; the
  validator counts it under `object.reference-missing`, its message naming the generation the object carries; a new
  `PdfDocument.GetObject(int)` reads an object by its number, the pair of `ObjectNumbers` (a breaking change of
  `GetObject(PdfObjectId)`, `fix!:`); and the walk's threshold `ObjectGraph.MaxWaitingCounts` is an internal constant
  under a third kind ADR 34 now recognizes — a threshold that changes only when the library reads an object.
- **What changed.** The reader notes the generation each object it reads carries and compares every reference with
  it, what it keeps by number included; its own and the validator's reads of what an entry places go by number. A
  catalog found by its type is named under its generation; a `/Length`, a deferred one and an `/Encrypt` under another
  generation name what the file lacks, whatever a guard did. The validator's walk tells each reference at its holder,
  walks an object only through one naming its generation, and keeps of references to objects it has yet to read
  counts by holder, bounded, reading an object early past the bound.
- **Review** (ADR 54): four rounds. Four blockers, all E1 on the reader's or the walk's memory, each confirmed by a
  refuter and fixed: the set of reported references (round 1), then references to an object the walk has yet to read,
  kept per reference (round 1), per generation (round 2) and per holder and object (round 3, on a valid file). No
  major. Three minors: two fixed (a guard's cut taking precedence over another generation, in `/Length` and
  `/Encrypt`), one filed ([#456]); about thirty nits, the validator's other walks by number filed ([#455]). The
  real-damage lens compared `main` and the branch over about 8,300 variants: no difference but the decided one.
- **Mutation** (ADR 53 amended): 33 mutants over the reported set's bound, the reader's checks of a `/Length`, a
  deferred length, an `/Encrypt` and a free entry, the reports mark, and the walk's counts, claims and early reads. 31
  killed, by the suite and by tests the step added; 2 equivalent, confirmed by a second agent: the mark's union in
  `BringForward`, which no read reaches between the mark and it, and `ResolveLength`'s skip of a missing presence,
  whose value reads as null either way.
- **The issues.** Closes [#185]. Filed under M02: [#455] (batch 41), [#456] (batch 40).
- **Checks.** The batch check at `ab02627`: 13,674 unit tests, with 235 of the 242 remote documents, 13,671 passed
  and 3 skipped; the 72 timing and memory tests alone; the corpus differential against `main` identical over 802
  reads; the integration suite and the .NET 11 compatibility island green in CI; `Remote corpus` run 145 green; the
  site. Patch coverage 99.43 %, 175 of 176 lines whole: the partial one is `TakeCatalog`'s generation of 0, which no
  input takes, a catalog the search took having been read, and its generation noted, first. Benchmarks against
  `main`, alternating: time within noise; allocation up 8 % reading every page of 1,000, 11.5 % validating them.
- **For callers.** `GetObject(PdfObjectId)` reads as null an identifier whose generation is not the object's, reported;
  `GetObject(int)` reads by number. No committed or fetched document reads otherwise.

## 2026-11-26 — Batch 38: the rebuild's scan — values a window cuts among placed headers, and a header's verdict ([#454])

- **The question.** Measured on `main` at `1d4f0a5`. A value a window cuts, with headers the indexes place inside it
  in comment lines or strings, regrew every load's window from 8 KB up past them: a table placing a header on each of
  1,000 lines of 70 spaces read 137 MB, 2,000 lines 487 MB (#387); 5,000 lines of `k 0 obj(`, opened and validated,
  2.8 s and 981 MB, 20,000 lines 47 s and 16.8 GB. [#389] did not reproduce: a header past a stream's first
  `endstream` is missing, not unindexed, the reads spent or not. A rebuild took `7 5 obj -3 0 obj` for a definition
  that holds no value (#438.1), asked a member's verdict again for each listing (#438.2), and the memo's scan lexed
  every header's (#438.3).
- **Settled with the maintainer** on 2026-11-26, each as recommended: an internal bound, not a guard (ADR 34),
  `MaxPlacedHeadersInValue` = 64; past it, the value's data ends at the first placed header, reported by
  `syntax.truncated-object`.
- **What changed.** A load counts the rows both indexes place inside a value it reads on, its own stepped over; past
  64 the data ends at the first. A header that more than 64 rows part is none at its place; a whole number naming
  another object is read no further. What a load learns of a cut header — its number, the largest window that cut it,
  the smallest that found none — is kept per reader and answers the loads after it as reading again would. A pair out
  of a header's range is no header (#438.1); a member's verdict is asked once (#438.2); a value is told from its first
  byte where it decides (#438.3). [#389] is held by a test row.
- **Review** (ADR 54): six rounds. Five blockers, all E1 on hand-made shapes, all fixed: one comment line holding a
  header's tokens (round 1), then the family of many rows at one long header, as on `main` (rounds 2 to 5). No major;
  ten minors, fixed or filed; twelve nits. The real-damage lens found no object changed over 24,000 to 27,000 variants
  a round; round 6 checked 15,366 answers of the memo against reading again, none differing.
- **Mutation** (ADR 53 amended): 63 mutants over the bound, the refusal, the memo and the member's verdict. 55 killed,
  by the suite and by tests the step added; 1 equivalent, confirmed by a second agent, which refuted another claim,
  then killed; 7 filed in [#449], [#452] and [#453].
- **The issues.** Closes [#387], [#389], [#438]. Filed under M02: [#449] to [#453], placed in batches 42, 43 and a
  new 46.
- **Checks.** The batch check at `115dc48`; 13,639 unit tests at `cbaed88`, with 235 of the 242 remote documents;
  the 69 timing and memory tests and the 623 of `HostileInputTests` and `WindowEdgeTests` alone; the corpus
  differential against `main` identical over 802 reads, the forced rebuilds included; the integration suite green in
  CI; `Remote corpus` run 144 green; the site. Patch coverage 98.10 %: two partial arms in `NoteNoHeader`, the memo's
  creation, which no input takes, and a smaller window's verdict, [#453]'s input. Benchmarks against
  `main`, alone, alternating: the memo's scan 6 to 9 % faster (median), 4 % on `percent-strings`; 100,000 listings
  of one member read 1.81 MB against 7.41. The shapes of #387 read linearly: 37.7 MB at 2,000 lines against 487;
  20,000 lines of `k 0 obj(`, 1.3 s and 188 MB.
- **For callers.** No public API change. A damaged value with more than 64 placed headers inside it reads as ending at
  the first; a header that many rows part is none at its place.

## 2026-11-25 — Dependabot's backlog taken in one pull request

- **The question.** Sixteen Dependabot pull requests were open, the oldest from 2026-09-30, none of which had merged
  (#439). The maintainer asked for the packages to be updated so that Dependabot starts again from a clean slate.
- **What changed.** One pull request carries the updates: the GitHub Actions group (#334), the NuGet group (#408:
  xunit.v3, Testcontainers, the coverage extension, FsCheck, JsonSchema.Net, PDFsharp, itext), the release tooling's
  handlebars and undici (#242, #337), the website's transitive packages (#153, #233, #272, #285, #339, #340, #341,
  #417, through `npm update`), and Pillow 13 for the corpus builder (#269). Each Dependabot pull request it covers
  closes as its update lands on `main`.
- **Left out.** #266, the preset `conventional-changelog-conventionalcommits` 10: with it, semantic-release's notes
  generator throws, as the preset asks for `conventional-changelog-writer` 9 and the tooling ships 8 ([#446]). #246,
  a pin of `System.Security.Cryptography.Pkcs` 8.0.2: `dotnet list package --vulnerable --include-transitive` finds
  no vulnerable package without it. #444, the first grouped security pull request, left to show whether the bypass
  merges it (#439).
- **CodeQL.** #444, approved and green, still did not merge: CodeQL's default setup ran no analysis on it and
  reported `neutral`, and the ruleset required code scanning results. The maintainer dropped that rule on 2026-11-26;
  CodeQL still runs and alerts. #444 then showed `behind`: the ruleset asked a branch to be up to date with `main`,
  and Dependabot rebases only a pull request in conflict. The maintainer dropped that requirement the same day, and
  #444 was asked to rebase (`@dependabot rebase`).
- **Checks.** Release build without warnings; the unit suite; the documentation site built and checked; actionlint
  1.7.12. The release tooling classified commits and rendered notes before and after. Pillow 13 rebuilt the scanned
  page of the corpus with the same JPEG bytes as 12.3, only ReportLab's dates differing.

## 2026-11-25 — Dependabot's security updates grouped, and its bypass of the approval ([#439], [#440])

- **The question.** Dependabot pull requests queued for auto-merge never merged: the ruleset on `main` waits for a
  code-owner approval (#439). npm security updates under `/docs/website` arrived one pull request each, as
  version-update groups do not apply to security updates (#440).
- **Settled with the maintainer**, on 2026-11-25: Dependabot goes on the ruleset's bypass list rather than the
  approval being dropped for everyone; CodeQL stays required.
- **What changed.** Every entry of `.github/dependabot.yml` has a second group, `applies-to: security-updates`, for
  minor and patch updates; a major security update still arrives alone. Validated against the schema store's
  Dependabot schema. `docs/releasing.md`'s settings table names the bypass; the setting itself is the maintainer's to
  make, as no session can edit a ruleset.
- **Left open.** GitHub's documentation lists Dependabot among the actors a ruleset can let bypass, but says neither
  which actor a merge by auto-merge counts as (the workflow's token enabled it) nor whether a bypass skips the
  required checks too. #439 stays open until a Dependabot pull request is seen merging on green checks alone, and a
  red one not merging.

## 2026-11-25 — Dependabot auto-merge moved off `pull_request_target`

- **The question.** From 2026-12-02, GitHub Actions blocks `pull_request_target` by default in public repositories, and
  `dependabot-auto-merge.yml` ran on nothing else: it would no longer run at all.
- **What changed.** The workflow runs on `pull_request` (`opened`, `synchronize`, `reopened`). A run Dependabot
  triggers gets a read-only `GITHUB_TOKEN`. GitHub's *Automating Dependabot with GitHub Actions* page says a
  `permissions:` key raises it, and its own auto-merge example does exactly that, so the job keeps `contents: write`
  and `pull-requests: write`. Every guard stays: the author and the actor are `dependabot[bot]`, the head repository is
  this one, `fetch-metadata` is pinned by SHA, the patch-and-minor allow-list (#196) holds, the merge is
  `gh pr merge --auto --squash`, and no code is checked out. The header comment states the new threat model: the
  workflow file now comes from the pull request's head, and the guards hold the job to Dependabot's own branches of
  this repository. `docs/threat-model.md` says no workflow runs on `pull_request_target` any more.
- **Checks.** actionlint 1.7.12, the binary and digest CI's `workflows` job pins: clean. zizmor 1.33.1: the
  `dangerous-triggers` finding is gone. `bot-conditions` on the `github.actor` check was there before and stays, as
  the guard is kept on purpose beside the author check, which cannot be spoofed.
- **Found and left.** None of the twenty or so open Dependabot pull requests merges, even with green checks: the
  ruleset waits for a code-owner approval, and CodeQL's `neutral` may block too ([#439], the maintainer's to settle).
  npm security updates under `/docs/website` arrive one at a time ([#440]).

## 2026-11-25 — The thirty-three debts no batch held, placed in batches 32 to 45

- **The question.** After batch 27 merged, thirty-three debts filed under M02 held no batch: [#387] to [#389] and
  [#391] to [#393], which batch 33 filed; [#401] to [#403] and [#405], batch 26; [#410] to [#414] and [#416], [#420] to
  [#426], [#428] to [#435], [#437] and [#438], batch 27's four pull requests.
- **Settled with the maintainer**, on 2026-11-25, each as recommended: four join a batch whose code they share —
  [#426], the stack-cut test's flake, batch 32, the tests' own debt; [#392], the memo's kinds near a lost `endstream`,
  batch 34, the search near a row; [#388] and [#432], what the edges of the scan's pieces and a load's window take,
  batch 35. The twenty-nine others make eight new batches by code area, at most six issues each: 38, the rebuild's scan
  ([#387], [#389], [#438]); 39, a rebuild's indirect lengths and object streams ([#391], [#393], [#405]); 40, object
  stream headers and stream values a cut object holds ([#411], [#424], [#425], [#416]); 41, the nesting guards under
  `ThrowOnLimit` and the validator's walk ([#412], [#413], [#410], [#414]); 42, the parser at a guard's edge ([#420] to
  [#423]); 43, the chain and the loads at guards ([#428] to [#431], [#435]); 44, faulted tables and the rows the chain
  does not take ([#433], [#434], [#437]); 45, filter reports ([#401] to [#403]).
- **The order.** Batch 38 opens next, before batch 28: [#387] is a denial of service, a rebuild or a validation in
  time the square of the lines, and such debts have always come first. Batches 39 to 45 follow batch 37.
- **Where it is written.** `docs/status.md`, *Next concrete step*, step 4's list and its placements; no issue changes.
- **The rule from now on**, the maintainer's of 2026-11-25: a debt filed under M02 is placed in a batch when it is
  filed — an existing one whose code it shares, within six issues, or a new one —, recorded in step 4's list and named
  in its body (`CLAUDE.md`, *Tracking*; the `batch` skill's closing step).

## 2026-11-25 — Batch 27, fourth pull request: a hidden end proven by the rows not taken, and a rebuild's readable definition ([#436])

- **The question.** Measured on `main` at `98db003`. A stream whose `/Length` a guard hid was proven by the object the
  merged index places after it, so that after an update redefining that object, the older definition sitting right
  there proved nothing: under `MaxObjectLength` 1024, the stream read as cut (#287). Once the searches for `endstream`
  had read their budget, a deferred length counting the end-of-line before the chain's `endstream` was reported past
  it (#293: 2,296,059 bytes searched against 2,103,660). Under a hidden end, Flate decoded the data three times where
  a run of white space followed, raw deflate included (#290, point 2). A rebuild kept a last definition that holds no
  value — `7 5 obj` then `)`, `trailer` or the end of the file — over the readable one before it (#351).
- **Settled with the maintainer**, on 2026-11-25, each as recommended: a definition met again that holds no value
  leaves the one before it kept, a value read in part still winning, and `object.redefined` says so (#351); R12-2
  kept, a section lacking rows beside a cut value read as read whole whatever the value holds, written in ADR 34
  (#290, point 1). Settled by the measurement: the chain's `endstream` is read where it stopped, without a search
  (#293); every in-file row the chain reads and does not take is kept, bounded by `MaxIndexEntries` apart from the
  index (#287).
- **What changed.** The rebuild's scan judges a number defined again by the 64 bytes past its `obj` (`NoValueReach`,
  ADR 34), its memo noting the verdict per header; an object stream member replaces a direct definition with no value
  after it. The chain notes the places of the rows it supersedes or refuses, given back when a table is read again or
  a place a search tried is dropped; a proof counts them where a header starts there. `EndStreamAfter` reads the
  keyword past a lone LF. `ChecksumDisagrees` runs only on a checksum mismatch, with a benchmark.
- **Review** (ADR 54): two rounds. Round 1, four lenses — the rebuild's scan, the chain's proofs, texts and tests,
  real damage over about 32,300 variants a side: no blocker; two majors, confirmed by refuters and fixed — an update
  cut after the header of a number an object stream held served null, and a classic table read again in a larger
  window noted its rows twice, a false `limit.index-entries` under a lowered bound —; three minors fixed; about twelve
  nits. Round 2, two lenses over the fixes: no blocker, no major — two minors and six nits; its behavior fixes, made
  before the loop stopped, taken back and filed, its tests kept.
- **Mutation** (ADR 53 amended): 69 mutants. 40 killed by the suite, 21 by new tests; 5 equivalent, confirmed by a
  second agent, which refuted two more claims, then killed; 3 filed in [#437] (the give-backs, the sorting while a
  place is read). The final pass's speed fix had ten more: 6 killed, 1 of them by a new row, 4 equivalent, confirmed.
- **The issues.** Closes [#287], [#290], [#293], [#351]. Filed under M02: [#437], [#438].
- **Checks.** The batch check at `91c3fde`, 10,703 unit tests; the 69 timing and memory tests, the 359 of
  `HostileInputTests` and the 252 of `FilterTests` alone; the corpus differential against `main` identical; `Remote
  corpus` run 142 green at `91c3fde`. Benchmarks against `main`, alone, twice in opposite orders: Flate under a hidden
  end 23 to 53 % faster on raw deflate and a short checksum, allocating a third less; opening an index within the
  noise, `Update` allocating 0.5 MB more for the 30,000 rows it supersedes. They caught the scan for the memo 16 to 45
  % slower on files of 100,000 small objects, a rebuild redefining one number 200,000 times 36 to 51 %: the final pass
  lexes the verdict from past `obj` (11 to 20 %, and 3 to 15 %, left in [#438]). Patch coverage 97.95 %, three arms no
  input takes.
- **For callers.** No public API change. A stream after a redefined object is proven by the definition the file still
  holds; a rebuild serves the readable definition before one that holds no value, and says so; `limit.index-entries`
  also bounds the rows the chain does not take.

## 2026-11-25 — Batch 27, third pull request: the chain at its guards ([#427])

- **The question.** Measured on `main` at `ba64b1f`. White space past `MaxTrailerLength` before a section `startxref` or
  a `/Prev` names was charged to the file: `file.startxref-wrong` or `xref.section-not-found`, Errors, and the
  section searched for nearby (#289; #295's two files had been settled by batch 19). A `/Prev` written whole before a
  trailer guard's cut, or in a stream whose value a guard cut, was neither judged nor followed (#328, #329). The chain's
  own load of a `/Prev` whose header `MaxObjectLength` cut searched near the entry and rebuilt the index (#292). A table
  mid-chain with a bad row, header or stray token ended the chain: older sections unread, everything they index rebuilt
  (#324).
- **Settled with the maintainer**, on 2026-11-24, each as recommended: that white space makes the guard's section, as
  does a header cut inside its tokens (ADR 34 amended), and white space before an object's header keeps its behavior,
  filed ([#428]); the chain's own loads stop at the guard, a later read following the load rule; a faulted table named
  by a `/Prev` is read on to its own trailer and its `/Prev` handed on, every number below its `/Size` refused to older
  rows. Settled by the measurement: a `/Prev` whole before a cut is judged, not followed, as #264 judges one past a rows
  guard; a whole `/XRefStm` before a trailer cut over rows read whole is still followed.
- **What changed.** A classic table's windows open at its keyword. A stream whose header is whole but whose value a
  trailer guard cut before it said what it is makes the guard's section (`PdfObjectParser.ValueKindCut`). Faulted tables
  read on from their first fault, the search for their trailer in growing pieces, ending at a `startxref` or `xref`;
  a `/Size` the rows read contradict, or too many lost ranges, refuse every number. The chain's stop is marked apart
  (`_cutAtStop`) and dropped by the next load. `TrailerValueWrongRule` judges a table's `/Prev`.
- **Review** (ADR 54): two rounds. Round 1, four lenses — loading and faulted tables, the chain at guards, texts and
  tests, real damage over 168 corpus documents in about 128,000 runs: one blocker, a stream's value cut before it starts
  taken for a shifted section and an older revision served under the default limits, the same on `main`, confirmed by a
  refuter and fixed; three minors fixed (the refusal against `/Size`, the read-on's start and its search crossing into a
  newer table's trailer, seen on a PDFMaker file damaged by one byte); about thirteen nits. Round 2, three lenses over
  the fixes: no blocker, no major — one minor and four nits, fixed in the final pass or filed.
- **Mutation** (ADR 53 amended): 162 mutants over 21 defenses. 148 killed by the suite, two of them by hanging the
  search past a table's rows; 7 by new tests — where the read-on starts when the misreading runs over the trailer
  keyword, what a `/Size` of 0 or 1 refuses, the chain's stop past a rebuild it set off and a stopped object a rebuild
  finds in an object stream —; 7 equivalent, confirmed by a second agent, which refuted two more claims.
- **The issues.** Closes [#289], [#295], [#328], [#329], [#292], [#324]. Filed under M02: [#428] to [#435].
- **Checks.** The batch check at `8e75b8e`, 10,627 unit tests; the 69 timing and memory tests and the 359 of
  `HostileInputTests` alone; the corpus differential against `main` identical; `Remote corpus` run 138 green on its
  first attempt; benchmarks against `main`, alone, twice in opposite orders: allocation identical but for a field of
  the reader, time within the noise — a few cases faster or slower by up to 7 % in both orders, as the probe, whose
  code is untouched, is 4 to 8 % slower. Patch coverage 98.64 %, three partial lines no input takes.
- **For callers.** No public API change. Under a trailer guard, a section the guard hid is reported as the guard's
  (`xref.checked-in-part`) instead of an Error of the file, and a `/Prev` written whole before the cut is judged; a
  faulted table mid-chain no longer costs a rebuild of what older sections index.

## 2026-11-24 — Batch 27, second pull request: the parser at its guards ([#419])

- **The question.** Measured on `main` at `5780810`. At the largest window `MaxObjectLength` or `MaxTrailerLength`
  allows, the parser kept what the window's edge parted as if the file had written it: a reference cut after its number
  read as integers (#262: `/Kids [3 0 R 4 0 R]` cut at 49 bytes read `[3 0 R, 4, 0]`); a name, a real or an integer cut
  mid-way read shorter (#279: `/Fl`, `1` of `1.5`); an object stream member whose closed string or name ended at the
  bound was taken for cut, `limit.object` reported and thrown under `ThrowOnLimit` (#282); `streamX` cut after `stream`
  read as a stream keyword, its data `X…` decoded and failing (#294).
- **Settled with the maintainer**, on 2026-11-24: at a guard's cut, keep no token the edge parts, nor the one or two
  integers a reference it cuts may start; an integer at the edge stays cut, even followed by white space, since it may
  start `n 0 R` (#282 amended); a string the edge leaves open is a separate debt ([#420]); [#415] closed here, its rule
  written where `/N` and `/First` are judged.
- **What changed.** The parser is told when its window is a guard's (`guardEdge`): there, a name, a real or a keyword
  that reaches the edge is asked of the file, or of the decoded data for a member, as `endobj` and `R` already were, and
  dropped where a regular byte follows; an integer whose look-ahead for `G R` meets the edge is dropped with its
  generation. An array leaves a dropped value out, a dictionary the key it was for, a value alone reads as null.
  `stream` is a stream keyword only whole, at any window's edge. The validator's member reads ask the same edge. A
  `/Type`, `/XRefStm` or `/Root` the cut parts is no longer read as another value: the guard's report stands for it.
- **Review** (ADR 54): one round, four lenses — real damage over 168 corpus documents in 9,692 guard variants, parser,
  reader, texts and tests. No blocker, no major. One minor, the delimiters an edge leaves undecided, filed with the open
  strings ([#420]); eleven nits: eight texts and tests fixed in the final pass, three filed ([#421], [#423]). The final
  pass also held [#415]'s rule by a test per key and shape, and the validator's member edge.
- **Mutation** (ADR 53 amended): 68 mutants over the drop, the resets, the stream gates, `EndsAtGuardEdge`, the edge and
  the call sites. 57 killed by the suite, 8 by new tests — nested containers, a parser parsing twice, a growable
  window's edge, the chain's check-only read, a stray delimiter ending a member or a trailer at its guard ([#420]
  widened) —, 3 equivalent, confirmed by a second agent; the final pass's 4 on [#415]'s conditions killed by its theory.
- **The issues.** Closes [#262], [#279], [#282], [#294], [#415]; settles [#328]'s `/XRefStm` half. Filed under M02:
  [#420] to [#426].
- **Checks.** The batch check at `69c11ec`, 10,410 unit tests; the 69 timing and memory tests alone; the corpus
  differential identical; `Remote corpus` run 137 green on its second attempt — its first ran short of stack in a test
  of nesting, filed ([#426]): this branch takes 3.5 % more stack per nested dictionary at tier 0. Benchmarks against
  `main`, alone, twice in opposite orders: the parser within a few percent, allocation identical. Patch coverage 100 %.
- **For callers.** No public API change. Under a guard's cut, fewer values are read than before, none of them one the
  file did not write; a member whose string, name, real or keyword ends at `MaxObjectLength` is read whole and not cut.

## 2026-11-24 — Batch 27, first pull request: the nesting guards, and what a read keeps by its depth ([#409])

- **The question.** Measured on `main` at `ad21642`, twice: a container nested past 128 levels, or a load nested past 64,
  read as null under a constant, reported `syntax.depth-exceeded`, no guard; what a read the nesting cut gave was kept and
  served at any depth, so that an object read otherwise after another (#163: of 64 streams each taking its `/Filter` from
  the next, 5 read null after 3, `"five"` fresh); under `ThrowOnLimit`, 25, 50 and 100 candidates through a 4 MB stream
  over a bomb read 222, 437 and 866 MB ([#397]); a header value a guard cut was the file's fault ([#395]); the probe's
  header reads depended on what was read before through streams on a loop ([#313]).
- **Settled with the maintainer.** On 2026-11-23: the batch's nineteen issues in four pull requests by area; the guards
  `MaxNestingDepth` (128) and `MaxNestedLoads` (64), defaults unchanged, `syntax.depth-exceeded` withdrawn; then, once
  keeping cut reads by depth proved either memory-hungry or exponential under a small cache, a bound per read. On
  2026-11-24: the store's mutants held by its own tests, ten intricate survivors filed rather than tested, a departure
  from ADR 53's letter.
- **What changed.** The two guards. What a read keeps — an object, an object stream's contents, a kept exception —
  carries its depth and serves only reads as deep, or, cut, from the same base; cut results are kept by base in
  `BoundedStore`, objects one each once the read ends; within one read, an object loaded again from where the cache let it
  go reads as null. A guard's exception is kept in exception filters: no stack overflow under `ThrowOnLimit` (main's at
  50 nested decodings on 1.5 MB too). [#395]'s and [#313]'s header reads; the walk parses again what the reader does.
- **Review** (ADR 54): two rounds. Round 1, four lenses: three blockers — exponential re-reads within a read, a stack
  overflow under `ThrowOnLimit`, a trailer's nesting cut ending the chain — and a slow leak; round 2, three lenses: no
  blocker or major, nits fixed or filed. CI on .NET 11 then showed the walk 4 % past its timing bound: four million table
  writes a validation, deferred into a run of integers.
- **Mutation** (ADR 53 amended): 420 mutants. Parser and validator 135: 92 killed by the suite, 27 by new tests, 16
  equivalent. Reader 277: 171 by the suite (6 by time-out), 48 by new tests, 17 more by the store's tests, 31
  equivalent, 10 filed ([#414], [#415]). The walk's notes 8: 7 killed, 1 equivalent. The second opinion confirmed 41 of
  the 48 equivalents and held the 7 others by tests.
- **The issues.** Closes [#163], [#313], [#395], [#396], [#397]. Filed under M02: [#410] to [#416].
- **Checks.** The batch check at `ee4927c`, 10,256 unit tests; the 69 timing and memory tests alone; the corpus
  differential identical; `Remote corpus` run 135 green. Benchmarks against `main`, alone: time within noise, 7 % more
  allocated reading every page, each cached object carrying its depth. Patch coverage 99.75 % by Codecov's rule: one
  rethrow in a filter that catches nothing.
- **For callers.** New: `PdfReaderLimits.MaxNestingDepth`, `MaxNestedLoads`, codes `limit.nesting-depth` and
  `limit.nested-loads`; withdrawn: `PdfDiagnosticCodes.SyntaxDepthExceeded`. An object reads the same whatever was read
  before; past the nesting, a stream is decoded about once for each depth a read reaches it from.

## 2026-11-22 — Batch 26, second pull request: counts in plain digits, and why a rebuild loses an object ([#407])

- **The question.** Measured on `main` at `2e07dca`, twice: a message grouped the digits of some counts and not of
  others, one message both, and an object stream's header fault was written twice, by the reader and by the validator,
  in other words and other digits ([#326]). The check of objects the chain places soundly in an object stream a rebuild
  serves otherwise said only that the rebuilt index lacked one, or nothing, where the definition it serves did not list
  it, could not be read or was no object stream, and compared its served definition with the row, so that a row a few
  bytes early made every sound member a candidate ([#349]).
- **Settled with the maintainer** (2026-11-22, each as recommended): no count grouped, a whole-megabyte or -kilobyte
  bound keeping its unit; the reader's predicates the single text of a header fault, which the finding quotes; each
  reason a rebuild loses an object given; after the mutation step, [#406], this pull request's own regression, fixed
  here. Settled by the measurement: `xref.entry-broken`, Error, no new rule; the served definition told by where a load
  found its header.
- **What changed.** Every count of a message is written in plain digits. `ObjectStreamHeader` writes a header's fault
  once. The probe judges each candidate once per served stream: lacking it, it says why — the definition does not list
  it, can be read only in part or not at all, is no object stream, is itself a member, or is not held —; serving it
  elsewhere, where it is written as a stream or not listed; a stream a reader limit left out is skipped.
- **Review** (ADR 54): one round, three lenses — the wording, the probe's paths, real damage (the corpus at default and
  lowered limits, under `ThrowOnLimit`, about 18,000 damaged variants a worktree). No blocker or major; one minor, E4 on
  real files (the bound-in-units rule worded wider than the code), and six nits, one this pull request's own regression
  against `main` (a full index read as a loss), fixed in the final pass with the texts; one nit, an extra header read
  for a signed header, left as cost only.
- **Mutation** (ADR 53 amended): 132 mutants over 53 of 161 changed code lines; 101 killed by the suite, 1 stillborn;
  tests kill 21 of the 30 survivors. The second opinion overturned 4 of 12 equivalents: 3 now held by tests, the fourth
  told apart only by a false finding — an object the reader serves said lost where the rebuild keeps the chain's own row
  of its stream outside the file, a regression against `main` filed as [#406], which the maintainer chose to fix here;
  confirmed equivalent again on the fixed code. 9 equivalents stand.
- **The issues.** [#326], [#349], [#406]. Filed under M02: [#405], a rebuild that takes an object stream's members in
  through a value of its dictionary that a stream it expands later replaces, which the second opinion found. Considered
  and not filed: a member its stream does not list read as null with no report of the reader, in every case alike.
- **Checks.** The batch check at `5fb2ae2`, 12,997 unit tests; the 69 timing and memory tests alone; `Remote corpus` run
  133 green. The corpus differential moves the counts, the header faults and [#349]'s reasons only. No benchmark: no hot
  path changed. Patch coverage 96.40 % by Codecov's rule: five lines, defensive arms no input takes.
- **For callers.** No new code, rule or severity. Messages read their counts in plain digits; a lost object's finding
  says why.

## 2026-11-22 — Batch 26, first pull request: predictors, abbreviated filter names, and filter reports of cut data ([#404])

- **The question.** Measured on `main` at `2e07dca`, twice: a TIFF predictor at 1, 2, 4 or 16 bits a component left its
  data predicted, a `/Colors` past 32 was clamped, and a PNG pixel's bytes rounded down, so `/Colors 3
  /BitsPerComponent 4` decoded otherwise than qpdf, MuPDF and PDFium — all in silence, as was every parameter value the
  reader replaced ([#162]). A filter named by an inline image's abbreviation (`/Fl`, `/DCT`, …) stopped decoding; a
  cross-reference stream so named rebuilt the file ([#250]). A filter report on data a guard ended quoted the cut as the
  data's length, so a deferred stream's fault was held twice ([#283]); a deferred cross-reference stream kept the
  carriage return its length leaves out, completing a checksum or a row with it ([#288]).
- **Settled with the maintainer** (2026-11-22, each as recommended): the batch in two pull requests by area, decoding
  here, the messages and the probe ([#326], [#349]) next; a new `filter.parameters-invalid`, Warning, once for each value
  replaced; an invalid `/Predictor` split as PDFium splits it; a crypt filter other than `/Identity` in a document that
  gives no `/Encrypt` passed along, reported; abbreviations read, under a new `filter.name-abbreviated`, Repair; a
  report on cut data with no length, counting "the part of its data read"; the carriage return dropped on both paths.
  [#395] to [#397] placed in batch 27.
- **What changed.** Predictors are undone at every width, in place, the row length weighed in 64 bits before any
  allocation; a partial last row is kept and undone as far as it goes. Abbreviations are read by decoding, the
  cross-reference stream check, `HasImageFilter` and the validator alike. Filter reports of cut data read the same
  whatever the cut, so the document holds them once. A deferred stream's data is taken again, or decoded again, without
  the carriage return, its first reports withdrawn.
- **Review** (ADR 54): one round, three lenses — predictors against independent references (25,000 random cases), the
  reader's paths, real damage over the corpus and about 10,000 damaged variants. No blocker or major; one minor, E4 on
  real files (an unknown PNG filter type counted against the rows of the part read), and seven nits. The final pass
  fixed the texts; the behavior left is filed.
- **Mutation** (ADR 53 amended): 313 mutants over 112 of 278 changed code lines; 251 killed by the suite, 1 hung; tests
  kill 29 of the 61 survivors. The second opinion overturned 3 of 32 equivalents, told apart by the reads a caller's own
  source counts, now held by tests; 29 stay. No debt.
- **The issues.** [#162], [#250], [#283], [#288]. Filed under M02: [#401], two filter reports that still depend on how
  much was decoded; [#402], three edges of the deferred stream's retake; [#403], an object stream whose filters decode
  nothing reported as a header fault.
- **Checks.** The batch check at `9950958`, 12,959 unit tests; the 69 timing and memory tests alone; `Remote corpus`
  run 131 green. The corpus differential is identical at default limits. Benchmarks against `main`, alone and twice:
  the same allocations, times within the runs' spread. Patch coverage 99.57 % by Codecov's rule: one line, a defensive
  check no input takes.
- **For callers.** Two new codes. Data that decoded wrongly or stayed predicted now decodes as other readers decode it;
  abbreviated filters decode; a filter report on cut data no longer depends on where the cut fell.

## 2026-11-21 — Batch 25, second pull request: what the validator's walk of object streams follows again ([#400])

- **The question.** Measured on `main` at `b8f6f7d`: each walk of a waiting object stream — one whose standing waits on
  streams not known yet — followed every value again from the start: ten streams of ten holders the cache let go took
  1.35 GB and 4.4 s, thirty-one of thirty-two 13.9 GB and 44 s ([#315]). The walk kept its nests by the stream heading
  them, so a nest met from another head was parsed again, up to 14.5 to 29.4 MB a stream ([#181], its walk's part).
  [#314] named four classes of objects the walk leaves to the reader.
- **Settled with the maintainer** (2026-11-20 and 21, each as recommended): [#314] closed by its documentation, its four
  classes pinned by their tests; links kept for `ObjectCacheCapacity × 62` streams, about 20 MB at the default cache;
  flattened nests let go first in, first out. After round 1, a stream's parameters in a store of their own,
  `ObjectCacheCapacity` entries of numbers and references only; past it, a stream is read again as on `main`.
- **What changed.** The walk keeps, per stream, the first object its `/Length` names and where its chain leads; a
  flattened run per nest; the parameters decoding reads; and, across the walks of one waiting stream, each value's
  outcome, so that a walk made again follows only the values that read as null an object of a stream not known yet.
  Each store is a cache (ADR 34): past it, the walk follows the file again, to the same verdict. Findings, their order
  and messages are `main`'s on every input tried; the reader's diagnostics during and after a validation can differ on
  hand-made files, where the walk no longer loads through the reader what it kept.
- **Review** (ADR 54): two rounds. Round 1 found one blocker, E1 on a hand-made file and a regression — a link kept its
  stream's parameters whole, 113 MiB live at a cache of 64 against 4.7 on `main` — fixed by the store above; round 2
  only nits. Differentials over 41,000 runs of generated files with every parameter type and rebuilt indexes, 403
  corpus documents and 7,177 damaged variants under a dozen settings: no finding differs.
- **Mutation** (ADR 53 amended): 267 mutants over 148 of 245 changed code lines; 169 killed by the suite, none hung;
  tests kill 89 of the 98 survivors. The second opinion overturned 3 of 12 equivalents — one a finding on a hand-made
  shape, the same on `main`, now held by a test —; 9 stay. No debt.
- **The issues.** [#181], [#314], [#315]. Filed under M23: [#399], the walk about a fifth slower over a thousand streams
  in nests, a nit on a hand-made shape.
- **Checks.** The batch check at `2f8cc89`; the 69 timing and memory tests alone; CI green, integration, the site and the .NET 11
  island included; `Remote corpus` run 130 green on the code.
  Benchmarks against `main`, alone, alternated: a thousand streams hiding their holders behind their `/Length` walked in
  56 to 59 ms and 17.8 MB against 4.62 to 4.78 s and 1.50 GB; nests at a thousand streams 326 to 381 ms against 288 to
  328 ([#399]), a megabyte more; the rest and validation within the runs' spread. Patch coverage 98.64 % by Codecov's
  rule: three lines of `Describe`'s defensive check of the index, which no input takes.
- **For callers.** No API change. Validating a file whose object streams depend on each other no longer walks again
  what it met; reader diagnostics read during a validation of a hand-made file may differ, its findings do not.

## 2026-11-21 — Batch 25, first pull request: what the library's walks decode again, and overlapping stream data ([#398])

- **The question.** Measured on `main` at `b8f6f7d`: the library's walks decoded again, for each member they read, the
  object streams the reader had let go — a hundred rows 99 decodings, 6 s and 9.9 GB; a valid file of 200 pages
  alternating between two 20 MB object streams 200 decodings in its page tree's walk ([#181]). Under `ThrowOnLimit` a
  broken `/Root`'s search read a bomb again for each candidate. Two hundred streams whose data share a stretch read it
  199 times from a file ([#280]); a wrong `/Length` read 64 bytes it held ([#296]); the pending note of dropped codes
  grew with nested loads ([#385]).
- **Settled with the maintainer** (2026-11-20, each as recommended): two pull requests by area, the reader's first; a
  guard scoped to the library's walks, `MaxObjectStreamDecodePasses`, 4, `limit.object-stream-decodes`; [#280] counted
  lazily; [#181]'s grown windows moved to [#387]; [#314] closed by its documentation, in the second. After round 1, the
  catalog's candidates the guard cut read again grouped by stream; after round 2, one total of the lengths taken unread.
- **What changed.** Within a walk, past four times what the first decodings gave, a stream is not decoded again and its
  members read null for that walk; a caller's own reads are never cut. The orphaned-page rule reads grouped by stream.
  Under `ThrowOnLimit` a load's and a decoding's exception are kept as their values are and thrown again. Every length
  taken unread counts once per data start and number into one total: past four times the file, data ends at the first of
  64 placed starts inside it, within a second allowance, or reads empty, reported. What follows a found `endstream` is
  read from the bytes held; a mark gives back its note's window. No corpus document changes.
- **Review** (ADR 54): five rounds: 4, 3, 3, 1 and no blocker, each E1 on a hand-made file; three were regressions
  against `main` — a walk reading an object again for each candidate, through a decoding that gave nothing, a load that
  met the cut, the guard's own exception — each now kept for the walk. Three minors, 29 nits. Real damage, up to 180,000
  reads a round, the count and the guards forced low: nothing but the guards' documented effects.
- **Mutation** (ADR 53 amended): 439 mutants over 249 of 525 changed lines; 260 killed by the suite, none hung; tests
  kill 128 of the 177 survivors, three through a 2 GB source generated as it is read. The second opinion overturned 8 of
  57 equivalents, a third agent one more; 49 stay. No debt.
- **The issues.** [#280], [#296], [#385]; [#181] advanced. Filed under M02: [#395], [#396], [#397] — the last E1 by the
  letter on a hand-made file, as on `main` and slower there.
- **Checks.** The batch check at `d95e0f0`; the 61 timing and memory tests alone; CI green, integration and the site
  included; `Remote corpus` run 128 green on the code. Benchmarks against `main`, alone, alternated: a wrong `/Length`
  read from a file about 7 % faster at 4 KB, allocations equal; the rest within the runs' spread, opening about 200
  bytes more. Patch coverage 98.21 % by Codecov's rule, eight partial lines no input takes.
- **For callers.** `PdfReaderLimits.MaxObjectStreamDecodePasses` and `limit.object-stream-decodes`; overlapping data
  past the bound reads cut or empty, reported `stream.length-invalid`; under `ThrowOnLimit` a load or decoding that
  reached a guard throws its first exception again. Validating first reports in another order, the same set.

## 2026-11-19 — Batch 33, second pull request: the indirect lengths a rebuild's scan confirms, and its memo's kinds ([#394])

- **The question.** Measured on `main` at `bcb3653`: after a reported guard sent a valid file into a rebuild, the scan
  read data whose indirect `/Length` it could not confirm up to its first `endstream`, taking an attached file's headers
  and a trailer in a comment: wrong objects served ([#363]). The memo's kinds held Clean what a comment or string hides
  past a lost `endstream` ([#365]) and an attached file's objects ([#366]), and Raw what follows where the scan could
  not learn a load's end ([#372]).
- **Settled with the maintainer** (2026-11-17 to 19, each as recommended): confirm an indirect length from its object,
  the search's bounds internal constants with a written reason; after round 1, its budget internal and silent,
  `MaxRebuildReadPasses` back to direct lengths, only the first header past the data deciding unless it is an attached
  file; a lone hidden header near a shifted row now an Error where [#360] pinned Clean; the later residuals filed.
- **What changed.** The object is one of the last eight values since the last trailer, the first holding an integer
  deciding, else the first header past the first `endstream` (for an attached file, the first of its number within a
  mebibyte); the search stops at a revision's `%%EOF`, under four times the file. The memo sweeps for what a comment or
  string hides, holds an attached file's places Raw, and ends a load's data at a line-start `xref` or `trailer`. No
  corpus document changes, by default or after a forced rebuild.
- **Review** (ADR 54): three rounds. Round 1: 1 blocker (an older revision's length object), 2 majors (Ghostscript's
  object streams reaching the guard; length objects before their streams spending it), 3 minors, 8 nits. Round 2: 1
  blocker (an attachment's search crossing a revision), 3 minors, 7 nits. Round 3: 1 blocker by the letter, equal to
  `main`, folded into an accepted residual, 5 minors, 8 nits. Real damage, up to 180,000 reads a round: no change.
- **Mutation** (ADR 53 amended): 314 mutants over 165 of 354 changed lines; 198 killed by the suite, 6 hung; tests kill
  the hangs and 85 survivors. The second opinion overturned 10 of 32 equivalents and found an empty read at a file's end
  that a strict source refuses (#167), fixed; 25 equivalents stay.
- **The issues.** [#363], [#365], [#366], [#372]. Filed under M02: [#391], [#392], [#393].
- **Checks.** 12,589 unit tests at `797ca09`, 12,586 passed and 3 skipped; the 60 timing and memory tests alone; CI
  green, Codecov's patch whole; `Remote corpus` run 125 green; the corpus differential: no object or finding changes.
  Benchmarks against `main`, alone, within noise once one statement's temporaries, which had taken the scan's loop past
  the JIT's threshold of tracked locals and cost 4 MB of strings holding a `%` a seventh, were written out ([#374]).
- **For callers.** A rebuild serves a valid file's own objects where its streams' lengths are indirect.
  `MaxRebuildReadPasses` counts direct lengths only; `xref.entry-unconfirmed` and `xref.checked-in-part` are reworded.

## 2026-11-18 — Batch 33, first pull request: a load's look past a whole value, and the rebuild's read bound ([#386])

- **The question.** Measured on `main` at `445d2e5`: a file of comment lines holding headers the rebuild's scan takes
  opened in time in the square of its lines, 0.55 s at 2,500 and 6 s at 10,000 ([#362]). The scan was linear; the
  expansion's loads were not, each one's look at the token past its value crossing every line after it, its window
  regrown eight times over. Past four times the file's length of confirming reads, a valid file's stream data was read as
  the bytes give it, a wrong object possibly served, and nothing reported the bound ([#361]).
- **Settled with the maintainer** (2026-11-17, each as recommended): two pull requests by area, [#362] and [#361] first;
  the bound made a guard, `PdfReaderLimits.MaxRebuildReadPasses`, 4, reported as `limit.rebuild-reads`. On 2026-11-18,
  after round 3: the simple cap, no value ever cut.
- **What changed.** A load keeps a value read whole as read, its window not regrown, where only what follows it reached
  the edge and the first row past it, of either index, lexes forward to a header that starts at the row. Past the guard,
  the scan reads each stream it cannot confirm as intact up to its first `endstream` and reports once; the index stops
  short only where that data hides a header; the memo's kind reads have their own internal bound. No corpus document
  changes, by default or after a forced rebuild.
- **Review** (ADR 54): four rounds. Rounds 1 to 3 found 3, 2 and 2 blockers, each widening of a rule that ended an
  object's data at a placed header bringing new ones on valid files — a string or a content stream cut after a forced
  rebuild, a window grown to the guard. The maintainer chose the round-1 cap with its own gaps paid, values cut inside
  them filed: [#387]. Round 4: no blocker or major, one minor, two nits; the minor and a residual whose fixes change
  behavior are [#388] and [#389]. Real damage, about 21,000 reads a round: no change; the cap fired on no real file.
- **Mutation** (ADR 53 amended): 302 mutants over 89 of the 242 changed lines; 180 killed by the suite, 9 hung. Tests
  kill the hangs and 68 survivors, 4 of them written when the second opinion overturned 7 of 49 equivalents; 42 stay
  equivalent; one differs only through [#388]'s defect, two only on a source near 2^63 bytes: [#390], under M23.
- **The issues.** [#362], [#361]. Filed: [#387], [#388] and [#389] under M02, [#390] under M23.
- **Checks.** 12,363 unit tests at `c935daf`, 12,360 passed and 3 skipped, with 235 of the 242 remote documents; the
  timing and memory tests alone; CI green with the integration suite and the site; 99.53 % of the patch, the one partial
  line a branch no input takes; `Remote corpus` run 123 green; the corpus differential over 403 documents, by default
  and after a forced rebuild: no object or finding changes. The benchmarks against `main`, alone, within noise but the
  search past a comment holding `endstream` over 4 MB of white space, a quarter slower: the JIT held its byte loop's
  state in memory once the search's bound became a parameter, and the loop, moved into a method of its own, is back
  within noise.
- **For callers.** `PdfReaderLimits.MaxRebuildReadPasses` (4; `Unbounded` lifts it; zero or less refused) and the code
  `limit.rebuild-reads`; past it, an object the index left out is unknown, and reading one throws under `ThrowOnLimit`.

## 2026-11-17 — Batch 24: what a full diagnostics record still answers for ([#384])

- **The question.** Measured on `main` at `edd3021`, twice, identical: batch 11 had paid [#169]'s reader side — a
  cross-reference stream, object stream header or member a guard cut stays the guard's at any capacity —, but past the
  capacity a caller could not see a guard: `HasWarnings` and `Contains` read the entries kept only. With no room, a
  cross-reference stream whose `/Length` the chain reported earned `file.trailer-malformed`, an Error, the reader taking
  any dropped entry for a syntax fault. The capacity options took negative values, the cache's floor of 64 unsaid.
- **Settled with the maintainer** (2026-11-17, each as recommended): `Contains` and the `Has` properties answer for every
  entry, kept or dropped, as a validation report does (ADR 36), with no new member; a diagnostic capacity of zero keeps
  nothing and a negative capacity is refused; the cache's floor is documented.
- **What changed.** Each `PdfDiagnostics` notes the severity and code of what its capacity drops — once on a document's
  record —, through its marks, rollbacks and moves; a dropped entry is a syntax fault only under a `syntax.` code. A
  section record boxes its rare mark, so the mark's new field costs the others nothing. No object served and no finding
  changes on a valid file.
- **Review** (ADR 54): one round, three lenses — the bookkeeping, with a model-based probe of 4,000 random sequences;
  the invariants; real damage, about 77,000 damaged variants against a full record and room to spare, and the texts:
  no blocker, major or minor, ten nits, three found twice. The final pass fixed texts and tests; the nit whose fix
  changes code — the pending record's note growing with nested loads and kept at its peak — is filed: [#385].
- **Mutation** (ADR 53 amended): 26 mutants over the defenses among the changed lines — the capacities' refusals, the
  cache's floor, the note's dedupe and its window; 18 killed by the suite, 5 by tests the step wrote, 3 equivalent, a
  second agent agreeing; two of those are named in [#385], whose fix's test kills them.
- **The issues.** [#169]; batch 24 is paid, [#144] having gone with [#141] in [#254].
- **Checks.** 12,214 unit tests, 12,211 passed and 3 skipped, with 235 of the 242 remote documents; the timing and
  memory tests alone; CI green with the integration suite; the patch's coverable lines whole; `Remote corpus` run 122 green;
  the parser and reader benchmarks against `main`, within noise; the corpus differential over 403 documents at
  capacities 1,000, 0 and 7: no finding or kept entry changes, and at 0 and 7 `Contains` and the `Has` properties answer
  as at 1,000; IBM's QMF manual, which passes 1,000, now answers for the `filter.*` codes it dropped.
- **For callers.** `Contains`, `HasRepairs`, `HasWarnings` and `HasConformanceLoss` answer for entries the capacity
  dropped; `DiagnosticCapacity`, `ObjectCacheCapacity` and `PdfDiagnostics.Capacity` throw `ArgumentOutOfRangeException`
  for a negative value.

## 2026-11-17 — The debts batches 21 and 22 filed, placed

- **The question.** Twenty-six debts filed under M02 by batch 21's two pull requests and batch 22's ([#353] to
  [#359], [#361] to [#363], [#365] to [#379], [#381]) were in no batch.
- **Settled with the maintainer** (2026-11-17, each as recommended), by the code each shares, read from the issues'
  bodies: five new batches, 33 to 37 — the headers the rebuild's scan takes in stream data it cannot confirm, with the
  denial of service [#362]; the searches near a row and an offset and a data end without `endstream`; the header walk,
  the scan's pieces and the expansion's order; a rebuild's trailer merge and encryption at opening; the chain's tables
  and trailers since [#322]. Batch 33 runs right after batch 24. [#381] joins batch 31 with [#111], which then opens in
  two pull requests; [#374] joins batch 30 with [#192]; [#359] goes with slice 5 ([#61]), as its body says; [#367]
  moves to M03 with [#52], as [#331] did, and [#373] to M23, as [#343] did.
- **For callers.** Nothing changes; `docs/status.md`, *Next concrete step*, lists the batches.

## 2026-11-17 — Batch 22, second pull request: what file.root-invalid says of the catalog after a rebuild ([#382])

- **The question.** Measured on `main` at `a2f82d9`, twice, identical: a document rebuilt as it opens with no catalog
  at all earned no finding — only `t02-01-001` among the 81 corpus documents whose chain is not read ([#132]); a
  catalog whose own load rebuilds the index was found, the rebuild running its own search once the load returns since
  [#167] — [#229]'s text no longer held, a test closes it —; and `file.root-invalid` ended "No object of the file is a
  catalog" where a guard cut a candidate, a rebuild made `/Root` lead to the catalog, or an older trailer gave it
  ([#260]).
- **Settled with the maintainer** (2026-11-17, each as recommended): the trailer the rebuild merged judged only where the
  reader found no catalog at all; after rounds 1 and 2, fixing their minors — wording on real-file shapes — in a further
  round, the second with a neutral clause for a `/Root` that led to nothing.
- **What changed.** Where the chain gave no index and no catalog is found, the rebuilt trailer is judged, unless a guard
  cut `/Root` or left objects out of the rebuilt index. The finding ends with what the reader knows: the catalog it
  took, the one a rebuild made `/Root` lead to, the object a guard cut or left out there, none among what it read whole
  where a guard cut some, or none among what it could read. A `/Root` that led to nothing read as null through the
  chain, or reads as null, guessing no cause. No object the reader serves changes.
- **Review** (ADR 54): three rounds. Round 1, three lenses: no blocker or major, 3 minors — wording on real-file
  shapes — and a nit regression. Round 2, two lenses: no blocker or major, 3 minors. Round 3, one lens: no blocker or
  major, a minor the final pass fixed. Filed: [#381].
- **Mutation** (ADR 53 amended): 24 mutants over the defenses among the changed lines; 18 killed by the suite, 5 by
  tests the step wrote. The one claimed equivalent a second agent told apart through a caller that removes `/Root`, the
  original wrong there: the search now notes every candidate a guard cut, and the suite kills that line's 2 mutants.
- **The issues.** [#132], [#229] and [#260]; batch 22 is paid.
- **Checks.** `Remote corpus` runs 119 and 120 green; 12,231 unit tests, 12,228 passed and 3 skipped; the timing and
  memory tests alone; the patch's 40 coverable lines whole; the site; the corpus differential over 408 documents:
  `t02-01-001` gains `file.root-invalid`, `t02-01-002`'s finding is worded anew, no object changes.
- **For callers.** A document rebuilt as it opens with no catalog now earns `file.root-invalid`; its message, and that of
  every `file.root-invalid`, ends with what the reader knows of the catalog rather than a claim about the file.

## 2026-11-16 — Batch 22, first pull request: why the chain leaves the index to a rebuild at opening ([#380])

- **The question.** Measured on `main` at `7e8dd24`, twice, identical: a chain each of whose sections reads whole and
  indexes nothing was rebuilt at opening with no finding ([#218]); a table whose `trailer` keyword no dictionary
  follows was read as sound, what older sections index reading as null ([#322]); the section `startxref` names, there
  and unreadable or missing, left only `xref.rebuilt` ([#323]); `xref.section-malformed` was silent where the trailer
  was at fault too ([#325]).
- **Settled with the maintainer** (2026-11-16, each as recommended): the batch's seven issues in two pull requests by
  area, the chain first, the catalog after a rebuild ([#132], [#229], [#260]) next; a new Error rule,
  `xref.chain-empty`; a table whose trailer keyword no dictionary follows read in part, the first section included;
  a dictionary the rows run into with no keyword read as the trailer; `xref.section-missing` for a `startxref` that
  names no section; after round 1, fixing its three minors — regressions on hand-made shapes — in a second round.
- **What changed.** Such a keyword-less dictionary is the table's trailer — its `/Prev` followed, its `/Root`,
  `/Encrypt` and `/ID` kept, which a rebuild lost — and the table is read in part, no older row standing for a number
  it does not give, rows having perhaps been lost with the keyword. The first section's loss is reported before the
  rebuild. `xref.section-malformed` names a section's own fault whatever its trailer's.
- **Review** (ADR 54): two rounds. Round 1, five lenses: one major claimed, a refuter downgrading it to a nit, 3
  minors, about twenty nits. Round 2, three lenses over the fixes: no blocker, major or minor; the final pass fixed the
  texts. Filed: [#375] to [#379].
- **Mutation** (ADR 53 amended): 23 mutants over the defenses among the changed lines; 18 killed by the suite, 4 by
  tests the step wrote, 1 equivalent, checked by a second agent.
- **The issues.** [#218], [#322], [#323] and [#325]; the catalog's three, [#132], [#229] and [#260], in the next.
- **Checks.** CI green, the integration suite and the .NET 11 island included; `Remote corpus` run 118 green; 12,206
  unit tests, 12,203 passed and 3 skipped; the timing and memory tests alone; the patch's 114 coverable lines whole;
  the site; the corpus differential over 408 documents: no finding nor object changes, 65 gain
  `xref.section-missing` at opening, 5 `xref.section-unreadable`, iPRES `t04-008` and `t04-009` read in part.
- **For callers.** A rebuild at opening now says why in the diagnostics; an encrypted file whose `trailer` keyword is
  lost keeps its `/Encrypt`, refused rather than read as ciphertext; a new Error rule judges an empty chain.

## 2026-11-16 — Batch 21, second pull request: what lies inside another object, told in the searches near a row and near an offset ([#171])

- **The question.** Measured on `main`: a header or a cross-reference section inside a string, a stream's data or a
  comment stood for the file's own in the search near an entry's row and in the search near an offset the chain names,
  and a window's start could cut a header's number ([#171]). The rebuild's half came in [#352].
- **What it does.** The rebuild's own scan, made once per document and only when a search needs it, is kept as a memo of
  the headers, `xref` keywords and trailers it takes, each held as taken between objects or in another object's bytes,
  16 bytes a place, bounded by `MaxIndexEntries` as a guard; a rebuild after a search replays it. The search near a row
  ranks clean candidates first, then the one its neighboring rows support, then the nearest; the search near an offset
  skips a place the scan does not take, reading nothing there. A choice the reader cannot vouch for is the validator's
  Error, under two new rules, `xref.entry-unconfirmed` and `xref.section-unconfirmed`; the object served is the same
  either way. A `trailer` keyword the scan's piece cut, once skipped, is merged.
- **Settled with the maintainer.** The memo from one scan; the nearest supported candidate; an Error under a rule of its
  own; every round 4 finding fixed, the batch passing its 1,000 lines of `src/` (about 1,340 at the end); the read past
  a length taken from the bytes bounded, after the final pass reopened the loop; [#361] filed rather than an eighth fix
  of the read budget; today, the overflow below fixed in the pull request.
- **Review** (ADR 54): eight rounds — 18 findings in round 1 (1 blocker, 1 major), 10 in round 2 (1 major), 17 in round
  3 (3 majors), 12 in round 4 (4 blockers, 2 majors), 9 in round 5, which stopped the loop until the final pass found a
  blocker on a valid hand-made file; 6 in round 6 (2 blockers, 1 major), 9 in round 7 (5 blockers, one cause: a length
  read from the bytes that cut a stream's data), 8 in round 8 (1 minor, 7 nits). Round 8's rule: a length the scan
  cannot confirm changes only how the memo counts places. Filed: [#361] to [#363], [#365] to [#372]; [#353], [#358],
  [#361] and [#372] commented.
- **Mutation** (ADR 53 amended): 396 mutants over the defenses among the changed lines. 247 killed by the suite, 6 of
  them by a hang, each timing-only kill re-run alone (one survived it); 115 by tests the step wrote, 2 of them timing
  rows, each re-run on the final commit; 32 equivalent, each checked by a second agent, which overturned 6 first
  verdicts; 2 filed, told apart only past 2^30 slots ([#373]). The step found a defect `main` had not: a length past the
  end of a source that says it holds `long.MaxValue` bytes overflowed, and opening threw; fixed, its 7 mutants run, 1
  equivalent.
- **Checks.** `Remote corpus` run 117 green; CI green; 11,688 unit tests, the timing ones alone; the rebuild's
  benchmarks within `main`'s spread, allocations equal; the JIT's lost inlining of the lexer in the scan filed as
  [#374]; the patch's coverage 99.5 % as Codecov counts it, its three lines a guard no call reaches and an arm a value
  returned before never takes.
- **For callers.** A search near a row or an offset no longer takes a header or a section another object holds for the
  file's own; two new Error rules say where the reader could not vouch for its choice. A document whose searches ask for
  the memo pays one scan of the file; a sound one, nothing.

## 2026-11-13 — Batch 21, first pull request: what a rebuild takes, and encryption decided at opening ([#154], [#171], [#327], [#348], [#350])

- **The question.** Measured on `main` at `7bccd5b`, twice, identical: a rebuild took any header the bytes spelled — in
  an attachment's stream data, a string, a comment — and the newest won, so an injected page tree replaced the file's
  own ([#171]); a rebuild lost an `/Encrypt` kept in a cross-reference stream, and one resolving to null refused the
  document ([#154]); `4 +0 obj` was no header to the scan ([#327]); the expansion followed the order numbers were met
  ([#348]); the scan rented 2 MiB from a file source ([#350]).
- **Settled with the maintainer** (2026-11-13, each as recommended): all of [#171] in this batch, as two pull requests
  by area — this one the rebuild, the next the searches near an offset and a row, which closes it; what the file
  delimits hides the headers inside; signs read as the lexer reads them; a non-dictionary `/Encrypt` leaves the document
  unencrypted, reported; encryption decided at opening; a string that holds `endobj`, or that the end of the data leaves
  open, delimits nothing (round 1's one major); the second resolution of `/Encrypt` removed (the mutation step).
- **What changed.** The scan delimits each object it takes as a load reads it, in pieces of a megabyte, each byte
  searched, swept, lexed and walked back a bounded number of times. The rebuild merges cross-reference streams' trailer
  keys newest first. Object streams are taken in from the last written. `IsEncrypted` is fixed as the document opens.
- **Review** (ADR 54): five rounds. Round 1: six lenses, 29 findings — 11 blockers, all the new scan's cost, 1 major, 17
  minors and nits. Rounds 2 to 4: one or two blockers each, in the code the round before had written. Round 5: no
  blocker and no major, 3 minors and a nit.
- **Mutation** (ADR 53 amended): 92 mutants over the defenses among the changed lines. 50 killed by the suite, 34 by
  tests the step wrote and re-run on the final commit, 6 equivalent, each checked by a second agent, 1 filed ([#353]), 1
  gone with its code: the second agent overturned its equivalence, and the maintainer removed the redundant resolution.
  The step also found two defects, filed in [#356] and [#358].
- **Checks.** Forced rebuild of 403 corpus documents: four change objects, each for the better; 50 lose a false
  `trailer.root-recovered`. CI green at `7a91f02`; `Remote corpus` run 113 green; the patch's coverage 99.52 % as
  Codecov counts it, its three partial lines branches no input takes. A rebuild's scan costs 1.2 to 3 times what it did,
  allocating what it did; 12,000 `trailer` keywords that comments hold take 0.2 ms against 250 to 470.
- **Filed**: [#353] to [#358] under M02, from the review and the step; [#359], from the corpus differential.
- **For callers** (`fix!`). A rebuilt index no longer serves a header another object holds, and may serve another
  definition than before: an object stream's newest. `IsEncrypted` is decided as the document opens;
  `trailer.encrypt-invalid` and `trailer.encrypt-late` are new. `4 +0 obj` is object 4.

## 2026-11-12 — Batch 20: which definition a rebuild keeps, and what a dropped place leaves ([#189], [#276], [#320])

- **The question.** Measured on `main` at `86e8d9c`, twice, identical: a rebuild kept a direct definition over a newer
  copy in a later object stream, and of two object streams the one it happened to take first ([#189]); `10 0 objx` was a
  header to the scan and to both searches near an offset, not to a load; an object a rebuild serves from another
  definition of its object stream read as null with no finding ([#276]); a place the search near a missing section tried
  and dropped left its rows, its refused numbers and the incomplete mark ([#320]).
- **Settled by measurement.** The definition the file writes last wins, a member counting where its stream lies: of 403
  corpus documents only two truncated PDFBox files change, each now serving its newest revision — the `/Info` with the
  newest `/ModDate`, the struct tree of the last revision, which adds five true `object.reference-missing`. A dropped
  place's reading is a tentative one of the index, whose offsets bound no search until kept, so that dropping it sorts
  nothing; a guard it reached stands ([#221]).
- **Settled with the maintainer** (2026-11-12, three questions, each as recommended): [#276] by the probe, an
  `xref.entry-broken` finding, not a new rule nor the reader; a last definition that reads as nothing, filed as [#351];
  `object.redefined` keeps counting a number reused under a new generation.
- **Review** (ADR 54, its first batch): one round, seven lenses, 21 findings — the one major, a real portfolio whose
  attachment's uncompressed object stream outranks the host's objects once damaged, refuted as [#171]'s; 5 minors, 15
  nits. The final pass fixed texts and tests; [#348], [#349] and [#350] hold the rest, whose fixes change behavior.
- **Mutation** (ADR 53 amended): 51 mutants over the defenses among the changed lines; 27 killed by the suite, 12 by
  tests written in the step — 3 after a second opinion overturned their verdict —, 12 equivalent, each checked twice.
- **Checks.** `Remote corpus` run 111 green; CI green; the patch's coverage 98.7 % as Codecov counts it, its two partial
  lines defensive branches no input takes.
- **For callers.** A rebuilt index may serve another definition of an object than before: the one the file writes last
  (`fix!`). `10 0 objx` is no header anywhere. A rebuild's lost member is an `xref.entry-broken` finding. A file whose
  relocation dropped a decoy reads as one without it.

## 2026-11-11 — Where a batch's time goes, and what the review protects

- **The question.** Batch 19 took eight days: 13 review rounds, 13 fix workflows, a mutation step over its whole
  patch. Before its merge the maintainer asked whether that time is justified, whether there are too many unit tests,
  whether mutation testing is worth it, and what takes the time. Answered from the transcripts of the batch's 255
  workflow agents, its 314 kept findings classed one by one, and the mutation step's ledger:
  [Where a batch's time goes](research/2026-11-session-speed.md).
- **What it found.** 71 % of the findings changed nothing a caller can observe; 83 of the 91 that changed behavior
  needed a hand-made file, and 64 of the 91 were regressions of the batch's own fixes. Round 5 had no blocker and no
  major. About 6,000 mutants since batch 5 found one defect of the library; batch 19's 3,736 found none. The suite runs
  in 4 minutes; the time is the model reading contexts of about 232,000 tokens, round after round.
- **Settled with the maintainer** (2026-11-11, eight questions, six as recommended; the maintainer chose a cap of
  eight rounds over five, and compacting the documents now over a rule for new texts only):
  [ADR 54](adr/0054-review-and-documentation-effort-follow-what-protects-the-library.md) — severity by effect and by
  whether real files have the input; rounds stop at the first with no blocker and no major, eight at most; round 1
  on the whole patch with a real-damage lens, later rounds on the previous fixes; refuters for blockers and majors
  only; batches of at most six issues and about 1,000 lines of code; a behavior written once, beside the code.
  [ADR 53](adr/0053-mutation-testing-runs-a-fixed-catalog-over-the-changed-code.md) amended: defenses only, once per
  pull request, equivalence through documents and the public API.
- **Done.** The threat model compacted to what each defense stops, where it lives and the test class that holds it;
  this journal moved out of `status.md` and its older entries summarized (303 KB to 82 KB); the `batch` skill and
  `.claude/scripts/batch-check.sh`; `CLAUDE.md` brought in line. In its own pull request, merged first ([#345]):
  `PdfFileReader.cs` split into ten partial files by concern, a pure move.

## 2026-11-03 — Batch 19: where the chain's sections lie, and what it reports of one it reads in part ([#156], [#188], [#197], [#207], [#208], [#210], [#221], [#222], [#241], [#261], [#264], [#281], [#317])
- **The question.** Measured on `main`: a section the chain names that cannot be read was sought nearby and landed on
  one already read, reporting a false loop or reading an object as null in silence ([#188], [#281]).
- **Settled with the maintainer** (2026-11-03, 11 of 12 as recommended): a section is there where its offset holds
  `xref` or a `/Type /XRef` stream, one that cannot be read reported there, never sought nearby, such a stream's `/Prev`
  followed; no older row stands for a number a section that lost rows declares, refused ranges kept to 4,096 (ADR 34); a
  section read in part is `xref.section-unreadable`; an empty table indexes nothing, `xref.section-empty`, a repair,
  rule `xref.subsection-missing`, a warning; a reserved-type row reads as null, `xref.entry-reserved` and rule
  `xref.entry-type-reserved`, warnings, ISO 32000-1 defining types 0 to 2; an `/XRefStm` naming no stream of its
  revision is `xref.hybrid-stream-lost`, a warning, rule `xref.hybrid-stream-wrong`, an error, `xref.chain-loop` kept to
  `/Prev`; [#317]'s test probe given 1,000 findings' room; one notion of what the chain read; `trailer.root-recovered`
  once a document; against the recommended debt, the `endstream` search's stop follows the rebuild's scan.
- **Settled in the reviews** (twenty questions, each as recommended): an unreadable place that declares itself a section
  ends a relocation where nearest, changing [#320]; what an unreadable classic table an `/XRefStm` names lost is
  refused; `file.size-wrong` judges no chain ending in a loop; a linked section read from its first token, its white
  space bounded by `MaxTrailerLength`, past it `limit.trailer`; `xref` in stream data left to [#171]; a stream whose
  filters decode nothing holds no rows and hands its `/Prev` on; a hybrid table's own stream is sought only at or after
  the one its `/XRefStm` read, its costs filed ([#333], [#332]); `xref.stream-passed-over`, a warning, names only a
  place that declares itself, withheld once a trailer guard cut a named offset; a header reached at a sign is told by
  its digits, never read twice. On 2026-11-10 the loop was made to stop at a round with no blocker or major surviving.
- **Reviewed** thirteen times, 328 findings, 14 refuted: one blocker, in round 4, and majors by round 10, 3, 4, 2, 0, 1,
  2, 9, 3, 8, 1, 1 and 2, the last two refuted; all fixed but [#171]'s stream-data reading, [#332] and [#333].
- **Done** in [#344], closing the heading's issues: 512 bytes searched either side of an offset ([#197]); headers with
  comments read as a load does ([#261]); a guard-stopped section judged as a whole read judges it (ADR 34, amended on
  2026-11-04); a stream whose `/Size` or `/Index` a guard cut has its data decoded, so `MaxStreamLength`,
  `MaxFilterChainLength` or `MaxDecodedStreamLength` may be met first; counts worded through `CountText` ([#241]).
- **Tests and mutation.** 1,809 new unit tests, 6,657 to 8,466; patch coverage 1,460 of 1,461 lines and 1,307 of 1,313
  branches, `src/` 99.48 %. Of the 3,736 mutants run at the end, 3,193 killed, 224 did not build, 319 survived: 113
  killed by new tests, 206 equivalent, 39 of 245 verdicts of equivalence overturned; none left to a debt.
- **Filed** under M02: [#320], [#321], [#322], [#323], [#324], [#325], [#326], [#327], [#328], [#329], [#330], [#332],
  [#333]; under M03, [#331]; under M23, [#343]; [#336] and [#342], tests failing on Windows coverage or load.

## 2026-10-30 — Batch 18: what a rebuild leaves a caller, and what the validator's analyses cost ([#167], [#168], [#201], [#277], [#307], [#312])
- **The question.** Measured on `main`: a rebuild made a caller's enumeration of `ObjectNumbers` or `Diagnostics` throw
  and merged trailers into the `Trailer` it had handed out ([#167]); analyses kept every fault before `FindingCapacity`
  applied, 2.4 GB for a report of 1,000 ([#168]); object streams walked again what their decoding reads and page tree
  frames kept each node ([#201]); the walk followed `/Filter` whole, missing loops through streams ([#277]).
- **Settled with the maintainer** (2026-10-30, all four as recommended): enumerations go on over what was there when
  they began, through a public `PdfDiagnostics.Enumerator`, a binary break typed `fix!` (ADR 48), and a trailer taken
  stays as it was, `Count`, `Catalog` and `IsEncrypted` staying live; each analysis writes what the report has room for
  and counts the rest; a page tree frame keeps its node's `/Count` and `/Kids`, not the node, [#311] filed; the
  Arlington walk's queue left to [#309].
- **Settled in the reviews** (fifteen questions, all but one as recommended): another stream's object followed only
  where its decoding is the same in every read order, nests kept by the stream heading them; against the recommendation,
  [#312] closed in the batch, followed where the holder's closure is acyclic; a rebuild the source fails run again by
  the next read, what it reported withdrawn; nests past the cache documented under [#181]; [#314] and [#315] filed; a
  cost-only mutant killed by a deterministic measure, else equivalent, its cost bounded; `trailer` taken anywhere left
  to [#171] and [#49]; the trailer scan loads nothing, so it merges the same trailers whatever is in flight, noting a
  nested stream or a reference under `syntax.unexpected-token`; two timing tests held by allocation; the walks probe the
  stack before each level, the cut reported once a document under `syntax.depth-exceeded`.
- **Reviewed** ten times, 191 findings, until a round had no minor: eleven majors in rounds 1 to 9 (2, 5, 2, 0, 0, 0, 1,
  0, 1), ten fixed, among them a stack overflow that ended the process, and nests past the cache documented under
  [#181]; of the tenth's two, one refuted, one [#163]'s residual.
- **Done** in [#318], 116 commits, paying the heading's six issues: no read asks the source for no byte; circular object
  streams found by Tarjan's algorithm in linear time; `ObjectGraph` keeps of an object still to read its number, never
  what it holds; the dependency walk follows each object stream as the reader decodes it, `MaxNestedLoads` made
  internal; the suite's threads run on `Stacks`, 256 KB or 1.5 MB; ADR 50, on what a validation changes for a caller.
- **Tests and mutation.** 1,084 new unit tests, 5,573 to 6,657; patch coverage 1,122 of 1,123 lines, 933 of 935
  branches. 1,675 distinct mutants: 1,593 killed, 57 equivalent and one more by reading, 8 equivalent in what is
  reported, their cost bounded, 17 superseded; none filed.
- **Filed** under M02: [#309] the Arlington walk's queue, [#312], paid in the batch, [#313] verdicts that depend on read
  order, older, [#314], [#315] a waiting stream's walk per holder, [#317] a .NET 11 timing flake; under M03, blocking
  its slice 5, [#310], objects a caller can change; under M23, [#311].

## 2026-10-28 — Batch 17: numbers a file chooses to share a bucket ([#155])
- **The question.** .NET puts an `int` in the bucket its value leaves modulo a prime anyone can read, so object numbers
  that prime apart share one bucket: on `main`, 34,167 one-row subsections opened in 1.9 s against 0.04 s, a million
  references resolved in 56 s against 0.73 s, under every guard. Four ways were prototyped and measured.
- **Settled with the maintainer** (2026-10-28, all four as recommended): the index dense in arrays, a seeded map past
  its slots, and every other table keyed by numbers hashed through the seed (ADR 52); the seed `System.HashCode`'s,
  drawn once as .NET does for strings; `PdfObjectId` and `PdfDiagnostic` hashed through it, their equality the record's;
  a test that reads the code, covering every numeric key.
- **Settled later.** On 2026-10-29: no more check of each commit built and tested alone, for every batch, since CI runs
  on each push and a batch is squashed; the library builds no type parameter it is given, generic code taking a factory,
  since the twenty-second round found `new()` reached through a dispatch the reading does not follow. On 2026-10-30, as
  the review's mutation sweeps had gone a level deeper each round for seven rounds, they were bounded, then made a rule
  for every pull request that changes `src/` (ADR 53): a survivor is a gap in the tests, never a review finding.
- **Reviewed** thirty-two times, 286 findings. Three majors, all in round 1: a stale `/Size` making room for one entry
  more at each older section, the index copied whole each time, 3.6 GB for a thousand sections, found twice; and lazy
  reading's measured section left with the hash table's figures. Later rounds hardened the test's two readings of the
  code, and from round 25 swept the compiled reading with mutants, until ADR 53.
- **Done** in [#308], 64 commits: `PdfObjectId` and `PdfDiagnostic` hash through `System.HashCode`; `PdfXRefTable` keeps
  numbers and entries in two arrays, finding a number in a slot while numbers run in order, past them in a seeded map,
  40 bytes an object against 52 to 63; a stale `/Size` bounds nothing once an older section numbers past the newer ones,
  so that the index doubles rather than grows by one; `SeededComparer` for every other table keyed by numbers;
  `SeededComparerTests` refuses a hash collection over a key a file can steer not handed `SeededComparer.Instance`, and
  any that enumerates by hash but `PdfName`'s interning table. ADR 34's row for `MaxIndexEntries` amended on 2026-10-28.
- **Tests and mutation.** 230 new unit tests, 5,343 to 5,573; the patch's 191 measurable lines all covered. Each
  condition the rounds added failed a sample written for it or was judged equivalent; eight sweeps of the compiled
  reading, rounds 25 to 32, ran 3,676 mutants, the last 687: 545 failing a test, 64 survivors held by samples, 78
  classed.
- **Filed** under M23: [#305], the seeded hash the validator's walks pay, about 15 % on the rules; [#306], the source
  reading's survivors. Under M02: [#307], a disposed document's memory test that failed once in CI's .NET 11 job. Found
  in the batch: coverage probes broke the compiled reading in CI runs 813 to 819, read through since.

## 2026-10-27 — The remote corpus: a patient fetcher, an encrypted cache, and the project's own copies ([#204], [#291])
- **The question.** RADAR timed out on the ipres2017 archive again in the nightly run 82 (2026-10-26), web.archive.org
  on the USDA's fact sheet; run 83 passed whole. The maintainer's decision of 2026-10-25 had three parts: a cache no
  pull request's run can read, a fetcher that waits as hosts ask and says what failed, and a repository of the project's
  own for the documents a license lets it copy.
- **The fetcher** (`tests/corpus/build/fetch_remote.py`): four attempts, 15 s, 1 min and 2 min apart; a 429 or a 503
  carrying `Retry-After` retried after the delay it asks, capped at 2 min; a host that wore out every attempt on a
  document gets one attempt for each later one, so that an outage costs minutes, not the job's hour; every failed
  attempt printed, and counted by host in the job summary; `--pins` and `--files`. 25 new tests, 48 in all.
- **The cache** (`.github/workflows/remote-corpus.yml`): keyed by the SHA-256 of every remote document's pin, restored
  from the nearest older key, saved only when every document was fetched, and encrypted with `REMOTE_CORPUS_CACHE_KEY`,
  a secret set on 2026-10-27, since GitHub lets a pull request's run, a fork's included, restore its base branch's
  cache. A run without the secret fetches everything.
- **The copies** (ADR 51): [AdCodicem/AdCodicem.Pdf.Corpus](https://github.com/AdCodicem/AdCodicem.Pdf.Corpus), public,
  created on 2026-10-27, with immutable releases: 15 files, 102 documents, about 257 MB, and USGS Professional Paper 1
  (146.7 MB) as a release's asset. Each license was read again for that very file, recorded in `source.copy`;
  `source.publisher` keeps the publisher's URL, which the fetcher falls back to when the copy is unavailable, never when
  it is refused. Seven of the 109 documents a license was announced to cover stayed at their publisher. The schema holds
  `source.copy` and `source.publisher` together, and the copy's URL to a commit or a release of that repository.
- **Checked**: the 102 copies fetched by the fetcher, every pin matching; its 48 tests; 9 new cases of the manifest's
  schema tests.
- **Merged** with [#300]: `Remote corpus` run 84 passed all 242 documents on the branch, run 85 on `main` filled the
  cache, and run 86 restored and decrypted it, nothing downloaded.
- **Two Government of Canada forms copied too**, IRCC's IMM 1344 and the CFIA's form 5704, the maintainer letting
  non-commercial terms count since the copy repository sells nothing (ADR 51, amended). Massachusetts's dashboard, with
  no copy beyond fair use, and the USDA's Hebrew fact sheet, its translator unknown, are not copied.
- **Note for this machine**: Python's TLS refused www.radar-service.eu's chain, which curl accepted, most likely an
  interception on the workstation; CI never met it, and the archive no longer comes from RADAR.

## 2026-10-25 — Batch 16: where a stream's data ends, and what a guard's cut leaves ([#170], [#174], [#220], [#224], [#230], [#263])
- **The question.** [#174], [#220]: an unconfirmed `/Length` was searched in windows charged to `MaxObjectLength` or the
  trailer's bound; [#170]: streams kept their raw bytes, unfiltered data came back whole; [#224], [#263]: values a guard
  cut read as the file's; [#230]: an unclosed object took the next's entries.
- **Settled with the maintainer**, all eleven questions as recommended (2026-10-22, 23): an `endstream` past white space
  and comments confirms a `/Length`, `MaxEndStreamGap` removed (Q1); one memoized search per unconfirmed length, to the
  next header or indexed object, stream data never charged to `MaxObjectLength` (Q2); else the `endobj` ends the data,
  `stream.truncated` or `stream.length-invalid` (Q3); the next header closes open containers, `syntax.truncated-object`
  (Q4); no raw data kept (Q5); a guard, `MaxStreamLength`, 256 MB, `limit.stream-length` (Q6); a deferred
  cross-reference stream read past the window, `MaxTrailerLength` bounding its dictionary alone (Q7, Q8); a value
  leading to what a guard cut is the guard's, ending the chain, nothing rebuilt (Q9, Q10); `LimitSince` gone (Q11).
- **Reviewed** thirteen times, 325 findings, each put to a refuter, every major fixed; settled on the way, as
  recommended: a comment is white space after a length only past white space, and after `endobj` (F5, F6); a missing
  `endstream` under a length unindexed or cut the guard's (F8, G3, X1); `limit.stream-length` reported on each decode
  (G4); `HasImageFilter` reads what `Decode` reads (G2); data a spelled header stops under a hidden length the guard's
  (R4-1); a reference the guard parts after `N G ` no missing `endobj` (R4-23); a hybrid stream's `/Prev` judged as
  written (R4-15); an `endstream` under a hidden length the file's only where what follows proves it (R6-1, R6-2), data
  whose end only it says decoded as hidden (R8-1); a moved section the guard's only if declared before the cut (R8-3);
  hidden-end cases fixed as they stand (R12-1); a section lacking rows read as whole (R12-2); a last round (R12-3).
- **Done** in [#297], squashed at the maintainer's choice, merged on 2026-10-25; ADR 34 amended (2026-10-23 to 25):
  `MaxStreamLength` a guard, `EndStreamSearchPasses` an internal constant. 643 new unit tests, 4,689 to 5,332; every
  round's mutants killed or shown equivalent; of the patch's 39 partial lines, 30 held by tests, 9 no input takes.
- **Filed** under M02: [#279], [#282], [#287], [#289], [#290], [#292] to [#295] with batch 27; [#280], [#296] with batch
  25; [#283], [#288] with batch 26; [#281] with batch 19. [#264]'s first gap paid here.
- **Remote corpus** ([#204], decided 2026-10-25): documents a license lets the project copy kept, unmodified, in a
  repository of their own ([#291]), `tests/corpus/remote/` cached between runs, the fetcher waiting as hosts ask.

## 2026-10-22 — Batch 15: object stream members ([#160], [#161], [#200], [#202], [#255], [#257], [#273], [#274], [#275])
- **The question.** [#160]: a member was parsed over the whole decoded data, past `MaxObjectLength`, its header's tables
  allocated from `/N`; [#161]: a stream inside an object stream decoded under the default guards; [#200]: members one
  byte apart each parsed to the data's end; [#202]: a member past the data or written as a stream earned no finding;
  [#255]: a chain-place read noted faults of a definition no longer served; [#257]: no test held that a finished rebuild
  forgets what read as null during the loads in flight.
- **Settled with the maintainer**, eight questions, each as recommended but Q7: a member parsed to the next one's start,
  the last to the data's end, as qpdf and pdf.js read it, no further than `MaxObjectLength`, `limit.object` (Q1); a pair
  not past the one before, or whose member would start at or past the data's end, ends the header,
  `object-stream.unreadable` and `xref.object-stream-broken` (Q2); a `/N` past what `/First` bytes can list,
  ⌊(`/First`+1)/4⌋, caps the tables alone (Q8); a member written as a stream reads as null, nothing kept,
  `object-stream.member-stream` once, its entry `xref.entry-broken`'s (Q3, Q5, Q6); a chain-place read records nothing
  when the index serves another definition (Q4); [#273] to [#275], which the measurements filed, all paid here, the
  maintainer's choice where [#275] alone was recommended (Q7).
- **Reviewed** five times, each finding put to a reproducer: 48 findings (44 confirmed, 13 major), 29 (26, 7 major), 16
  (13, 4 major), 14 (10, 1 major), 6 (2). Settled, as recommended: a header breaking after listing every object the
  index places is no finding, and a member written as a stream only a rebuilt index places judged, closing [#202] (R1);
  a guard a catalog candidate's `/Type` reaches held until the search after a rebuild ends, a `/Type` naming an object
  its stream holds circular (R2); the decoding keys followed as the reader reads them, a filter and its parameters
  through containers, `/Type`, `/Length`, `/N`, `/First` through references alone (R3); the filter walk filed (R4).
- **Done** in [#278], 37 commits: a stream not of `/Type /ObjStm` serves no member, to the reader, the rebuild and the
  validator; reports of loads in flight withdrawn once their rebuild finishes; ADR 34's classification. PDFBox's
  `pdfbox3947` reads 81 of its 100 objects, the manifest no longer requiring `object.redefined` of it.
- **Tests**: 109 new unit tests, 4,580 to 4,689; 44 mutants in four rounds, all killed, three by tests written for them.
- **Filed** under M02: [#276] (batch 20), an object served from another definition of its stream lost unreported; [#277]
  (batch 18), the filter walk. [#181] told of the catalog search's re-reads, [#37] of the members' cache weight.

## 2026-10-18 — Batch 14: page tree findings that say where, and nothing judged that a limit cut ([#129], [#175], [#256], [#259])
- **The question.** [#129]: the page tree rules worded a kid with no number of its own badly and located it at the
  document or at "object 0 0"; [#175]: they judged what a reader limit cut — missing kids, count mismatches, orphaned
  pages, invalid boxes —, and a catalog cut before `/Type` had the index rebuilt and `file.root-invalid` say none
  existed; [#256]: the cross-reference probe took for a header what a load refuses.
- **Settled with the maintainer**, four questions, each as recommended: a kid with no number named by its path from the
  object it is written in, as the Arlington walk and the object graph name a value, and located there (Q1); as the
  Arlington walk does, nothing written in a cut object judged, a cut node's `/Count` unjudged, no page called orphaned
  since the walk is partial, the references a cut `/Kids` lists still walked (Q2); the object `/Root` names taken as
  read when a limit cut it, no search, no rebuild, `file.root-invalid` not judging it (Q3); the probe and settling share
  one decision, a header read as a load reads it, up to `MaxObjectLength`, its reads bounded at twice the file per
  validation, an internal constant (ADR 34), past which, or past `MaxObjectLength`, `xref.checked-in-part` (Q4).
- **Reviewed** thirteen times; the first gave 26 findings, all confirmed, one blocking: an older kids walk that never
  ended. Settled, as recommended: a header's reading charges the bytes it crossed, windows grown eightfold, a valid file
  never reaching twice its length, replacing batch 13's R5 (R1); the parser rules out a header at the first token none
  begins with, no `limit.object` for junk (R2); an array of kids with a number of its own walked as a node,
  `page-tree.cycle`, `page-tree.node-repeated` (R3); the object graph reports a reference to nothing in a cut `/Kids`,
  the probe looking near an entry outside the file (R4). At the maintainer's choice, [#259] (a catalog in a cut object
  stream) and P1-02 (one in a cut trailer) paid here; after the final check, a `/Root` naming an object a guard left
  unindexed taken as read, null until the guard is lifted, not `trailer.root-recovered`, one the hidden trailers lack
  still looked for.
- **Done** in [#265], 61 commits: `FileStructure.RootCutByGuard` and `TrailersHiddenByGuard`. Docs: ADR 50, M02.
- **Tests**: 327 new unit tests, 4,253 to 4,580; 152 mutants, 113 killed as the tests stood, 32 by tests written for
  them, the final fix's 4 by its tests, 3 equivalent; the header's reading fuzzed over a million rows, no mismatch.
- **Filed** under M02: [#260] (batch 22), [#261] and [#264] (batch 19), [#263] (batch 16), [#262] (batch 27). [#197]
  told that the probe reaches its window too.

## 2026-10-17 — Batch 13: a report that does not depend on what was read before it ([#128], [#237], [#253])
- **The question.** [#237]: a read could make the reader rebuild its index halfway through a validation, so the rules
  before it and after it read different documents; [#128]: the walk of the object streams' dependencies read an index
  such a rebuild changes. Over 90 crafted shapes, a fresh validation, a second one and one after a read disagreed in 72,
  and `Validate` crashed on two. Three designs were prototyped. [#253]: an allocation window a collection paused counted
  9,000 bytes for 4,096. Ten questions followed.
- **Settled with the maintainer**, each as recommended but Q9: `PdfValidator.Validate` settles the index first,
  `PdfFileReader.SettleIndex` rebuilding once when a later read still could, a rebuild forgetting what was noted of the
  definitions it replaces, `FileStructure` the document as it opened (Q1); an object whose own load set off a rebuild
  not cached (Q2); a limit that rebuild reaches throws under `ThrowOnLimit` before any rule (Q3); `file.root-invalid`
  not judged when a guard hid `/Root` at opening (Q4); rows judged as the file wrote them (Q5); the exceptions named and
  the lazy-reading wording qualified (Q6); `WasRepaired` changes as on any rebuild (Q7); Q8 replaced by R2; tests per
  mechanism and a corpus sweep in the integration suite, the one test there with no independent tool, the maintainer's
  own (Q9); allocation windows under 16 KB measured as the least of unpaused ones (Q10).
- **Reviewed** twice, each settled as recommended: 36 findings, 2 blocking, 31 confirmed; then 25, 3 blocking, all held.
  A rebuild a load sets off finished from its scan once no load is in flight (R1); the object graph reads an object
  again to describe it (R2); settling takes a header past the object guard as a read does (R3); the rebuild expands
  once, when finished (R4); settling reads at most twice the file's length past each header's first two windows, then
  rebuilds (R5); the walk's memo keyed by number, holding what the reader's cache holds (R6); the outermost load
  finishes the rebuild for any exception, the scan's guard thrown first, a failed finish left to the next read (R7).
- **Done** in [#258], 25 commits. Docs: ADR 50 (*Validation settles the reader before its rules*), amending ADR 36; a
  document whose index a read rebuilds after opening wanted in `corpus-contributions.md`.
- **Tests**: 335 new unit tests, 3,918 to 4,253, and 168 integration, 1,327 to 1,495; of the fixes' mutants, 39 failed a
  test and one never finished, one lived on, filed as [#257]; the patch's 211 lines covered, every branch taken.
- **Filed** under M02: [#256] with batch 19 beside [#197], the probe taking for a header what a read refuses; [#257] and
  [#255] with batch 15. [#168] told of the walk's per-stream pass and the graph's retention.

## 2026-10-15 — Slice 4's blockers, brought forward: [#141] and [#144]
- **The question.** The maintainer asked for the M02 issues that block slice 4 ([#60]) to be paid first, one commit
  each, in one pull request. [#141]: ASCII85, ASCIIHex and RunLength passed over what their format does not allow in
  silence, and LZW took data without its end-of-data code as whole. [#144]: a document's diagnostics held a stream's
  filter fault once for each decoding — the reader's, a rebuild's, the validator's, a caller's. Five questions followed.
- **Settled with the maintainer**, each as recommended: every error ISO 32000 names in these formats reported, a missing
  end marker and a `<~` introducer included, nothing after the end marker (Q1); a missing end marker a repair after a
  whole group, pair or run, a warning inside one, bytes passed over and broken markers warnings (Q2), LZW's missing
  end-of-data code likewise (Q3); the document's list holds each report a decoding makes once, whoever decodes, a
  caller's own list getting every decoding's (Q4); a guard's report held once too, the guard still counted and
  `ThrowOnLimit` throwing at each decoding, ADR 34 amended (Q5).
- **Done** in [#254], one commit per issue: the four filters decode such data as other readers do and report it as
  `filter.failed`, once for each kind and step; decodings report into `PdfDiagnostics.Decodings`, moved into the
  document's list only past the copies it holds.
- **Reviewed** twice: 29 findings, 20 kept and 4 more weighed by hand, 16 distinct, all fixed; then 9, 7 kept, all
  fixed.
- **Tests**: 231 new unit tests, 3,687 to 3,918, and 21 integration, 1,306 to 1,327, holding each case to qpdf; 31
  mutants, all killed; the patch's 166 lines covered, every branch taken. Across the corpus, 1,082 repeats gone.
- **Filed** under M02: [#253], with batch 13, an allocation window of `HostileInputTests` a collection pauses. The Flate
  message's "the 1 bytes decoded" is [#241]'s.

## 2026-10-15 — Batch 12: filter chains ([#165], [#166], [#199], [#209], [#219], [#247])
- **The question.** [#165]: decoding one stream decoded another its filter's parameters name, while holding its own
  output, 64 deep, about 250 MB live; [#166]: `MaxDecodedStreamLength` bounded each filter of a chain alone, so a
  513-byte stream naming `/RunLengthDecode` sixteen times allocated 3.3 GB, nothing reported; [#199]: what a filter
  before the bound kept was handed on as whole, the guard's cut reported as damage; [#209]: a `/Filter` element naming
  no filter was skipped; [#219]: Arlington typed `/DecodeParms` by nothing; [#247]: allocation windows a collection
  paused failed.
- **Settled with the maintainer**, fifteen questions, each as recommended: after a cut, the filters after it decode what
  was kept as cut data, under one report (Q1); the filters before the last share one `MaxDecodedStreamLength`, the last
  keeping its own, no new property (Q2); a Flate step that decodes nothing ends the chain (Q3), and so does an element
  naming no filter, a `/Filter` resolving to null none at all (Q4); parameters paired as qpdf pairs them (Q5); every
  value a step reads resolved before any data, nothing more (Q6); a hex digit or ASCII85 group a cut parted dropped, a
  predictor undoing its last row's part (Q7); Arlington types `/DecodeParms` by the filter at its place (Q8); GC
  sampling, real and hostile shapes, a property and pause-free windows for the tests (Q9 to Q12); `HasImageFilter`
  through the same resolver, abbreviated names filed (Q13); after the review, a seventh guard (Q14) and `/Crypt` neither
  charged nor the last (Q15).
- **Done** in [#252]: a stream resolves its filters and their values before any data (`FilterChain`), the 64-deep chain
  holding 32 MB; `filter.unsupported` with the element's place and kind; `PdfReaderLimits.MaxFilterChainLength`, 64,
  `limit.filter-chain`, `int.MaxValue` under `Unbounded`, a cross-reference or object stream it ends read as cut;
  Arlington's ties fall from 4,497 to 3,364. ADR 34 amended twice, the second time for the guard and `/Crypt`.
- **Reviewed** twice: 19 findings, 12 kept, then 12, 11 kept, all fixed.
- **Tests**: 144 new, 3,543 to 3,687; 55 mutants, 54 killed, the last differing only past about 2 GB, which no test can
  hold here; the patch's 316 lines covered, every branch taken.
- **Filed**: [#250], abbreviated filter names, under M02 with [#162]; [#251], a Flate decode allocating about three
  times its output, under M23.

## 2026-10-14 — Batch 11: the index's size, the first new guard ([#164], [#183])
- **The question.** [#164]: nothing bounded how many entries the index held: one-byte rows under two Flate filters
  claimed 268 million entries until the process ran out of memory, nothing reported. [#183]: a rebuild stopped in
  silence after two million headers, and a sound file whose table or chain a guard cut was rebuilt as damaged,
  `xref.rebuilt`. Measured, more: a classic table `MaxXRefSectionLength` cut lost its trailer and `/Encrypt`, opening an
  encrypted file as plain, and `MaxSubsectionEntries` and `MaxRepairObjects` did not bound what ADR 34 said.
- **Settled with the maintainer**, thirteen questions, each as recommended: a guard's cut is no damage, what lies past
  it reading as null, unindexed, until the caller lifts the property, nothing rebuilt for it, a rebuild damage forces
  keeping what the cut chain read, a chain left with no section read rebuilt as before (Q1, Q13);
  `PdfReaderLimits.MaxIndexEntries`, `limit.index-entries`, 8,388,607 by default, the most Annex C advises,
  `int.MaxValue` under `Unbounded`, counting distinct object numbers through one gate, `MaxSubsectionEntries` and
  `MaxRepairObjects` folded into it (Q2 to Q6); a full index reads a number it lacks as null, reported once, and under
  `ThrowOnLimit` a rebuild finishes, then throws (Q7, Q9); room made for a section's rows before reading them, bounded
  by what it holds (Q8); `xref.checked-in-part` once where the index filled, an object a guard hid unknown in every rule
  (Q10); a table `MaxXRefSectionLength` cuts keeps its trailer (Q11).
- **Done** in [#249]: `ObjectPresence.Unindexed`; the rebuild scans to the file's end, the newest definition winning;
  the chain ends at any cut a guard makes; the index makes room for a section's rows once.
  System.Security.Cryptography.Pkcs pinned to 8.0.2 after two advisories of 2026-10-14. ADR 34 amended.
- **Reviewed** twice: 27 findings, 25 kept, 2 refuted; then 20, all kept, all fixed.
- **Tests**: 104 new, 3,439 to 3,543; 80 mutants, 77 killed, one gone with the code it mutated, two equivalent; the
  patch's 278 lines covered, every branch taken but one the compiler adds.
- **Filed**: nothing. [#158] told its `MaxRepairObjects` item is paid, [#169] its first item on the reader's side.

## 2026-10-13 — Batch 10: the reader's public surface ([#190], [#212])
- **The question.** [#190]: `PdfDocument.Version` said 1.4 of a file that declares no version, `Open(Stream)` read a
  `MemoryStream` from its origin or its position depending on how it was built, and a disposed document kept answering;
  [#212]: the objects' public `ToString` wrote what the file wrote, raw and whole, and `PdfReal`'s rounded to six
  decimals. A critic found more: `Version` ignored the catalog's `/Version`, a stream not rewound opened as a damaged
  file, and a reused buffer after `Dispose` served another file's objects. Ten questions followed.
- **Settled with the maintainer**, each as recommended: after `Dispose`, every member but `Diagnostics` throws
  `ObjectDisposedException`, so does whatever reaches back from an object taken before, and the reader lets go of what
  it kept; `Version` is null when the header names no version, otherwise the header's or the catalog's later `/Version`,
  a header without one declaring none whatever the catalog says; a header's version is a digit, a period and a digit,
  then white space, a comment or the end of the file; `Open(Stream)` reads a seekable stream from its start, one that
  cannot seek from where it stands, only an exact `MemoryStream` in its buffer; names, dictionaries and streams describe
  themselves as messages quote them, a string as escaped C# text cut past 127 characters, a real as the shortest decimal
  that reads back, with a point; the reader stops being disposable.
- **Done** in [#248]: `Version` is `string?`, worked out once at opening; `file.header-version-invalid` judges `1.7abc`
  whole; `page-tree.mediabox-invalid` quotes each corner as the file wrote it. Docs: `reference/object-model.md`, new;
  `M03.md` says what an input that declares no version is written as.
- **Reviewed** once, over five lenses: 25 findings, each put to two refuters, 22 kept and fixed, 3 refuted — among them
  that a catalog `/Version` the model does not describe turns version-aware rules off, which is the decision.
- **Tests**: 126 new, 3,313 to 3,439; 52 mutants, 51 killed, one changing nothing a test can see, kept as a defense; the
  patch's 168 lines covered, every branch taken but two, partial before. 14 corpus versions change as decided, nothing
  else.
- **Filed**: [#241], the messages' "1 bytes", with batch 19; [#247], an allocation test's flake, with batch 12; [#240]
  under M03, a full rewrite keeping a catalog `/Version` lower than the header.

## 2026-10-04 — Batch 9: offsets past what a long holds, and where a trailer's finding goes ([#125], [#126])

- **The question.** [#125]: the header's offset was added to every offset the file gives unchecked, so with bytes before
  the header an offset near the largest long wrapped negative: loops and cuts went unsaid, sections and rows were
  misread, findings fell outside the file and `Validate` threw ([#167]'s). [#126]: a trailer value's finding was located
  at the first section's trailer, past the file's end when `startxref` named an offset past it.
- **Settled with the maintainer**, each as recommended: a message names an offset whose shift overflows exactly, on 64
  unsigned bits, while the records keep a position saturated at `long.MaxValue`, past the end of any file, and the
  offset as written beside it; a trailer finding is located at the newest trailer the reader merged — the first
  section's when the chain read it, otherwise the newest a rebuild found, otherwise the document; one test in the
  header's frame at every shift site, the validator's two copies and negative offsets included, a negative offset lying
  before the file's start; two neighbors paid, `xref.chain-loop`'s wording for an offset outside the file and
  `PdfDiagnostic.Position` documenting that the file's length designates its end.
- **Done**, in [#238]: every shift site, the validator's included, tests an offset before adding the header's; a cut
  outside the file is placed at the section that names it, and `limit.xref-section-count` names its offset; an offset
  the reader found is a position, even before the header. The corpus reaches none of it; its records are unchanged.
- **Reviewed.** One review, five lenses: 28 findings, each put to two refuters, 27 kept, 1 refuted; among them a
  regression of the batch's own, a section found before the header read as a negative offset that made a loop.
- **Tests**: 57 new, 3,256 to 3,313; 40 mutants of the defenses, 37 failing a test, 3 equivalent and kept as defenses.
- **Tracking.** Filed [#237] (a rebuild the object graph's walk triggers merges keys the walk has passed, so a first
  validation misses what a second finds), with [#128] in batch 13. Commented: [#167], [#171], [#154], [#188], [#197].

## 2026-10-04 — The design system on the site, the README and the package, outside any milestone ([#235])

- **The question.** Apply the AdCodicem design system, as AdCodicem.ValueObjects did, to the site, the README and the
  package icon; scope and choices settled with the maintainer one question at a time.
- **In the design system first**: the compact Pdf lockups the navbar's 34px calls for, and the AdCodicem lockups with
  their name outlined, for the footer.
- **Done**: the tokens, fonts, syntax palette and four color schemes, with theme and contrast toggles; the Pdf lockup
  and favicons; the documentation under `/docs`, behind a homepage whose example is frozen with each stable line and
  compiles against the current API, every former address redirected; a 404 page; a local search over the user
  documentation, the API reference in an index of its own; the README's banner; the package's icon, the Pdf tile.
- **Decided on a measurement**: the project documents are left out of the search index, which they would take from
  0.7 MB to 12.7 MB, fetched by every reader's first search.
- **Left**: the startup hook failed to install the SDK, the Ubuntu archive's index being stale ([#234]); fixed the same
  day: the hook refreshes the index and retries when the install fails.

## 2026-10-03 — Batch 8: what the parser read in silence ([#119], [#172])

- **The question.** [#119]: an array or a dictionary left open at the end of the data was read in silence; [#172]: so
  were an open string, stray hexadecimal bytes, a name's `#` that is no escape, and a repeated key, a later null keeping
  the earlier value.
- **Settled with the maintainer**, each as recommended: `syntax.truncated-object` for what the end of the data leaves
  open, once per cut, for the innermost construct, where it opens; the parser, told whether its buffer ends the data,
  reports the end only then, which removes a false report at the rebuild's 64 KB edge ([#49]'s) and a false guard cut; a
  key given again keeps its last value, a null given last removing it, every repeat reported, as the ADR index records;
  new codes `syntax.hex-string-invalid`, `syntax.name-escape-invalid` and `syntax.key-repeated`, `#00` staying the
  validator's; a new `syntax.*` code in a trailer or a cross-reference stream's dictionary makes it malformed; bounding
  a member at the next member's offset stays [#160]'s, the validator gaining no rule; four neighbors paid: no message
  formatted once the diagnostics are full, a syntax fault reported once however often it is reparsed, what precedes a
  guard's cut kept (ADR 34), and an `endobj` where a value or a key should be ending every open container.
- **Done**, in [#231]. **Tests**: 153 new, 3,103 to 3,256; of 39 mutants, 37 fail a test, 2 are equivalent.
- **Reviewed.** One review, five lenses: 33 findings, 29 kept whole, 3 in part, 1 refuted, and 2 from a completeness
  critic; fixed among them a regression. Found by mutation after it, and fixed: a stream whose `/Length` the file cannot
  hold silenced a later repeated key.
- **Tracking.** Filed [#229] (a catalog whose own load rebuilds the index is tested by neither search), with [#132] in
  batch 22, and [#230] (an object that lost its closing delimiter and its `endobj` takes the next one,
  `object.endobj-missing` unsaid), with [#174] in batch 16. Left: [#169]'s capacity-0 case. Commented: [#49].

## 2026-10-03 — Weekly previews and versioning, outside any milestone ([#227])

- **The question.** Apply AdCodicem.ValueObjects' preview and versioning pattern (its ADR-0009 and ADR-0010), each part
  justified by a measurement here, not copied. Measured: one preview per push, 20 of 47 with the inputs of the one
  before; numbers taken from the run; no attestation; 610 MB restored while holding `id-token: write`; a stable path,
  never run, that would push to `main` with `GITHUB_TOKEN`, which the ruleset refuses.
- **Settled with the maintainer**, each as recommended: `preview.yml` (`nuget`) and `release.yml` (`nuget-stable`, with
  a reviewer); weekly previews, and a push redeploying the site when nothing that ships changed; a breaking change
  releases a minor while the major is 0; a release App past the ruleset; scripts for several packages from now on; a
  compatibility island of a consumer application and the rolled-forward suite; `Build and unit tests`,
  `Integration tests`, `Conventional commits` and `workflows` as required checks; this issue to track it.
- **Done**: ADR 48 (one version, independent of .NET, `conventionalcommits`, the 0.x rule, Dependabot's lines, the
  island) and ADR 49 (weekly gated previews, publish/repair/none, the pack without credentials, attestation, the site),
  which supersedes ADR 30's preview track and amends ADR 31. Pack of `src/` only, every package attested; the release
  scripts, actionlint and shellcheck on every pull request; Dependabot with a week of cooldown and auto-merge by
  allow-list; `CLAUDE.md`: questions to the maintainer go through `AskUserQuestion`.
- **Reviewed** adversarially by a fresh agent: no defect failing CI, publishing a wrong version or leaking a credential.
- **Left to the maintainer**, before or right after the merge: the `preview.yml` Trusted Publishing policy (before), the
  `nuget-stable` environment and its reviewer, both environments limited to `main` ([#178]), the release App and its
  bypass ([#41]), the required checks ([#41], [#196]); then dispatch `preview.yml` once, check the first preview's
  attestation, and delete the old `release.yml` policy.

## 2026-10-03 — Batch 7: the generation a rebuilt or relocated entry records ([#118])

- **The question.** [#118]: the rebuild's scan recorded every object at generation 0, so a finding located `5 0` an
  object the file writes `5 1 obj`. Two more sites made a generation up: a relocation took the generation of whichever
  reference asked first, and a catalog found by its type went into the trailer as `N 0 R`.
- **Settled with the maintainer**, each as recommended: the scan, the relocation and the recovered `/Root` record the
  header's generation, or the entry's, which pays [#185]'s relocation bullet; the live index gives the entry's — the
  row's for a chain entry, the header's once rebuilt or relocated —, and only a row whose header contradicts it at the
  offset it gives, followed by a rebuild set off elsewhere, names an object two ways, which `xref.generation-mismatch`
  reports; the last definition of a number wins, under its own generation, which one a rebuild keeps staying [#189]'s;
  an in-use generation of 65,535 is kept; [#185] stays in batch 28, `object.redefined` unchanged, noted on [#189];
  [#158]'s `MaxRepairObjects` test is written with [#183] in batch 11.
- **Done**, in [#226]. In the corpus, 6 entries move and no finding, diagnostic or expectation. `lazy-reading.md` says
  which definition a rebuilt map keeps, and which rules name an object from the map, the row or the reference.
- **Reviewed.** One review, five lenses and a completeness critic: 26 findings, each put to a refuter, 17 kept, 9
  refuted. Among the fixes: the probe read a relocated header through 64 bytes only, so a longer one earned no
  `xref.generation-mismatch`; the object stream walk named a stream two ways, a regression of this batch.
- **Tests**: 31 new, 3,072 to 3,103; eight mutants, each failing a test.
- **Tracking.** No new debt. Commented: [#189] (a number reused under a new generation; a last header reading as null
  winning over a readable one), [#185] (its relocation parts paid or now false), [#183], [#128], [#175].

## 2026-10-03 — Batch 6: what the chain refers to while it is read ([#182], [#215], [#216])

- **The question.** [#182]: a cross-reference stream's `/W`, `/Size`, `/Index`, `/Filter`, `/DecodeParms` and `/Length`
  were resolved while the chain was read, and what that load rebuilt, corrected or cached was served as the file's
  index; with it [#215], integral reals read in silence where an integer is required, and [#216], `/W`'s bound of 8.
- **Settled with the maintainer**, each as recommended: while the chain is read nothing loads, a lookup with no side
  effect reading an object only where a section already read places it (its type-1 row, at the exact offset, under the
  same number and generation, within `MaxObjectLength`, not a stream); a value the rows need written as a reference is
  read through it and reported, a Warning, one it cannot read making the section malformed, `/Prev` and `/XRefStm`
  alike; a `/Length` it cannot read takes the data up to its `endstream`, checked once the chain is read;
  `file.trailer-value-wrong`, a new Warning, judges each section's trailer as written, `/Size` staying
  `file.size-wrong`'s; [#215] read as written and reported, `AsInteger` unchanged, a new Warning,
  `xref.object-stream-value-wrong`, for an object stream's `/N` and `/First`, ordinary streams' `/DecodeParms` a debt;
  [#216]: fields wider than 8 bytes read when their excess is zero, a nonzero excess refusing the row alone; a lookup a
  guard cuts is unresolved and reports nothing; the empty chain found a debt ([#218]), with [#132] in batch 22.
- **Done**, in [#225]; `xref.object-stream-value-wrong` takes an object stream's `/Length` too, which the Arlington walk
  never reaches. **Reviewed.** One review, five lenses and a completeness critic: 33 findings, 26 kept and fixed, 7
  refuted. **Tests**: 129 new, 2,943 to 3,072; eight mutants, each failing a test.
- **Tracking.** Filed: [#218], [#219] (ordinary streams' `/DecodeParms` untyped), [#220] (a self-indexed `/Length` past
  64 KB), [#221] (a reserved row type skipped, not read as null), [#222] (a classic section with no subsection), [#223]
  (five manifest entries naming structure their files lack), [#224] (a guard-cut `/Length` called null).

## 2026-10-02 — Batch 5: the numbers read from the file ([#157], [#186])

- **The question.** [#157]: a 19-digit integer wrapped to a value the file chose, a 309-digit real read as an infinity,
  and numbers were narrowed to `int` before their checks. [#186], from M01's review: six in ten reals below 1 read an
  ulp or more off, which M03's slice 1, whose rewrite must not move a value it read, cannot accept.
- **Settled with the maintainer**, each as recommended: the exact fast path, `mantissa / 10^k` when both are exact
  doubles, the framework's parse for the rest; an integer past a `long` reads as the nearest real, with no report,
  `-9223372036854775808` staying `long.MinValue`; a number beyond a double reads as null, reported as
  `syntax.number-out-of-range`, a Warning, an underflow unreported; object numbers 1 to 2,147,483,647 and generations 0
  to 65,535 are internal constants (ADR 34), `/W`'s bound of 8 a debt; a fault in a cross-reference stream's numbering
  makes the section malformed, one in a row refuses that row and reads on, the report left to [#210], free rows exempt;
  an object stream's header ends at a pair no member can have; `AsInteger`'s bound corrected, integral reals still
  admitted; [#158]'s number properties and `/W`'s hostile test paid, the benchmark committed before the change; [#212]
  commented, `DescribeValue` corrected here, the integral reals filed.
- **Done**, in [#217], the code's commit a `feat:`. A refused row stands alone, no older section's row serving the
  object; `reader-limits.md` lists three bounds that cannot be lifted. No manifest entry moves.
- **Reviewed.** One review, four lenses and a completeness critic: 34 findings, 31 kept and fixed, 3 refuted, among them
  a regression of this batch, a refused row letting an older section's row serve a superseded revision.
- **Tests**: 142 new, 2,801 to 2,943; every defense mutated, each mutant failing a test but one equivalent.
- **Tracking.** Filed under M02, paid in batch 6 with [#182]: [#215] (integral reals read in silence as integers) and
  [#216] (`/W`'s bound of 8, unclassified under ADR 34). Commented: [#158], [#202], [#210].

## 2026-10-02 — Batch 4: the budgets the index changes are measured against ([#193])

- **The question.** [#193], from M01's review: no test held M01's budget for a file of several hundred thousand objects,
  nor a time budget for every corpus document; none was stated, and no CI job set a timeout.
- **Settled with the maintainer**, each as recommended: 300,000 objects, through a classic table and a cross-reference
  stream, written by `TestPdfBuilder` with one page; the stream's rows stored by Flate, not compressed, since compressed
  they allocate 0.65 % more under CI's zlib-ng than under the sessions' zlib; `Open` from a `byte[]`, after a first
  opening, measured per thread; the measured figure plus 5 %; each measured `Open` also held to 10 s; 20 s for each
  operation on a corpus document; 15 minutes on `ci.yml`'s jobs, `release.yml`'s two test jobs and the documentation's
  deployment; a CTRF report of the remote corpus's acceptance tests, kept as an artifact; the journal's budget measured
  after a first reading, and M23's account of it corrected; the documentation's bytes per object rewritten as measured;
  [#212] placed in batch 10, with [#190].
- **Done**, in [#214], merged on 2026-10-02: each of five operations on a corpus document held to 20 s; the timeouts and
  the report in four workflows. At 300,000 objects, opening allocates 32.6 MB through the table and 45.2 MB through the
  stored stream; on GitHub's runners each operation stays at least six times under its 20 s.
- **Reviewed.** One review, four lenses, each finding put to a refuter: fixed among others a commit subject over
  commitlint's 100 characters and the journal's first assertion inside its measured span; 2 refuted.
- **Tests**: 2 new, 2,799 to 2,801; the corpus theories now time five operations, each budget failing without its
  defense.
- **Tracking.** Commented, with the measurements: [#180] (a valid table of a million objects opened from a path leaves
  55.9 MB pooled), [#181], [#164], [#62], [#37].

## 2026-10-01 — Batch 3: what a message quotes of the file ([#159])

- **The question.** [#159], from the threat model: messages quoted the file's names and keywords whole and unescaped,
  and numbers under the host's culture. A name of megabytes was copied into every report and kept for the document's
  life; a line feed, an escape sequence or a C1 control reached the host's logs as itself.
- **Settled with the maintainer**, each as recommended: a quote is written as a PDF writer writes a name (ISO 32000-1,
  7.3.5), keywords by the same rule; it is cut past 127 bytes, an internal constant, with ADR 34 amended to say so; the
  cut note gives the whole's length; a stream's length fault keeps what `/Length` held, not words about it; decoding
  stops at the first unknown filter; strings are never quoted; every number of `src/` is formatted with the invariant
  culture, held by a corpus test under a Persian culture; one helper in `AdCodicem.Pdf.IO`, which the validator shares;
  a key path keeps its first and last four steps; the public `ToString`s are left to a debt ([#212]).
- **Done**, in [#213], merged on 2026-10-02: `FileQuote`, a 64 MB name costing its 127-byte quote and no copy, behind
  every message that quotes a name; `filter.unsupported` stops the chain, "decoding stopped there". Each hostile shape
  is held to an allocation budget; no message of the 401 corpus documents changes under the invariant culture.
- **Reviewed.** One review, five lenses, each finding put to a refuter. Fixed: a caller's name past U+00FF cut and
  counted in characters. Refuted as this batch's: a non-name `/Filter` element skipped in silence ([#162], [#209]).
- **Tests**: 246 new, 2,553 to 2,799, 168 of them the corpus theory under fa-IR; each defense fails a test when removed.
  The loop over a chain's filters, rewritten, pays [#158]'s intermediate step cut at the bound.
- **Tracking.** Filed [#212] (the public `ToString`s of `PdfName`, `PdfDictionary`, `PdfStream` and `PdfString` raw and
  unbounded), which [#137] waits on. Commented: [#161], [#175], [#162].

## 2026-10-01 — Batch 2: the reader's codes and positions ([#187])

- **The question.** [#187], from M01's review: five situations raised under codes whose meaning does not cover them, a
  documented code nothing raised, and positions that are no offset in the file.
- **Settled with the maintainer**, each as recommended: a file with no `%PDF-` in its first 4,096 bytes is the new
  `header.missing`, a Repair at its first byte (-1 for an empty source), no longer `xref.rebuilt`; a section `/Prev` or
  `/XRefStm` names outside the file is one `xref.section-missing`, a `startxref` outside it the rebuild alone, and
  `xref.entry-out-of-range` an object's entry only, with no position; an offset outside the file is placed at what named
  it, the offset in the message, `xref.chain-cycle` adding the header's offset; a section that is there and cannot be
  read is the new `xref.section-unreadable`, a Warning at the section, its fault in the message, relocation left to
  [#188]; a family for object streams, `object-stream.member-moved` (Repair) and `object-stream.unreadable` (Warning),
  placed where the stream's data starts, as is a fault met inside a member, the stream, the object and the byte of
  decoded data in the message; each reported once, a misplaced member per stream and number, a stream's own fault per
  stream; `object.redefined` raised once per rebuild, as Information with no position.
- **Done**, in [#211]: `/N` and `/First` checked as `long` before any narrowing, an explicit `/N 0` an empty stream; a
  section a guard cut, and what the parser met at a guard's cut, are the guard's to report (ADR 34).
- **Reviewed.** One review, four lenses: 31 findings, 26 kept, 5 refuted. **Tests**: 49 new, 2,504 to 2,553.
- **Tracking.** Filed under M02: [#207] (a table the end of the file cuts before its trailer, read in silence), [#208]
  (the chain stops at an unreadable cross-reference stream whose `/Prev` is known), [#209] (`filter.unsupported` with no
  position), [#210] (a section read only in part, reported nowhere); [#137] waits on them. Commented: [#125], [#157],
  [#171]. M02's checklist ticks M01's review, merged with [#198].

## 2026-10-01 — Step 4's order, and its first batch: a reference to object 0 ([#117])

- **The question.** The maintainer asked for the next step to begin and every ambiguity to be put to them. Analysts read
  the 46 debts under M02, none stale; a critic moved [#187], [#159], [#193] and [#182] before what rests on them.
- **Settled with the maintainer**, each as recommended: the thirty-four debts filed since 2026-09-29 join the twelve
  already in step 4, interleaved by shared code and dependencies, the denial-of-service debts brought forward, in
  thirty-two batches; batches by code path, one pull request each, this session paying the first alone; a batch's design
  questions put when it starts, after measuring, not all 113 at once; a batch that can move what a remote document gives
  runs `Remote corpus` on its branch before it merges; [#158]'s tests written, as `Refs #158`, in the batch that changes
  their code, [#158] closing last; a defect found outside every issue reproduced, then filed as debt; for [#117], both
  of the validator's "no reference" sentinels replaced.
- **[#117].** `0 0 R` read as two integers and a stray `R`. It is now a reference to object 0, which heads the free list
  and is never in use (ISO 32000-1, 7.5.4), and reads as null; object 0 is held missing whatever the table says.
- **Reviewed.** One review, four lenses: fifteen findings, none refuted, coming to seven, among them a false
  `xref.object-stream-circular`. **Tests**: sixteen new, each failing when its defense is removed.
- **Tracking.** [#144] blocks slice 4 ([#60]); [#137] waits on every issue under M02. Filed under M02: [#199] (a false
  `filter.failed` after a step the guard cut), [#200] (object-stream members one byte apart, quadratic), [#201] (the
  dependency walk again for every stream), [#202] (a member the reader gives up on, reported by no rule).
- **Left**: the journal summarized after the merge, which found [#50]'s closing recorded nowhere and M23 still planning
  it ([#205], under M23). Filed [#204], under no milestone: the remote fetcher ignores `Retry-After`, logs no failed
  attempt and caches nothing between runs, a cache being the maintainer's call under ADR 32.

## 2026-10-01 — M01's review after the fact ([#136])

- **What it is.** The adversarial review ADR 46 asks of every milestone, run on M01 after the fact, under M02, by a
  session that worked on none of it. The report is [`docs/reviews/M01.md`](reviews/M01.md).
- **Counts.** Pass 1, blind, gave 107 candidates; pass 2 dropped 37 and merged the rest into 20; refutation refuted
  none, and two splits and one finding after the triage made 23: 9 fixed here, 11 filed under M02 in nine issues, 2
  under later milestones, 1 under none, none put to the maintainer.
- **Fixed in the review's pull request**: one public type per file (R-08); analysis back at `latest-recommended` (R-09);
  the core's `InternalsVisibleTo` grant to the HTML assemblies removed (ADR 36, R-10); the tests M01 lacked (R-16); the
  documents brought in line (R-14, R-18 to R-20); `docs.yml`'s checkout drops its token beside `pages: write` (R-21).
- **Filed under M02**, which now waits on them: [#185] (a reference's generation compared with nothing), [#186] (reals
  not read as the nearest `double`; it blocks M03's slice 1), [#187] (codes outside their meaning), [#188] (a relocated
  section landing on one already read), [#189] (a rebuild keeping an older direct definition), [#190] (`PdfDocument`'s
  version, stream position and behavior after `Dispose`), [#192] (LZW decoding allocating per code), [#193] (no budget
  for a large index or a full read), [#197] (the nearby search near the file's start).
- **Filed elsewhere**: [#191] under M03, before [#35] records the API baseline; [#194] (the fuzzing's repeated seeds)
  under M23; [#195] (unhashed Python pins) under none; [#196] (Dependabot's auto-merge fails open), outside the extent
  and not counted, under none at the maintainer's choice. The threat model's gaps name every issue the review filed but
  [#186] and [#187], which are no defense.
- **Decided by the maintainer**: the triage as proposed; [#186] and [#192] under M02 rather than M03 and M23; `M01.md`'s
  first acceptance row aligned with the manifest's floor rather than the test tightened.

## 2026-10-01 — The threat model's first version ([#135])

- **What it is.** `docs/threat-model.md`: assets, attackers and trust boundaries; shared defenses; a section for each
  surface the reader and the validator open, each defense naming where it lives, the test that fails if it goes and
  whether the fuzzing reaches it; the supply chain; the twenty-nine surfaces still to come; what is out of scope.
- **How it was checked.** Every gap suspected was reproduced against the Release build, or traced in the code, and
  compared with the issues; what survived went into thirty issues, none fixed here, as #135 asks.
- **What it found**, the worst first. Few-hundred-byte files making the reader hold gigabytes: [#166], [#164], [#165],
  [#170], [#160]. Work beyond the file: [#155], [#181], [#168]. Wrong answers: encryption lost on a rebuild ([#154]),
  numbers that wrap ([#157]), a header found inside stream data ([#171]), filter parameters decoded wrong ([#162]), a
  guard's report lost once the diagnostics are full ([#169]). Untyped exceptions ([#167]). Tests weaker than their names
  and fuzzing that reaches no guard ([#158], [#176]). Supply chain: release jobs building with publish rights ([#177]),
  nothing tying publishing to `main` ([#178]), a dependency-free core held by review alone ([#179]).
- **Fixed in passing**: four internal constants give their ADR 34 reason where they are declared; `SECURITY.md` no
  longer calls the dependency versions locked ([#43] is open); two documents corrected.
- **Decided by the maintainer**: the reader's and the validator's debts go under M02, not M23; `MaxDepth` and
  `MaxNestedLoads` become guards, since a valid file can exceed both ([#163]). Proposed and accepted: the fuzzing gaps
  under M23, beside its coverage-guided fuzzing ([#176]); the pooled buffers under M16, where decryption brings secrets
  into them ([#180]); the three supply-chain issues under no milestone.
- **Comments**: on [#37], a cached object weighs about thirty times its syntax; on [#53], a length between
  `Array.MaxLength` and `int.MaxValue` throws an `OutOfMemoryException`.

## Earlier, in brief

The detail is in git and in the pull requests; what still matters is in the records and in this file.

- **2026-09-12 and 13 — foundations and M01.** Nineteen decisions (now ADRs); M01 in seven slices; English throughout;
  acceptance on real documents, expectations from independent tools, never from our reader; two test levels, the second
  running qpdf in a container; a Docusaurus site; warnings as errors. Milestones renumbered since (`docs/roadmap.md`).
- **2026-09-14 — M01 closed.** Fuzzing found a process-killing recursion; relocation became three counted attempts.
- **2026-09-15 and 16 — publishing.** Previews on every merge, stable releases by hand (ADR 30); `v0.1.0` the baseline.
- **2026-09-19 — first packages and the supply chain.** The first previews reach nuget.org through trusted publishing.
- **2026-09-22 — the site.** Repaired, each page checked; versioned docs (ADR 31); a ruleset on `main`.
- **2026-09-24 — the corpus from public sources.** Rules on names relaxed with the maintainer; a remote corpus for what
  may be used but not redistributed, or over 2 MB (ADR 32); one manifest. T21, T23 and T24 found.
- **2026-09-25 — more corpus, and fuzzing.** The OPF format-corpus screened; the iPRES 2017 set (ADR 33); nightly
  fuzzing from one document per reader structure plus a rotating share. T25 to T27 found.
- **2026-09-26 — T21 and T23.** A too-small window no longer leaves reports behind. T29 fixed; T30, T31 found.
- **2026-09-26 — the reader's guards, validation's first rule, and three reader debts.** ADR 34 and invariant 12: every
  valid PDF is readable, the five guards are `PdfReaderLimits` a caller may raise, each under its own `limit.*` code;
  ADR 35: measured unsafe code; ADR 36: validation in the core, `PdfValidator`, `file.eof-missing`; previews carry no
  guarantee (ADR 30); a manifest JSON schema; CodeQL left to GitHub's default setup. T31, T32, T25: a filter's 256 MB
  bound, a lost Flate tail and an undefined LZW code reported; a section `/Prev` misses found within 512 bytes.
- **2026-09-26 and 27 — the roadmap revised from a feature survey.** 32 milestones, M00 to M31, numbered in working
  order, the case file before the HTML engine; ADRs 37 to 44; 173 open points settled, sixteen by the maintainer's
  decisions D1 to D13, American spelling among them (ADR 20, amended); `Comparison benchmarks`' first run left open.
- **2026-09-27 — T27, and M02's second slice.** A reference to an object the file lacks reads as null, silently; `/Prev`
  and `/XRefStm` are direct integers only. Slice 2 ([#58]): twenty `file.*` and `xref.*` rules held to qpdf. ADR 45, the
  maintainer's: an error says the reader cannot vouch it reads the file as written, a warning that it read it as
  evidently meant; no `Critical` before M05 ([#109]); left silent: [#107], [#108] (M23), [#111].
- **2026-09-27 — tracking on GitHub, and a disclaimer.** `docs/roadmap.md` stays the reference, `Tracking` mirroring it
  as milestones, never dated; slices become `slice` issues when a milestone starts, debts `debt` issues ([#34] to [#56])
  and wanted documents `help wanted` ones, which `stale.yml` spares; open questions discussions. At the maintainer's
  request, a `Disclaimer` in the README and on the site; the roadmap called an intention.
- **2026-09-28 — the project's coverage, and Codecov's rules.** Settled with the maintainer: the project may lose half a
  point at most, each patch 95 %, `tests/` unmeasured; code goes only when no input can reach it, never because no
  corpus file does; a defensive branch stays; a public member nothing calls is asked about.
- **2026-09-28 — four reader fixes on `main`, beside slice 3.** An object read once whatever generation names it;
  `syntax.depth-exceeded`; decoded object streams kept to 32 MB in all (T33, [#50]); a misplaced member found by lookup.
- **2026-09-28 — M02 slice 3: the object, page tree and Arlington rules.** Settled after measuring: one finding per
  fault, hand-written over generated rules; missing references and page-tree faults warnings, a loop an error, a page
  left out information; qpdf's page count. Arlington rules generated, MIT kept (ADR 44, amended), overridden where
  ISO 32000-1 is looser; a key newer than the file's version to [#123]. Filed [#117] to [#120], [#121] (M23).
- **2026-09-29 — slice 3 merged, and the rest of `src/` covered.** The maintainer's coverage rule: 100 % of each patch
  the aim, 95 % the floor, every non-private member covered, no private member or compiler branch tested for its own
  sake. Filed [#125], [#126], [#128], [#129].
- **2026-09-29 — what remains of M02, and how work waits and is reviewed.** Settled in M02's review with the maintainer
  ([#133]): every issue under M02 paid in it, [#123] moved to M20, the Arlington overrides confirmed (ADR 44); [#55]
  with [#120], [#56], ten debts, then slices 4 to 6, a pull request per batch; the two [#47] documents skip only the
  laziness test; `QpdfRefereeTests` counts damaged trees' pages too; an issue's body declares what it waits on, which
  `Tracking` mirrors; a `help wanted` issue goes under the first milestone it unblocks that has not started. ADR 46:
  every milestone ends with an adversarial review by a fresh session, its last slice ([#137] for M02).
- **2026-09-29 — a stream's length past the window ([#55]), said as the file wrote it ([#120]).** Merged with [#140] on
  2026-09-30. A wrong `/Length` reads to the first `endstream`, within bounds no read changes, as the maintainer settled
  once reviews found order-dependent lengths; no guard (ADR 34); a header with a comment between its tokens not taken
  (maintainer, 2026-09-30), taken since batch 19 ([#261]). Order-dependent crafted files: [#138] (M23).
- **2026-09-30 — a damaged Flate stream keeps what it decoded ([#56], T40).** The maintainer settled: data that faults
  is read again after the fault only, whole when only the checksum disagrees; a managed inflater and smaller reads
  turned down; a new warning, `filter.checksum-mismatch`; corrupt data stays `filter.failed`; no new bound (ADR 34).
  Merged with [#147]. Filed [#141] to [#146].
- **2026-09-30 — the user documentation along Diátaxis ([#148], ADR 47).** Each choice put to the maintainer: four
  sections, one mode per page; a tutorial's code a tested sample; the rules table in the reference, versioned; the API
  under `reference/api`, old addresses redirected. Filed [#149]: `Open(Stream)` copies a seekable stream into memory.

[#34]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/34
[#35]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/35
[#37]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/37
[#41]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/41
[#43]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/43
[#47]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/47
[#49]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/49
[#50]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/50
[#52]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/52
[#53]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/53
[#55]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/55
[#56]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/56
[#58]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/58
[#60]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/60
[#61]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/61
[#62]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/62
[#107]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/107
[#108]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/108
[#109]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/109
[#111]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/111
[#117]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/117
[#118]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/118
[#119]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/119
[#120]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/120
[#121]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/121
[#123]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/123
[#125]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/125
[#126]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/126
[#128]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/128
[#129]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/129
[#132]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/132
[#133]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/133
[#135]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/135
[#136]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/136
[#137]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/137
[#138]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/138
[#140]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/140
[#141]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/141
[#144]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/144
[#146]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/146
[#147]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/147
[#148]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/148
[#154]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/154
[#155]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/155
[#156]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/156
[#157]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/157
[#158]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/158
[#159]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/159
[#160]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/160
[#161]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/161
[#162]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/162
[#163]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/163
[#164]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/164
[#165]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/165
[#166]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/166
[#167]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/167
[#168]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/168
[#169]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/169
[#170]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/170
[#171]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/171
[#172]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/172
[#174]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/174
[#175]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/175
[#176]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/176
[#177]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/177
[#178]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/178
[#179]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/179
[#180]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/180
[#181]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/181
[#182]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/182
[#183]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/183
[#185]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/185
[#186]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/186
[#187]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/187
[#188]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/188
[#189]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/189
[#190]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/190
[#191]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/191
[#192]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/192
[#193]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/193
[#194]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/194
[#195]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/195
[#196]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/196
[#197]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/197
[#198]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/198
[#199]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/199
[#200]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/200
[#201]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/201
[#202]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/202
[#204]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/204
[#205]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/205
[#207]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/207
[#208]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/208
[#209]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/209
[#210]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/210
[#212]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/212
[#213]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/213
[#214]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/214
[#215]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/215
[#216]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/216
[#217]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/217
[#218]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/218
[#219]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/219
[#220]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/220
[#221]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/221
[#222]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/222
[#223]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/223
[#224]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/224
[#225]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/225
[#226]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/226
[#227]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/227
[#229]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/229
[#230]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/230
[#231]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/231
[#234]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/234
[#235]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/235
[#237]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/237
[#240]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/240
[#241]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/241
[#247]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/247
[#250]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/250
[#251]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/251
[#253]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/253
[#254]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/254
[#255]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/255
[#256]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/256
[#257]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/257
[#258]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/258
[#259]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/259
[#260]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/260
[#261]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/261
[#262]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/262
[#263]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/263
[#264]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/264
[#265]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/265
[#273]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/273
[#274]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/274
[#275]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/275
[#276]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/276
[#277]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/277
[#278]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/278
[#279]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/279
[#280]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/280
[#281]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/281
[#282]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/282
[#283]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/283
[#287]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/287
[#288]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/288
[#289]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/289
[#290]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/290
[#291]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/291
[#292]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/292
[#294]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/294
[#295]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/295
[#296]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/296
[#297]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/297
[#305]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/305
[#306]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/306
[#307]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/307
[#308]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/308
[#309]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/309
[#310]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/310
[#311]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/311
[#312]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/312
[#313]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/313
[#314]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/314
[#315]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/315
[#317]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/317
[#318]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/318
[#320]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/320
[#321]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/321
[#322]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/322
[#323]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/323
[#324]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/324
[#325]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/325
[#326]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/326
[#327]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/327
[#328]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/328
[#329]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/329
[#330]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/330
[#331]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/331
[#332]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/332
[#333]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/333
[#336]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/336
[#342]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/342
[#343]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/343
[#344]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/344
[#345]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/345
[#348]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/348
[#349]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/349
[#350]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/350
[#351]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/351
[#352]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/352
[#353]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/353
[#354]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/354
[#355]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/355
[#356]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/356
[#357]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/357
[#358]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/358
[#359]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/359
[#360]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/360
[#361]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/361
[#362]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/362
[#363]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/363
[#365]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/365
[#366]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/366
[#367]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/367
[#368]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/368
[#369]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/369
[#370]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/370
[#371]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/371
[#372]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/372
[#373]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/373
[#374]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/374
[#375]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/375
[#376]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/376
[#377]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/377
[#378]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/378
[#379]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/379
[#380]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/380
[#381]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/381
[#382]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/382
[#384]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/384
[#385]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/385
[#386]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/386
[#387]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/387
[#388]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/388
[#389]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/389
[#390]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/390
[#391]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/391
[#392]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/392
[#393]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/393
[#394]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/394
[#395]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/395
[#396]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/396
[#397]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/397
[#398]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/398
[#399]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/399
[#400]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/400
[#401]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/401
[#402]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/402
[#403]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/403
[#404]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/404
[#405]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/405
[#406]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/406
[#407]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/407
[#409]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/409
[#410]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/410
[#411]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/411
[#412]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/412
[#413]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/413
[#414]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/414
[#415]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/415
[#416]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/416
[#419]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/419
[#420]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/420
[#421]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/421
[#423]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/423
[#425]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/425
[#426]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/426
[#427]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/427
[#428]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/428
[#429]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/429
[#430]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/430
[#431]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/431
[#432]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/432
[#433]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/433
[#434]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/434
[#435]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/435
[#293]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/293
[#436]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/436
[#437]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/437
[#438]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/438
[#439]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/439
[#440]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/440
[#449]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/449
[#450]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/450
[#451]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/451
[#452]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/452
[#453]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/453
[#454]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/454
[#455]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/455
[#456]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/456
[#457]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/457
[#173]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/173
[#458]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/458
[#459]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/459
[#462]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/462
[#463]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/463
[#464]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/464
[#466]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/466
[#467]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/467
[#468]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/468
[#469]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/469
[#470]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/470
[#471]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/471
[#472]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/472
[#473]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/473
[#474]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/474
[#475]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/475
[#476]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/476
[#479]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/479
[#480]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/480
[#482]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/482
[#483]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/483
[#481]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/481
[#484]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/484
[#491]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/491
[#422]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/422
[#424]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/424
[#446]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/446
[#503]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/503
[#504]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/504
[#505]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/505
[#506]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/506
[#507]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/507
[#508]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/508
[#509]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/509
[#510]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/510
[#514]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/514
[#516]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/516
[#517]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/517
[#531]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/531
[#532]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/532
[#533]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/533
[#534]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/534
[#540]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/540
[#518]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/518
[#525]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/525
[#526]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/526
[#527]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/527
[#511]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/511
[#512]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/512
[#513]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/513
[#522]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/522
[#523]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/523
[#524]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/524
[#520]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/520
[#550]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/550
[#552]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/552
[#553]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/553
[#554]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/554
[#555]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/555
[#544]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/544
[#545]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/545
[#546]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/546
[#537]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/537
[#538]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/538
[#539]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/539
[#557]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/557
[#558]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/558
[#559]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/559
[#543]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/543
[#561]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/561
[#547]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/547
[#548]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/548
[#565]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/565
[#563]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/563
[#566]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/566
[#567]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/567
[#568]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/568
[#569]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/569
[#570]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/570
[#571]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/571
[#572]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/572
[#574]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/574
[#575]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/575
[#576]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/576
[#577]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/577
[#578]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/578
[#586]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/586
[#587]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/587
[#588]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/588
[#589]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/589
[#591]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/591
[#593]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/593
[#594]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/594
[#595]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/595
[#39]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/39
[#65]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/65
[#598]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/598
[#599]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/599
[#609]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/609
[#610]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/610
[#611]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/611
[#612]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/612
[#600]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/600
[#601]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/601
[#613]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/613
[#619]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/619
[#645]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/645
[#618]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/618
[#614]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/614
[#615]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/615
[#616]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/616
[#623]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/623
[#622]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/622
[#603]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/603
[#36]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/36
[#617]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/617
[#607]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/607
[#620]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/620
[#621]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/621
[#625]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/625
[#626]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/626
[#627]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/627
[#628]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/628
[#634]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/634
[#636]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/636
[#632]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/632
[#638]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/638
[#605]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/605
[#630]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/630
[#602]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/602
[#635]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/635
[#639]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/639
[#604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/604
[#643]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/643
[#606]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/606
[#647]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/647
[#648]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/648
[#608]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/608
[#654]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/654
[#652]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/652
[#653]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/653
[#662]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/662
[#658]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/658
[#659]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/659
[#660]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/660
[#656]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/656
[#665]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/665
[#666]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/666
[#667]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/667
[#675]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/675
[#676]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/676
[#677]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/677
[#668]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/668
[#669]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/669
[#670]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/670
[#671]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/671
[#672]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/672
[#678]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/678
[#681]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/681
[#683]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/683
[#684]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/684
[#685]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/685
[#686]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/686
[#687]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/687
[#688]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/688
[#689]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/689
[#690]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/690
[#691]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/691
[#692]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/692
[#693]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/693
[#674]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/674
[#694]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/694
[#695]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/695
[#696]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/696
[#697]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/697
[#698]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/698
[#699]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/699
[#700]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/700
[#701]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/701
[#702]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/702
[#703]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/703
[#704]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/704
[#705]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/705
[#706]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/706
[#708]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/708
[#710]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/710
[#718]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/718
[#720]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/720
[#713]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/713
[#714]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/714
[#715]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/715
[#716]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/716
[#717]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/717
[#723]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/723

[#721]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/721
[#712]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/712
[#724]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/724
[#725]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/725
[#728]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/728
[#729]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/729
[#740]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/740
[#741]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/741
[#738]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/738
[#736]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/736
[#746]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/746
[#744]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/744
[#749]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/749
[#750]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/750
[#734]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/734
[#752]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/752
[#757]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/757
[#758]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/758
[#759]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/759
[#760]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/760
[#761]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/761
[#762]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/762
[#763]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/763
[#767]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/767
[#765]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/765
[#768]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/768
[#771]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/771
[#772]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/772
[#773]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/773
[#777]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/777
[#783]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/783
[#775]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/775
[#776]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/776
[#766]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/766
[#769]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/769
[#770]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/770
[#774]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/774
[#778]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/778
[#779]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/779
[#780]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/780
[#781]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/781
[#782]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/782
[#784]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/784
[#142]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/142
[#143]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/143
[#786]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/786
[#787]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/787
[#788]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/788
[#789]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/789
[#790]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/790
[#791]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/791
[#792]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/792
[#793]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/793
[#66]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/66
[#795]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/795
[#796]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/796
[#797]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/797
[#799]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/799
[#802]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/802
[#803]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/803
[#806]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/806
[#807]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/807
[#809]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/809
[#810]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/810
[#811]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/811
[#814]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/814
[#815]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/815
[#993]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/993
[#931]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/931
[#996]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/996
[#880]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/880
[#891]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/891
[#963]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/963
[#973]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/973
[#974]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/974
[#948]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/948
[#893]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/893
[#940]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/940
[#892]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/892
[#881]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/881
[#882]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/882
[#883]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/883
[#903]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/903
[#886]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/886
[#887]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/887
[#956]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/956
[#957]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/957
[#958]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/958
[#959]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/959
[#890]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/890
[#897]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/897
[#901]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/901
[#904]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/904
[#884]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/884
[#935]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/935
[#923]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/923
[#888]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/888
[#921]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/921
[#939]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/939
[#944]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/944
[#977]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/977
[#972]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/972
[#976]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/976
[#983]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/983
[#1010]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1010
[#1011]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1011
[#1012]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1012
[#951]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/951
[#885]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/885
[#929]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/929
[#930]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/930
[#936]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/936
[#937]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/937
[#914]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/914
[#915]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/915
[#889]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/889
[#925]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/925
[#928]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/928
[#918]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/918
[#919]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/919
[#926]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/926
[#933]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/933
[#934]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/934
[#945]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/945
[#952]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/952
[#962]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/962
[#966]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/966
[#967]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/967
[#1001]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1001
[#1002]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1002
[#1003]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1003
[#1013]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1013
[#947]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/947
[#984]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/984
[#985]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/985
[#989]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/989
[#965]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/965
[#969]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/969
[#1014]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1014
[#895]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/895
[#1000]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1000
[#932]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/932
[#1004]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1004
[#1005]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1005
[#1019]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1019
[#1020]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1020

[#1007]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1007
[#1008]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1008
[#1009]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1009
[#1017]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1017
[#1022]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1022
[#1023]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1023
[#1025]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1025
[#1026]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1026
[#1027]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1027
[#1029]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1029
[#1030]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1030
[#1031]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1031
[#1032]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1032
[#1033]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1033
[#1034]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1034
[#1035]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1035
[#1036]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036
[#1037]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1037
[#1038]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1038
[#1040]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1040
[#1041]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1041
[#1042]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1042
[#1043]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1043
[#1044]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1044
[#1045]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1045
[#1046]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1046
[#1047]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1047
[#1048]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1048
[#1049]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1049
[#1050]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1050
[#1051]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1051
[#1052]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1052
[#1053]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1053
[#1054]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1054
[#1055]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1055
[#1056]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1056
[#1057]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1057
[#1058]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1058
[#1059]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1059
[#1060]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1060
[#1061]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1061
[#1062]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1062
[#992]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/992
[#1021]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1021
[#1063]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1063
[#950]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/950
[#1064]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1064
[#1066]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1066
[#1067]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1067
[#1068]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1068
[#1069]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1069
[#1070]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1070
[#1071]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1071
[#1072]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1072
[#1073]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1073
[#1074]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1074
[#1075]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1075
[#1076]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1076
[#1078]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1078
[#1079]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1079
[#1080]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1080
[#1081]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1081
[#1082]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1082
[#1083]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1083
[#1084]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1084
[#1085]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1085
[#1086]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1086
[#1088]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1088
[#1089]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1089
[#1090]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1090
[#1092]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1092
[#1093]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1093
[#1094]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1094
[#1095]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1095
[#1096]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1096
[#1097]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1097
[#1098]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1098
[#1099]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1099
[#1100]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1100
[#1101]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1101
[#1102]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1102
[#1103]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1103
[#1104]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1104
[#1105]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1105
[#1106]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1106
[#1107]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1107
[#1108]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1108
[#1110]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1110
[#1111]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1111
[#1112]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1112
[#1113]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1113
[#1114]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1114
[#1115]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1115
[#1116]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1116
[#1117]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1117
[#1118]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1118
[#1119]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1119
[#1120]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1120
[#1121]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1121
[#1122]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1122
[#1123]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1123
[#1126]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1126
[#1139]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1139
[#1140]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1140
[#1125]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1125
[#1129]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1129
[#1135]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1135
[#1136]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1136
[#1137]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1137
[#1141]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1141
[#1143]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1143
[#1145]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1145
[#1147]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1147
[#1148]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1148
[#1150]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1150
[#1151]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1151
[#1154]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1154
[#1155]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1155
[#1161]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1161
[#1162]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1162
[#1165]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1165
[#1166]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1166
[#1168]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1168
[#1170]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1170
[#1171]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1171
[#1173]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1173
[#1174]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1174
[#1175]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1175
[#1176]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1176
[#1181]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1181
[#1182]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1182
[#1183]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1183
[#1134]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1134
[#1177]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1177
[#1179]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1179
[#1180]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1180
[#1185]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1185
[#1186]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1186
[#1189]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1189
[#1193]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1193
[#1196]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1196
[#1178]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1178
[#1187]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1187
[#1188]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1188
[#1194]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1194
[#1195]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1195
[#1197]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1197
[#1199]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1199
[#1200]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1200
[#1198]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1198
[#1192]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1192
[#1130]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1130
[#1202]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1202
[#1207]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1207
[#1208]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1208
[#1209]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1209
[#1210]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1210
[#1214]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1214
[#1215]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1215
[#1216]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1216
[#1217]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1217
[#1221]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1221
[#1213]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1213
[#1223]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1223
[#1224]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1224
[#1225]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1225
[#1226]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1226
[#1227]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1227
[#1231]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1231
[#1232]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1232
[#1233]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1233
[#1236]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1236
[#1237]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1237
[#1240]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1240
[#1241]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1241
[#1242]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1242
[#1248]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1248
[#1254]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1254
[#1255]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1255
[#1256]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1256
[#1257]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1257
[#1259]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1259
[#1262]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1262
[#1265]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1265
[#1266]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1266
[#1243]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1243
[#1244]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1244
[#1245]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1245
[#1246]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1246
[#1249]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1249
[#1250]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1250
[#1267]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1267
[#1269]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1269
[#1272]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1272
[#1277]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1277
[#1278]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1278
[#1279]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1279
[#1247]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1247
[#1251]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1251
[#1284]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1284
[#1285]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1285
[#1286]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1286
[#1288]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1288
[#1289]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1289
[#1292]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1292
[#1293]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1293
[#1252]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1252
[#1296]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1296
[#1297]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1297
[#1298]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1298
[#1299]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1299
[#1300]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1300
[#1301]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1301
[#1302]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1302
[#1303]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1303
[#63]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/63
[#69]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/69
[#70]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/70
[#72]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/72
[#81]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/81
[#88]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/88
[#89]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/89
[#1294]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1294
[#1304]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1304
[#1306]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1306
[#1295]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1295
[#1309]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1309
[#54]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/54
[#1311]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1311
[#1328]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1328
[#1329]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1329
[#1332]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1332
[#1337]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1337
[#1339]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1339
[#1342]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1342
[#1345]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1345
[#1347]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1347
[#1349]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1349
[#1351]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1351
[#1354]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1354
[#1358]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1358
[#1360]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1360
[#1363]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1363
[#1372]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1372
[#1373]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1373
[#71]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/71
[#82]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/82
[#83]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/83
[#84]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/84
[#1334]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1334
[#1335]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1335
[#1361]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1361
[#1374]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1374
[#1375]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1375
[#1377]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1377
[#1383]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1383
[#1384]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1384
[#1385]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1385
[#1386]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1386
[#1387]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1387
[#1388]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1388
[#1389]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1389
[#1390]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1390
[#1391]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1391
[#1327]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1327
[#1394]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1394
[#1411]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1411
[#1413]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1413
[#1414]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1414
[#1408]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1408
[#1409]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1409
[#1422]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1422
[#1423]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1423
[#1424]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1424
[#1425]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1425
[#1426]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1426
[#1427]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1427
[#1428]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1428
[#1430]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1430
[#1432]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1432
[#1433]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1433
[#1434]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1434
[#1435]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1435
[#1436]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1436
[#1437]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1437
[#1438]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1438
[#1439]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1439
[#1440]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1440
[#1441]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1441
[#1442]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1442
[#1443]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1443
[#1444]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1444
[#1445]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1445
[#1448]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1448
[#1451]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1451
[#1460]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1460
[#1465]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1465
[#1466]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1466
[#1471]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1471
[#1473]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1473
[#73]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/73
[#1446]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1446
[#1450]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1450
[#1486]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1486
[#1492]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1492
[#1493]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1493
[#1499]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1499
[#1517]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1517
[#1519]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1519
[#1521]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1521
[#1522]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1522
[#1537]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1537
[#1538]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1538
[#1539]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1539
[#1520]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1520
[#1523]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1523
[#1535]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1535
[#1536]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1536
[#1543]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1543
[#1524]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1524
[#1540]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1540
[#1544]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1544
[#1525]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1525
[#1541]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1541
[#1542]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1542
[#1559]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1559
[#1576]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1576
[#1579]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1579
[#1572]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1572
[#1575]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1575
[#1581]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1581
[#1584]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1584
[#1595]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1595
[#1605]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1605
[#1606]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1606
[#1609]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1609
[#1545]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1545
[#1547]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1547
[#1585]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1585
[#1586]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1586
[#1602]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1602
[#1611]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1611
[#1612]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1612
[#1613]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1613
[#1621]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1621
[#1622]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1622
[#1623]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1623
[#1624]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1624
[#1562]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1562
[#1563]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1563
[#1570]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1570
[#1571]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1571
[#1577]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1577
[#1546]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1546
[#1500]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1500
[#1502]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1502
[#1509]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1509
[#1494]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1494
[#1503]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1503
[#1496]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1496
[#1479]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1479
[#1495]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1495
[#1488]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1488
[#1498]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1498
[#1529]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1529
[#1596]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1596
[#1600]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1600
[#1601]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1601
[#1604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1604
[#1628]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1628
[#1629]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1629
[#1630]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1630
[#1631]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1631
[#1632]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1632
[#1634]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1634
[#1636]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1636
[#1637]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1637
