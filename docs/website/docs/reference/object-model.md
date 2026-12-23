---
title: Object model
description: The PDF objects a document hands out, the value each holds, and what each says of itself through ToString.
---

# Object model

The types of `AdCodicem.Pdf.Objects` that a document hands out, through `GetObject`, `Trailer`, `Catalog`, `Info` and the
references they hold, and how a document records a change to them. Every one derives from `PdfObject`, a `closed` class
([ADR 58](/project/adr/pdfobject-is-closed)): these ten types are all there are, so a `switch` over a `PdfObject` that
names each is exhaustive, with no `_` arm and no warning. How a document reads them only when asked is explained in
[Lazy reading](../concepts/lazy-reading.md); their members are in the [API reference](api/AdCodicem.Pdf.Objects.md).

## The types

| Type | What it holds | Its value | `ToString()` |
|---|---|---|---|
| `PdfNull` | The null object, and what a reference to an object the file lacks resolves to | — | `null` |
| `PdfBoolean` | `true` or `false` | `Value` | `true`, `false` |
| `PdfInteger` | A whole number within a `long`; one a file writes past it is read as a `PdfReal` | `Value` | Its digits: `-17` |
| `PdfReal` | A real number, as the `double` nearest to what the file wrote | `Value` | The shortest decimal that reads back to `Value`, with a decimal point: `0.0000001`, `4.0` |
| `PdfName` | A name, such as `/Type` | `Value`, without its solidus | The name as a writer writes it: `/Pa#0Age` |
| `PdfString` | A string's bytes, text or binary | `Bytes`; `ToText()` for its text | Its text between double quotes, escaped: `"Annual report"` |
| `PdfArray` | An ordered list of objects | Its items, by index | `[array of 3]` |
| `PdfDictionary` | Entries, each keyed by a name | Its entries, by key | `<</Type /Page ... 5 entries>>`, or `<<dictionary of 5>>` when its `/Type` is no name |
| `PdfStream` | A dictionary and its encoded data, which a stream read from a document [reads each time it is asked for](#a-streams-data) | `Dictionary`, `GetRawBytes()`; `Decode()` for the decoded data | `<</Image stream of 4096 bytes>>`, by its `/Subtype`, else its `/Type` |
| `PdfReference` | A reference to an object, such as `12 0 R` | `Id`; `Resolve()` for the object | `12 0 R` |

## What `ToString()` gives

`ToString()` describes an object for a debugger, a log line or a test's failure message: on one line, in printable
ASCII, whatever the file wrote, and bounded however long what it describes — fewer than 500 characters for a name, a
dictionary or a stream, about 810 at most for a string, 327 for a real. A name holding a line feed or an escape
sequence reaches no terminal or log as one. It is not the value: read `Value`,
`Bytes`, `ToText()` or `GetRawBytes()` for that. Numbers are written in the invariant culture, whatever
`CultureInfo.CurrentCulture` is.

### Names, dictionaries and streams

A name is quoted as the library's messages quote one, under the rules of
[How a message quotes the file](diagnostics.md#how-a-message-quotes-the-file): every byte a writer does not write as
itself — white space, a control character, the number sign, a delimiter — as `#` and two hexadecimal digits, and, past
127 bytes, a cut that says how long the whole is.

| The name holds | `ToString()` |
|---|---|
| `Type` | `/Type` |
| `Esc`, an escape, `[31mred`, a line feed, `line` | `/Esc#1B#5B31mred#0Aline` |
| `A B#` | `/A#20B#23` |
| `café`, read from a file as Latin-1 | `/caf#E9` |
| 4,194,304 times `A` | `/` and its first 127 `A`, then ` (the first 127 of 4194304 bytes)` |

A dictionary is described by its `/Type`, quoted the same way, and its count of entries: `1 entry`, `2 entries`. A
stream is described by its `/Subtype`, or else its `/Type`, and the count of its encoded bytes: `1 byte`, `4096 bytes`.
Neither describes its entries, and a stream's data is not read.

### Strings

A string's text, as `ToText()` reads it ([below](#a-strings-text)), between double quotes, every character outside
printable ASCII escaped as C# writes it in a literal:

| Character | Written |
|---|---|
| A backslash, a double quote | `\\`, `\"` |
| Null, tab, line feed, carriage return | `\0`, `\t`, `\n`, `\r` |
| Any other character outside U+0020 to U+007E — an escape, `é`, U+202E, half of a surrogate pair | `\u` and four hexadecimal digits: `\u001B`, `\u00E9`, `\u202E`, `\uD83D` |

Past 127 characters the text is cut, and the description says how many the whole holds: a string of 4,194,304 `A` is
described as a double quote, its first 127 `A`, a double quote, and ` (the first 127 of 4194304 characters)`. The
whole is counted as it is read, and only what is shown is kept.

### Reals

A real is written as PDF writes one: the shortest decimal that reads back to the same `double`, never with an exponent,
always with a decimal point, so that it reads as a real and not as an integer. Nothing is rounded. An integer a file
writes past what a `long` holds is read as a real, and so described with its point: `92233720368547760000.0`.

| `Value` | `ToString()` |
|---|---|
| 4 | `4.0` |
| 1E-07 | `0.0000001` |
| 1E+20 | `100000000000000000000.0` |
| 2 / 3 | `0.6666666666666666` |
| 0.1 + 0.2, computed | `0.30000000000000004` |
| `NaN`, `Infinity`, which only a caller can build, and no file can hold | `NaN`, `Infinity`, `-Infinity` |

The longest description is 327 characters, that of -4.9E-324, the negative of the smallest positive double.

## Names a caller builds

A name is bytes. `PdfName.Get` takes one character for each, from U+0000 to U+00FF, as the reader carries the names it
reads; `PdfName.FromText` takes text and encodes it as UTF-8 first, as ISO 32000-2 recommends for a name that stands
for text. The two agree on ASCII.

| Built with | `Value` | Written |
|---|---|---|
| `PdfName.Get("Café")` | `Café`, four bytes | `/Caf#E9` |
| `PdfName.FromText("Café")` | `CafÃ©`, the five bytes of its UTF-8 | `/Caf#C3#A9` |
| `PdfName.Get("Café €")` | holds U+20AC, which no byte carries | refused, `PdfWriteException` |

A name holding a character past U+00FF can be built, compared and described, but not written: writing it throws
[`PdfWriteException`](diagnostics.md#exceptions). The *Written* column is what a save writes
([Saving](saving.md)).

## A string's text

A string is bytes, which `Bytes` gives as they are. `ToText()` reads them as a text string (ISO 32000-2 7.9.2.2), in the
encoding its first bytes select, and never throws:

| The string starts with | Read as |
|---|---|
| `FE FF` | UTF-16BE |
| `FF FE` | UTF-16LE, which ISO 32000 does not allow and some producers write |
| `EF BB BF` | UTF-8, which PDF 2.0 allows |
| Anything else | PDFDocEncoding (Annex D): Latin-1 but for 40 codes — `0x80` is `•`, `0x92` `™`, `0xA0` `€`, `0x18` to `0x1F` the spacing accents |

- A **language escape** — U+001B, a two-byte language code, an optional two-byte country code, U+001B — is removed from
  UTF-16 and UTF-8 text where one to four code units lie between its two U+001B: `"\u001Ben\u001BTitle"` reads as
  `Title`. Any other U+001B is kept as text: `"\u001B[1mBold\u001B[0m"` reads as written.
- A code PDFDocEncoding leaves **undefined** — `0x00` to `0x08`, `0x0B`, `0x0C`, `0x0E` to `0x17`, `0x7F`, `0x9F`,
  `0xAD` — reads as the character of its own number, as Latin-1 reads it.
- A sequence no encoding holds — a dangling last byte of UTF-16, half of a surrogate pair alone, an invalid or cut UTF-8
  sequence — reads as U+FFFD, one for each maximal ill-formed part.

`PdfString.FromText` writes a text the other way: in PDFDocEncoding, a byte per character, when every character has a
code there; otherwise in UTF-16BE behind `FE FF`, in hexadecimal notation. It never writes UTF-8. A text whose first
characters would read as a byte order mark — `þÿ`, `ÿþ`, `ï»¿` — is written in UTF-16, so that it reads back as written.
A text holding half of a surrogate pair alone is refused with `ArgumentException`, by `PdfString.FromText` as by
`PdfName.FromText`: no text changes on its way to a string or a name.

| Built with | `Bytes` |
|---|---|
| `PdfString.FromText("Café €")` | `43 61 66 E9 20 A0`, PDFDocEncoding |
| `PdfString.FromText("Ωmega")` | `FE FF 03 A9 00 6D 00 65 00 67 00 61` |

## A stream's data

A `PdfStream` holds its dictionary and a `PdfStreamData`. For a stream read from a document, that says where the
encoded bytes lie and how many there are, not what they are: they are read each time something asks for them, and kept
by nothing — neither the stream nor the document's object cache —, so that a stream costs its data only while it is
read or decoded, and for as long as the caller keeps what that gave.

| Member | What it gives | What it costs |
|---|---|---|
| `Dictionary` | The stream's dictionary | Nothing: it was read with the stream |
| `RawLength`, `Data.Length` | The count of the stream's encoded bytes in the file: its `/Length` where an `endstream` confirms it, otherwise as far as the reader takes the data to run ([Where a stream ends](../concepts/diagnostics.md#where-a-stream-ends)). Data longer than `MaxStreamLength` is counted whole | Nothing: found when the stream is parsed |
| `Data.Position` | The offset in the file the data starts at | Nothing |
| `GetRawBytes()`, `Data.GetBytes()` | The encoded bytes, as the file holds them, up to `MaxStreamLength`: past it, the bytes within the bound, and `limit.stream-length` reported once for the stream, in the document's diagnostics | A read, each call: from a document opened from bytes or from a stream, the bytes lent where they lie, without a copy — a view of that memory, which keeps it alive for as long as you hold it, and changes as it does; from one opened from a path, read from the file into an array of their length |
| `Decode()` | The data the stream's filters decode, as far as they go: decoding stops at an image filter, at a filter the library does not know, and where the [reader limits](reader-limits.md) end it — a `/Filter`, a `/DecodeParms` or a parameter that leads to an object a limit cut or left out of the index among them. Data cut at `MaxStreamLength` is decoded as far as it was read, and `limit.stream-length` reported in the diagnostics you pass, each time | A read, as `GetRawBytes()` makes, then what each filter produces; data no filter decodes comes back as it was read |
| `HasImageFilter()` | Whether `Decode()` hands back an encoded image: whether `/Filter` names an image filter before anything that ends decoding whatever the data holds — a filter the library does not know, an element that names no filter, a filter past `MaxFilterChainLength`, a value or parameter of the filters' that leads to an object a limit cut or left out of the index | None of the data: what decoding reads before the image filter — the filters' names, and the parameters of a Flate, LZW or `/Crypt` step before it —, which can load an object, and decode the object stream that holds it, as decoding would |

Opened with `ThrowOnLimit`, a document's streams throw a `PdfLimitExceededException` from `GetRawBytes()` and
`Decode()` instead, each time their data runs past `MaxStreamLength`; `Decode()` throws at the other limits it reaches
too, and `HasImageFilter()` when loading a value the filters read reaches one. No call's result is kept for the next:
a caller that uses the data twice keeps what one call gave, rather than call again
([Tune the reader's memory](../guides/tune-reader-memory.md#read-a-streams-data-once)).

Data built with `PdfStreamData.FromMemory` is held by the stream, whatever its length, and handed back as it was given;
its `Position` is -1.

## Objects taken before a rebuild

A document's index can be rebuilt after it opened, when a read or the start of a validation asks for it
([Lazy reading](../concepts/lazy-reading.md#what-a-rebuild-after-opening-changes) says when). The reader changes
nothing it handed out before:

| Taken before the rebuild | After it |
|---|---|
| `Trailer` | The trailer as it was. The rebuild merges the trailers it finds, and sets a `/Root` it searched for, in a new dictionary, which the next `Trailer` gives, and `Catalog` reads; a trailer taken after the rebuild is never changed. `IsEncrypted` does not change: it is decided as the document opens, and an `/Encrypt` only the rebuild merged, or one the rebuilt index resolves to what encrypts a document where the opening's did not, is reported as [`trailer.encrypt-late`](diagnostics.md#codes) |
| An object from `GetObject`, `Catalog` or a reference resolved | The object as it was read. The next read of its number reads it through the rebuilt index, as a new instance, which may differ |
| An enumeration of `ObjectNumbers` under way | The numbers the index held when the enumeration began, without a copy; the next enumeration gives the rebuilt index's |
| An enumeration of `Diagnostics` under way | The entries recorded when the enumeration began; `Count` and the next enumeration give the rebuild's too. Once it has ended, it stays ended, whatever is recorded after |

Only a `PdfFileSource` of your own, reading the document from inside the read that rebuilds, can take a trailer the
rebuild still changes: the new dictionary, which may gain the trailers and the `/Root` the rebuild merges and sets
after. If the source fails the rebuild — its scan or its finish —, `Trailer`, `Catalog`, `ObjectCount` and
`ObjectNumbers` describe the unfinished rebuild until the next read or validation runs it again, and
`Catalog` may meanwhile give an object that is no catalog
([Lazy reading](../concepts/lazy-reading.md#what-a-rebuild-after-opening-changes) says what that leaves out).

What the document handed out cannot be changed: it is read-only ([Changing a document](#changing-a-document)).

## Changing a document

Every dictionary and array a document reads from its file — an object, an object stream's member, a stream's
`Dictionary`, the `Trailer` — is read-only, and says so through `IsReadOnly`. Why is explained in
[The change set](../concepts/the-change-set.md).

| Member | What it does |
|---|---|
| `Set`, `Remove` on a dictionary; `Add`, `Insert`, `Set`, `RemoveAt`, `Clear` on an array | Change a writable container; throw `InvalidOperationException` on a read-only one, the message naming `Clone()` and `PdfDocument.SetObject` — the trailer's naming `PdfDocument.SetInfo`, since no object holds it |
| `Clone()` on a dictionary or an array | A writable copy: every entry in its order, every dictionary and array held directly copied in its turn, as deep as they nest; a reference, a stream and a scalar the same instance. A container held twice is held twice by the copy; one that holds itself gives a copy that holds itself |
| `new PdfArray(items)` | Refuses a null item, as `Add` does, with `ArgumentException` naming its index |
| `PdfDocument.SetObject(id, value)` | Records `value` under `id`'s number and generation. The number reads `value` under that generation, null under another. The first edit of any kind settles the index as a validation does, reading the file alone, which may rebuild it |
| `PdfDocument.AddObject(value)` | Records a new object one above the highest number the file names — defines, or names in a trailer or in a reference inside an object, so that no dangling reference comes to read it — or the change set holds, generation 0, and gives a reference to it. The first number given reads every object once to know those numbers, unless a save already did; a number named far above those defined is skipped when the numbers given reach it, the numbers between given (`object.number-past-index`), and a read the `MaxObjectStreamDecodePasses` guard cuts gives no number, throwing `PdfLimitExceededException` whatever `ThrowOnLimit` says. Numbers it gives are not listed by `ObjectNumbers` |
| `PdfDocument.RemoveObject(id)` | Records the removal of `id`'s number: it reads as null, and a reference to it too |
| `PdfDocument.SetInfo(info)` | Makes the trailer's `/Info` refer to `info`: the object it refers to takes it — unless that is another object of the document, the catalog or a dictionary giving a name `/Type`, a dictionary `/Parent` or an array `/Kids`, as a damaged file's `/Info` can be, which is left as it is (a text `/Type`, a custom property, does not count) —, or a new object is added |
| `PdfDocument.RemoveInfo()` | Removes the trailer's `/Info`, and leaves the object it refers to |

A value is kept as given, not copied, and cannot be a `PdfReference`. `GetObject`, every reference read from the
document, `Trailer`, `Catalog` and `Info` read the change set's version of a number it holds. A validation does not: it
judges the file ([Validation](validation.md)). The exact rules are on each member in the
[API reference](api/AdCodicem.Pdf.Documents.PdfDocument.md).

## Objects from a disposed document

An object keeps what it holds once its document is disposed: a dictionary's direct values, an array's items, a stream's
`RawLength`, every object's `ToString()`. What reaches back into the document throws `ObjectDisposedException`, however
the document was opened and whether or not it was read before: `Resolve()` on a reference, and every accessor that
resolves one, such as `GetDictionary`; `GetRawBytes()` and `Decode()` on a stream read from the file, and
`HasImageFilter()` when it has a value to load. Raw bytes taken before from a document held in memory stay a view of
that memory, and so does what `Decode()` gave back when no filter changed the data — with no filter, or where decoding
stopped at the first: an image filter, one the library does not know or could not decode the data with, the end of the
chain —: they keep it alive for as long as they are held, and change as it does.
