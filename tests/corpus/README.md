# Test corpus

Real documents from real producers, plus copies damaged on purpose. The policy — where documents come
from, what the manifest promises and what closing a milestone requires — is in `docs/corpus.md`.

```
sources/          the HTML documents the corpus is generated from
build/            the generation scripts and their pinned Python requirements
documents/        the committed files, by use case, PDF unless their entry says otherwise
vendor/           third-party files, by source, used unmodified under the terms in NOTICE
remote/           documents we may use but not redistribute, put there by build/fetch_remote.py (ADR 32);
                  ignored by git, never committed
manifest.json     the index: one entry per document, with what tests must observe
manifest.schema.json  the JSON schema the manifest is held to, and the one editors apply to it
```

`manifest.json` describes every document once, whoever produced it. `build/build_corpus.py` writes the
entries of what it generates, marked `"builtBy": "build_corpus.py"`, and replaces only those. Every other
entry is written by hand — third-party files, documents from `build/build_word.ps1` or from the field,
remote documents — and the script adds nothing to it but the referees' verdicts: qpdf's, and pyHanko's revisions and
signatures (`docs/corpus.md`).

Write entries with an editor that reads JSON Schema — Visual Studio Code does, from the manifest's own
`"$schema"` key: it completes the field names, explains each, and flags a misspelled key, a use case that is
not a category or a diagnostic code the reader does not have before any test runs. `CorpusManifestSchemaTests`
checks the same rules in CI.

## Regenerating

Documents are **committed**, not generated at test time: producer output changes with producer version,
and a suite that shifts underneath you is worse than no suite. Regenerate deliberately, review the diff,
and say in the commit message why the corpus changed.

```bash
pip install -r tests/corpus/build/requirements.txt -r tests/corpus/build/requirements-weasyprint.txt \
  -r tests/corpus/build/requirements-qrbill.txt -r tests/corpus/build/requirements-annotations.txt
apt-get install -y --no-install-recommends qpdf libtiff-tools   # a referee, and the writer of the TIFF files
apt-get install -y --no-install-recommends libpangoft2-1.0-0    # what WeasyPrint sets text with
python3 tests/corpus/build/build_corpus.py
```

The script needs Chromium and LibreOffice Writer on the machine. In a Claude Code web session:

```bash
apt-get install -y --no-install-recommends libreoffice-writer   # Chromium is already at /opt/pw-browsers
```

It regenerates only what it produces. Every other document is left alone, and so is its entry, but for the
referee's verdict, which the script refreshes.

**Office desktop writers** — Word's Save as PDF, the Microsoft Print to PDF driver, and the PDF24 printer
(PScript5 PostScript converted by Ghostscript) — run only on Windows, so their documents come from
`build/build_word.ps1` rather than from the script above:

```powershell
./tests/corpus/build/build_word.ps1   # Windows with Word and PDF24 Creator; prints the versions to record
```

Both printers stamp the Windows account that printed into `/Author`, whatever the document says. For PDF24
the account arrives as the PostScript's `%%For` comment, which the script sets to `AdCodicem` before PDF24
converts the job, so the PDF is untouched. The Microsoft driver offers no such intermediate: the script
overwrites its `/Author` token in place with a neutral value of the same length, so no offset moves, and
records the file as derived. Any output that still names the account is deleted.

**What Chromium does with the lines of a text** — `build/chromium_lines.mjs`, `build/chromium_line_boxes.mjs` and
`build/chromium_bidi_lines.mjs`, run with Node.js and Playwright — writes `chromium-lines.txt`, from the HTML sources of the
corpus, `chromium-line-boxes.txt` and, of lines beside floats and of boxes that move, `chromium-line-floats.txt`, and, by the last, `chromium-bidi-lines.txt`, of lines read both ways, and
`chromium-justified-lines.txt`, of lines filled, in `tests/AdCodicem.Pdf.Html.Tests/Fixtures`: the tests of the lines read them, with no browser.

**Rebuilding the signed variants only** — `python3 tests/corpus/build/build_corpus.py --signed` — writes the files
`build_corpus.py` signs under `documents/signed/` again from the committed contract and ZUGFeRD invoice, with qpdf and the packages of
`requirements.txt`, and replaces their entries; nothing else is rebuilt, and the same pins give the same bytes. A variant renamed or
dropped from the script leaves its old file behind, to delete by hand: the script removes no file it does not write.

**Rebuilding the damaged copies with a known original only** — `python3 tests/corpus/build/build_corpus.py --damaged`
— writes the damaged copies of other producers' documents and of the signed twin under `documents/damaged/` again,
from the committed originals, with qpdf and the packages of `requirements.txt`, and replaces their entries in place;
the invoice's own five copies are rebuilt only with the invoice. A copy renamed or dropped from the script leaves its
old file behind, to delete by hand; its entry goes once the file is gone.

**Rebuilding the linked pieces, the portfolio and the scan batch only** — `python3 tests/corpus/build/build_corpus.py
--pieces` — needs Chromium, LibreOffice, qpdf and the packages of `requirements.txt`, and replaces their six entries.

**Rebuilding the acceptance text of M08 only** — `python3 tests/corpus/build/build_corpus.py --typography` — needs Chromium,
LibreOffice, qpdf, Pango and the packages of both requirements files, and replaces its three entries.

**Rebuilding the paged report of M12 only** — `python3 tests/corpus/build/build_corpus.py --paged-media` — needs Chromium, qpdf, Pango and
the packages of `requirements.txt` and `requirements-weasyprint.txt`, and replaces its two entries.

**Rebuilding the letterhead of M09 only** — `python3 tests/corpus/build/build_corpus.py --letterhead` — needs Chromium, qpdf and
the packages of `requirements.txt`, and replaces its entry.

**Rebuilding the annotated documents of M11 only** — `python3 tests/corpus/build/build_corpus.py --annotations` — needs qpdf,
LibreOffice, Chromium with Playwright for Node, npm, and the packages of `requirements.txt` and `requirements-annotations.txt`, and
replaces their entries. The same pins give the same bytes, but for LibreOffice's and pdf.js's documents, which hold the time.

**Rebuilding the image files only** — `python3 tests/corpus/build/build_corpus.py --images` — writes the files of
`corpus_images.py` under `documents/scan/` again, with libtiff's `tiffcp` (Debian's `libtiff-tools`) and the packages of
`requirements.txt`, replaces their entries, and records what Pillow reads in every committed image file. The same
versions, which the manifest's `producers` states, give the same bytes.

**Refreshing the referees' verdicts on committed documents only** — after adding a file under `vendor/` or
`documents/` with its entry, or after a referee's pin moves — rebuilds nothing, and needs qpdf and the packages of
`requirements.txt`, pyHanko among them, which writes each document's revisions and signatures (M04). It is best run
in the container the integration tests use, so the recorded verdict is that exact qpdf's:

```bash
docker run --rm -v "$PWD/tests/corpus:/corpus" alpine:3.21 \
  sh -c "apk add --no-cache qpdf python3 tzdata >/dev/null && python3 -m venv /venv \
    && /venv/bin/pip install --quiet --no-cache-dir --no-deps --only-binary=:all: -r /corpus/build/requirements.txt \
    && /venv/bin/python /corpus/build/build_corpus.py --committed-only"
```

## Adding a document

Contributing a file from the field — Word, Acrobat, a scanner, a supplier's ERP, or something that broke
your tooling? `docs/corpus-contributions.md` is the specification: what is wanted, what to check before
handing it over, and which of the public and private corpora it belongs in.


1. Add a generator to `build_corpus.py` if it can be produced. Otherwise, drop it under
   `documents/<use-case>/` — or, for a third party's file, under `vendor/<source>/`, with its license added
   to `NOTICE` — and describe it in `manifest.json`, by hand, after the entries marked `builtBy`. Keep it
   small if you can; over 2 MB it is not committed at all, but described as a remote document (below).
2. Write its entry, including what tests must observe: page count, whether it is well formed,
   which diagnostics the reader must report, which validation findings it earns (`findings`, left out when
   none), and whatever later milestones will assert (text, attachments, form fields, conformance level). A valid document that exceeds a default reader limit also gets
   `readerLimits`, the limits it is opened with (`docs/corpus.md`).
   A file that is not a PDF — an image, an XML invoice, an FDF or XFDF file, a message, a DOCX — names its `format`
   beside `file`, and its `expect` holds that format's block instead (`docs/corpus.md`, *Formats other than PDF*).
3. Establish the page count — or, for another format, its block — with an **independent tool**, never with our own reader — an expectation
   derived from the code under test proves nothing.
4. Record the origin and the license. Contributed documents must carry no confidential content.
5. Record the referee's verdict on a PDF with `build_corpus.py --committed-only`, as above.

`CorpusReadingTests` fails if a file of any format is added without a manifest entry
(`The_corpus_manifest_describes_every_document_present` and `…_every_file_of_another_format_present`): a document nobody asserts anything about is clutter, not coverage.

## Confidential documents

This repository is public, so anything committed here is published. Documents that cannot be published go
in `tests/corpus/private/`, described by `tests/corpus/private.json` in the same format as the manifest —
the one entry list kept apart, because git must ignore it.
Both are ignored by git; the test suite merges them when they are there and runs on the public corpus when
they are not, so a private corpus never breaks anyone else's build.

That is the place for documents from the field — files from Word, Acrobat, a scanner, a supplier's ERP, or
anything that broke somebody's tooling. If a document can be anonymized enough to publish, it is worth far
more in the public corpus: strip it, check what its metadata still says about its origin, and add it under
`documents/` with its provenance.

## Remote documents

Some public files are worth testing against but cannot be committed: attachments to other projects' bug
reports, vendors' samples under "all rights reserved", ShareAlike sets whose license would reach every
derivative we make, and any document over 2 MB, whatever its license. ADR 32 keeps them out of git and in the
tests: the manifest describes them with origin `remote` and a mandatory `source.url`, `source.sha256` and
`source.bytes`, and the test suite leaves out those whose file has not been fetched. The main job still reads
their entries: `CorpusReadingTests.Remote_documents_are_pinned_and_kept_where_git_ignores_them` fails on a
remote entry outside `remote/`, on a file under `remote/` not marked remote, and on a missing URL, SHA-256 or
size.

A document its publisher serves only inside an archive — the iPRES 2017 hand-built set, one BagIt tar on
RADAR — is a **member** of that archive (ADR 33). Its entry keeps `source.sha256` and `source.bytes` for the
document, points `source.url` at the archive, and pins the archive in `source.archive`:

```jsonc
"source": {
  "url": "https://www.radar-service.eu/radar-backend/archives/JtlOdwQquZWDqQdq/versions/1/content",
  "sha256": "81cb5b5a…",                 // the document, as copied out
  "bytes": 635,
  "landingPage": "https://doi.org/10.22000/53",
  "archive": {
    "sha256": "33b2b451…",               // the archive, as downloaded
    "bytes": 613888,
    "member": "10.22000-53/data/dataset/Test_Corpus/T04_019_trailer-wrong-xref-byte-offset.pdf"
  }
}
```

The fetcher downloads an archive at most once a run, and only when one of its members is missing or stale;
an outage costs one set of retries for all of them. It opens only an uncompressed tar whose hash matched,
copies the named member into the entry's file — never to a path read from the archive — and checks the
member's own hash. `CorpusReadingTests.A_document_taken_from_an_archive_pins_the_archive_and_itself` requires
every entry naming an archive to pin it the same way, each member to be taken once, and its path to stay
inside the archive. The fetcher's own rules are tested on every change, against a local server:

```bash
python3 -m unittest discover -s tests/corpus/build -p "test_*.py"   # the fetcher's rules, no network
python3 tests/corpus/build/fetch_remote.py          # fetch what is missing, verify what is present
python3 tests/corpus/build/fetch_remote.py --list   # each document's state, nothing fetched
python3 tests/corpus/build/fetch_remote.py --files  # each document's path, as the job's cache packs them
python3 tests/corpus/build/fetch_remote.py --pins   # one SHA-256 of every pin: the job's cache key
dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release
```

A download whose SHA-256 or size differs from the pinned one is refused: the file changed at its source, so
it is a new document, reviewed as one — never accepted by updating the hash. The `Remote corpus` workflow does the
same every night and by manual dispatch, and reports an unavailable document as such rather than as a
failing test. A failing host is retried four times, 15 s, 1 min and 2 min apart, or after the delay a 429 or a 503
asks for in `Retry-After`, capped at 2 min; every failed attempt is printed as it happens. The job keeps what it
fetched in the Actions cache, encrypted, so a night meets the network only for what changed (`docs/corpus.md`).

A document whose license allows verbatim redistribution — CC BY-SA, CC0, a US federal work, or non-commercial terms
whose conditions the copy repository meets — is fetched from the
project's copy in [AdCodicem/AdCodicem.Pdf.Corpus](https://github.com/AdCodicem/AdCodicem.Pdf.Corpus) (ADR 51):
`source.url` names it at a commit of that repository, or as a release asset over 100 MB; `source.publisher` keeps
the publisher's URL, tried when the copy cannot be had; `source.copy` gives the date the license was read again for
that very file, and the terms that allow the copy. To copy one, commit it there first, unmodified, with its
license and attribution in that repository's `REUSE.toml` and README, then point the entry at that commit.

To add one, choose an immutable URL — a repository commit, an Internet Archive `id_` copy, a permanent
publisher URI, or an archive deposit whose checksum its repository publishes — and write the entry as for any other document, with its file under `remote/<source>/`,
origin `remote`, expectations established with independent tools, and `license` saying why the file is
remote rather than vendored. Titles and `textContains` strings are
published with the manifest, so they carry no personal data. Then fetch it and record the referee's
verdict, in the container the integration tests use:

```bash
python3 tests/corpus/build/fetch_remote.py
docker run --rm -v "$PWD/tests/corpus:/corpus" alpine:3.21 \
  sh -c "apk add --no-cache qpdf python3 tzdata >/dev/null && python3 -m venv /venv \
    && /venv/bin/pip install --quiet --no-cache-dir --no-deps --only-binary=:all: -r /corpus/build/requirements.txt \
    && /venv/bin/python /corpus/build/build_corpus.py --remote"
```

Where this machine cannot reach a document's host, GitHub's runners can: a dispatch of the `Remote corpus` workflow
with *record-referee-verdicts* (`gh api -X POST repos/AdCodicem/AdCodicem.Pdf/actions/workflows/remote-corpus.yml/dispatches
-f ref=<branch> -f "inputs[record-referee-verdicts]=true"`) runs the command above there and keeps the manifest it
wrote as the artifact `remote-referee-verdicts`. Take from it only the `expect` of the remote entries, after reading
the diff: the rest is the dispatched ref's, which `main` may have moved past.

Nothing under `remote/` is committed, nor anything derived from it — a damaged or repaired variant, a
rendering. Moving the directory aside to test without it? Move it out of the repository: a renamed
directory is no longer ignored.
