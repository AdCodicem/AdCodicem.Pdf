---
title: Diagnostics
sidebar_position: 2
description: Why the reader repairs what it can and returns an account of what it did, and how it reasons about damaged streams.
---

# Diagnostics

Real PDFs are frequently not conforming. A reader that refuses them fails where every reader on the
market succeeds; a reader that silently patches them leaves you guessing. This library does the third
thing: it repairs what it can and **returns an account of what it did**.

The report is a returned value, not a log: it can be inspected, serialized, asserted on in your own tests,
and used to decide whether to accept a file into your system. [Find out what the reader
repaired](../guides/find-what-the-reader-repaired.md) shows how; [Diagnostics](../reference/diagnostics.md), in the
reference, lists every severity and code.

## What the reader did, not what is wrong

Diagnostics say what the reader did to read a file. To know what is wrong with the file itself — whether or
not the reader could work around it —, [validate it](validation.md): findings are a separate verdict, with
their own severities and rule identifiers that never reuse a diagnostic code. A `Repair` says what the reader did,
not how wrong the file is.

## Where a stream ends

The reader parses an object through a window of the file — 8 KB to start with — and reads it again
through a larger one when it runs past the edge. What the smaller window saw there, such as a string
without its end, is dropped with that attempt, so the report says what the object holds, not where a window
happened to end. When `MaxObjectLength` allows no larger window, the object is kept as far as it was read, but for a
token the edge parts — a string it leaves open among them —, which is dropped, and the guard is reported: what the parse met before the edge — a stray token, a key that is not a name — is reported beside
it, and nothing of the token the edge cut, nor of what that token leaves open, nor of the next object's header the edge
cut short inside an array or a dictionary — `6 0` or `6 0 ob`, whose number and generation would otherwise read as keys
that are not names, or, for `6 0 ob`, which no reference can be, the number as a value —, is. A stream's data is no part of what a window must hold: where it
ends is found in the file, whatever window its dictionary was read through, and it never counts toward
`MaxObjectLength`.

A stream's declared length is confirmed by the `endstream` that must follow it, after any white space and comments,
however many — a comment only once white space comes before it: ISO 32000-1 (7.2.3) counts a comment as white space
outside a stream's data, and a `%` right where the declared length ends is the data's, the length too short. Past the
window, the reader asks the file for the bytes after the declared length rather than reading the data, reading on as
far as white space and comments run, and they tell it whether `endobj` follows too. Any other
stream — its length unconfirmed, or a `/Length` that gives none — is searched once for the first `endstream` after the
start of its data, which ends it, but for one a comment between an object header's tokens holds, below: in the bytes the
parser holds, then in the file, up to the next object — the one the file's index places as the file wrote it (as the
reader rebuilt it when the document opened, if the file wrote none), or the first object header, `N G obj`, the file's
bytes hold, whichever comes first —, or up to the end of the file. The search is made once for the place the data
starts at, for the object read first: another object whose data starts there — one body that many headers name — takes
what it found without searching again, which, for that object, is a length taken without reading where the data ends,
weighed as below.

Stopping at the next object keeps a later object's `endstream` from ending this stream, which is what a stretch of
zeros that erased the end of one and the objects after it would otherwise do, or an object whose entry the index lost.
The next object the index places stops it where a load reads that object from its row: at the offset the index gives
where a header starts there, white space and comments before it or not, a header there in a comment or in another
stream's data included — the index designates it, and telling would take a scan of the file for each stream —; and,
where a stretch of zeros erased that header, where the zeros end, a declared length that ends before there kept, data
no declared length fits ending at the row. A row that names no header — one shifted back into the data, say — is
passed, so that it cuts nothing a declared length fits past it, but only where the search past it stops at that row's
own object: anywhere else, the row bounds the search where it points
([#368](https://github.com/AdCodicem/AdCodicem.Pdf/issues/368)).
Text in a damaged stream's data that reads as an object header stops the search as well: an object number and a
generation the parser takes, however many zeros lead them, white space between the three tokens, however much, white
space, a delimiter that ends a token — `)`, `>`, `[`, `]`, `{`, `}` — or the start of the search before them, and white
space, a delimiter or the end of the search after them. Comments may lie between the tokens, as a load reads them: the
line a comment ends is read from its start, as the scan that rebuilds a damaged index reads it — but for the line of the
`obj` keyword itself, which is read by its digits whatever a comment or a string there holds, so that `% 5 0 obj` or
`(x 5 0 obj)` on a line stops the search where a load reads a comment or a string. That is deliberate: the search reads
a damaged stream's data, which no load lexes, and that scan reads the data of a stream whose length it cannot confirm
as the bytes give it too, taking such a header, so that the two agree
([#171](https://github.com/AdCodicem/AdCodicem.Pdf/issues/171)); between objects, it takes no header that starts in a
comment or a string ([Lazy reading](lazy-reading.md#what-opening-actually-does)). A regular character, or a `(`, `<`,
`/` or `%` that opens a string, a name or a comment, glued before the number makes no header, here or for that scan —
but for the end-of-file marker, which that scan reads as a comment that ends with itself, taking `%%EOF1 0 obj` for
object 1's header, as a writer that appends an update with no end of line leaves it; a sign before the number makes none
here, where that scan reads a number written with signs as the lexer reads it, the first sign deciding
([#327](https://github.com/AdCodicem/AdCodicem.Pdf/issues/327)). A dictionary's `<<` is a token of its own, which opens
no string: `<<4 0 obj` is object 4's header, here and for that scan
([#353](https://github.com/AdCodicem/AdCodicem.Pdf/issues/353)).
Neither `xref` nor `trailer` stops a search: the stream of a classic file's last object, which no object follows, is
searched through the table and the trailer to the end of the file.

A comment between a header's tokens may hold `endstream`, which then ends no data before that header. A first
`endstream` inside a comment, on a line whose tokens before the comment may begin a header — a run of digits last, or
none —, waits for what follows its line: only the rest of the comment, white space and comments, and a header's
generation can lie between it and the `obj` of a header that starts before it. The first token past that line outside a
comment decides, or the two where the first is a run of digits: an `obj` where the rule above takes a header stops the
search at that header, which starts before the keyword; anything else leaves the keyword to end the data. Those tokens
are read through the search's own reads, so that where the reads part the data changes nothing, however short a source
cuts them ([#52](https://github.com/AdCodicem/AdCodicem.Pdf/issues/52)), and no further than the search would read
without the keyword; a search that can read no further — the document's searches having read as much of the file as they
may, or a source that gives nothing more — takes the keyword. The data so ends at the same place whether the index
places the header's object or not, but where the comment holds, before the keyword, text that the line of an `obj`,
read by its digits, makes a header (above): past the stream's `endobj`, a line `12 % 5 0 obj endstream` and then
`0 obj` run the data on to `5 0 obj` where no row places object 12, and leave that `endobj` to end it where one does.

With no `endstream` before the stop, the object's `endobj` plays its part. A declared length that ends before the stop,
and that the object's `endobj` follows as an `endstream` would, is kept: the stream lost only its `endstream`. Otherwise,
the object's own `endobj`, when only white space and comments separate it from the stop, ends the data, the end-of-line
before it left out. Both are reported as `stream.truncated` — but where what parts a declared length that ends before the
stop from that `endobj` is what is left of an `endstream` damaged in place, a line that keeps the keyword's first bytes,
its last, or both: the declared length is then kept, and reported as `stream.length-invalid`. Without one, a declared
length that ends before the stop is kept, and whether the object ends with its `endobj` is not judged; and the data
otherwise runs to the stop — to the row, where the search stopped past zeros or white space at it —, a declared
length past it cut there, the object judged to lack its `endobj` unless what is taken holds one — what is taken ends
where the stopping header starts, so that an `endobj` a comment between that header's tokens holds plays no part,
wherever the reader's reads part the data. Both are reported as
`stream.length-invalid`, but data that runs to the end of the file as `stream.truncated`.

A `/Length` that names an object one of the reader's limits cut is judged by what the cut left of it. An integer, or any
other value the cut object still holds but a container, is whole — the cut keeps no token it parts
([Tokens a bound parts](../reference/reader-limits.md#tokens-a-bound-parts)) — and is the file's, judged as a length
read whole is ([#425](https://github.com/AdCodicem/AdCodicem.Pdf/issues/425)). Null, or an array or a dictionary the cut
may have left open, is the guard's: the data is found by
its `endstream`, as for a stream with no length, and nothing is said of the length, while a missing `endstream` is
still the file's, and reported. One that names an object a guard left out of
the index is not judged either: its data is found the same way, and a missing `endstream` reported as the file's. Such a
stream may be valid, its length only hidden, and its data may spell an object header, as an embedded PDF file's does —
and the `endstream` of a stream the embedded file holds, which no search can tell from the stream's own. A header the
data spells that stops the search, with no `endobj` of the object's own before it, leaves the data up to it to the
guard, and so does an `endstream` the data spells — inside a string, say, an `endobj` after it or not —: the data is
marked cut by the guard, whose report the document holds, whether the object ends with `endobj` is not judged, and
nothing is said of the file. Only what follows the object's end — its `endobj`, or the `endstream` where none follows —
can prove an `endstream` the stream's own: the next object the index places, or the older definition a row an update
superseded still places, or a cross-reference stream the chain
read, or the end of the file, which data that goes on is never followed by, or the `xref` or `startxref` keyword, which the data may spell as well — data that spells
`endstream`, then one of them, and goes on is taken to end there, which only the hidden length could tell. The end is
then the file's, and so is an `endobj` the object lacks — but for white space or comments before the keyword, an
end-of-line above all, which only the hidden length says are the data's or not: its end is decoded as one the guard hides, and a
filter that runs out there, a Flate checksum short of a carriage return, says nothing of the file. A whole reference the cut left, `6 0 R` before the window's end, is no length
it hid: it leads on to the object it names, as read whole.

A cross-reference stream whose `/Length` the chain cannot read yet, which a valid file may hold, is searched as well, up
to the next object the sections read so far place, or the end of the file, and its length read once the chain is. Its
rows may spell an object header and end in a carriage return: no header stops its search, and a carriage return before
the line feed that precedes `endstream` is kept. Data with no `endstream` before that stop ends nowhere the section
says, and its rows are not read — the file's fault, unless the `/Length` leads to an object one of the reader's limits
cut: the length that would have said where the data ends is then the guard's, and so is the section, the chain ending
there. Where such a `/Length` leaves the data at the first `endstream`, the rows it lacks are the guard's too, unless
what follows that `endstream` proves it the stream's own, as above: they are then the file's to lack.

The search is not one of the reader's limits: a valid file's `endstream` follows its length, so only a damaged stream is
searched — and a cross-reference stream whose `/Length` the chain cannot read yet, and a stream whose `/Length` a guard
hid —, each once. Where it stops depends
on the file's bytes and on its index as the file wrote it, which the reader rebuilding or correcting its own index later
does not change: in the 401 documents of the project's test corpus measured, each stream takes the same length whatever
was read before it — though a damaged index can still serve another copy of an object, at another offset, according to
what was read first. A file crafted for it can still make what a stream holds depend on which object was asked for
first. What the searches of one document read together is bounded: none starts once they have read four times the file's
length. For a valid file, what they read — its cross-reference streams searched, its streams whose length a guard hid,
the white space after a declared length read on — comes to about twice the file, three times over white space that is
both the data a search takes and the run a declared length is read on through, and the proofs that an `endstream`
found under a hidden length is the stream's own, 48 or 64 bytes past each, once, and the white space they cross once more at
most, to about three times the file in all; the searches of damaged
streams read twice the file at most — 0.35
of it at most, all searches together, in the test corpus — unless their stretches overlap: one object's header inside
another's dictionary, or a header the search does not take — a regular character glued before its number — that the
index as the file wrote it does not place. Past the bound, only the bytes the parser holds are searched: a declared
length that ends before the next object is kept, the data otherwise taken up to it or to the end of the file, and the
report says so — but for a stream whose length a guard hid, whose data up to there is the guard's, as an `endstream`
nothing proves is. Data so taken counts, with the lengths an `endstream` confirms and what a search made for another
object whose data starts at the same place found — not for the object it was made for, which read where its data
ends —, among the lengths taken without reading where the data ends
([Bounds that stay internal](reader-limits.md#bounds-that-stay-internal)): where such streams overlap past their bound, the data ends at an object an index places inside
it, or reads empty, and is reported, a hidden length's too, once for the place the data starts at, though another fault
of the stream was reported there before.

## Damaged stream data

Damaged stream data decodes as far as it goes, and what decoded is kept, with a report. A Flate stream whose tail was
lost, as a file cut short or a producer that stopped writing leaves it, is a warning: what decoded before the end is all
there is. A Flate stream that lost only the zlib checksum after its last block decoded whole, unchecked, and is a
repair, as a stream with no zlib header at all is; one that ends inside its checksum is compared with the bytes of it
it keeps, a repair where they agree, a checksum mismatch where they do not. A Flate stream that turns corrupt is a warning too: decoding stops at
the fault, and what decoded before the byte the fault lies in is kept; what that one byte decoded ahead of the fault can
be lost with it, though no stream in the project's test corpus lost any. The report says at which byte of the encoded
data the fault was found and how many bytes were kept, and does not vouch for them: the damage may lie before the point
where decoding found it, since damaged data can go on decoding, wrongly, for a while. A stream in which nothing decodes
before that byte is left encoded, and reported as one that could not be decoded; a cross-reference stream so left holds
no rows, and its section cannot be read ([#221](https://github.com/AdCodicem/AdCodicem.Pdf/issues/221)). Finding what
decoded before a fault reads the stream's data again, the last few kilobytes before the fault a byte at a time; a sound
stream is read once.

A Flate stream that decodes to its end, but whose zlib checksum disagrees with what it decoded to, is a
warning of its own, `filter.checksum-mismatch`: all of its data is kept, as other readers keep it, and some of
it may be wrong — the checksum does not say where; of data that decoded to nothing, the report says only that it
did. In the project's test corpus, none of the 86 such streams could be shown intact, and 39 were shown damaged, 28
of them by a change of line endings that, undone, makes the checksum agree. That change is undone: the reader tries,
at each line feed and carriage return of the data, the edits such a tool makes — a carriage return inserted before a
line feed or dropped before one, a line feed inserted after a carriage return or read as one — and keeps the first
whose checksum agrees, reported as a repair under the same code, naming the edit and the byte. The search takes a time in
proportion to the stream's length, wherever in it the change lies; a stream that needs two edits is left as it decoded, and
so may be a long one of many line endings, most of all one that was stored rather than compressed. A checksum may
also agree by chance with an edit that is not the change made, which gives wrong data reported as repaired: hardly ever in compressed
data, up to about once in a thousand damaged streams where long data was stored.

An LZW stream that uses a code it has not defined stops there, since what follows cannot be read reliably.

ASCII85, ASCIIHex and RunLength data that breaks its format is decoded as other readers decode it, and reported. A byte
that encodes nothing where it stands — outside the alphabet, or a `z` inside an ASCII85 group — is passed over and the
rest decoded: a warning, since what the rest decodes to may not be what was encoded, where qpdf and MuPDF stop at that
byte. An ASCII85 group whose value does not fit in four bytes decodes to its four low-order bytes, as every reader
measured decodes it, and is a warning too; a `~` that something other than `>` follows ends the data, what follows lost.
The `<~` PostScript writes before ASCII85 data is passed over, and the data read as meant: a repair, where qpdf and MuPDF
read nothing.

Data whose end marker is missing — ASCII85's `~>`, ASCIIHex's `>`, RunLength's end-of-data byte, LZW's end-of-data
code — is decoded to its end, as every reader measured decodes it, and reported, since the format asks for the marker.
Data that ends after a whole group, pair or run lost nothing anyone can tell: a repair. Data that ends inside one was
likely cut short: the unit is completed as a last one is, or kept as far as it goes, or, for a single ASCII85 digit,
which encodes no byte, and for an LZW code the data holds only part of, dropped — a warning. An LZW stream is padded to
the byte with zero bits after its last code: a whole byte past it, or a bit that is set, is part of a code. What follows an end marker is no part of the data, and is not reported. Of
data the reader cut, the end is the reader's, and no marker is missing from it.

Decoding is lazy like the rest of reading, so a stream's damage is reported when the stream is decoded, not when the
document opens, and once in the document's diagnostics, however often it is decoded: the reader decodes an object stream
again once it let it go, and the validator decodes it again. Diagnostics you pass to `Decode` of your own hold each
decoding's account — and a stream you built in memory and decode without a `PdfDiagnostics` of your own has nowhere to
report, and reports nothing. A document's stream never decodes in silence.

## The reader's limits are not faults

Growing windows, reading a stream's data, and decoding are bounded. The `limit.*` codes report the reader's own limits,
not faults of the file: a valid document can reach them — a large-format scan decodes past the 256 MB a stream
may decode to by default. What fits within the limit is kept, and the limit replaces what the parser met where it
stopped. [Reader limits](reader-limits.md) explains why they exist and why they are on by default.

## Exceptions, by contrast

Exceptions are reserved for what makes the operation impossible: the input is not a PDF, or it is encrypted and
cannot be opened. Anything the reader can work around is a diagnostic, never an exception — unless you ask for one:
with `PdfReaderOptions.ThrowOnLimit`, reaching a reader limit throws from whichever operation reached it, for an
application that would rather refuse a document than read part of it. The
[reference](../reference/diagnostics.md#exceptions) lists them.
