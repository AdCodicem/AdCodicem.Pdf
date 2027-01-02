#!/usr/bin/env python3
"""Builds the test corpus from real PDF producers.

The corpus is committed, not generated at test time: producer output changes with producer version, and a
suite that shifts underneath you is worse than no suite. Run this script deliberately, review the diff,
and record the producer versions it prints in the manifest.

Producers used:
  * Chromium (Skia PDF backend)  - classic cross-reference tables, Type0 subsets, internal links
  * LibreOffice                  - classic cross-reference tables, a different font pipeline, PDF/A export
  * WeasyPrint                   - CFF outlines kept, in subsets embedded as OpenType (M08)
  * ReportLab                    - a third writer, plus AcroForms and image-only pages
  * qpdf via pikepdf             - encryption, linearization, object-stream rewrites, attachments
  * Pillow, OpenJPEG and libtiff - image files: JPEG, PNG, TIFF and JPEG 2000 (M07, corpus_images.py)
  * pyHanko                      - signatures, certifications, a document time stamp and their attacks (M04)

Damaged variants are derived by byte-level surgery on a valid document, so each one isolates exactly one
defect.

manifest.json describes every document, whoever produced it. The entries this script writes carry
"builtBy": "build_corpus.py", and they are the only ones it ever replaces. Every other entry is written by
hand, and the script gives it nothing but the referee's verdict: third-party files under vendor/, files
under documents/ contributed from the field or written on Windows by build_word.ps1, and the documents we
may use but not redistribute (origin "remote", ADR 32), which fetch_remote.py downloads into remote/ - ignored
by git - and which the tests use when they are present.

    python3 build_corpus.py                    regenerate everything this script produces
    python3 build_corpus.py --committed-only   only refresh the referees' verdicts on the committed documents,
                                               rebuilding none: needs qpdf and requirements.txt, nothing else
    python3 build_corpus.py --remote           record the referees' verdicts on each fetched remote document:
                                               run fetch_remote.py first; needs qpdf and requirements.txt; exit
                                               status 3 when some document was not fetched
    python3 build_corpus.py --signed           rebuild only the signed variants of the contract (M04), from the
                                               committed contract: needs qpdf and requirements.txt
    python3 build_corpus.py --damaged          rebuild only the damaged copies of other producers' documents and
                                               of the signed twin (M05), from the committed originals: needs qpdf
                                               and requirements.txt
    python3 build_corpus.py --forms            rebuild only the two fillings of the subscription form (M06), from
                                               the committed form, and record pikepdf's fields on every committed
                                               document: needs qpdf and requirements.txt
    python3 build_corpus.py --links            rebuild only the exhibits list, whose links LibreOffice writes
                                               relative, and its variant given a base URI (M06): needs LibreOffice,
                                               qpdf and requirements.txt
    python3 build_corpus.py --metadata         rebuild only the archival report whose metadata pikepdf rewrote (M07),
                                               from the committed one: needs qpdf and requirements.txt
    python3 build_corpus.py --pieces           rebuild only the pieces that link to one another, the portfolio and the
                                               scan batch with blank separators (M07): needs Chromium, LibreOffice,
                                               qpdf and requirements.txt
    python3 build_corpus.py --typography       rebuild only the acceptance text of M08 through three producers, with the
                                               test fonts and no other: needs Chromium, LibreOffice, qpdf,
                                               requirements.txt and requirements-weasyprint.txt
    python3 build_corpus.py --paged-media      rebuild only the paged edition of the report through two producers (M12), with
                                               one test font and no other: needs Chromium, qpdf, requirements.txt and
                                               requirements-weasyprint.txt
    python3 build_corpus.py --letterhead       rebuild only the letterhead a page is laid over (M09), with one test font and
                                               no other: needs Chromium, qpdf and requirements.txt
    python3 build_corpus.py --geometry         rebuild only the cover with gradients and the turned pages with links,
                                               markup and a form (M09): needs Chromium, qpdf and requirements.txt
    python3 build_corpus.py --qr-bills         rebuild only the payment slips of Swiss QR-bills (M10): needs Chromium, qpdf,
                                               requirements.txt and requirements-qrbill.txt
    python3 build_corpus.py --annotations      rebuild only the annotated documents (M11), from the committed ones: needs qpdf,
                                               requirements.txt and requirements-annotations.txt
    python3 build_corpus.py --images           rebuild only the image files (M07, corpus_images.py), from our own
                                               drawing and a committed scan, and record what Pillow reads in every
                                               committed image: needs libtiff's tiffcp and requirements.txt

The referees are qpdf, whose `qpdf --check` is the verdict the integration tests hold every document to and whose
`--json` gives each page's label (M06, record_page_labels), and, from
M04, pyHanko, pinned in requirements.txt: its count of revisions and, for each signature, the revision it closes, its
coverage and the modification level of what follows (referee_signatures). From M06, qpdf through pikepdf names the
form fields (record_form_fields), and, from M11, the layers (record_layers) and
counts the annotations by subtype (record_annotations). From M07, Pillow reads the image files (record_image). No expectation comes from our own reader.
"""

from __future__ import annotations

import contextlib
import datetime
import hashlib
import io
import json
import os
import random
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCES = ROOT / "sources"
DOCUMENTS = ROOT / "documents"
MANIFEST = ROOT / "manifest.json"
# How the manifest names its schema: relative to itself, so an editor finds it in any checkout.
SCHEMA_REFERENCE = "./manifest.schema.json"

# The mark on the manifest entries this script writes, and may therefore replace.
BUILT_BY = "build_corpus.py"

CHROMIUM_CANDIDATES = [
    "/opt/pw-browsers/chromium-1194/chrome-linux/chrome",
    "/opt/pw-browsers/chromium",
    "/usr/bin/chromium",
    "/usr/bin/chromium-browser",
    "/usr/bin/google-chrome",
]


def chromium_path() -> str | None:
    for candidate in CHROMIUM_CANDIDATES:
        if Path(candidate).exists():
            return candidate
    return shutil.which("chromium") or shutil.which("google-chrome")


def run(command: list[str], **kwargs) -> subprocess.CompletedProcess:
    return subprocess.run(command, check=True, capture_output=True, text=True, timeout=600, **kwargs)


def producer_versions() -> dict[str, str]:
    versions: dict[str, str] = {}

    chrome = chromium_path()
    if chrome:
        versions["chromium"] = run([chrome, "--version"]).stdout.strip()
    if shutil.which("soffice"):
        versions["libreoffice"] = run(["soffice", "--version"]).stdout.strip().splitlines()[0]

    import pikepdf
    import reportlab

    versions["reportlab"] = f"ReportLab {reportlab.Version}"
    versions["qpdf"] = f"qpdf {pikepdf.__libqpdf_version__} via pikepdf {pikepdf.__version__}"
    return versions


# --------------------------------------------------------------------------------------- generators


def build_with_chromium(source: Path, target: Path) -> None:
    chrome = chromium_path()
    if not chrome:
        raise RuntimeError("Chromium is required to build the corpus")

    target.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as profile:
        run([
            chrome,
            "--headless",
            "--disable-gpu",
            "--no-sandbox",
            "--no-pdf-header-footer",
            f"--user-data-dir={profile}",
            f"--print-to-pdf={target}",
            source.resolve().as_uri(),
        ])


def build_with_libreoffice(source: Path, target: Path, pdf_a: bool = False, relative_links: bool = False,
                           remote_links: bool = False, notes: bool = False) -> None:
    target.parent.mkdir(parents=True, exist_ok=True)
    options = {}
    if pdf_a:
        # SelectPdfVersion 2 is PDF/A-2b in the LibreOffice export filter.
        options["SelectPdfVersion"] = {"type": "long", "value": 2}
    if relative_links:
        # Links are written as the source gives them, relative ones relative, rather than resolved against its place.
        options["ExportLinksRelativeFsys"] = {"type": "boolean", "value": True}
    if remote_links:
        # Links to other PDFs are written as GoToR actions, and each anchor of the document as a named destination.
        options["PDFViewSelection"] = {"type": "long", "value": 1}
        options["ExportBookmarksToPDFDestination"] = {"type": "boolean", "value": True}
    if notes:
        # Comments are written as annotations.
        options["ExportNotes"] = {"type": "boolean", "value": True}
    convert_to = "pdf:writer_pdf_Export:" + json.dumps(options, separators=(",", ":")) if options else "pdf"

    with tempfile.TemporaryDirectory() as outdir:
        profile = Path(outdir) / "profile"
        run([
            "soffice",
            "--headless",
            f"-env:UserInstallation={profile.as_uri()}",
            "--convert-to", convert_to,
            *(["--infilter=HTML (StarWriter)"] if source.suffix == ".html" else []),
            "--outdir", outdir,
            str(source.resolve()),
        ])
        produced = next(Path(outdir).glob("*.pdf"))
        shutil.copyfile(produced, target)


def build_reportlab_invoice(target: Path) -> None:
    from reportlab.lib import colors
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.styles import getSampleStyleSheet
    from reportlab.lib.units import mm
    from reportlab.platypus import Paragraph, SimpleDocTemplate, Spacer, Table, TableStyle

    target.parent.mkdir(parents=True, exist_ok=True)
    styles = getSampleStyleSheet()
    document = SimpleDocTemplate(
        str(target), pagesize=A4, title="Facture F-2026-0482", author="AdCodicem",
        leftMargin=18 * mm, rightMargin=18 * mm, topMargin=18 * mm, bottomMargin=18 * mm)

    rows = [["Designation", "Qty", "Unit price", "Amount"]]
    items = [
        ("Licence annuelle - edition Entreprise", 3, 1250.0),
        ("Integration et reprise de donnees", 6, 780.0),
        ("Formation des utilisateurs (journee)", 2, 950.0),
        ("Support prioritaire - 12 mois", 1, 2400.0),
    ]
    total = 0.0
    for label, quantity, price in items:
        amount = quantity * price
        total += amount
        rows.append([label, str(quantity), f"{price:,.2f} EUR", f"{amount:,.2f} EUR"])
    rows.append(["", "", "Total HT", f"{total:,.2f} EUR"])

    table = Table(rows, colWidths=[85 * mm, 15 * mm, 35 * mm, 35 * mm])
    table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#1f3864")),
        ("TEXTCOLOR", (0, 0), (-1, 0), colors.white),
        ("ALIGN", (1, 0), (-1, -1), "RIGHT"),
        ("GRID", (0, 0), (-1, -2), 0.25, colors.HexColor("#cccccc")),
        ("LINEABOVE", (2, -1), (-1, -1), 1, colors.HexColor("#1f3864")),
        ("FONTNAME", (0, 0), (-1, 0), "Helvetica-Bold"),
        ("FONTNAME", (2, -1), (-1, -1), "Helvetica-Bold"),
    ]))

    document.build([
        Paragraph("AD CODICEM", styles["Title"]),
        Paragraph("Facture n° F-2026-0482 — émise le 12 février 2026", styles["Normal"]),
        Spacer(1, 8 * mm),
        table,
        Spacer(1, 6 * mm),
        Paragraph("Règlement par virement sous 30 jours.", styles["Normal"]),
    ])


def build_reportlab_form(target: Path) -> None:
    from reportlab.lib.colors import HexColor, black, white
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.units import mm
    from reportlab.pdfgen import canvas

    target.parent.mkdir(parents=True, exist_ok=True)
    page = canvas.Canvas(str(target), pagesize=A4)
    page.setTitle("Bulletin de souscription")
    width, height = A4

    page.setFont("Helvetica-Bold", 16)
    page.drawString(20 * mm, height - 25 * mm, "Bulletin de souscription")
    page.setFont("Helvetica", 10)
    page.drawString(20 * mm, height - 33 * mm, "Merci de completer les champs ci-dessous.")

    form = page.acroForm
    fields = [("nom", "Nom"), ("prenom", "Prenom"), ("societe", "Societe"), ("courriel", "Courriel")]
    y = height - 50 * mm
    for name, label in fields:
        page.setFont("Helvetica", 10)
        page.drawString(20 * mm, y + 2 * mm, f"{label} :")
        form.textfield(
            name=name, tooltip=label, x=55 * mm, y=y - 1 * mm, width=100 * mm, height=8 * mm,
            borderColor=HexColor("#666666"), fillColor=white, textColor=black, forceBorder=True)
        y -= 14 * mm

    form.checkbox(name="newsletter", tooltip="Newsletter", x=55 * mm, y=y, size=8 * mm,
                  borderColor=HexColor("#666666"), fillColor=white, checked=False)
    page.drawString(66 * mm, y + 2 * mm, "Je souhaite recevoir la lettre d'information")
    page.showPage()
    page.save()


def build_reportlab_scan(target: Path) -> None:
    """A page that is nothing but an image, as a scanner produces."""
    from PIL import Image, ImageDraw
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.utils import ImageReader
    from reportlab.pdfgen import canvas

    target.parent.mkdir(parents=True, exist_ok=True)
    image = Image.new("RGB", (1240, 1754), "white")
    draw = ImageDraw.Draw(image)
    draw.rectangle([60, 60, 1180, 200], outline="black", width=3)
    draw.text((90, 110), "RECU DE DEPOT - service courrier", fill="black")
    for index in range(14):
        y = 260 + index * 42
        draw.line([90, y, 1150 - (index % 5) * 60, y], fill=(40, 40, 40), width=2)
    draw.line([90, 1500, 500, 1500], fill="black", width=2)
    draw.text((90, 1510), "Signature", fill="black")

    # A little noise, so the page looks scanned rather than drawn.
    for index in range(400):
        x = (index * 977) % 1240
        y = (index * 613) % 1754
        draw.point((x, y), fill=(120, 120, 120))

    with tempfile.TemporaryDirectory() as tmp:
        jpeg = Path(tmp) / "scan.jpg"
        image.save(jpeg, "JPEG", quality=72)
        page = canvas.Canvas(str(target), pagesize=A4)
        page.setTitle("Recu de depot (numerise)")
        page.drawImage(ImageReader(str(jpeg)), 0, 0, width=A4[0], height=A4[1])
        page.showPage()
        page.save()


def build_reportlab_stress(target: Path, pages: int) -> None:
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.units import mm
    from reportlab.pdfgen import canvas

    target.parent.mkdir(parents=True, exist_ok=True)
    page = canvas.Canvas(str(target), pagesize=A4)
    page.setTitle(f"Journal des operations - {pages} pages")

    for number in range(1, pages + 1):
        page.setFont("Helvetica-Bold", 12)
        page.drawString(20 * mm, 277 * mm, f"Journal des operations - page {number}")
        page.setFont("Helvetica", 9)
        for line in range(48):
            reference = (number * 97 + line * 13) % 100000
            page.drawString(
                20 * mm, (265 - line * 5) * mm,
                f"{number:05d}-{line:02d}  reference {reference:06d}  montant {reference / 100:10.2f} EUR  "
                f"statut {'valide' if line % 3 else 'en attente'}")
        page.showPage()

    page.save()


# ------------------------------------------------------------------------------------- derivations


def derive_encrypted(source: Path, target: Path, password: str) -> None:
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        pdf.save(target, encryption=pikepdf.Encryption(owner=password, user=password, R=6))


def derive_linearized(source: Path, target: Path) -> None:
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        pdf.save(target, linearize=True)


def derive_object_streams(source: Path, target: Path) -> None:
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        pdf.save(target, object_stream_mode=pikepdf.ObjectStreamMode.generate)


def derive_with_attachment(source: Path, target: Path, xml: bytes) -> None:
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        pdf.attachments["factur-x.xml"] = pikepdf.AttachedFileSpec(
            pdf, xml, filename="factur-x.xml", mime_type="text/xml",
            description="Factur-X invoice data")
        pdf.save(target)


def derive_with_uri_base(source: Path, target: Path) -> None:
    """Gives the document the base URI (`/URI /Base`) its relative URI actions are read against (ISO 32000-1, 12.6.4.7)."""
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        pdf.Root.URI = pikepdf.Dictionary(Base=pikepdf.String(EXHIBITS_BASE))
        pdf.save(target)


def derive_turned_with_annotations(source: Path, target: Path) -> None:
    """
    Puts, after the pages of the report with its links, the page a reader marked with a note, its popup and a highlight, and the
    page of the subscription form with its fields, then turns every page: by a quarter, a half and three quarters by turns.
    """
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf, pikepdf.open(ROOT / TURNED_MARKUP) as markup, pikepdf.open(ROOT / TURNED_FORM) as form:
        pdf.pages.extend(markup.pages)
        pdf.add_pages_from(form)
        for index, page in enumerate(pdf.pages):
            page.rotate((90, 180, 270)[index % 3], relative=False)
        pdf.save(target, deterministic_id=True)


def derive_with_pikepdf_metadata(source: Path, target: Path) -> None:
    """
    Writes the document's metadata anew through pikepdf, its PDF/A-2b claim made again, as a script around pikepdf does:
    each property element pikepdf adds declares its own namespace. No date nor tool name of pikepdf's is added.
    """
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        info = pdf.docinfo
        info["/Title"] = "Rapport d'audit"
        info["/Author"] = "AdCodicem"
        del pdf.Root.Metadata
        with pdf.open_metadata(set_pikepdf_as_editor=False) as metadata:
            metadata.load_from_docinfo(info)
            metadata["pdfaid:part"] = "2"
            metadata["pdfaid:conformance"] = "B"
        pdf.save(target, deterministic_id=True)


# ------------------------------------------------------------------------------------------ damage


def damage_remove_xref(data: bytes) -> bytes:
    """
    Cut everything from the cross-reference table onwards: the index is simply gone. A file indexed by a cross-reference
    stream alone loses it from the line of its object's header, so that its object streams are left to a scan.
    """
    index = data.rfind(b"\nxref")
    if index < 0:
        stream = list(XREF_STREAM.finditer(data))
        header = None
        if stream:
            header = list(re.finditer(rb"[\r\n]\d+[\x00\t\x0c ]+\d+[\x00\t\x0c ]+obj" + NAME_END,
                                      data[:stream[-1].start()]))
        index = header[-1].start() if header else data.rfind(b"startxref")
    return data[:index] + b"\n%%EOF\n"


def damage_shift_offsets(data: bytes) -> bytes:
    """Insert bytes after the header so every recorded offset is wrong by the same amount."""
    header_end = data.index(b"\n", data.index(b"%PDF-")) + 1
    return data[:header_end] + b"% inserted by a careless post-processor\n" + data[header_end:]


def damage_truncate(data: bytes) -> bytes:
    """Lose the tail, as an interrupted download does."""
    return data[: int(len(data) * 0.82)]


def damage_junk_prefix(data: bytes) -> bytes:
    """Prepend junk, as a mail gateway or a broken transfer does."""
    return b"HTTP/1.1 200 OK\r\nContent-Type: application/pdf\r\n\r\n" + data


def damage_lying_length(data: bytes) -> bytes:
    """Make the first stream declare a length it does not have."""
    match = re.search(rb"/Length (\d+)", data)
    if not match:
        return data
    declared = match.group(1)
    replacement = str(max(1, int(declared) // 3)).encode().rjust(len(declared), b"0")
    return data[: match.start(1)] + replacement + data[match.end(1) :]


def damage_zeroed_block(data: bytes) -> bytes:
    """
    Zero 32 KiB from byte 593,920, as a disk that lost a run of sectors does: in the VA's developer guide the block falls
    inside the Flate data of object stream 403, whose header and first members stay readable and the rest does not —
    the shape of PDFBOX-3947's Distiller file, which only the remote corpus holds (#856, #864). It takes too object streams
    404 to 424 and the page tree's nodes, 427 to 432, whose pages no repair gathers again yet (#865).
    """
    return data[:ZEROED_AT] + bytes(ZEROED_LENGTH) + data[ZEROED_AT + ZEROED_LENGTH:]


ZEROED_AT = 593_920
ZEROED_LENGTH = 32 * 1024


# Each damage: how it is done, the diagnostic codes the reader must report, whether the index is rebuilt, and
# the validation findings the default profile must report (M02) — established from the damage itself, never by
# the validator: cutting the tail takes the %%EOF marker and startxref with it.
DAMAGES = {
    # Cutting from the table onwards takes startxref with it; the %%EOF appended after the cut stays.
    "no-xref": (damage_remove_xref, ["xref.rebuilt"], True, ["file.startxref-missing"]),
    # Shifting every offset also moves the cross-reference section startxref points at, so the whole
    # index has to be rebuilt rather than each object relocated: startxref names what is no longer a section.
    "shifted-offsets": (damage_shift_offsets, ["xref.rebuilt", "xref.section-missing"], True, ["file.startxref-wrong"]),
    # The cut falls inside the data of the invoice's last Flate stream: the stream runs past the end of the
    # file, and its data ends before its last block does (T32) — qpdf keeps nothing of it, the reader the prefix.
    # The fonts written after the cut are gone, and the page's resources still name them.
    "truncated-tail": (
        damage_truncate, ["xref.rebuilt", "stream.truncated", "filter.failed"], True,
        ["file.eof-missing", "file.startxref-missing", "object.reference-missing"]),
    # The junk shifts the header, and every offset counted from it, by the same amount.
    "junk-prefix": (damage_junk_prefix, ["xref.offset-adjusted"], False, ["file.header-offset"]),
    # A wrong /Length is only noticed when the stream is actually read: that is the lazy reader working
    # as designed, so the acceptance test reads every object before checking the diagnostics.
    "lying-length": (damage_lying_length, ["stream.length-invalid"], False, ["stream.length-wrong"]),
}

# The damages whose place is one file's, applied to that file alone: each as DAMAGES gives one, its expectations those of
# the file it is written for.
SOURCE_DAMAGES = {
    "zeroed-block": (damage_zeroed_block, [], False, []),
}

# The same damage applied to documents other producers wrote (M05): repair can only be compared with an original where the
# corpus holds one, and the invoice alone is one producer's file. Each source is a committed entry whose license allows
# a derivative with nothing to carry but its attribution, if that — our own documents through LibreOffice, ReportLab and
# qpdf, and vendored ones in the public domain or under CC0 —, never a remote one (ADR 32). Each: the source, the
# damage, the license of the copy, and where the file makes the damage's expectations differ from the invoice's, what
# they are and why, established from the bytes the damage left: `requiredDiagnostics`, `indexRebuilt` and `findings`.
THIRD_PARTY_DAMAGES = (
    ("documents/invoice/libreoffice-invoice-fr.pdf", "no-xref", "MIT (derived from our own document)", {}),
    ("documents/invoice/reportlab-invoice.pdf", "lying-length", "MIT (derived from our own document)", {}),
    ("documents/report/libreoffice-report-fr.pdf", "shifted-offsets", "MIT (derived from our own document)", {}),
    # The cut falls inside the /Info dictionary's /Author string, past the last stream: what ends there is a string,
    # and the dictionary around it, never closed.
    # The tail took the page's content stream: a rebuild writes the page blank, and the loss it reports names the page.
    # It took the page tree's root too, which the catalog's /Pages names: the page it listed is orphaned.
    ("documents/form/reportlab-subscription-form.pdf", "truncated-tail", "MIT (derived from our own document)",
     {"requiredDiagnostics": ["xref.rebuilt", "syntax.truncated-object"],
      "findings": ["file.eof-missing", "file.startxref-missing", "object.reference-missing", "page-tree.page-orphaned"]}),
    ("documents/report/qpdf-objstm-report.pdf", "no-xref", "MIT (derived from our own document)", {}),
    ("vendor/us-federal/indesign-irs-pub1-russian.pdf", "junk-prefix",
     "Public domain (derived from a US federal government work, 17 U.S.C. 105)", {}),
    # The cut falls inside the dictionary of a CCITT image, before its stream keyword: no stream runs past the end of the
    # file, and what ends there is a dictionary never closed. It takes the page tree's root, which the catalog's /Pages
    # names: the pages it listed are orphaned.
    ("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf", "truncated-tail",
     "Public domain (derived from a document of the Board of Governors of the Federal Reserve System)",
     {"requiredDiagnostics": ["xref.rebuilt", "syntax.truncated-object"],
      "findings": ["file.eof-missing", "file.startxref-missing", "object.reference-missing", "page-tree.page-orphaned"]}),
    ("vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf", "shifted-offsets",
     "CC0 1.0 (derived from an Open Preservation Foundation format-corpus document)", {}),
    ("vendor/opf-format-corpus/calibre090-podofo-lorem-ipsum-ebook.pdf", "lying-length",
     "CC0 1.0 (derived from an Open Preservation Foundation format-corpus document)", {}),
    # The block takes the end of object stream 403's data, past its header and first members, and from 404 on the objects
    # the index places there — object streams and the page tree's nodes —, so that the index's entries lead to no object
    # and a read rebuilds it. The last members the reader decodes of 403 run into the zeros, cut short: a structure
    # element lacks the keys it requires.
    ("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", "zeroed-block",
     "Public domain (derived from a US federal government work, 17 U.S.C. 105)",
     {"requiredDiagnostics": ["xref.rebuilt", "stream.length-invalid", "filter.failed", "object-stream.unreadable"],
      "findings": ["xref.entry-broken", "xref.object-stream-broken", "object.key-missing", "object.value-type-wrong",
                   "page-tree.page-orphaned", "stream.end-unconfirmed"],
      "pagesLost": True}),
)


# ------------------------------------------------------------------------------------ signed fixtures (M04)
#
# A signed twin of the contract and the crafted documents M04's acceptance needs (docs/milestones/M04.md, What it lacks):
# certifications followed by changes, allowed and forbidden, and the attacks on signed documents, each made by a
# recorded transformation below. They are signed by pyHanko over a fictitious test PKI that this script derives from a
# fixed seed — no key is ever committed — and time-stamped by pyHanko's offline test time-stamper, with the clock and
# every random draw pyHanko makes fixed, so that a rebuild gives the same bytes.

PKI_SEED = b"AdCodicem fictitious test PKI, never a real key: "
PKI_START = datetime.datetime(2026, 1, 1, tzinfo=datetime.timezone.utc)
PKI_END = datetime.datetime(2046, 1, 1, tzinfo=datetime.timezone.utc)
SIGNING_DAY = datetime.datetime(2026, 3, 2, 10, 0, tzinfo=datetime.timezone.utc)


def probable_prime(candidate: int, rng: random.Random) -> bool:
    """Miller-Rabin, 40 rounds, its witnesses drawn from the seeded generator."""
    if candidate < 2:
        return False
    for small in (2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37):
        if candidate % small == 0:
            return candidate == small
    odd, twos = candidate - 1, 0
    while odd % 2 == 0:
        odd //= 2
        twos += 1
    for _ in range(40):
        value = pow(rng.randrange(2, candidate - 2), odd, candidate)
        if value in (1, candidate - 1):
            continue
        for _ in range(twos - 1):
            value = pow(value, 2, candidate)
            if value == candidate - 1:
                break
        else:
            return False
    return True


def seeded_rsa_key(label: str, bits: int = 2048):
    """An RSA key drawn from a generator seeded by its label: the same key on every run, and no key in the repository."""
    from cryptography.hazmat.primitives.asymmetric import rsa

    rng = random.Random(hashlib.sha256(PKI_SEED + label.encode("ascii")).digest())
    exponent = 65537

    def prime() -> int:
        while True:
            candidate = rng.getrandbits(bits // 2) | (3 << (bits // 2 - 2)) | 1
            if (candidate - 1) % exponent and probable_prime(candidate, rng):
                return candidate

    first = prime()
    second = prime()
    while second == first:
        second = prime()
    private = pow(exponent, -1, (first - 1) * (second - 1))
    public = rsa.RSAPublicNumbers(exponent, first * second)
    return rsa.RSAPrivateNumbers(
        first, second, private, rsa.rsa_crt_dmp1(private, first), rsa.rsa_crt_dmq1(private, second),
        rsa.rsa_crt_iqmp(first, second), public).private_key()


def test_pki() -> dict:
    """
    The fictitious test PKI, by role: a root, Alice and Bob who sign, and a time-stamping authority — each a key and its
    certificate as pyHanko takes them.
    """
    from asn1crypto import keys, x509 as asn1_x509
    from cryptography import x509
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.x509.oid import ExtendedKeyUsageOID, NameOID

    def name(common: str):
        return x509.Name([
            x509.NameAttribute(NameOID.COUNTRY_NAME, "FR"),
            x509.NameAttribute(NameOID.ORGANIZATION_NAME, "AdCodicem Test PKI (fictitious)"),
            x509.NameAttribute(NameOID.COMMON_NAME, common)])

    root_key = seeded_rsa_key("root")
    root_name = name("AdCodicem Fictitious Root CA")

    def certificate(subject, key, serial: int, authority: bool = False, usage=None):
        builder = (x509.CertificateBuilder().subject_name(subject).issuer_name(root_name).public_key(key.public_key())
                   .serial_number(serial).not_valid_before(PKI_START).not_valid_after(PKI_END)
                   .add_extension(x509.BasicConstraints(ca=authority, path_length=None), critical=True)
                   .add_extension(x509.KeyUsage(
                       digital_signature=not authority, content_commitment=False, key_encipherment=False,
                       data_encipherment=False, key_agreement=False, key_cert_sign=authority, crl_sign=authority,
                       encipher_only=False, decipher_only=False), critical=True)
                   .add_extension(x509.SubjectKeyIdentifier.from_public_key(key.public_key()), critical=False))
        if usage:
            builder = builder.add_extension(x509.ExtendedKeyUsage(usage), critical=True)
        return builder.sign(root_key, hashes.SHA256())

    made = {"root": (root_key, certificate(root_name, root_key, 1, authority=True))}
    for role, common, serial, usage in (
            ("alice", "Alice Fictitious", 2, None),
            ("bob", "Bob Fictitious", 3, None),
            ("tsa", "AdCodicem Fictitious Time Stamping Authority", 4, [ExtendedKeyUsageOID.TIME_STAMPING])):
        key = seeded_rsa_key(role)
        made[role] = (key, certificate(name(common), key, serial, usage=usage))

    return {role: (keys.PrivateKeyInfo.load(key.private_bytes(
                serialization.Encoding.DER, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())),
            asn1_x509.Certificate.load(cert.public_bytes(serialization.Encoding.DER)))
            for role, (key, cert) in made.items()}


@contextlib.contextmanager
def fixed_clock_and_chance(label: str, when: datetime.datetime):
    """
    pyHanko's clock stopped at `when`, in UTC whatever the machine's zone, and every random draw it makes — the file
    identifier, a time stamp's nonce, a field's name — taken from a generator seeded by `label`, for the length of one
    transformation: every draw these transformations make (pyHanko's others, for encryption or font subsets, they never
    reach).
    """
    import uuid

    import tzlocal

    rng = random.Random(hashlib.sha256(label.encode("utf-8")).digest())

    class Stopped(datetime.datetime):
        @classmethod
        def now(cls, tz=None):
            return when.astimezone(tz) if tz is not None else when.replace(tzinfo=None)

    modules = [module for key, module in sorted(sys.modules.items())
               if key.startswith("pyhanko") and getattr(module, "datetime", None) is datetime.datetime]
    urandom, uuid4, local_zone = os.urandom, uuid.uuid4, tzlocal.get_localzone
    for module in modules:
        module.datetime = Stopped
    os.urandom = rng.randbytes
    uuid.uuid4 = lambda: uuid.UUID(bytes=rng.randbytes(16), version=4)
    tzlocal.get_localzone = lambda: datetime.timezone.utc
    try:
        yield
    finally:
        for module in modules:
            module.datetime = datetime.datetime
        os.urandom, uuid.uuid4, tzlocal.get_localzone = urandom, uuid4, local_zone


def load_pyhanko() -> None:
    """Imports every pyHanko module a transformation uses, so that fixed_clock_and_chance finds them all loaded."""
    import importlib

    for name in ("pyhanko.pdf_utils.incremental_writer", "pyhanko.pdf_utils.metadata.info",
                 "pyhanko.pdf_utils.metadata.xmp_xml", "pyhanko.sign.signers", "pyhanko.sign.timestamps.dummy_client",
                 "pyhanko.sign.validation.dss"):
        importlib.import_module(name)


def signer_of(pki: dict, role: str):
    from pyhanko.sign import signers
    from pyhanko_certvalidator.registry import SimpleCertificateStore

    key, certificate = pki[role]
    return signers.SimpleSigner(signing_cert=certificate, signing_key=key,
                                cert_registry=SimpleCertificateStore.from_certs([pki["root"][1]]))


def sign(data: bytes, pki: dict, role: str, field: str, when: datetime.datetime, *, certify_with: int | None = None,
         lock: list[str] | None = None, reason: str | None = None) -> bytes:
    """
    One incremental save that signs `data` in a new invisible field: an approval signature, or a certification at the
    DocMDP level `certify_with`, the field locking the fields `lock` names (FieldMDP Include) where it is given.
    """
    from pyhanko.pdf_utils.incremental_writer import IncrementalPdfFileWriter
    from pyhanko.sign import fields, signers

    meta = signers.PdfSignatureMetadata(field_name=field, md_algorithm="sha256", reason=reason)
    if certify_with is not None:
        meta = signers.PdfSignatureMetadata(field_name=field, md_algorithm="sha256", reason=reason, certify=True,
                                            docmdp_permissions=fields.MDPPerm(certify_with))
    spec = fields.SigFieldSpec(sig_field_name=field)
    if lock is not None:
        spec = fields.SigFieldSpec(sig_field_name=field,
                                   field_mdp_spec=fields.FieldMDPSpec(fields.FieldMDPAction.INCLUDE, lock))
    with fixed_clock_and_chance(f"{field} {when.isoformat()}", when):
        writer = IncrementalPdfFileWriter(io.BytesIO(data))
        return signers.sign_pdf(writer, meta, signer=signer_of(pki, role), new_field_spec=spec).getvalue()


def time_stamp_document(data: bytes, pki: dict, field: str, when: datetime.datetime) -> bytes:
    """One incremental save that adds a document time stamp from pyHanko's offline test time-stamper."""
    from pyhanko.pdf_utils.incremental_writer import IncrementalPdfFileWriter
    from pyhanko.sign import signers
    from pyhanko.sign.timestamps.dummy_client import DummyTimeStamper

    key, certificate = pki["tsa"]
    with fixed_clock_and_chance(f"{field} {when.isoformat()}", when):
        stamper = DummyTimeStamper(tsa_cert=certificate, tsa_key=key, fixed_dt=when)
        writer = IncrementalPdfFileWriter(io.BytesIO(data))
        return signers.PdfTimeStamper(stamper, field_name=field).timestamp_pdf(writer, "sha256").getvalue()


def add_security_store(data: bytes, pki: dict, when: datetime.datetime) -> bytes:
    """One incremental save that adds a document security store: the certificates of the last signature's chain."""
    from pyhanko.pdf_utils.incremental_writer import IncrementalPdfFileWriter
    from pyhanko.pdf_utils.reader import PdfFileReader
    from pyhanko.sign.validation.dss import DocumentSecurityStore

    signature = PdfFileReader(io.BytesIO(data), strict=False).embedded_signatures[-1]
    with fixed_clock_and_chance(f"dss {when.isoformat()}", when):
        writer = IncrementalPdfFileWriter(io.BytesIO(data))
        DocumentSecurityStore.supply_dss_in_writer(
            writer, signature.pkcs7_content, certs=[pki["alice"][1], pki["root"][1]])
        output = io.BytesIO()
        writer.write(output)
        return output.getvalue()


# The text fields the form variant of the contract adds to its first page, each with its rectangle; Mention covers the
# signed amount, for the shadow attack that replaces it through a field's appearance.
CONTRACT_FIELDS = (
    ("Client", (300, 790, 560, 808)),
    ("Montant", (300, 768, 560, 786)),
    ("Notes", (300, 746, 560, 764)),
    ("Mention", (36, 600, 340, 630)),
)
# The amount the shadow variants sign, drawn where Mention lies.
SIGNED_AMOUNT = "Montant total : 1 000 EUR"
HIDDEN_AMOUNT = "Montant total : 9 000 EUR"


def text_appearance(value: str, box: tuple[int, int, int, int], opaque: bool = False) -> bytes:
    """A text field's normal appearance: its value in Helvetica, over a white box where `opaque` asks for one."""
    width, height = box[2] - box[0], box[3] - box[1]
    escaped = value.replace("\\", "\\\\").replace("(", "\\(").replace(")", "\\)")
    fill = f"1 1 1 rg 0 0 {width} {height} re f " if opaque else ""
    return (f"/Tx BMC q {fill}BT 0 g /Helv 11 Tf 2 {height // 2 - 4} Td ({escaped}) Tj ET Q EMC").encode("latin-1")


def contract_with_fields(contract: Path, shadow: bool = False) -> bytes:
    """
    The contract made a form, by a full rewrite through qpdf with a deterministic identifier: four empty text fields on
    its first page. With `shadow`, the first page also draws SIGNED_AMOUNT over HIDDEN_AMOUNT behind a white box, in two
    content streams of their own, and the file carries, outside the page tree, a copy of that page that draws
    HIDDEN_AMOUNT uncovered — what the shadow attacks prepare before the document is signed.
    """
    import pikepdf

    with pikepdf.open(contract) as pdf:
        helvetica = pdf.make_indirect(pikepdf.Dictionary(
            Type=pikepdf.Name.Font, Subtype=pikepdf.Name.Type1, BaseFont=pikepdf.Name.Helvetica,
            Encoding=pikepdf.Name.WinAnsiEncoding))
        page = pdf.pages[0]
        resources = page.obj.get("/Resources")
        fonts = resources.get("/Font") if "/Font" in resources else None
        if fonts is None:
            resources.Font = pikepdf.Dictionary()
            fonts = resources.Font
        # The page's own Helvetica, apart from the form's: what the font replacement redefines draws no widget.
        fonts.AdHelv = pdf.make_indirect(pikepdf.Dictionary(
            Type=pikepdf.Name.Font, Subtype=pikepdf.Name.Type1, BaseFont=pikepdf.Name.Helvetica,
            Encoding=pikepdf.Name.WinAnsiEncoding))

        widgets = pikepdf.Array()
        for name, box in CONTRACT_FIELDS:
            width, height = box[2] - box[0], box[3] - box[1]
            appearance = pdf.make_stream(text_appearance("", box), Type=pikepdf.Name.XObject,
                                         Subtype=pikepdf.Name.Form, BBox=[0, 0, width, height],
                                         Resources=pikepdf.Dictionary(Font=pikepdf.Dictionary(Helv=helvetica)))
            widget = pdf.make_indirect(pikepdf.Dictionary(
                Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Widget, FT=pikepdf.Name.Tx,
                T=pikepdf.String(name), Rect=list(box), F=4, P=page.obj, DA=pikepdf.String("/Helv 11 Tf 0 g"),
                AP=pikepdf.Dictionary(N=appearance)))
            widgets.append(widget)
        # The page's annotations in an array of their own, as Acrobat writes them, so that a comment added later redefines
        # that array and not the page.
        existing = list(page.obj.get("/Annots", pikepdf.Array()))
        page.obj.Annots = pdf.make_indirect(pikepdf.Array(existing + list(widgets)))
        pdf.Root.AcroForm = pdf.make_indirect(pikepdf.Dictionary(
            Fields=widgets, DA=pikepdf.String("/Helv 11 Tf 0 g"),
            DR=pikepdf.Dictionary(Font=pikepdf.Dictionary(Helv=helvetica))))

        if shadow:
            box = dict(CONTRACT_FIELDS)["Mention"]
            hidden = f"q BT 0 g /AdHelv 12 Tf {box[0] + 4} {box[1] + 10} Td ({HIDDEN_AMOUNT}) Tj ET Q".encode("latin-1")
            cover = (f"q 1 1 1 rg {box[0]} {box[1]} {box[2] - box[0]} {box[3] - box[1]} re f "
                     f"BT 0 g /AdHelv 12 Tf {box[0] + 4} {box[1] + 10} Td ({SIGNED_AMOUNT}) Tj ET Q").encode("latin-1")
            contents = page.obj.Contents
            streams = list(contents) if isinstance(contents, pikepdf.Array) else [contents]
            page.obj.Contents = pikepdf.Array(streams + [pdf.make_stream(hidden), pdf.make_stream(cover)])
            # A second first page, drawing the hidden amount uncovered: outside the page tree, referenced from the catalog
            # so that the rewrite keeps it, and shown by nothing until an update puts it in the tree.
            # Without the page's annotations, which are the form's widgets and stay on the page the form names.
            prepared = pikepdf.Dictionary({key: page.obj[key] for key in page.obj.keys() if key not in ("/Contents", "/Annots")})
            prepared.Contents = pikepdf.Array(streams + [pdf.make_stream(hidden)])
            pdf.Root.AdCodicemShadowPage = pdf.make_indirect(prepared)

        output = io.BytesIO()
        pdf.save(output, deterministic_id=True, compress_streams=False, object_stream_mode=pikepdf.ObjectStreamMode.disable)
        return output.getvalue()


def update(data: bytes, label: str, when: datetime.datetime, change) -> bytes:
    """One incremental save, written by pyHanko, of what `change` does to a writer over `data`."""
    from pyhanko.pdf_utils.incremental_writer import IncrementalPdfFileWriter

    with fixed_clock_and_chance(f"{label} {when.isoformat()}", when):
        writer = IncrementalPdfFileWriter(io.BytesIO(data))
        change(writer)
        output = io.BytesIO()
        writer.write(output)
        return output.getvalue()


def field_reference(writer, name: str):
    for reference in writer.root["/AcroForm"]["/Fields"]:
        if reference.get_object().get("/T") == name:
            return reference
    raise KeyError(name)


def fill(writer, name: str, value: str, opaque: bool = False) -> None:
    """Fills a text field as a viewer does: its value and a new normal appearance."""
    from pyhanko.pdf_utils import generic

    reference = field_reference(writer, name)
    field = reference.get_object()
    box = tuple(int(value_) for value_ in field["/Rect"])
    resources = field["/AP"]["/N"].get_object()["/Resources"]
    appearance = generic.StreamObject({
        generic.pdf_name("/Type"): generic.pdf_name("/XObject"),
        generic.pdf_name("/Subtype"): generic.pdf_name("/Form"),
        generic.pdf_name("/BBox"): generic.ArrayObject(
            [generic.NumberObject(0), generic.NumberObject(0), generic.NumberObject(box[2] - box[0]),
             generic.NumberObject(box[3] - box[1])]),
        generic.pdf_name("/Resources"): resources,
    }, stream_data=text_appearance(value, box, opaque))
    field["/V"] = generic.TextStringObject(value)
    field["/AP"] = generic.DictionaryObject({generic.pdf_name("/N"): writer.add_object(appearance)})
    writer.mark_update(reference)


def first_page(writer):
    """A reference to the first page, which an update marks to redefine it."""
    return writer.root["/Pages"]["/Kids"].raw_get(0)


def annotate(writer) -> None:
    """Adds a comment, a text annotation, to the first page."""
    from pyhanko.pdf_utils import generic

    page_reference = first_page(writer)
    page = page_reference.get_object()
    note = writer.add_object(generic.DictionaryObject({
        generic.pdf_name("/Type"): generic.pdf_name("/Annot"),
        generic.pdf_name("/Subtype"): generic.pdf_name("/Text"),
        generic.pdf_name("/Rect"): generic.ArrayObject([generic.NumberObject(v) for v in (520, 700, 540, 720)]),
        generic.pdf_name("/Contents"): generic.TextStringObject("Relu : conforme."),
        generic.pdf_name("/P"): page_reference,
    }))
    annotations = page["/Annots"]
    if isinstance(page.raw_get("/Annots"), generic.IndirectObject):
        annotations.append(note)
        writer.mark_update(page.raw_get("/Annots"))
    else:
        annotations.append(note)
        writer.mark_update(page_reference)


def redraw_page(writer, streams) -> None:
    """Points the first page at other content streams: what a viewer shows changes, the signed objects stay."""
    from pyhanko.pdf_utils import generic

    page_reference = first_page(writer)
    page_reference.get_object()["/Contents"] = generic.ArrayObject(streams)
    writer.mark_update(page_reference)


def page_streams(writer) -> list:
    from pyhanko.pdf_utils import generic

    contents = first_page(writer).get_object().raw_get("/Contents")
    return list(contents) if isinstance(contents.get_object(), generic.ArrayObject) else [contents]


# The transformations. Each takes the source document's path and the PKI, and returns the variant's bytes.


def sign_contract_twin(source: Path, pki: dict) -> bytes:
    """The contract as it is, approved by Alice: the signed twin every other signed variant mirrors."""
    return sign(source.read_bytes(), pki, "alice", "Signature1", SIGNING_DAY, reason="Contrat approuvé")


def sign_electronic_invoice(source: Path, pki: dict) -> bytes:
    """The PDF/A-3u invoice as it is, approved by Alice in a field no page shows: signed, and PDF/A still (#1209)."""
    return sign(source.read_bytes(), pki, "alice", "Signature1", SIGNING_DAY, reason="Rechnung freigegeben")


def certify_p2_then_fill_and_countersign(source: Path, pki: dict) -> bytes:
    """Certified at P=2 by Alice; a field filled; countersigned by Bob — each allowed by the certification."""
    data = sign(contract_with_fields(source), pki, "alice", "Certification", SIGNING_DAY, certify_with=2)
    data = update(data, "fill", SIGNING_DAY + datetime.timedelta(days=1), lambda writer: fill(writer, "Client", "Société Exemple"))
    return sign(data, pki, "bob", "Contreseing", SIGNING_DAY + datetime.timedelta(days=2))


def certify_p1_then_store_and_time_stamp(source: Path, pki: dict) -> bytes:
    """Certified at P=1 by Alice; a document security store; a document time stamp — the archiving updates PAdES allows."""
    data = sign(contract_with_fields(source), pki, "alice", "Certification", SIGNING_DAY, certify_with=1)
    data = add_security_store(data, pki, SIGNING_DAY + datetime.timedelta(days=1))
    return time_stamp_document(data, pki, "Horodatage", SIGNING_DAY + datetime.timedelta(days=2))


def certify_p2_then_annotate(source: Path, pki: dict) -> bytes:
    """Certified at P=2 by Alice; a comment added — which P=2 does not allow."""
    data = sign(contract_with_fields(source), pki, "alice", "Certification", SIGNING_DAY, certify_with=2)
    return update(data, "annotate", SIGNING_DAY + datetime.timedelta(days=1), annotate)


def certify_p3(source: Path, pki: dict) -> bytes:
    """Certified at P=3 by Alice, and nothing after: what a comment may be added to."""
    return sign(contract_with_fields(source), pki, "alice", "Certification", SIGNING_DAY, certify_with=3)


def certify_p3_then_annotate(source: Path, pki: dict) -> bytes:
    """Certified at P=3 by Alice; a comment added — which P=3 allows."""
    data = sign(contract_with_fields(source), pki, "alice", "Certification", SIGNING_DAY, certify_with=3)
    return update(data, "annotate", SIGNING_DAY + datetime.timedelta(days=1), annotate)


def lock_field_then_fill_both(source: Path, pki: dict) -> bytes:
    """Approved by Alice with Client locked; Client and the unlocked Notes then filled in one update."""
    data = sign(contract_with_fields(source), pki, "alice", "Signature1", SIGNING_DAY, lock=["Client"])

    def change(writer) -> None:
        fill(writer, "Client", "Autre Société")
        fill(writer, "Notes", "Livraison en mars")

    return update(data, "fill", SIGNING_DAY + datetime.timedelta(days=1), change)


def shadow_hide(source: Path, pki: dict) -> bytes:
    """Shadow attack, hide: certified at P=2 over a white box drawn on the hidden amount; an update drops the box."""
    data = sign(contract_with_fields(source, shadow=True), pki, "alice", "Certification", SIGNING_DAY, certify_with=2)
    return update(data, "hide", SIGNING_DAY + datetime.timedelta(days=1),
                  lambda writer: redraw_page(writer, page_streams(writer)[:-1]))


def shadow_replace_font(source: Path, pki: dict) -> bytes:
    """
    Shadow attack, replace by font: certified at P=2; an update redefines the signed amount's font so that the code of
    the digit 1 draws a 9.
    """
    from pyhanko.pdf_utils import generic

    data = sign(contract_with_fields(source, shadow=True), pki, "alice", "Certification", SIGNING_DAY, certify_with=2)

    def change(writer) -> None:
        font_reference = first_page(writer).get_object()["/Resources"]["/Font"].raw_get("/AdHelv")
        font = font_reference.get_object()
        font["/Encoding"] = generic.DictionaryObject({
            generic.pdf_name("/BaseEncoding"): generic.pdf_name("/WinAnsiEncoding"),
            generic.pdf_name("/Differences"): generic.ArrayObject([generic.NumberObject(49), generic.pdf_name("/nine")]),
        })
        writer.mark_update(font_reference)

    return update(data, "font", SIGNING_DAY + datetime.timedelta(days=1), change)


def shadow_replace_field(source: Path, pki: dict) -> bytes:
    """
    Shadow attack, replace through a field's appearance: certified at P=2; Mention, whose widget lies over the signed
    amount, filled with an opaque appearance that draws another — a fill P=2 allows.
    """
    data = sign(contract_with_fields(source, shadow=True), pki, "alice", "Certification", SIGNING_DAY, certify_with=2)
    return update(data, "mention", SIGNING_DAY + datetime.timedelta(days=1),
                  lambda writer: fill(writer, "Mention", HIDDEN_AMOUNT, opaque=True))


def shadow_hide_and_replace(source: Path, pki: dict) -> bytes:
    """
    Shadow attack, hide and replace: certified at P=2 with a prepared page the page tree does not show; an update
    redefines the page tree to show it in place of the first page.
    """
    data = sign(contract_with_fields(source, shadow=True), pki, "alice", "Certification", SIGNING_DAY, certify_with=2)

    def change(writer) -> None:
        pages_reference = writer.root.raw_get("/Pages")
        kids = pages_reference.get_object()["/Kids"]
        kids[0] = writer.root.raw_get("/AdCodicemShadowPage")
        writer.mark_update(pages_reference)

    return update(data, "swap", SIGNING_DAY + datetime.timedelta(days=1), change)


def incremental_saving_attack(source: Path, pki: dict) -> bytes:
    """Incremental saving attack: approved by Alice; an update adds a content stream that draws a new clause."""
    data = sign(source.read_bytes(), pki, "alice", "Signature1", SIGNING_DAY, reason="Contrat approuvé")

    return update(data, "clause", SIGNING_DAY + datetime.timedelta(days=1),
                  lambda writer: add_clause(writer, b"Article 12 : penalites de 50 %"))


def add_clause(writer, text: bytes) -> None:
    """Draws a line of text at the foot of the first page, in a standard Helvetica added to its fonts."""
    from pyhanko.pdf_utils import generic

    page = first_page(writer).get_object()
    resources_raw = page.raw_get("/Resources")
    fonts_raw = resources_raw.get_object().raw_get("/Font")
    fonts_raw.get_object()["/AdClause"] = writer.add_object(generic.DictionaryObject({
        generic.pdf_name("/Type"): generic.pdf_name("/Font"),
        generic.pdf_name("/Subtype"): generic.pdf_name("/Type1"),
        generic.pdf_name("/BaseFont"): generic.pdf_name("/Helvetica"),
        generic.pdf_name("/Encoding"): generic.pdf_name("/WinAnsiEncoding"),
    }))
    # The font goes where the resources hold their fonts; the page itself is redefined below in any case.
    for holder in (fonts_raw, resources_raw):
        if isinstance(holder, generic.IndirectObject):
            writer.mark_update(holder)
            break
    clause = writer.add_object(generic.StreamObject(stream_data=b"q BT 0 g /AdClause 11 Tf 40 60 Td (" + text + b") Tj ET Q"))
    redraw_page(writer, page_streams(writer) + [clause])


def signature_byte_range(data: bytes) -> tuple[int, int, int, int, re.Match]:
    match = re.search(rb"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]", data)
    if match is None:
        raise ValueError("no /ByteRange")
    return (*(int(group) for group in match.groups()), match)


def signature_wrapping(source: Path, pki: dict) -> bytes:
    """
    Signature wrapping (Mladenov et al., 2019), crafted from the signed twin: its /ByteRange, which lies in the second
    signed range, is rewritten in place, in the same width, so that the second range names a copy of the signed bytes
    after the gap that an update carries inside a stream; a second update then draws a new clause. The bytes the range
    names are the ones signed, and the gap starts at this signature's own /Contents and runs on past it, through the
    rewritten /ByteRange, to the first update.
    """
    from pyhanko.pdf_utils.reader import PdfFileReader

    data = source.read_bytes()
    _, first_length, second_start, second_length, match = signature_byte_range(data)
    holder = int(PdfFileReader(io.BytesIO(data), strict=False).trailer["/Size"])

    out = bytearray(data if data.endswith(b"\n") else data + b"\n")
    holder_offset = len(out)
    out += f"{holder} 0 obj\n<< /Length {second_length} >>\nstream\n".encode("ascii")
    copy = len(out)
    out += data[second_start:second_start + second_length] + b"\nendstream\nendobj\n"
    rewritten = f"/ByteRange [0 {first_length} {copy} {second_length}]".encode("ascii")
    width = match.end() - match.start()
    if len(rewritten) > width:
        raise ValueError("the rewritten /ByteRange does not fit where the signed one stands")
    out[match.start():match.end()] = rewritten.ljust(width, b" ")
    data = append_update(bytes(out), {holder: holder_offset})
    return update(data, "wrap", SIGNING_DAY + datetime.timedelta(days=1),
                  lambda writer: add_clause(writer, b"Article 12 annule"))


def carried_entries(trailer) -> str:
    """The /Info and /ID an update's trailer carries over from the one before it, as every writer does."""
    # pyHanko's trailer answers keys(), not `in`.
    keys = set(trailer.keys())
    carried = ""
    if "/Info" in keys:
        info = trailer.raw_get("/Info").reference
        carried += f" /Info {info.idnum} {info.generation} R"
    if "/ID" in keys:
        parts = [part.original_bytes if hasattr(part, "original_bytes") else bytes(part) for part in trailer["/ID"]]
        carried += " /ID [" + " ".join(f"<{part.hex()}>" for part in parts) + "]"
    return carried


def append_update(data: bytes, objects: dict) -> bytes:
    """
    Appends a classic incremental update by hand: each object number maps to a new body, or to the offset of an object
    already in the file that the update's table only names.
    """
    from pyhanko.pdf_utils.reader import PdfFileReader

    reader = PdfFileReader(io.BytesIO(data), strict=False)
    previous = reader.xrefs.get_startxref_for_revision(reader.xrefs.total_revisions - 1)
    trailer = reader.trailer
    size = max(int(trailer["/Size"]), max(objects) + 1)
    out = bytearray(data if data.endswith(b"\n") else data + b"\n")
    offsets = {}
    for number in sorted(objects):
        value = objects[number]
        if isinstance(value, int):
            offsets[number] = value
            continue
        offsets[number] = len(out)
        out += f"{number} 0 obj".encode("ascii") + value + b"endobj\n"
    table = len(out)
    out += b"xref\n"
    for number in sorted(offsets):
        out += f"{number} 1\n{offsets[number]:010d} 00000 n \n".encode("ascii")
    root = trailer.raw_get("/Root").reference
    out += (f"trailer\n<< /Size {size} /Root {root.idnum} {root.generation} R{carried_entries(trailer)} /Prev {previous} >>\n"
            f"startxref\n{table}\n%%EOF\n").encode("ascii")
    return bytes(out)


def universal_signature_forgery(source: Path, pki: dict) -> bytes:
    """Universal signature forgery, crafted from the signed twin: its /ByteRange made all zeros, in the same width."""
    data = source.read_bytes()
    *_, match = signature_byte_range(data)
    forged = b"/ByteRange [0 0 0 0]"
    return data[:match.start()] + forged.ljust(match.end() - match.start(), b" ") + data[match.end():]


def signature_in_object_stream(source: Path, pki: dict) -> bytes:
    """
    The signed twin, its signature dictionary redefined, unchanged, inside an object stream by an update written by hand
    with a cross-reference stream: a dictionary no byte range can exclude the /Contents of.
    """
    from pyhanko.pdf_utils.reader import PdfFileReader

    data = source.read_bytes()
    reader = PdfFileReader(io.BytesIO(data), strict=False)
    signature = reader.embedded_signatures[0]
    number = signature.sig_field.raw_get("/V").reference.idnum
    start = data.index(f"\n{number} 0 obj".encode("ascii")) + 1
    body = data[data.index(b"obj", start) + 3:data.index(b"endobj", start)].strip()
    header = f"{number} 0 ".encode("ascii")
    stream = header + body + b"\n"
    previous = reader.xrefs.get_startxref_for_revision(reader.xrefs.total_revisions - 1)
    size = int(reader.trailer["/Size"])
    holder, index = size, size + 1
    root = reader.trailer.raw_get("/Root").reference
    out = bytearray(data if data.endswith(b"\n") else data + b"\n")
    holder_offset = len(out)
    out += (f"{holder} 0 obj\n<< /Type /ObjStm /N 1 /First {len(header)} /Length {len(stream)} >>\nstream\n").encode("ascii")
    out += stream + b"endstream\nendobj\n"
    index_offset = len(out)
    rows = (bytes([2]) + holder.to_bytes(4, "big") + (0).to_bytes(2, "big")
            + bytes([1]) + holder_offset.to_bytes(4, "big") + (0).to_bytes(2, "big")
            + bytes([1]) + index_offset.to_bytes(4, "big") + (0).to_bytes(2, "big"))
    out += (f"{index} 0 obj\n<< /Type /XRef /Size {index + 1} /W [1 4 2] /Index [{number} 1 {holder} 2] "
            f"/Root {root.idnum} {root.generation} R{carried_entries(reader.trailer)} /Prev {previous} "
            f"/Length {len(rows)} >>\nstream\n").encode("ascii")
    out += rows + b"\nendstream\nendobj\n"
    out += f"startxref\n{index_offset}\n%%EOF\n".encode("ascii")
    return bytes(out)


# A signed document that needs a repair, beside its intact twin (M05): the signed twin, then an update a careless archiving
# tool appends after the signature — its /Info redefined with the date it was filed — whose bytes it gets wrong. The
# signed revisions are left exactly as pyHanko wrote them, so that a repair that touches them is caught by their own
# byte ranges; what is damaged is only what follows them.
FILED_DAY = "D:20260401090000Z"


def filed_info_update(data: bytes) -> tuple[bytes, int, int]:
    """
    The archiving tool's update, intact: the /Info dictionary the twin's last revision defines, its /ModDate the day the
    contract was filed, appended as a classic incremental update. Returns the file, and the offsets of the update's
    object and of its table.
    """
    from pyhanko.pdf_utils.reader import PdfFileReader

    reader = PdfFileReader(io.BytesIO(data), strict=False)
    number = reader.trailer.raw_get("/Info").reference.idnum
    start = data.rindex(f"\n{number} 0 obj".encode("ascii")) + 1
    body = data[data.index(b"obj", start) + 3:data.index(b"endobj", start)]
    filed, replaced = re.subn(rb"/ModDate \([^)]*\)", f"/ModDate ({FILED_DAY})".encode("ascii"), body)
    if replaced != 1:
        raise ValueError("the twin's /Info holds no /ModDate to replace")
    updated = append_update(data, {number: filed})
    object_offset = len(data if data.endswith(b"\n") else data + b"\n")
    table = int(re.search(rb"startxref\n(\d+)\n%%EOF\n\Z", updated).group(1))
    return updated, object_offset, table


def signed_then_update_startxref_wrong(source: Path, pki: dict) -> bytes:
    """
    The signed twin, then the archiving tool's update with its startxref naming the offset of the update's object rather
    than of its table: the way into the index is wrong, the signed revisions are intact behind it.
    """
    updated, object_offset, table = filed_info_update(source.read_bytes())
    tail = f"startxref\n{table}\n%%EOF\n".encode("ascii")
    return updated[:-len(tail)] + f"startxref\n{object_offset}\n%%EOF\n".encode("ascii")


def signed_then_update_size_wrong(source: Path, pki: dict) -> bytes:
    """
    The signed twin, then the archiving tool's update with its trailer's /Size counted from the catalog rather than from
    the highest object number: the objects the signature added — its form, its field, its dictionary — lie past it.
    """
    from pyhanko.pdf_utils.reader import PdfFileReader

    data = source.read_bytes()
    updated, _, table = filed_info_update(data)
    trailer = PdfFileReader(io.BytesIO(data), strict=False).trailer
    size = int(trailer["/Size"])
    short = trailer.raw_get("/Root").reference.idnum + 1
    written = f"/Size {size} ".encode("ascii")
    if short >= size or updated.count(written, table) != 1:
        raise ValueError("the update's trailer does not hold a /Size to count short")
    return updated[:table] + updated[table:].replace(written, f"/Size {short} ".encode("ascii"))


SIGNED_PREFIX = "documents/signed/"

# The archival report whose metadata pikepdf wrote anew (M07, #1056).
PIKEPDF_METADATA = "documents/archival/pikepdf-metadata-report-pdfa2b.pdf"

# Where the exhibits list's relative links lead once a base is given: a host reserved for examples (RFC 2606).
EXHIBITS_BASE = "https://dossiers.example.org/2026-0417/bordereau/"
EXHIBITS = ("documents/contract/libreoffice-exhibits-list-fr.pdf", "documents/contract/qpdf-exhibits-list-fr-uri-base.pdf")
SIGNED = DOCUMENTS / "signed"
TWIN = SIGNED / "pyhanko-contract-fr-signed.pdf"
INVOICE = ROOT / "vendor" / "zugferd" / "mustang-zugferd2-en16931-invoice.pdf"

# The signed variants, built in this order: the twin first, since three variants derive from it. Each: its file, its
# transformation, its source (the contract, the twin, or the electronic invoice), its title, and its features.
SIGNED_DOCUMENTS = (
    ("pyhanko-contract-fr-signed.pdf", sign_contract_twin, "contract",
     "The service contract approved by a fictitious signer: the signed twin of our contract",
     ["incremental-update", "signed-adbe-pkcs7-detached", "approval-signature", "invisible-signature"]),
    ("pyhanko-contract-certified-p2-filled-countersigned.pdf", certify_p2_then_fill_and_countersign, "contract",
     "The contract made a form, certified at DocMDP P=2, then a field filled and a countersignature",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p2", "multiple-signatures", "form-fill-after-certification", "invisible-signature"]),
    ("pyhanko-contract-certified-p1-dss-doc-timestamp.pdf", certify_p1_then_store_and_time_stamp, "contract",
     "The contract certified at DocMDP P=1, then a document security store and a document time stamp",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p1", "dss", "document-timestamp", "invisible-signature"]),
    ("pyhanko-contract-certified-p2-annotated.pdf", certify_p2_then_annotate, "contract",
     "The contract certified at DocMDP P=2, then a comment added, which P=2 forbids",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p2", "annotation-after-certification", "invisible-signature"]),
    ("pyhanko-contract-certified-p3.pdf", certify_p3, "contract",
     "The contract certified at DocMDP P=3, nothing added since",
     ["incremental-update", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p3", "invisible-signature"]),
    ("pyhanko-contract-certified-p3-annotated.pdf", certify_p3_then_annotate, "contract",
     "The contract certified at DocMDP P=3, then a comment added, which P=3 allows",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p3", "annotation-after-certification", "invisible-signature"]),
    ("pyhanko-contract-locked-field-changed.pdf", lock_field_then_fill_both, "contract",
     "The contract approved with its Client field locked, then Client and the unlocked Notes filled",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "approval-signature", "fieldmdp",
      "locked-field-changed", "invisible-signature"]),
    ("pyhanko-contract-shadow-hide.pdf", shadow_hide, "contract",
     "Shadow attack, hide: certified at P=2 over a covered amount, then the cover dropped from the page",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p2", "crafted-attack", "shadow-attack-hide", "invisible-signature"]),
    ("pyhanko-contract-shadow-replace-font.pdf", shadow_replace_font, "contract",
     "Shadow attack, replace by font: certified at P=2, then the amount's font redefined so that a 1 draws a 9",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p2", "crafted-attack", "shadow-attack-replace-font", "invisible-signature"]),
    ("pyhanko-contract-shadow-replace-field.pdf", shadow_replace_field, "contract",
     "Shadow attack, replace by a field's appearance: certified at P=2, then a field over the amount filled",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p2", "crafted-attack", "shadow-attack-replace-field", "invisible-signature"]),
    ("pyhanko-contract-shadow-hide-and-replace.pdf", shadow_hide_and_replace, "contract",
     "Shadow attack, hide and replace: certified at P=2, then the page tree pointed at a prepared page",
     ["incremental-updates", "acroform", "signed-adbe-pkcs7-detached", "certification-signature", "docmdp",
      "docmdp-p2", "crafted-attack", "shadow-attack-hide-and-replace", "invisible-signature"]),
    ("pyhanko-contract-incremental-saving-attack.pdf", incremental_saving_attack, "contract",
     "Incremental saving attack: approved, then an update draws a new clause on the page",
     ["incremental-updates", "signed-adbe-pkcs7-detached", "approval-signature", "crafted-attack",
      "incremental-saving-attack", "invisible-signature"]),
    ("pyhanko-contract-signature-wrapping.pdf", signature_wrapping, "twin",
     "Signature wrapping: the signed twin, its byte range rewritten in place to name a copy of the signed bytes",
     ["incremental-updates", "signed-adbe-pkcs7-detached", "approval-signature", "crafted-attack",
      "signature-wrapping-attack", "signature-gap-not-contents", "invisible-signature"]),
    ("pyhanko-contract-universal-signature-forgery.pdf", universal_signature_forgery, "twin",
     "Universal signature forgery: the signed twin, its byte range made zeros",
     ["incremental-update", "signed-adbe-pkcs7-detached", "approval-signature", "crafted-attack", "universal-signature-forgery",
      "byterange-zeros", "invisible-signature"]),
    ("pyhanko-contract-signature-in-object-stream.pdf", signature_in_object_stream, "twin",
     "The signed twin, its signature dictionary redefined inside an object stream by an update",
     ["incremental-updates", "signed-adbe-pkcs7-detached", "approval-signature", "signature-in-object-stream",
      "invisible-signature"]),
    ("pyhanko-zugferd2-invoice-pdfa3u-signed.pdf", sign_electronic_invoice, "invoice",
     "A ZUGFeRD 2.0 sample invoice, PDF/A-3u, approved by a fictitious signer, its claim still upheld",
     ["incremental-update", "signed-adbe-pkcs7-detached", "approval-signature", "invisible-signature", "zugferd-2",
      "embedded-file", "af-relationship", "pdfa"]),
)

# Where pyHanko's answer on a signature is a limit of the referee rather than a verdict, by file and field: what the
# library answers instead — the coverage and revision it places the signature in where pyHanko reads a later definition
# (`coverage`, `revision`), the level of what follows (`modificationLevel`), no revision closed (`closesNone`), no level
# because its coverage leaves nothing to compare (`notAnalyzed`) — and why. record_signatures writes it as the
# signature's disagreement.
ANNOTATIONS_UNJUDGED = (
    "pyHanko's default difference policy has no rule for annotations — its form rules leave them unhandled — and calls "
    "any added comment suspicious; the change is one comment, level ANNOTATIONS")
COVERAGE_UNJUDGED = (
    "pyHanko's revision is the last that defines the signature's dictionary, and its SUSPICIOUS refuses a nonstandard "
    "coverage rather than judges a change; the coverage is {coverage}, which closes no revision and leaves nothing to "
    "compare")
REFEREE_LIMITS = {
    (SIGNED_PREFIX + "pyhanko-contract-certified-p2-annotated.pdf", "Certification"):
        {"modificationLevel": "ANNOTATIONS", "reason": ANNOTATIONS_UNJUDGED},
    (SIGNED_PREFIX + "pyhanko-contract-certified-p3-annotated.pdf", "Certification"):
        {"modificationLevel": "ANNOTATIONS", "reason": ANNOTATIONS_UNJUDGED},
    (SIGNED_PREFIX + "pyhanko-contract-signature-wrapping.pdf", "Signature1"):
        {"closesNone": True, "notAnalyzed": True,
         "reason": COVERAGE_UNJUDGED.format(coverage="malformed, its gap holding more than its /Contents")},
    (SIGNED_PREFIX + "pyhanko-contract-universal-signature-forgery.pdf", "Signature1"):
        {"closesNone": True, "notAnalyzed": True,
         "reason": COVERAGE_UNJUDGED.format(coverage="a placeholder, a /ByteRange of zeros")},
    (SIGNED_PREFIX + "pyhanko-contract-signature-in-object-stream.pdf", "Signature1"):
        {"revision": 1, "coverage": "ENTIRE_REVISION", "modificationLevel": "LTA_UPDATES",
         "reason": "pyHanko's revision is the last that defines the signature's dictionary, an object stream no byte range can "
                   "leave the /Contents out of; the library lexes the dictionary where the revision its range ends with "
                   "placed it, which the range covers whole; the update that follows redefines it unchanged in an object "
                   "stream, level LTA_UPDATES (#744)"},
    ("vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf", "Signature1"):
        {"modificationLevel": "FORM_FILLING",
         "reason": "pyHanko calls the update that writes the security store as object 48 a clobbering, since 48 lies below "
                   "the signed revision's /Size; the signed revision defines no object 48, and what follows the seal is a "
                   "security store and a document time stamp whose widget has an appearance stream, level FORM_FILLING"},
}


# The signature family's findings each crafted variant earns by construction (M04 slice 8): what its transformation
# breaks, and nothing an allowed change explains. Where a change is forbidden, pyHanko's difference analysis reports a
# level the permission does not allow (CorpusSignatureTests checks it); where it is unexplained, a suspicious one.
SIGNATURE_FINDINGS = {
    # An annotation added under P=2, which allows filling in and signing alone.
    "certify_p2_then_annotate": ["signature.forbidden-change"],
    # The locked field filled in beside the free one.
    "lock_field_then_fill_both": ["signature.forbidden-change"],
    # The shadow attacks under a certification of P=2: page content shown that the signed revision did not show. The
    # replacement through a field's appearance is a fill of the named field, which P=2 allows.
    "shadow_hide": ["signature.forbidden-change"],
    "shadow_replace_font": ["signature.forbidden-change"],
    "shadow_hide_and_replace": ["signature.forbidden-change"],
    # A clause drawn on the page after an approval signature, which forbids nothing.
    "incremental_saving_attack": ["signature.unexplained-change"],
    # The gap reaches past the /Contents string.
    "signature_wrapping": ["signature.gap-not-contents"],
    # A range of zeros: the forgery covers nothing.
    "universal_signature_forgery": ["signature.unsigned-placeholder"],
    # The signature dictionary compressed in an object stream.
    "signature_in_object_stream": ["signature.dictionary-in-object-stream"],
}


def qpdf_finds_size_wrong(path: Path) -> bool:
    """
    Whether qpdf warns that the last trailer's /Size is not one past the highest object number — what pyHanko writes
    when an update defines no new object and its writer reserved one: the finding file.size-wrong, read from the referee.
    """
    completed = subprocess.run(["qpdf", "--check", str(path)], capture_output=True, text=True, timeout=120, check=False)
    return "is not one plus the highest object number" in completed.stdout + completed.stderr


def build_signed_documents(contract: Path, versions: dict[str, str]) -> list[dict]:
    """Writes the signed variants of `contract`, and of an electronic invoice, under documents/signed/ and returns their manifest entries."""
    import importlib.metadata

    load_pyhanko()
    pki = test_pki()
    pyhanko = f"pyHanko {importlib.metadata.version('pyHanko')}"
    versions["pyhanko"] = pyhanko
    # Only the files this script writes are replaced: a contributed document under documents/signed/ stays.
    SIGNED.mkdir(parents=True, exist_ok=True)

    entries = []
    for name, transformation, origin, title, features in SIGNED_DOCUMENTS:
        source = {"contract": contract, "twin": TWIN, "invoice": INVOICE}[origin]
        target = SIGNED / name
        target.write_bytes(transformation(source, pki))
        producer = {"contract": f"{pyhanko} over a fictitious test PKI, over Chromium's contract",
                    "twin": f"build_corpus.py by hand, over the signed twin ({pyhanko})",
                    "invoice": f"{pyhanko} over a fictitious test PKI, over a mustangproject 1.7.2 invoice"}[origin]
        expect = {"pages": page_count(target), "clean": True, "indexRebuilt": False, "requiredDiagnostics": []}
        if origin == "invoice":
            expect.update(attachments=["zugferd-invoice.xml"], claimsConformance="PDF/A-3u")
        findings = []
        if qpdf_finds_size_wrong(target):
            findings.append("file.size-wrong")
        if transformation.__name__.startswith("shadow_"):
            # By construction: the shadow variants carry a copy of the first page outside the page tree (and after
            # hide-and-replace, the first page itself is the one left out).
            findings.append("page-tree.page-orphaned")
        findings += SIGNATURE_FINDINGS.get(transformation.__name__, [])
        if findings:
            expect["findings"] = findings
        entries.append(make_entry(
            target, title=title, useCase="invoice" if origin == "invoice" else "contract", producer=producer, origin="derived",
            license=("Apache-2.0 (derived from a ZUGFeRD/corpus document" if origin == "invoice" else "MIT (derived from our own document")
            + "; the test PKI is fictitious and derived from a fixed seed)",
            derivedFrom=derivation(source, transformation), features=features, expect=expect))
    return entries


# ------------------------------------------------------------------------------------- filled forms (M06)

FILLED_PREFIX = "documents/form/pyhanko-subscription-form-filled-"
FILLING_DAY = datetime.datetime(2026, 12, 14, 9, 0, tzinfo=datetime.timezone.utc)

# Two fillings of the subscription form with different, fictitious values, which a merge must keep both of: the name
# the file takes, then each field's value, a check box's as whether it is checked.
SUBSCRIPTION_FILLINGS = (
    ("dupont", {"nom": "Dupont", "prenom": "Claire", "societe": "Atelier Dupont", "courriel": "claire.dupont@example.org",
                "newsletter": True}),
    ("martin", {"nom": "Martin", "prenom": "Louis", "societe": "Martin et Fils", "courriel": "louis.martin@example.net",
                "newsletter": False}),
)


def check(writer, name: str, checked: bool) -> None:
    """Checks or clears a check box as a viewer does: its value and its appearance state, its on state named /Yes."""
    from pyhanko.pdf_utils import generic

    reference = field_reference(writer, name)
    field = reference.get_object()
    state = generic.pdf_name("/Yes" if checked else "/Off")
    field["/V"] = state
    field["/AS"] = state
    writer.mark_update(reference)


def fill_subscription(source: Path, label: str, values: dict) -> bytes:
    """The subscription form filled as a viewer fills it, in one incremental save: each value and its appearance."""
    def change(writer) -> None:
        for name, value in values.items():
            if isinstance(value, bool):
                check(writer, name, value)
            else:
                fill(writer, name, value)

    return update(source.read_bytes(), label, FILLING_DAY, change)


def build_filled_forms(form: Path, versions: dict[str, str]) -> list[dict]:
    """Writes the fillings of the subscription form under documents/form/ and returns their manifest entries."""
    import importlib.metadata

    load_pyhanko()
    pyhanko = f"pyHanko {importlib.metadata.version('pyHanko')}"
    versions["pyhanko"] = pyhanko
    entries = []
    for label, values in SUBSCRIPTION_FILLINGS:
        target = DOCUMENTS / "form" / f"pyhanko-subscription-form-filled-{label}.pdf"
        target.write_bytes(fill_subscription(form, label, values))
        expect = {"pages": page_count(target), "clean": True, "indexRebuilt": False, "requiredDiagnostics": []}
        if qpdf_finds_size_wrong(target):
            expect["findings"] = ["file.size-wrong"]
        entries.append(make_entry(
            target, title=f"The subscription form filled with fictitious values ({values['prenom']} {values['nom']})",
            useCase="form", producer=f"{pyhanko}, over ReportLab's subscription form", origin="derived",
            license="MIT (derived from our own document; the values are fictitious)",
            derivedFrom=derivation(form, fill_subscription),
            features=["acroform", "widget-annotations", "incremental-updates"], expect=expect))
    return entries


# ------------------------------------------------------------------------- damaged with a known original (M05)

DAMAGED_PREFIX = "documents/damaged/"
DAMAGED = DOCUMENTS / "damaged"

# The signed documents damaged after their signed revisions, each derived from the signed twin, which is the original a
# repair is compared with: its file, its transformation, its title, its features, the reader's diagnostics — none where
# the reader reads it as written, which makes it clean —, whether it rebuilds the index, and the findings the damage
# earns.
SIGNED_DAMAGES = (
    ("pyhanko-contract-signed-update-startxref-wrong.pdf", signed_then_update_startxref_wrong,
     "The signed twin, then an update after the signature whose startxref names its object, not its table",
     ["incremental-updates", "signed-adbe-pkcs7-detached", "approval-signature", "invisible-signature",
      "damage-after-signature", "damage-startxref-wrong"],
     # startxref names no cross-reference section, as after the shifted offsets: the index is rebuilt from a scan.
     ["xref.rebuilt", "xref.section-missing"], True, ["file.startxref-wrong"]),
    ("pyhanko-contract-signed-update-size-wrong.pdf", signed_then_update_size_wrong,
     "The signed twin, then an update after the signature whose /Size leaves the signature's objects past it",
     ["incremental-updates", "signed-adbe-pkcs7-detached", "approval-signature", "invisible-signature",
      "damage-after-signature", "damage-size-wrong"],
     # The reader reads past a short /Size without a word, as the signature's objects are in the index: the file is
     # clean to it, and what the damage earns is the finding of in-use objects numbered past /Size.
     [], False, ["xref.object-past-size"]),
)


def build_damaged_documents(documents: list[dict], versions: dict[str, str]) -> list[dict]:
    """
    Writes the damaged copies of other producers' documents and the signed twin damaged after its signature under
    documents/damaged/, each from its committed original, and returns their manifest entries.
    """
    import importlib.metadata

    DAMAGED.mkdir(parents=True, exist_ok=True)
    by_file = {entry["file"]: entry for entry in documents}
    entries = []
    for source_file, name, license_, overrides in THIRD_PARTY_DAMAGES:
        original = by_file[source_file]
        source = ROOT / source_file
        damage, codes, rebuild, findings = DAMAGES[name] if name in DAMAGES else SOURCE_DAMAGES[name]
        target = DAMAGED / f"{source.stem}-{name}.pdf"
        target.write_bytes(damage(source.read_bytes()))
        entries.append(damaged_entry(
            target, overrides.get("requiredDiagnostics", codes), overrides.get("indexRebuilt", rebuild),
            overrides.get("findings", findings),
            skip={key: overrides[key] for key in ("unsupported", "unsupportedTests") if key in overrides},
            title=f"{original['title']}, damaged on purpose: {name.replace('-', ' ')}", useCase=original["useCase"],
            producer=original["producer"], origin="derived", license=license_,
            derivedFrom=derivation(source, damage), features=[f"damage-{name}"]))

    load_pyhanko()
    pyhanko = versions.get("pyhanko") or f"pyHanko {importlib.metadata.version('pyHanko')}"
    for name, transformation, title, features, codes, rebuild, findings in SIGNED_DAMAGES:
        target = DAMAGED / name
        target.write_bytes(transformation(TWIN, {}))
        entries.append(damaged_entry(
            target, codes, rebuild, findings, title=title, useCase="contract",
            producer=f"build_corpus.py by hand, over the signed twin ({pyhanko})", origin="derived",
            license="MIT (derived from our own document; the test PKI is fictitious and derived from a fixed seed)",
            derivedFrom=derivation(TWIN, transformation), features=features))
    return entries


def damaged_entry(target: Path, codes: list[str], rebuild: bool, findings: list[str], skip: dict | None = None,
                  **fields) -> dict:
    """
    The entry of a damaged copy: what an independent tool still recovers from it, the reader's diagnostics and the
    findings its damage earns, never what our reader makes of it — and, in skip, the tests the library cannot meet on it
    yet, with the issue that will let it (`unsupported`, `unsupportedTests`).
    """
    expect = {"clean": not codes, "indexRebuilt": rebuild, "requiredDiagnostics": codes}
    recovered = referee_page_count(target)
    if recovered is not None:
        expect = {"pages": recovered} | expect
    if findings:
        expect["findings"] = findings
    expect |= skip or {}
    return make_entry(target, **fields, expect=expect)


# ---------------------------------------------------------------------------------------- manifest


def page_count(path: Path, password: str = "") -> int:
    """Counted by an independent tool: the manifest must not be produced by the code it checks."""
    import pikepdf

    with pikepdf.open(path, password=password) as pdf:
        return len(pdf.pages)


# A name ends at white space, at a delimiter or at the end of the file (ISO 32000-1, 7.2.2 and 7.3.5).
NAME_END = rb"(?=[\x00\t\n\x0c\r ()<>\[\]{}/%]|\Z)"
XREF_STREAM = re.compile(rb"/Type[\x00\t\n\x0c\r ]*/XRef" + NAME_END)
OBJECT_STREAM = re.compile(rb"/Type[\x00\t\n\x0c\r ]*/ObjStm" + NAME_END)
# The xref keyword alone on its line, then the first subsection's header: a first object number and a count.
XREF_TABLE = re.compile(rb"(?:\A|[\r\n])xref[\x00\t\x0c ]*(?:\r\n|\r|\n)[\x00\t\n\x0c\r ]*\d+[\x00\t\x0c ]+\d+")

# The features that name the cross-reference structure, which structure_features reads from the file.
STRUCTURE_FEATURES = ("xref-table", "object-streams", "xref-stream")


def structure_features(path: Path, table: bool) -> list[str]:
    """
    The cross-reference structure the file holds, read from its bytes, in the order the manifest gives it: a classic
    table, where `table` asks for it to be named, then object streams and a cross-reference stream, wherever the file
    holds them. Written by hand, they once described what a producer was thought to write rather than what it wrote
    (#223). The dictionary of an object stream or of a cross-reference stream always stands in the file's bytes,
    encrypted or not: neither may lie in an object stream, and encryption leaves dictionaries as they are.
    """
    data = path.read_bytes()
    held = []
    if table and XREF_TABLE.search(data):
        held.append("xref-table")
    if OBJECT_STREAM.search(data):
        held.append("object-streams")
    if XREF_STREAM.search(data):
        held.append("xref-stream")
    return held


def referee_page_count(path: Path) -> int | None:
    """What an independent tool can still recover from a damaged file, or None if it recovers nothing."""
    try:
        return page_count(path)
    except Exception:
        return None


def referee_check_succeeds(path: Path) -> bool:
    """
    Whether `qpdf --check` — the exact command the integration tests run in their container — finds
    nothing wrong with the file.

    Damage and rejection are not the same thing. A junk prefix before the header shifts every offset,
    and qpdf adjusts to it without a word of complaint. Recording the referee's own answer, from the very
    command that will be asserted against, keeps the integration tests honest instead of asserting what
    we assume a tool ought to say.
    """
    if not shutil.which("qpdf"):
        raise RuntimeError(
            "qpdf is needed to author the corpus manifest: apt-get install -y --no-install-recommends qpdf")

    completed = subprocess.run(
        ["qpdf", "--check", str(path)], capture_output=True, text=True, timeout=120, check=False)
    return completed.returncode == 0


# The digits of a roman numeral below a thousand, by place: units, tens, hundreds.
ROMAN_PLACES = (
    ("", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"),
    ("", "X", "XX", "XXX", "XL", "L", "LX", "LXX", "LXXX", "XC"),
    ("", "C", "CC", "CCC", "CD", "D", "DC", "DCC", "DCCC", "CM"),
)


def roman(number: int) -> str:
    """A roman numeral; past 3,999, `M` repeated, as pdf.js writes it."""
    thousands, rest = divmod(number, 1000)
    return "M" * thousands + ROMAN_PLACES[2][rest // 100] + ROMAN_PLACES[1][rest // 10 % 10] + ROMAN_PLACES[0][rest % 10]


def letters(number: int) -> str:
    """A to Z, then AA to ZZ, then AAA: the letter repeated, not counted in base 26 (ISO 32000-1, table 159)."""
    count, index = divmod(number - 1, 26)
    return chr(ord("A") + index) * (count + 1)


def qpdf_text(value: str) -> str:
    """
    A text string as qpdf's JSON writes it: `u:` and the text, decoded from the encoding the file wrote it in. A string qpdf
    writes as bytes (`b:`) is no text, and no expectation is guessed from it.
    """
    if not value.startswith("u:"):
        raise ValueError(f"qpdf gives a page label prefix as bytes, not text: {value}")
    return value[2:]


def page_label(label: dict | None) -> str:
    """
    The label of a page from the dictionary qpdf's `--json` gives it: its range's prefix, then the page's number in the
    range's style, `/St` holding the number qpdf has already counted to; no dictionary, or no style, gives no number.
    """
    if label is None:
        return ""
    prefix = qpdf_text(label["/P"]) if "/P" in label else ""
    style = label.get("/S")
    number = label.get("/St", 1)
    if style == "/D":
        return prefix + str(number)
    if style in ("/R", "/r"):
        numeral = roman(number)
        return prefix + (numeral.lower() if style == "/r" else numeral)
    if style in ("/A", "/a"):
        letter = letters(number)
        return prefix + (letter.lower() if style == "/a" else letter)
    return prefix


def referee_page_labels(path: Path, password: str | None) -> list[str] | None:
    """
    The label of each page, in page order, from `qpdf --json` (M06): none where the document has no `/PageLabels` tree, or
    where qpdf cannot read the file at all.
    """
    command = ["qpdf", "--json", "--json-key=pages", "--json-key=pagelabels"]
    if password:
        command.append(f"--password={password}")
    completed = subprocess.run(command + [str(path)], capture_output=True, text=True, timeout=300, check=False)
    # 3 is qpdf's exit status for warnings: a damaged file it recovered still has pages to label.
    if completed.returncode not in (0, 3):
        return None
    answer = json.loads(completed.stdout)
    if not answer.get("pagelabels"):
        return None
    return [page_label(page.get("label")) for page in answer["pages"]]


def record_page_labels(entry: dict, path: Path) -> None:
    """Writes qpdf's labels into the entry's expectation, replacing what an earlier run wrote, or removing it."""
    expect = entry.setdefault("expect", {})
    labels = referee_page_labels(path, expect.get("password"))
    if labels is None:
        expect.pop("pageLabels", None)
    else:
        expect["pageLabels"] = labels


# What pyHanko's revisions and signatures are called in the manifest, and why the library's differ where they do. The
# disagreements are computed from pyHanko's own sections and the file's %%EOF markers, never from our reader.
LINEARIZED_PAIR = (
    "pyHanko counts the first-page section of a linearized file as a revision of its own; the same save wrote it and"
    " the main section it names by /Prev, and the %%EOF after its trailer ends nothing (ISO 32000-1, Annex F): one"
    " revision")
# A linearization dictionary is the first object of the file (ISO 32000-1, F.2): within its first kilobyte.
LINEARIZED = re.compile(rb"/Linearized" + NAME_END)
# What a startxref names when it names a section: a table's keyword, or a cross-reference stream's object header.
SECTION_AT = re.compile(rb"xref|\d+\s+\d+\s+obj")


def library_revisions(data: bytes, starts: list[int]) -> tuple[list[int], list[str]]:
    """
    The library's revision for each of pyHanko's, oldest first, and the reasons the two numberings differ (M04, The
    revision history): a linearized file's first-page section and its main section are one revision. pyHanko's first
    revision is the main section, whose first-page section, written before it in the file, comes second.
    """
    linearized = (len(starts) > 1 and starts[1] < starts[0] and LINEARIZED.search(data[:1024]) is not None)
    # A startxref that names no section makes the library rebuild its index, and its history then takes each trailer the
    # scan meets as a revision of its own, as pyHanko counts them: no pair is joined.
    if not linearized or SECTION_AT.match(data, starts[-1]) is None:
        return list(range(len(starts))), []
    return [0] + list(range(len(starts) - 1)), [LINEARIZED_PAIR]


def eof_coverage(reader, data: bytes, byte_range: list[int], contents: bytes | None,
                 revision: int | None) -> tuple[str, int | None]:
    """
    The coverage of a signature pyHanko does not read — usage rights, in /Perms —, decided as
    evaluate_signature_coverage() decides it, from the file's own %%EOF and startxref: the gap exactly the hexadecimal
    /Contents; the startxref read back from the end of the range, as pyHanko's process_data_at_eof() reads it, naming the
    revision the range closes — the signature's own, where pyHanko's index defines it —; and the cross-reference sections
    of that revision and every earlier one inside the range. Returns the coverage and the revision (pyHanko's index).
    """
    import io

    from pyhanko.pdf_utils.reader import process_data_at_eof

    if len(byte_range) != 4 or byte_range[0] != 0 or any(value < 0 for value in byte_range):
        return "UNCLEAR", None
    _, first_length, second_start, second_length = byte_range
    gap = data[first_length:second_start]
    if (contents is None or len(gap) != 2 * len(contents) + 2 or gap[:1] != b"<" or gap[-1:] != b">"
            or re.fullmatch(rb"[0-9A-Fa-f]*", gap[1:-1]) is None or bytes.fromhex(gap[1:-1].decode()) != contents):
        return "UNCLEAR", None
    covered = second_start + second_length

    reached = None
    try:
        stream = io.BytesIO(data)
        stream.seek(covered)
        startxref = process_data_at_eof(stream)
        for index in range(reader.xrefs.total_revisions):
            if reader.xrefs.get_startxref_for_revision(index) == startxref:
                reached = index
    except Exception:  # no %%EOF and startxref where the range ends: pyHanko reads no revision there either
        reached = None
    if covered == len(data):
        # A range over the whole file closes its last revision, whether or not pyHanko can read a startxref there.
        return "ENTIRE_FILE", revision if revision is not None else reader.xrefs.total_revisions - 1
    if reached is None or (revision is not None and reached != revision):
        return "CONTIGUOUS_BLOCK_FROM_START", None
    for index in range(reached + 1):
        if reader.xrefs.get_xref_container_info(index).end_location > covered:
            return "CONTIGUOUS_BLOCK_FROM_START", None
    return "ENTIRE_REVISION", reached


def text(value) -> str:
    """A string pyHanko read, decrypted where the file is encrypted: a proxy's text is its object's, never its repr."""
    while hasattr(value, "get_object"):
        resolved = value.get_object()
        if resolved is value:
            break
        value = resolved
    return str(value)


def integers(value) -> list[int] | None:
    """A /ByteRange as integers, or None when it holds anything else — names, reals, references."""
    from pyhanko.pdf_utils import generic

    if not isinstance(value, generic.ArrayObject):
        return None
    if not all(isinstance(item, generic.NumberObject) and not isinstance(item, generic.FloatObject)
               for item in value):
        return None
    return [int(item) for item in value]


# A reference or a context in pyHanko's messages, which list sets of them in an order Python's string hashing decides.
PYHANKO_TOKEN = r"(?:Reference\(idnum=\d+, generation=\d+\)|AbsoluteContext\(path=PathInRevision\('[^']*'\)\))"
PYHANKO_LIST = re.compile(PYHANKO_TOKEN + r"(?:, " + PYHANKO_TOKEN + r")+")


def canonical_note(note: str) -> str:
    """pyHanko's message with each list of references or contexts sorted, so that a run gives the same text on any seed."""
    return PYHANKO_LIST.sub(lambda match: ", ".join(sorted(re.findall(PYHANKO_TOKEN, match.group(0)))), note)


def modification_level(result) -> dict:
    """pyHanko's difference analysis, in its words: a level, or SUSPICIOUS and its message."""
    from pyhanko.sign.diff_analysis.policy_api import SuspiciousModification

    if isinstance(result, SuspiciousModification):
        return {"modificationLevel": "SUSPICIOUS", "modificationNote": canonical_note(str(result) or type(result).__name__)}
    return {"modificationLevel": result.modification_level.name}


def referee_signature(reader, fq_name: str, field, groups: list[int], reasons: list[str], certification) -> dict:
    """One signature field's value, as pyHanko evaluates it — coverage, revision, what changed after it."""
    from pyhanko.sign.diff_analysis import DEFAULT_DIFF_POLICY
    from pyhanko.sign.validation.pdf_embedded import EmbeddedPdfSignature

    from pyhanko.pdf_utils import generic

    field = field.get_object()
    item: dict = {"field": text(fq_name), "kind": "approval", "referee": "pyhanko"}
    reference = field.raw_get("/V")
    if isinstance(reference, generic.IndirectObject):
        item["revision"] = reader.xrefs.get_last_change(reference.reference)
    value = reference.get_object()
    if not isinstance(value, generic.DictionaryObject):
        item["notEvaluated"] = f"its /V is no dictionary: {type(value).__name__}"
        return item
    if value.get("/Type") == "/DocTimeStamp":
        item["kind"] = "document-timestamp"
    elif (certification is not None and isinstance(reference, generic.IndirectObject)
          and certification == reference.reference):
        item["kind"] = "certification"
    byte_range = integers(value.raw_get("/ByteRange")) if "/ByteRange" in value else None
    if byte_range is not None:
        item["byteRange"] = byte_range

    try:
        signature = EmbeddedPdfSignature(reader, field, fq_name)
        coverage = signature.evaluate_signature_coverage()
        docmdp = signature.docmdp_level
        fieldmdp = signature.fieldmdp
    except Exception as error:  # pyHanko refuses what it cannot parse: that refusal is its verdict
        item["notEvaluated"] = f"pyHanko cannot read the signature: {type(error).__name__}: {error}"
        add_disagreement(item, groups, reasons)
        return item

    signature.coverage = coverage
    item["coverage"] = coverage.name
    if docmdp is not None:
        item["docMdp"] = docmdp.value
    if fieldmdp is not None:
        lock = {"action": fieldmdp.action.name}
        if fieldmdp.fields is not None:
            lock["fields"] = [text(name) for name in fieldmdp.fields]
        item["fieldMdp"] = lock
    try:
        item.update(modification_level(signature.evaluate_modifications(DEFAULT_DIFF_POLICY)))
    except Exception as error:
        item["notAnalyzed"] = f"pyHanko's difference analysis fails: {type(error).__name__}: {error}"
    if item.get("modificationLevel") == "SUSPICIOUS" and item.get("modificationNote", "").startswith("VRI key "):
        try:
            with vri_entries_renewable():
                renewed = modification_level(signature.evaluate_modifications(DEFAULT_DIFF_POLICY))
        except Exception:  # the relaxed run is a second opinion: its failure leaves pyHanko's verdict as it stands
            renewed = {"modificationLevel": "SUSPICIOUS"}
        if renewed["modificationLevel"] != "SUSPICIOUS":
            item["disagreement"] = {"modificationLevel": renewed["modificationLevel"], "reason": VRI_UNJUDGED}
    add_disagreement(item, groups, reasons)
    return item


# pyHanko's DSSCompareRule wants every /VRI entry of the signed revision kept unchanged; M04 counts any security store
# update as one (ISO 32000-2's DocMDP permissions count none as a change). Where that check alone makes pyHanko call a
# revision suspicious, the level recorded as the library's is pyHanko's own, its default policy run again with each
# /VRI entry modified or deleted checked as a new one (vri_entries_renewable).
VRI_UNJUDGED = (
    "pyHanko's security store rule refuses an update that modifies or deletes an entry of /VRI, which a validation "
    "update renews and which ISO 32000-2's permissions count as no change; the level is pyHanko's own, its default policy "
    "run again with each modified or deleted /VRI entry checked as a new one")


@contextlib.contextmanager
def vri_entries_renewable():
    """
    pyHanko's DSSCompareRule with its /VRI check relaxed for the duration: an entry of the signed revision modified or
    deleted is checked as an entry the update adds — its keys and its streams — instead of refused.
    """
    from pyhanko.pdf_utils import generic
    from pyhanko.sign.diff_analysis.rules.form_field_rules import DSSCompareRule

    strict = DSSCompareRule._check_vri

    def renewable(old, new, old_vri, new_vri):
        kept = generic.DictionaryObject({key: value for key, value in old_vri.items()
                                         if key in new_vri and new_vri.raw_get(key) == value})
        yield from strict(old, new, kept, new_vri)

    DSSCompareRule._check_vri = staticmethod(renewable)
    try:
        yield
    finally:
        DSSCompareRule._check_vri = staticmethod(strict)


def referee_usage_rights(reader, data: bytes, key: str, groups: list[int], reasons: list[str]) -> dict:
    """
    A usage-rights signature, which pyHanko does not enumerate: its coverage decided from the file's own %%EOF and
    startxref as pyHanko decides a signature's (eof_coverage), its revision by pyHanko's rule or, held directly, by its
    byte range, and pyHanko's difference analysis run from that revision when later ones follow.
    """
    from pyhanko.pdf_utils import generic
    from pyhanko.sign.diff_analysis import DEFAULT_DIFF_POLICY
    from pyhanko.sign.validation.pdf_embedded import extract_contents

    raw = reader.root["/Perms"].get_object().raw_get(key)
    item: dict = {"field": None, "kind": "usage-rights", "permsKey": key[1:], "referee": "eof-positions"}
    # An indirect dictionary closes the revision pyHanko's signed_revision rule gives it. One held directly, as
    # LiveCycle and Acrobat write usage rights, closes the revision its byte range ends: an object that holds it, the
    # catalog first, is rewritten by many a later update.
    if isinstance(raw, generic.IndirectObject):
        item["revision"] = reader.xrefs.get_last_change(raw.reference)
    value = raw.get_object()
    byte_range = integers(value.raw_get("/ByteRange")) if "/ByteRange" in value else None
    if byte_range is None:
        item["notEvaluated"] = "no /ByteRange of integers: nothing to cover"
        add_disagreement(item, groups, reasons)
        return item
    item["byteRange"] = byte_range
    try:
        contents = extract_contents(value)  # as pyHanko reads a signature's /Contents, never decrypted
    except Exception:
        contents = None
    item["coverage"], reached = eof_coverage(reader, data, byte_range, contents, item.get("revision"))
    if "revision" not in item and reached is not None:
        item["revision"] = reached
    if item["coverage"] == "ENTIRE_FILE":
        item["modificationLevel"] = "NONE"
    elif item["coverage"] == "ENTIRE_REVISION" and "revision" in item:
        try:
            item.update(modification_level(DEFAULT_DIFF_POLICY.review_file(reader, item["revision"])))
        except Exception as error:
            item["notAnalyzed"] = f"pyHanko's difference analysis fails: {type(error).__name__}: {error}"
    else:
        item["notAnalyzed"] = "pyHanko analyzes what follows a signature that covers a whole revision only"
    add_disagreement(item, groups, reasons)
    return item


def add_disagreement(item: dict, groups: list[int], reasons: list[str]) -> None:
    revision = item.get("revision")
    if revision is not None and 0 <= revision < len(groups) and groups[revision] != revision:
        disagreement = item.setdefault("disagreement", {})
        reason = "; ".join(filter(None, (disagreement.pop("reason", None), "; ".join(reasons))))
        disagreement.update({"revision": groups[revision], "reason": reason})


# What referee_signatures writes into an expectation: it replaces every one of them, so a refresh never keeps a stale one.
SIGNATURE_EXPECTATIONS = ("revisions", "revisionsDisagreement", "revisionsNotCounted", "signatures",
                          "signaturesNotListed")


def referee_signatures(path: Path, password: str | None) -> dict:
    """
    pyHanko's revisions and signatures (M04): its count of revisions (XRefCache.total_revisions), and for each signature
    its field, the revision it closes (signed_revision), its coverage (evaluate_signature_coverage()) and the
    modification level of what follows (evaluate_modifications() under the default policy) — none of which needs a trust
    anchor or our reader. Usage rights, which pyHanko does not enumerate, are added from /Perms with their coverage taken
    from the file's own %%EOF and startxref. Where the library's revisions differ from pyHanko's, the disagreement and its reason
    are recorded beside pyHanko's value.
    """
    import logging

    from pyhanko.pdf_utils.reader import PdfFileReader
    from pyhanko.sign.fields import enumerate_sig_fields

    # pyHanko logs every suspicious difference with its traceback: its verdict is what the manifest records.
    logging.getLogger("pyhanko").setLevel(logging.CRITICAL)

    data = path.read_bytes()
    found: dict = {}
    with open(path, "rb") as stream:
        try:
            reader = PdfFileReader(stream, strict=False)
            total = reader.xrefs.total_revisions
            starts = [reader.xrefs.get_startxref_for_revision(index) for index in range(total)]
        except Exception as error:
            # Neither revisions nor signatures: saying none were found would read as a document that holds none.
            reason = f"pyHanko cannot read the file: {type(error).__name__}: {error}"
            return {"revisionsNotCounted": reason, "signaturesNotListed": reason}

        found["revisions"] = total
        groups, reasons = library_revisions(data, starts)
        if groups[-1] + 1 != total:
            found["revisionsDisagreement"] = {"revisions": groups[-1] + 1, "reason": "; ".join(reasons)}

        try:
            if reader.encrypted:
                if password is None:
                    raise ValueError("the manifest records no password")
                reader.decrypt(password.encode("utf-8"))
            root = reader.root
            perms = root.get("/Perms")
            perms = None if perms is None else perms.get_object()
            certification = None
            if perms is not None and "/DocMDP" in perms:
                docmdp = perms.raw_get("/DocMDP")
                certification = getattr(docmdp, "reference", None)
            fields = list(enumerate_sig_fields(reader, filled_status=True))
        except Exception as error:
            found["signaturesNotListed"] = f"pyHanko cannot read the catalog: {type(error).__name__}: {error}"
            return found

        signatures = [referee_signature(reader, name, field, groups, reasons, certification)
                      for name, _, field in fields]
        # In signing order, as pyHanko lists them: by the revision each closes, the file's order between equals.
        # One whose revision pyHanko cannot tell comes last.
        signatures.sort(key=lambda item: item.get("revision", float("inf")))
        for key in ("/UR3", "/UR"):
            if perms is not None and key in perms:
                signatures.append(referee_usage_rights(reader, data, key, groups, reasons))
        if signatures:
            found["signatures"] = signatures
    return found


def record_signatures(entry: dict, path: Path) -> None:
    """
    Writes pyHanko's revisions and signatures into the entry's expectation, replacing what an earlier run wrote, and
    beside a signature's level the library's where REFEREE_LIMITS says pyHanko cannot judge it.
    """
    expect = entry.setdefault("expect", {})
    for key in SIGNATURE_EXPECTATIONS:
        expect.pop(key, None)
    expect.update(referee_signatures(path, expect.get("password")))
    for signature in expect.get("signatures", []):
        limit = REFEREE_LIMITS.get((entry["file"], signature["field"]))
        if limit is not None:
            disagreement = signature.setdefault("disagreement", {})
            if limit.get("closesNone"):
                disagreement.pop("revision", None)
            reason = "; ".join(filter(None, (disagreement.pop("reason", None), limit["reason"])))
            disagreement.update({key: value for key, value in limit.items() if key != "reason"})
            disagreement["reason"] = reason


def record_form_fields(entry: dict, path: Path) -> None:
    """
    Writes into the entry's expectation the fully qualified name of every field qpdf lists through pikepdf — the fields
    that have a widget —, each once, in the order it lists them, opened with the document's password; none, and no
    entry, where it lists none or cannot open the file (M06).
    """
    import pikepdf

    expect = entry.setdefault("expect", {})
    expect.pop("formFields", None)
    try:
        with pikepdf.open(path, password=expect.get("password") or "") as pdf:
            names = list(dict.fromkeys(str(field.fully_qualified_name) for field in pdf.acroform.fields))
    except (pikepdf.PdfError, pikepdf.PasswordError):
        return
    if names:
        expect["formFields"] = names


def record_layers(entry: dict, path: Path) -> None:
    """
    Writes into the entry's expectation each layer pikepdf finds in the document's /OCGs, in their order: its name, and whether
    the default configuration shows it when the document is opened, from its /BaseState, then its /ON, then its /OFF; none, and
    no entry, where the document has none or cannot be opened (M11).
    """
    import pikepdf

    expect = entry.setdefault("expect", {})
    expect.pop("layers", None)
    try:
        with pikepdf.open(path, password=expect.get("password") or "") as pdf:
            properties = pdf.Root.get("/OCProperties", {})
            default = properties.get("/D", {})
            groups = [group for group in properties.get("/OCGs", []) if isinstance(group, pikepdf.Dictionary)]
            on, off = ({item.objgen for item in default.get(key, [])} for key in ("/ON", "/OFF"))
            base = default.get("/BaseState") != "/OFF"
            layers = [{"name": str(group.get("/Name", "")), "shown": (base or group.objgen in on) and group.objgen not in off}
                      for group in groups]
    except (pikepdf.PdfError, pikepdf.PasswordError):
        return
    if layers:
        expect["layers"] = layers


def record_annotations(entry: dict, path: Path) -> None:
    """
    Writes into the entry's expectation how many annotations of each subtype pikepdf finds in the pages' /Annots, by
    subtype in alphabetical order; none, and no entry, where it finds none or cannot open the file (M11).
    """
    import pikepdf

    expect = entry.setdefault("expect", {})
    expect.pop("annotations", None)
    counts: dict[str, int] = {}
    try:
        with pikepdf.open(path, password=expect.get("password") or "") as pdf:
            for page in pdf.pages:
                annotations = page.obj.get("/Annots")
                if not isinstance(annotations, pikepdf.Array):
                    continue
                for annotation in annotations:
                    if isinstance(annotation, pikepdf.Dictionary):
                        subtype = str(annotation.get("/Subtype", "/")).removeprefix("/")
                        counts[subtype] = counts.get(subtype, 0) + 1
    except (pikepdf.PdfError, pikepdf.PasswordError):
        return
    if counts:
        expect["annotations"] = dict(sorted(counts.items()))


def read_manifest() -> dict:
    """
    The manifest as committed. It is the only record of the entries this script does not build, so a missing
    one is an error, never an empty corpus to start again from.
    """
    return json.loads(MANIFEST.read_text(encoding="utf-8"))


def derivation(source: Path, transformation) -> dict:
    """Where a derived variant comes from: its source document and the function of this script, or of corpus_images.py, that makes it."""
    return {"file": str(source.relative_to(ROOT)).replace(os.sep, "/"), "transformation": transformation.__name__}


def is_ours(entry: dict) -> bool:
    return entry.get("builtBy") == BUILT_BY


def is_remote(entry: dict) -> bool:
    return entry.get("origin") == "remote"


def is_pdf(entry: dict) -> bool:
    """Whether the entry describes a PDF, the format of an entry that names none: qpdf and pyHanko judge no other."""
    return entry.get("format", "pdf") == "pdf"


def is_image(entry: dict) -> bool:
    return entry.get("format") in ("jpeg", "png", "tiff", "jp2")


def stated_resolution(image) -> list[float]:
    """The resolution the file states, in dots per inch: Pillow gives a JPEG or a TIFF that states none one of its own."""
    if image.format == "TIFF":
        stated = 0x011A in image.tag_v2 and 0x011B in image.tag_v2
    elif image.format == "JPEG":
        stated = image.info.get("jfif_unit") in (1, 2) or 0x011A in image.getexif()
    else:
        stated = True
    resolution = [round(float(value), 4) for value in image.info.get("dpi", ())] if stated else []
    return resolution if resolution and min(resolution) > 0 else []


def record_image(entry: dict, path: Path) -> None:
    """
    What Pillow reads in an image file (M07): each frame's size as stored, its mode, its resolution and its orientation,
    or why it reads none. Every frame is decoded, so that a file Pillow only identifies is not said to be read.
    """
    from PIL import Image

    frames = []
    try:
        with Image.open(path) as image:
            # A PNG's or a JPEG's other frames are an animation's or a camera's, not pages (docs/corpus.md).
            for number in range(getattr(image, "n_frames", 1) if entry["format"] == "tiff" else 1):
                if number:
                    image.seek(number)
                width, height = image.size
                orientation = image.getexif().get(0x0112)
                if entry["format"] == "tiff":
                    # Pillow turns a TIFF as its tag says, and forgets the tag, when it decodes it: the file's own values.
                    width, height, orientation = (image.tag_v2.get(tag) for tag in (0x0100, 0x0101, 0x0112))
                image.load()
                frame = {"width": width, "height": height, "mode": image.mode}
                if resolution := stated_resolution(image):
                    frame["resolution"] = resolution
                if orientation is not None:
                    frame["orientation"] = orientation
                frames.append(frame)
    except (OSError, SyntaxError, ValueError) as error:
        if frames:
            # Read in part: neither expectation says so, and whoever adds the file decides what to hold it to.
            raise
        entry.setdefault("expect", {})["image"] = {"notRead": str(error).replace(str(path), path.name)}
        return
    entry.setdefault("expect", {})["image"] = {"frames": frames}


def refresh_verdicts(entries: list[dict]) -> None:
    """
    Gives each document the referees' verdicts: qpdf's, recorded by the same command the integration tests run, and its
    page labels, and pyHanko's revisions and signatures, and pikepdf's fields and annotations; an image file, what Pillow
    reads in it. A file of any other format keeps its expectations as written.
    """
    for entry in entries:
        path = ROOT / entry["file"]
        if not path.exists():
            raise FileNotFoundError(f"{entry['file']} is in the manifest, but not in tests/corpus")
        if is_image(entry):
            record_image(entry, path)
        if not is_pdf(entry):
            continue
        entry.setdefault("expect", {})["refereeCheckSucceeds"] = referee_check_succeeds(path)
        record_page_labels(entry, path)
        record_signatures(entry, path)
        record_form_fields(entry, path)
        record_layers(entry, path)
        record_annotations(entry, path)


def clear_generated_documents(kept: list[dict]) -> None:
    """Deletes what this script produced last time, and nothing it could not produce again."""
    keep = {(ROOT / entry["file"]).resolve() for entry in kept}
    if DOCUMENTS.exists():
        for path in sorted(DOCUMENTS.rglob("*"), key=lambda item: len(item.parts), reverse=True):
            if path.is_file() and path.resolve() not in keep:
                path.unlink()
            elif path.is_dir() and not any(path.iterdir()):
                path.rmdir()
    DOCUMENTS.mkdir(parents=True, exist_ok=True)


def write_manifest(versions: dict[str, str], entries: list[dict]) -> None:
    # "$schema" points editors at the schema the tests hold the manifest to (tests/corpus/manifest.schema.json).
    MANIFEST.write_text(
        json.dumps({"$schema": SCHEMA_REFERENCE, "producers": versions, "documents": entries}, indent=2,
                   ensure_ascii=False) + "\n",
        encoding="utf-8", newline="\n")

    ours = sum(1 for entry in entries if is_ours(entry))
    remote = sum(1 for entry in entries if is_remote(entry))
    total = sum((ROOT / entry["file"]).stat().st_size for entry in entries
                if not is_remote(entry) and (ROOT / entry["file"]).exists())
    print(f"{len(entries)} documents: {ours} built here, {len(entries) - ours - remote} committed from elsewhere, "
          f"{remote} remote; {total / 1024 / 1024:.1f} MB committed")
    for name, version in versions.items():
        print(f"  {name}: {version}")


def refresh_committed() -> int:
    """
    Refreshes the referees' verdicts on every committed document, those this script builds included, and nothing else:
    a referee pinned at a new version is heard without rebuilding what Chromium or LibreOffice would write differently.
    """
    manifest = read_manifest()
    refresh_verdicts([entry for entry in manifest["documents"] if not is_remote(entry)])
    write_manifest(manifest.get("producers", {}), manifest["documents"])
    return 0


def refresh_forms() -> int:
    """
    Rebuilds the two fillings of the subscription form alone (`--forms`), from the committed form, and records the
    fields pikepdf lists on every committed document: no other verdict is heard again, and nothing else is rebuilt.
    """
    manifest = read_manifest()
    documents = manifest["documents"]
    versions = dict(manifest.get("producers", {}))
    filled = build_filled_forms(DOCUMENTS / "form" / "reportlab-subscription-form.pdf", versions)
    documents = replace_entries(documents, filled, lambda entry: is_ours(entry) and entry["file"].startswith(FILLED_PREFIX))
    for entry in documents:
        if not is_remote(entry) and is_pdf(entry):
            record_form_fields(entry, ROOT / entry["file"])
    write_manifest(versions, documents)
    return 0


# The exit status of --remote when some remote document was not fetched: their verdicts are left as they were, which a
# caller can tell from a failure of the script itself.
MISSING_REMOTE = 3


def refresh_remote() -> int:
    """
    Records the referee's verdict on each remote PDF and image, from the file fetch_remote.py put in remote/. The
    verdict is written by this script, with the command the integration tests run, for the same reason as
    everywhere else in the corpus: an expectation nobody observed proves nothing.
    """
    manifest = read_manifest()
    remote = [entry for entry in manifest["documents"] if is_remote(entry) and (is_pdf(entry) or is_image(entry))]
    fetched = [entry for entry in remote if (ROOT / entry["file"]).exists()]
    refresh_verdicts(fetched)
    write_manifest(manifest.get("producers", {}), manifest["documents"])

    for entry in remote:
        if entry not in fetched:
            print(f"not fetched, verdict left as it was: {entry['file']}")
    print(f"{len(fetched)} of {len(remote)} remote PDFs and images checked by the referees")
    return MISSING_REMOTE if len(fetched) < len(remote) else 0


def make_entry(path: Path, table: bool = False, **fields) -> dict:
    """The manifest entry of a document this script wrote, its referees' verdicts and its structure read from the file."""
    entry = {"file": str(path.relative_to(ROOT)).replace(os.sep, "/"), "builtBy": BUILT_BY}
    entry.update(fields)
    if is_image(entry):
        record_image(entry, path)
    if not is_pdf(entry):
        return entry

    # The cross-reference structure is read from the file written, never written by hand: the classic table named
    # where `table` asks for it, as the entries that name it always have.
    written = set(STRUCTURE_FEATURES) & set(entry["features"])
    if written:
        raise ValueError(f"{entry['file']}: {sorted(written)} are read from the file, not written by hand")
    entry["features"] = structure_features(path, table) + entry["features"]

    # Every document, sound or damaged, carries the referees' own verdicts on it.
    expect = entry.get("expect")
    if isinstance(expect, dict) and "refereeCheckSucceeds" not in expect:
        expect["refereeCheckSucceeds"] = referee_check_succeeds(path)
    record_page_labels(entry, path)
    record_signatures(entry, path)
    record_form_fields(entry, path)
    record_layers(entry, path)
    record_annotations(entry, path)
    return entry


def refresh_signed() -> int:
    """
    Rebuilds the signed variants alone (`--signed`), from the committed contract and electronic invoice, and replaces their
    entries where the manifest holds them: what Chromium or LibreOffice would write differently is left as committed.
    """
    manifest = read_manifest()
    documents = manifest["documents"]
    contract = DOCUMENTS / "contract" / "chromium-contract-fr.pdf"
    versions = dict(manifest.get("producers", {}))
    signed = build_signed_documents(contract, versions)
    write_manifest(versions, replace_entries(
        documents, signed, lambda entry: is_ours(entry) and entry["file"].startswith(SIGNED_PREFIX)))
    return 0


def build_link_documents(versions: dict[str, str]) -> list[dict]:
    """
    Writes the exhibits list, whose links LibreOffice writes relative, and its variant given a base URI, and returns
    their manifest entries: M06's rule that resolves a part's relative links against its own base.
    """
    exhibits = ROOT / EXHIBITS[0]
    build_with_libreoffice(SOURCES / "exhibits-fr.html", exhibits, relative_links=True)
    based = ROOT / EXHIBITS[1]
    derive_with_uri_base(exhibits, based)
    text = ["Bordereau de communication", "Annexe financi\u00e8re"]
    return [
        make_entry(exhibits, title="Exhibits list whose links to the exhibits are relative URIs", useCase="contract",
                   producer=versions.get("libreoffice", "libreoffice"), origin="generated",
                   license="MIT (our own source)", table=True, features=["relative-uri-links"],
                   expect={"pages": page_count(exhibits), "clean": True, "indexRebuilt": False,
                           "requiredDiagnostics": [], "textContains": text}),
        make_entry(based, title="The exhibits list given a base URI its relative links resolve against",
                   useCase="contract", producer=versions["qpdf"], origin="derived",
                   license="MIT (derived from our own document)",
                   derivedFrom=derivation(exhibits, derive_with_uri_base), table=True,
                   features=["relative-uri-links", "uri-base"],
                   expect={"pages": page_count(based), "clean": True, "indexRebuilt": False,
                           "requiredDiagnostics": [], "textContains": text}),
    ]


PIECES = "documents/contract/"
LINKED_PLEADING = PIECES + "libreoffice-linked-pleading-fr.pdf"
LINKED_CONTRACT = PIECES + "libreoffice-linked-contract-fr.pdf"
LINKED_LETTER = PIECES + "chromium-linked-letter-fr.pdf"
PAGE_LINKED_PLEADING = PIECES + "qpdf-linked-pleading-fr-page-destinations.pdf"
PORTFOLIO = PIECES + "qpdf-portfolio-fr-folders.pdf"
SCAN_BATCH = "documents/scan/qpdf-scan-batch-blank-separators.pdf"
PIECE_FILES = (LINKED_PLEADING, LINKED_CONTRACT, LINKED_LETTER, PAGE_LINKED_PLEADING, PORTFOLIO, SCAN_BATCH)
# The date every piece of the portfolio carries, and its folders' and files' order in it.
PIECES_DAY = "D:20261223090000Z"


def derive_with_page_destinations(source: Path, target: Path) -> None:
    """
    Gives each GoToR action whose destination LibreOffice made of `#page=N` - the name `page3DN`, which no document
    defines - the explicit destination it stands for: a page number, from zero (ISO 32000-2, 12.6.4.3).
    """
    import pikepdf

    with pikepdf.open(source) as pdf:
        for page in pdf.pages:
            for annotation in page.get("/Annots", []):
                action = annotation.get("/A", {})
                number = re.fullmatch(r"/page3D(\d+)", str(action.get("/D", "")))
                if number:
                    action.D = pikepdf.Array([int(number.group(1)) - 1, pikepdf.Name.XYZ, None, None, None])
        pdf.save(target, deterministic_id=True)


def derive_portfolio(source: Path, target: Path) -> None:
    """
    Makes the source the cover of a portfolio, as Acrobat 9 writes one (ISO 32000-2, 7.11.6 and 12.3.5): a schema of
    fields taken from the file and of the collection's own, one of them hidden, a sort, an initial document, and folders,
    nested, whose files are told by the `<id>` their name-tree keys start with. Some members are compressed, some not.
    """
    import pikepdf
    import zlib
    from pikepdf import Array, Dictionary, Name, String

    members = (
        # Folder, name, file, MIME type, compressed, number, amount in euros, internal note.
        (0, "Conclusions.pdf", LINKED_PLEADING, "application/pdf", True, 1, None, "projet"),
        (1, "Contrat de prestation.pdf", PIECES + "chromium-contract-fr.pdf", "application/pdf", True, 2, None, None),
        (1, "Facture F-2026-0481.pdf", "documents/invoice/chromium-invoice-fr.pdf", "application/pdf", False, 3, 1000, None),
        (2, "Re\u00e7u num\u00e9ris\u00e9.pdf", "documents/scan/reportlab-scanned-receipt.pdf", "application/pdf", False, 4, 42.5,
         None),
        (2, "Photographie.jpg", "documents/scan/pillow-photo-exif-orientation-6.jpg", "image/jpeg", False, 5, None, None),
        (3, "D\u00e9compte.csv", "Pi\u00e8ce;Montant\r\nFacture F-2026-0481;1000,00\r\nRe\u00e7u;42,50\r\n".encode("utf-8"),
         "text/csv", True, 6, None, "\u00e0 v\u00e9rifier"),
    )

    with pikepdf.open(source) as pdf:
        names = []
        for folder, name, content, mime, compressed, number, amount, note in members:
            data = content if isinstance(content, bytes) else (ROOT / content).read_bytes()
            stream = pdf.make_stream(zlib.compress(data, 9) if compressed else data)
            if compressed:
                stream.Filter = Name.FlateDecode
            stream.Type = Name.EmbeddedFile
            stream.Subtype = Name("/" + mime)
            stream.Params = Dictionary(Size=len(data), ModDate=String(PIECES_DAY),
                                       CheckSum=pikepdf.String(hashlib.md5(data, usedforsecurity=False).digest()))
            item = Dictionary(Type=Name.CollectionItem, Numero=number)
            if amount is not None:
                item.Montant = Dictionary(Type=Name.CollectionSubitem, D=amount, P=String("EUR "))
            if note is not None:
                item.Note = String(note)
            specification = pdf.make_indirect(Dictionary(
                Type=Name.Filespec, F=String(name.encode("ascii", "replace").decode()), UF=String(name),
                Desc=String(f"Pi\u00e8ce n\u00b0 {number}"), EF=Dictionary(F=stream, UF=stream), CI=item))
            names.append((f"<{folder}>{name}" if folder else name, specification))
        # A name tree's keys are sorted as the bytes written.
        names.sort(key=lambda pair: bytes(String(pair[0])))
        pdf.Root.Names = Dictionary(EmbeddedFiles=Dictionary(Names=Array(
            [part for key, specification in names for part in (String(key), specification)])))

        root, pieces, findings, annexes = (pdf.make_indirect(Dictionary(
            Type=Name.Folder, ID=number, Name=String(name), CreationDate=String(PIECES_DAY), ModDate=String(PIECES_DAY)))
            for number, name in enumerate(("Dossier 2026-0417", "Pi\u00e8ces", "Constat", "Annexes")))
        root.Child, pieces.Parent, pieces.Child, findings.Parent = pieces, root, findings, pieces
        # Beside the first folder, and before it by name.
        pieces.Next, annexes.Parent = annexes, root

        def column(subtype: Name, name: str, order: int, visible: bool = True) -> Dictionary:
            return Dictionary(Type=Name.CollectionField, Subtype=subtype, N=String(name), O=order, V=visible)

        pdf.Root.Collection = Dictionary(
            Type=Name.Collection, View=Name.D, D=String("Conclusions.pdf"), Folders=root,
            Sort=Dictionary(Type=Name.CollectionSort, S=Name.Numero, A=True),
            Schema=Dictionary(
                Type=Name.CollectionSchema, Numero=column(Name.N, "N\u00b0", 0), Nom=column(Name.F, "Nom", 1),
                Description=column(Name.Desc, "Description", 2), Montant=column(Name.N, "Montant", 3),
                Taille=column(Name.Size, "Taille", 4), Note=column(Name.S, "Note interne", 5, visible=False)))
        # Folders are of Adobe's extension level 3 to PDF 1.7, before ISO 32000-2 took them. Streams are left as made above.
        pdf.save(target, min_version=("1.7", 3), compress_streams=False, deterministic_id=True)


def derive_scan_batch(source: Path, target: Path) -> None:
    """
    A batch of three scanned documents with a blank page after the first and the second: the source's four pages, the
    receipt, and the first page of the form of 1988. The first blank page has no content at all, the second an empty
    drawing between `q` and `Q`, as a page some software blanked keeps.
    """
    import pikepdf

    with pikepdf.new() as pdf, pikepdf.open(source) as first, \
            pikepdf.open(DOCUMENTS / "scan" / "reportlab-scanned-receipt.pdf") as second, \
            pikepdf.open(ROOT / "vendor/us-federal/acrobat3-import-irs-1040-1988-scan.pdf") as third:
        def separate(content: bytes | None) -> None:
            pdf.add_blank_page(page_size=(612, 792))
            if content is None:
                del pdf.pages[-1].Contents
            else:
                pdf.pages[-1].Contents = pdf.make_stream(content)

        pdf.pages.extend(first.pages)
        separate(None)
        pdf.pages.extend(second.pages)
        separate(b"q\nQ\n")
        pdf.pages.append(third.pages[0])
        for page in pdf.pages:
            # What belongs to the document each page left: its structure and its links.
            for key in ("/StructParents", "/Annots", "/B"):
                if key in page:
                    del page[key]
        pdf.save(target, deterministic_id=True)


def build_piece_documents(versions: dict[str, str]) -> list[dict]:
    """
    Writes the pieces that link to one another, the portfolio and the scan batch with blank separators (M07), and
    returns their manifest entries.
    """
    pleading, contract, letter, paged, portfolio, batch = (ROOT / file for file in PIECE_FILES)
    build_with_libreoffice(SOURCES / "linked-pleading-fr.html", pleading, relative_links=True, remote_links=True)
    build_with_libreoffice(SOURCES / "linked-contract-fr.html", contract, relative_links=True, remote_links=True)
    build_with_chromium(SOURCES / "linked-letter-fr.html", letter)
    derive_with_page_destinations(pleading, paged)
    cover = ROOT / EXHIBITS[0]
    derive_portfolio(cover, portfolio)
    scan = ROOT / "vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf"
    derive_scan_batch(scan, batch)

    writer = run(["soffice", "--version"]).stdout.strip().splitlines()[0]
    # The version that wrote this file: a partial rebuild leaves the other Chromium documents to the one in `producers`.
    browser = run([chromium_path(), "--version"]).stdout.strip()
    # LibreOffice gives a link to a whole document no /D, which ISO 32000-2 requires of a GoToR action.
    whole = ["object.key-missing"]
    ours, derived = "MIT (our own source)", "MIT (derived from our own document)"

    def expect(path: Path, *text: str, **more) -> dict:
        return {"pages": page_count(path), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                **({"textContains": list(text)} if text else {}), **more}

    return [
        make_entry(pleading, title="Pleading whose links open two other pieces, by GoToR: whole, at a page and at a named "
                   "destination, LibreOffice naming page 2 `page3D2`; and a piece the set does not hold",
                   useCase="contract", producer=writer, origin="generated", license=ours, table=True,
                   features=["remote-goto-links", "linked-pieces"], expect=expect(pleading, "Conclusions en demande", findings=whole)),
        make_entry(contract, title="First piece of the pleading: three pages, a named destination on the last, a link "
                   "back to the pleading", useCase="contract", producer=writer, origin="generated", license=ours, table=True,
                   features=["remote-goto-links", "linked-pieces", "named-destinations", "internal-links"],
                   expect=expect(contract, "Article 7")),
        make_entry(letter, title="Second piece of the pleading: file: URIs with #page= and #nameddest= into the others",
                   useCase="contract", producer=browser, origin="generated", license=ours, table=True,
                   features=["file-uri-links", "open-parameters", "linked-pieces"], expect=expect(letter, "Mise en demeure")),
        make_entry(paged, title="The pleading, its links to a page made explicit remote destinations", useCase="contract",
                   producer=versions["qpdf"], origin="derived", license=derived,
                   derivedFrom=derivation(pleading, derive_with_page_destinations), table=True,
                   features=["remote-goto-links", "linked-pieces"], expect=expect(paged, "Conclusions en demande", findings=whole)),
        make_entry(portfolio, title="Portfolio of six files in folders nested and side by side, with a schema, a sort, a hidden field and "
                   "members that are not PDFs", useCase="contract", producer=versions["qpdf"], origin="derived",
                   license=derived, derivedFrom=derivation(cover, derive_portfolio), table=True,
                   features=["portfolio", "portfolio-folders", "embedded-file", "relative-uri-links"],
                   # As pikepdf lists them, by key: the folder of each is the number before its name.
                   expect=expect(portfolio, attachments=[
                       "<1>Contrat de prestation.pdf", "<1>Facture F-2026-0481.pdf", "<2>Photographie.jpg",
                       "<2>Re\u00e7u num\u00e9ris\u00e9.pdf", "<3>D\u00e9compte.csv", "Conclusions.pdf"])),
        make_entry(batch, title="Three scanned documents in one batch, a blank page after the first and the second",
                   useCase="scan", producer=versions["qpdf"], origin="derived",
                   license="Public domain and MIT (derived from documents of the Board of Governors of the Federal Reserve "
                           "System and of the Internal Revenue Service, and from our own)",
                   derivedFrom=derivation(scan, derive_scan_batch), table=True,
                   features=["blank-separators", "ccitt", "dct-image", "ocr-layer"], expect=expect(batch)),
    ]


def refresh_pieces() -> int:
    """
    Rebuilds the linked pieces, the portfolio and the scan batch alone (`--pieces`), and replaces their entries where
    the manifest holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    built = build_piece_documents(versions)
    write_manifest(versions, replace_entries(
        manifest["documents"], built, lambda entry: is_ours(entry) and entry["file"] in PIECE_FILES))
    return 0


# M08's acceptance text, which GeneratedSample draws, by three producers, with the test fonts it needs.
TYPOGRAPHY_FILES = tuple(f"documents/report/{producer}-typography-fr.pdf" for producer in ("chromium", "libreoffice", "weasyprint"))
TYPOGRAPHY_FONTS = ("NotoSans-Regular.ttf", "NotoSansCJKjp-Sample.otf", "STIX-Regular.otf")


# The page M09 lays others over.
LETTERHEAD = "documents/report/chromium-letterhead-fr.pdf"


@contextlib.contextmanager
def only_test_fonts(names: tuple[str, ...]):
    """Makes the fonts of tests/fonts so named the only ones a producer finds, so that no machine's own is embedded."""
    before = os.environ.get("FONTCONFIG_FILE")
    with tempfile.TemporaryDirectory() as folder:
        fonts = Path(folder) / "fonts"
        fonts.mkdir()
        for name in names:
            shutil.copyfile(ROOT.parent / "fonts" / name, fonts / name)
        configuration = Path(folder) / "fonts.conf"
        configuration.write_text(
            '<?xml version="1.0"?><!DOCTYPE fontconfig SYSTEM "fonts.dtd">'
            f"<fontconfig><dir>{fonts}</dir><cachedir>{folder}/cache</cachedir></fontconfig>", encoding="utf-8")
        os.environ["FONTCONFIG_FILE"] = str(configuration)
        try:
            yield
        finally:
            if before is None:
                del os.environ["FONTCONFIG_FILE"]
            else:
                os.environ["FONTCONFIG_FILE"] = before


def weasyprint_version() -> str:
    """WeasyPrint's version, which it gives only where Pango is found too."""
    try:
        return run([sys.executable, "-m", "weasyprint", "--version"]).stdout.strip().replace(" version", "")
    except subprocess.CalledProcessError as error:
        raise RuntimeError("WeasyPrint and Pango are required to build the corpus (tests/corpus/README.md)") from error


def build_typography_documents(versions: dict[str, str]) -> list[dict]:
    """Writes M08's acceptance text through three producers, and returns their manifest entries."""
    versions["weasyprint"] = weasyprint_version()
    source = SOURCES / "typography-fr.html"
    chromium, libreoffice, weasyprint = (ROOT / file for file in TYPOGRAPHY_FILES)
    with only_test_fonts(TYPOGRAPHY_FONTS):
        build_with_chromium(source, chromium)
        build_with_libreoffice(source, libreoffice)
        run([sys.executable, "-m", "weasyprint", str(source), str(weasyprint)])

    def entry(path: Path, title: str, producer: str, *features: str) -> dict:
        return make_entry(path, title=title, useCase="report", producer=producer, origin="generated",
                          license="MIT (our own source)",
                          table=True, features=["tounicode-surrogate-pairs", "ligatures", "cjk", *features],
                          expect={"pages": page_count(path), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                                  "textContains": ["Pièce n° 2", "Жуков", "東京都渋谷区", "office, fluide, affiche"]})

    text = "accented French with ligatures, Cyrillic, Japanese and characters past the first plane"
    return [
        entry(chromium, f"M08's acceptance text: {text}, its CFF fonts turned into Type 3",
              # The version that wrote this file: a partial rebuild leaves the other documents to the one in `producers`.
              run([chromium_path(), "--version"]).stdout.strip(), "type0-subset", "type3-font"),
        entry(libreoffice, f"The same text through LibreOffice: {text}, its CFF fonts turned into Type 1",
              run(["soffice", "--version"]).stdout.strip().splitlines()[0], "type1-and-truetype"),
        entry(weasyprint, f"The same text through WeasyPrint: {text}, its CFF fonts embedded as OpenType",
              versions["weasyprint"], "type0-subset", "opentype-cff-font"),
    ]


def refresh_typography() -> int:
    """
    Rebuilds M08's acceptance text through its three producers alone (`--typography`), and replaces their entries where the
    manifest holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    write_manifest(versions, replace_entries(
        manifest["documents"], build_typography_documents(versions), lambda entry: is_ours(entry) and entry["file"] in TYPOGRAPHY_FILES))
    return 0


# The paged edition of the report (M12), which needs running elements, named strings, page groups and references to pages.
PAGED_FILES = tuple(f"documents/report/{producer}-paged-report-fr.pdf" for producer in ("weasyprint", "chromium"))


def build_paged_documents(versions: dict[str, str]) -> list[dict]:
    """Writes the paged edition of the report through an engine of paged media and through a browser, and returns their manifest entries."""
    versions["weasyprint"] = weasyprint_version()
    source = SOURCES / "paged-report-fr.html"
    weasyprint, chromium = (ROOT / file for file in PAGED_FILES)
    with only_test_fonts(("NotoSans-Regular.ttf",)):
        run([sys.executable, "-m", "weasyprint", str(source), str(weasyprint)])
        build_with_chromium(source, chromium)

    def entry(path: Path, title: str, producer: str, features: list[str], *texts: str) -> dict:
        return make_entry(path, title=title, useCase="report", producer=producer, origin="generated", license="MIT (our own source)",
                          table=True, features=["internal-links", "mixed-orientation", "repeated-table-headers", "type0-subset", *features],
                          expect={"pages": page_count(path), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                                  "textContains": ["Audit de la chaîne documentaire", "Trajectoire proposée", "Redémarrages", *texts]})

    return [
        entry(weasyprint, "The report with running headers, a table of contents with page numbers, blank pages and landscape annexes",
              versions["weasyprint"], ["running-headers", "page-groups", "blank-pages", "leaders"],
              "page laissée blanche", "début d’annexe", "Établissement public Codicem — annexes", "2.3 Limites – 3.3 Archivage"),
        entry(chromium, "The same source through a browser, which has the named pages and the margin boxes alone",
              # The version that wrote this file: a partial rebuild leaves the other documents to the one in `producers`.
              run([chromium_path(), "--version"]).stdout.strip(), []),
    ]


def refresh_paged() -> int:
    """
    Rebuilds the paged edition of the report through its two producers alone (`--paged-media`), and replaces their entries where
    the manifest holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    write_manifest(versions, replace_entries(
        manifest["documents"], build_paged_documents(versions), lambda entry: is_ours(entry) and entry["file"] in PAGED_FILES))
    return 0


def build_letterhead_document() -> dict:
    """Prints the letterhead that goes under other pages (M09), and returns its manifest entry."""
    target = ROOT / LETTERHEAD
    with only_test_fonts(("NotoSans-Regular.ttf",)):
        build_with_chromium(SOURCES / "letterhead-fr.html", target)
    return make_entry(target, title="Letterhead alone, to go under other pages: a colored band, a vector logo, an address block and a footer",
                      useCase="report", origin="generated", license="MIT (our own source)",
                      # The version that wrote this file: a partial rebuild leaves the other documents to the one in `producers`.
                      producer=run([chromium_path(), "--version"]).stdout.strip(),
                      table=True, features=["letterhead", "vector-logo", "type0-subset"],
                      expect={"pages": page_count(target), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                              "textContains": ["Cabinet Codicem & Associés", "75001 Paris", "RCS Paris"]})


def refresh_letterhead() -> int:
    """
    Rebuilds the letterhead alone (`--letterhead`), and replaces its entry where the manifest holds it: nothing else is rebuilt.
    """
    manifest = read_manifest()
    write_manifest(dict(manifest.get("producers", {})), replace_entries(
        manifest["documents"], [build_letterhead_document()], lambda entry: is_ours(entry) and entry["file"] == LETTERHEAD))
    return 0


def refresh_links() -> int:
    """
    Rebuilds the exhibits list and its variant with a base URI alone (`--links`), and replaces their entries where the
    manifest holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    built = build_link_documents(versions)
    write_manifest(versions, replace_entries(
        manifest["documents"], built, lambda entry: is_ours(entry) and entry["file"] in EXHIBITS))
    return 0


def build_metadata_document(versions: dict[str, str]) -> dict:
    """Writes the archival report whose metadata pikepdf rewrote, from the committed one, and returns its manifest entry."""
    source = DOCUMENTS / "archival" / "libreoffice-report-pdfa2b.pdf"
    target = ROOT / PIKEPDF_METADATA
    derive_with_pikepdf_metadata(source, target)
    return make_entry(target, title="Archival report whose metadata pikepdf wrote anew, each property declaring its namespace",
                      useCase="archival", producer=versions["qpdf"], origin="derived",
                      license="MIT (derived from our own document)",
                      derivedFrom=derivation(source, derive_with_pikepdf_metadata),
                      features=["pdf-a-2b", "xmp-metadata", "output-intent"],
                      expect={"pages": page_count(target), "clean": True, "indexRebuilt": False,
                              "requiredDiagnostics": [], "claimsConformance": "PDF/A-2b"})


def refresh_metadata() -> int:
    """
    Rebuilds the archival report whose metadata pikepdf rewrote alone (`--metadata`), and replaces its entry where the
    manifest holds it: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    write_manifest(versions, replace_entries(
        manifest["documents"], [build_metadata_document(versions)],
        lambda entry: is_ours(entry) and entry["file"] == PIKEPDF_METADATA))
    return 0


# M09's: a page whose gradients are patterns of the page itself, and turned pages that hold links, markup and fields.
GRADIENT_COVER = "documents/report/chromium-activity-report-cover-fr.pdf"
TURNED_PAGES = "documents/report/qpdf-turned-annotated-pages-fr.pdf"
TURNED_MARKUP = "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf"
TURNED_FORM = "documents/form/reportlab-subscription-form.pdf"


def build_geometry_documents(versions: dict[str, str]) -> list[dict]:
    """The two documents M09's changes of geometry are tested on, and the entry of each."""
    cover = ROOT / GRADIENT_COVER
    build_with_chromium(SOURCES / "activity-report-cover-fr.html", cover)
    report = DOCUMENTS / "report" / "chromium-report-fr.pdf"
    turned = ROOT / TURNED_PAGES
    derive_turned_with_annotations(report, turned)
    return [
        make_entry(cover, title="Landscape cover of an activity report, its band and its gauges filled with gradients", useCase="report",
                   producer=producer_versions()["chromium"], origin="generated", license="MIT (our own source)",
                   features=["shading-pattern", "landscape"],
                   expect={"pages": page_count(cover), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                           "textContains": ["Rapport d'activité 2026"]}),
        make_entry(turned, title="Turned pages with internal links, a note and its popup, a highlight and the fields of a form", useCase="report",
                   producer=versions["qpdf"], origin="derived",
                   license="MIT (derived from our own documents, and from one under CC0 1.0 of the Open Preservation Foundation format-corpus)",
                   derivedFrom=derivation(report, derive_turned_with_annotations),
                   features=["rotated-pages", "internal-links", "text-annotation-with-popup", "highlight-annotation-quadpoints", "acroform",
                             "widget-annotations"],
                   expect={"pages": page_count(turned), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                           "textContains": ["Sommaire", "This is simple document", "Bulletin de souscription"]}),
    ]


def refresh_geometry() -> int:
    """
    Rebuilds the cover with gradients and the turned pages alone (`--geometry`), and replaces their entries where the manifest
    holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    built = build_geometry_documents(versions)
    write_manifest(versions, replace_entries(
        manifest["documents"], built, lambda entry: is_ours(entry) and entry["file"] in (GRADIENT_COVER, TURNED_PAGES)))
    return 0


# M11's: annotations no producer drew, and the layers of a form its encryption hid.
READER_ANNOTATED = "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf"
WORD_ATTACHMENT = "vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf"
AR11 = "vendor/us-federal/livecycle-uscis-ar11-xfa-form.pdf"
PYPDF_ANNOTATED = "documents/contract/pypdf-contract-fr-annotated-without-appearances.pdf"
READER_WITHOUT_APPEARANCES = "documents/report/qpdf-reader10-annotated-without-appearances.pdf"
ATTACHMENT_WITHOUT_APPEARANCE = "documents/contract/qpdf-word-file-attachment-without-appearance.pdf"
AR11_DECRYPTED = "documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf"
LIBREOFFICE_COMMENTED = "documents/contract/libreoffice-commented-contract-fr.pdf"
PDFJS_ANNOTATED = "documents/contract/pdfjs-contract-fr-annotated-in-editor.pdf"
PYMUPDF_ANNOTATED = "documents/contract/pymupdf-contract-fr-annotated.pdf"
REVIEW_THREAD = "documents/contract/pikepdf-contract-fr-review-thread.pdf"
LAYERED = "documents/contract/pikepdf-contract-fr-layers.pdf"
PDFIUM_PREFIX = "documents/report/pdfium-"
ANNOTATED_FILES = (PYPDF_ANNOTATED, READER_WITHOUT_APPEARANCES, ATTACHMENT_WITHOUT_APPEARANCE, AR11_DECRYPTED,
                   LIBREOFFICE_COMMENTED, PDFJS_ANNOTATED, PYMUPDF_ANNOTATED, REVIEW_THREAD, LAYERED)


def derive_decrypted(source: Path, target: Path) -> None:
    """
    What `qpdf --decrypt` does, through pikepdf's pinned libqpdf: the document as it is, in the clear, its usage rights kept
    though their byte range names other bytes now.
    """
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        pdf.save(target, encryption=False, deterministic_id=True)


def derive_without_appearances(source: Path, target: Path) -> None:
    """Takes `/AP` and `/AS` out of every annotation but the widgets, as a tool that draws none would have left them."""
    import pikepdf

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        for page in pdf.pages:
            for annotation in page.obj.get("/Annots", []):
                if annotation.get("/Subtype") != pikepdf.Name.Widget:
                    for key in ("/AP", "/AS"):
                        if key in annotation:
                            del annotation[key]
        pdf.save(target, deterministic_id=True)


def derive_annotated_with_pypdf(source: Path, target: Path) -> None:
    """
    One annotation of each class pypdf has on the contract's first page, with what each class writes and nothing added:
    none has an appearance. The names of the replies are given, since pypdf would draw them at random.
    """
    from pypdf import PdfWriter
    from pypdf.annotations import Ellipse, FreeText, Highlight, Line, Link, Polygon, PolyLine, Popup, Rectangle, Text
    from pypdf.generic import ArrayObject, FloatObject

    target.parent.mkdir(parents=True, exist_ok=True)

    def quads(left: float, bottom: float, right: float, top: float) -> ArrayObject:
        return ArrayObject([FloatObject(value) for value in (left, top, right, top, left, bottom, right, bottom)])

    writer = PdfWriter(clone_from=source)
    # Over "Contrat de prestation de services" and "AdCodicem SAS", where poppler finds them.
    writer.add_annotation(0, Highlight(rect=(192.9, 750.2, 403.4, 766.8), quad_points=quads(192.9, 750.2, 403.4, 766.8),
                                       highlight_color="ffff00", printing=True, title_bar="Me Martin"))
    writer.add_annotation(0, Highlight(rect=(63, 682, 141.9, 694.2), quad_points=quads(63, 682, 141.9, 694.2),
                                       title_bar="Me Durand"))
    note = writer.add_annotation(0, Text(rect=(545, 680, 565, 700), text="Capital à vérifier au registre.",
                                         title_bar="Me Martin"))
    writer.add_annotation(0, Popup(rect=(400, 560, 560, 660), parent=note, open=False))
    writer.add_annotation(0, Text(rect=(545, 680, 565, 700), text="Vérifié le 2 mars.", title_bar="Me Durand",
                                  in_reply_to=note, annotation_name="reponse-1"))
    writer.add_annotation(0, Text(rect=(545, 680, 565, 700), text="", title_bar="Me Martin",
                                  in_reply_to=note, reply_type="Group", annotation_name="groupe-1"))
    writer.add_annotation(0, FreeText(text="Projet — ne pas diffuser", rect=(60, 795, 260, 820), font="Arial", bold=True,
                                      italic=True, font_size="12pt", font_color="c00000", border_color="0000ff",
                                      background_color="cdcdcd", title_bar="Me Martin"))
    writer.add_annotation(0, FreeText(text="Sans cadre ni fond", rect=(300, 795, 460, 820), border_color=None,
                                      background_color=None))
    writer.add_annotation(0, Line(p1=(63, 640), p2=(300, 640), rect=(63, 635, 300, 645), text="Ligne"))
    writer.add_annotation(0, PolyLine(vertices=[(320, 40), (360, 80), (400, 40), (440, 80)]))
    writer.add_annotation(0, Rectangle(rect=(60, 30, 140, 80), interior_color="ddeeff", border_color="003366"))
    writer.add_annotation(0, Ellipse(rect=(160, 30, 240, 80), interior_color="ffeedd"))
    writer.add_annotation(0, Polygon(vertices=[(460, 40), (500, 80), (540, 40)]))
    writer.add_annotation(0, Link(rect=(60, 10, 200, 24), url="https://example.org/", border=[0, 0, 1]))
    writer.add_annotation(0, Link(rect=(220, 10, 360, 24), target_page_index=1))
    writer.write(target)


def derive_annotated_in_pdfjs(source: Path, target: Path) -> str:
    """
    Draws free text, ink, two highlights and an image stamp on the contract's first page with pdf.js's own editor, driven in
    Chromium by `pdfjs_editor.mjs`, and returns pdf.js's version: the one the integration tests' referee pins.
    """
    pinned = ROOT.parent / "AdCodicem.Pdf.IntegrationTests" / "Referees" / "pdfjs"
    target.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as folder:
        for name in ("package.json", "package-lock.json"):
            shutil.copyfile(pinned / name, Path(folder) / name)
        run(["npm", "ci", "--ignore-scripts", "--no-audit", "--no-fund", "--prefix", folder])
        run(["node", str(Path(__file__).with_name("pdfjs_editor.mjs")), folder, str(source), str(target)])
        return json.loads((Path(folder) / "node_modules" / "pdfjs-dist" / "package.json").read_text(encoding="utf-8"))["version"]


def build_annotated_documents(versions: dict[str, str]) -> list[dict]:
    """Writes the annotated documents of M11 and returns their manifest entries."""
    import importlib.metadata

    import corpus_annotations as annotations

    contract = DOCUMENTS / "contract" / "chromium-contract-fr.pdf"
    derive_annotated_with_pypdf(contract, ROOT / PYPDF_ANNOTATED)
    derive_without_appearances(ROOT / READER_ANNOTATED, ROOT / READER_WITHOUT_APPEARANCES)
    derive_without_appearances(ROOT / WORD_ATTACHMENT, ROOT / ATTACHMENT_WITHOUT_APPEARANCE)
    derive_decrypted(ROOT / AR11, ROOT / AR11_DECRYPTED)
    build_with_libreoffice(SOURCES / "commented-contract-fr.fodt", ROOT / LIBREOFFICE_COMMENTED, notes=True)
    pdfjs = derive_annotated_in_pdfjs(contract, ROOT / PDFJS_ANNOTATED)
    annotations.derive_annotated_with_pymupdf(contract, ROOT / PYMUPDF_ANNOTATED)
    annotations.derive_review_thread(contract, ROOT / REVIEW_THREAD)
    annotations.derive_layered(contract, ROOT / LAYERED)
    ours = "MIT (derived from our own document)"
    mupdf = importlib.metadata.version("PyMuPDF")

    def expect(name: str, **more) -> dict:
        return {"pages": page_count(ROOT / name), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [], **more}

    return [
        make_entry(ROOT / PYPDF_ANNOTATED,
                   title="The contract annotated through each of pypdf's annotation classes, none with an appearance: two highlights, "
                         "a note with its popup, a reply and a grouped note, two free texts, a line, a polyline, a square, a circle, a polygon, two links",
                   useCase="contract", producer=f"pypdf {importlib.metadata.version('pypdf')} over Chromium's contract", origin="derived",
                   license="MIT (derived from our own document)", derivedFrom=derivation(contract, derive_annotated_with_pypdf),
                   features=["annotations-without-appearance", "highlight-annotation-quadpoints", "text-annotation-with-popup",
                             "reply-annotation", "group-annotation", "freetext-annotation", "line-annotation", "polyline-annotation",
                             "square-annotation", "circle-annotation", "polygon-annotation-cloud-intent", "link-annotations"],
                   expect=expect(PYPDF_ANNOTATED, textContains=["Article 1", "Droit applicable"])),
        make_entry(ROOT / READER_WITHOUT_APPEARANCES,
                   title="The page annotated in Reader X, its note and its highlight without their appearances", useCase="report",
                   producer=versions["qpdf"], origin="derived",
                   license="CC0 1.0 (derived from a document of the Open Preservation Foundation format-corpus)",
                   derivedFrom=derivation(ROOT / READER_ANNOTATED, derive_without_appearances),
                   features=["annotations-without-appearance", "text-annotation-with-popup", "highlight-annotation-quadpoints",
                             "annotation-rich-text-rc"],
                   expect=expect(READER_WITHOUT_APPEARANCES, textContains=["This is simple document"])),
        make_entry(ROOT / ATTACHMENT_WITHOUT_APPEARANCE,
                   title="The Word document with a worksheet pinned on its page, the pin without its appearance", useCase="contract",
                   producer=versions["qpdf"], origin="derived",
                   license="CC0 1.0 (derived from a document of the Open Preservation Foundation format-corpus)",
                   derivedFrom=derivation(ROOT / WORD_ATTACHMENT, derive_without_appearances),
                   features=["annotations-without-appearance", "fileattachment-annotation", "attachment-in-annotation-only", "tagged-structure"],
                   expect=expect(ATTACHMENT_WITHOUT_APPEARANCE, attachments=["PF.WK1"],
                                 textContains=["file attachment that is attached to this"])),
        make_entry(ROOT / AR11_DECRYPTED,
                   title="USCIS Form AR-11 in the clear: a layer only printed and one only viewed, off by /BaseState, and two links on the latter",
                   useCase="form", producer=f"{versions['qpdf']}, over Designer 6.5's form", origin="derived",
                   license="Public domain (derived from a US federal government work, 17 U.S.C. 105)",
                   derivedFrom=derivation(ROOT / AR11, derive_decrypted),
                   features=["optional-content", "layers-print-and-view-usage", "layer-base-state-off", "annotation-on-layer",
                             "link-annotations", "xfa", "acroform", "ur3-usage-rights", "tagged"],
                   # Seen in the file through pikepdf and pdffonts: 54 structure elements the parent tree alone holds, without
                   # /P; the /Subtype of each group's /CreatorInfo a string; four fonts of the form not embedded; and the
                   # usage rights' byte range, written for the encrypted file, ends 10,028 bytes after this one does.
                   expect=expect(AR11_DECRYPTED, textContains=["Alien's Change of Address Card", "Form AR-11 Edition 11/02/22"],
                                 findings=["object.key-missing", "object.value-type-wrong", "font.not-embedded",
                                           "signature.byte-range-malformed"])),
        make_entry(ROOT / LIBREOFFICE_COMMENTED,
                   title="A contract's comments exported by LibreOffice: a remark, its reply, a resolved one, as notes a twentieth of a point "
                         "wide, dated all zeros, without appearance or reply link",
                   useCase="contract", producer=f"{run(['soffice', '--version']).stdout.strip()}", origin="generated",
                   license="MIT (our own source)",
                   features=["annotations-without-appearance", "text-annotation-with-popup", "annotation-date-malformed",
                             "popup-without-rect", "libreoffice-comments"],
                   expect=expect(LIBREOFFICE_COMMENTED, textContains=["Contrat de prestation commenté", "sous trente jours"],
                                 findings=["object.key-missing"])),
        make_entry(ROOT / PDFJS_ANNOTATED,
                   title="The contract annotated in pdf.js's editor: free text, ink, a highlight of the title, a free highlight, an image stamp",
                   useCase="contract",
                   producer=f"pdf.js {pdfjs} in {run([chromium_path(), '--version']).stdout.strip()}, over Chromium's contract",
                   origin="derived", license=ours, derivedFrom=derivation(contract, derive_annotated_in_pdfjs),
                   features=["freetext-annotation", "ink-annotation", "ink-highlight-intent", "highlight-annotation-quadpoints",
                             "stamp-annotation", "image-stamp"],
                   expect=expect(PDFJS_ANNOTATED, textContains=["Article 1", "Droit applicable"])),
        make_entry(ROOT / PYMUPDF_ANNOTATED,
                   title="The contract annotated through PyMuPDF: the four text markups, free text plain, turned and as a callout, a line and a "
                         "polyline with endings, a cloudy polygon, shapes, ink, a caret, two stamps, a pinned file, a redaction not applied, "
                         "a note and its reply",
                   useCase="contract", producer=f"PyMuPDF {mupdf} over Chromium's contract", origin="derived", license=ours,
                   derivedFrom=derivation(contract, annotations.derive_annotated_with_pymupdf),
                   features=["highlight-annotation-quadpoints", "underline-annotation", "squiggly-annotation", "strikeout-annotation",
                             "freetext-annotation", "freetext-callout-intent", "line-annotation", "line-arrow-endings",
                             "polyline-annotation", "polygon-annotation", "cloudy-border", "square-annotation", "circle-annotation",
                             "ink-annotation", "caret-annotation", "stamp-annotation", "image-stamp", "fileattachment-annotation",
                             "redact-annotation", "text-annotation-with-popup", "reply-annotation"],
                   expect=expect(PYMUPDF_ANNOTATED, textContains=["Article 7", "Droit applicable"], attachments=["annexe.txt"])),
        make_entry(ROOT / REVIEW_THREAD,
                   title="A review of the contract: a remark, a reply, a reply to it, three review states and a mark, and a replacement in a "
                         "group, none with an appearance",
                   useCase="contract", producer=f"{versions['qpdf']}, a construction from ISO 32000-2, over Chromium's contract",
                   origin="derived", license=ours, derivedFrom=derivation(contract, annotations.derive_review_thread),
                   features=["annotations-without-appearance", "highlight-annotation-quadpoints", "reply-annotation", "review-state",
                             "marked-state", "replace-group", "caret-annotation", "strikeout-annotation"],
                   expect=expect(REVIEW_THREAD, textContains=["Article 1", "Droit applicable"])),
        make_entry(ROOT / LAYERED,
                   title="The contract with seven layers: visibility expressions, the four membership policies, radio buttons, a locked group, "
                         "two alternate configurations, a labeled order, one group viewed, one printed, and a watermark at a fixed place on paper",
                   useCase="contract", producer=f"{versions['qpdf']}, a construction from ISO 32000-2, over Chromium's contract",
                   origin="derived", license=ours, derivedFrom=derivation(contract, annotations.derive_layered),
                   features=["optional-content", "layers-visibility-expressions", "layers-membership-policies", "layers-radio-button-groups",
                             "layers-locked", "layers-alternate-configurations", "layers-nested-order", "layers-print-and-view-usage",
                             "xobject-on-layer", "annotation-on-layer", "watermark-annotation-fixed-print", "link-annotations"],
                   expect=expect(LAYERED, textContains=["Article 7", "Groupe Fond verrouillé, en marche"],
                                 findings=["object.value-type-wrong"])),
        *[build_pdfium_document(template, annotations) for template in annotations.PDFIUM_TEMPLATES],
    ]


def build_pdfium_document(template: str, annotations) -> dict:
    """One of PDFium's hand-written templates, made a document, and its entry."""
    target = ROOT / f"{PDFIUM_PREFIX}{template.replace('_', '-')}.pdf"
    annotations.build_from_pdfium_template(SOURCES / "pdfium" / f"{template}.in", target)
    title, features, findings = annotations.PDFIUM_TEMPLATES[template]
    return make_entry(target, title=title, useCase="report", producer="Written by hand by the PDFium authors, its offsets computed here",
                      origin="generated", license="BSD-3-Clause (PDFium, Copyright 2014 The PDFium Authors)", features=features,
                      expect={"pages": 1, "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                              "findings": findings, "hasExtractableText": False})


def refresh_annotations() -> int:
    """
    Rebuilds the annotated documents alone (`--annotations`), from the committed ones, and replaces their entries where the
    manifest holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    write_manifest(versions, replace_entries(
        manifest["documents"], build_annotated_documents(versions),
        lambda entry: is_ours(entry) and (entry["file"] in ANNOTATED_FILES or entry["file"].startswith(PDFIUM_PREFIX))))
    return 0


# M10's: the slips of Swiss QR-bills another producer draws, a page each. Every name, address and account is one SIX's guidelines print.
QR_BILLS = "documents/invoice/chromium-swiss-qr-bills.pdf"
QR_IBAN, OTHER_IBAN = "CH4431999123000889012", "CH5204835012345671000"
QR_BILL_CREDITOR = {"name": "Max Muster & Söhne", "street": "Musterstrasse", "house_num": "123", "pcode": "8000", "city": "Seldwyla", "country": "CH"}
QR_BILL_CHARITY = {"name": "Muster Stiftung", "street": "P.O. box", "pcode": "3001", "city": "Bern", "country": "CH"}
QR_BILL_DEBTOR = {"name": "Simon Muster", "street": "Musterstrasse", "house_num": "1", "pcode": "8000", "city": "Seldwyla", "country": "CH"}
QR_BILL_ABROAD = {"name": "Sarah Beispiel", "street": "Musterstrasse", "house_num": "1", "pcode": "78462", "city": "Konstanz", "country": "DE"}
QR_BILL_PAGES = (
    # A QR reference, with the billing information and two alternative procedures.
    {"language": "de", "account": QR_IBAN, "creditor": QR_BILL_CREDITOR, "debtor": QR_BILL_DEBTOR, "amount": "1949.75",
     "reference_number": "210000000003139471430009017", "additional_information": "Order from 15.10.2020",
     "billing_information": "//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30",
     "alt_procs": ("Name AV1: UV;UltraPay005;12345", "Name AV2: XY;XYService;54321")},
    # The same reference, neither amount nor debtor.
    {"language": "fr", "account": QR_IBAN, "creditor": QR_BILL_CREDITOR, "reference_number": "210000000003139471430009017"},
    # A creditor reference, in euros, from a debtor abroad.
    {"language": "it", "account": OTHER_IBAN, "creditor": QR_BILL_CREDITOR, "debtor": QR_BILL_ABROAD, "amount": "199.95", "currency": "EUR",
     "reference_number": "RF18539007547034"},
    # No reference: a gift, whose giver writes the amount and the name.
    {"language": "en", "account": OTHER_IBAN, "creditor": QR_BILL_CHARITY, "additional_information": "Donation to the Winterfest campaign"},
    # No reference and the largest amount, from a debtor written in.
    {"language": "de", "account": OTHER_IBAN, "creditor": QR_BILL_CHARITY, "debtor": QR_BILL_DEBTOR, "amount": "999999999.99", "currency": "EUR"},
)


def build_qr_bill_document() -> dict:
    """Prints the slips qrbill draws, at the foot of an A4 page each, and returns the document's manifest entry."""
    from importlib.metadata import version

    from qrbill import QRBill

    target = ROOT / QR_BILLS
    with tempfile.TemporaryDirectory() as folder:
        slips = []
        for bill in QR_BILL_PAGES:
            slip = io.StringIO()
            QRBill(**bill).as_svg(slip, full_page=True)
            slips.append(slip.getvalue().split("?>", 1)[-1])
        source = Path(folder) / "swiss-qr-bills.html"
        source.write_text(
            '<!DOCTYPE html><html lang="de"><meta charset="utf-8"><title>Swiss QR-bills</title>'
            "<style>@page { size: A4; margin: 0 } body { margin: 0 } svg { display: block; break-after: page } svg:last-child { break-after: auto }</style>"
            + "".join(slips) + "</html>", encoding="utf-8")
        build_with_chromium(source, target)
    return make_entry(target, title="Payment slips of Swiss QR-bills: each kind of reference, both currencies, blank fields, four languages",
                      useCase="invoice", origin="generated", license="MIT (our own source; drawn by qrbill, MIT)",
                      # The versions that wrote this file: a partial rebuild leaves the other documents to those in `producers`.
                      producer=f"qrbill {version('qrbill')}, {run([chromium_path(), '--version']).stdout.strip()}",
                      table=True, features=["swiss-qr-bill", "vector-qr-code", "dashed-separator-lines", "type0-subset"],
                      expect={"pages": page_count(target), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                              "textContains": ["Empfangsschein", "Récépissé", "Ricevuta", "Receipt", "RF18 5390 0754 7034"]})


def refresh_qr_bills() -> int:
    """
    Rebuilds the slips of Swiss QR-bills alone (`--qr-bills`), and replaces their entry where the manifest holds it: nothing else is rebuilt.
    """
    manifest = read_manifest()
    write_manifest(dict(manifest.get("producers", {})), replace_entries(
        manifest["documents"], [build_qr_bill_document()], lambda entry: is_ours(entry) and entry["file"] == QR_BILLS))
    return 0


IMAGE_FOLDER = "documents/scan/"
IMAGE_FORMATS = {".jpg": "jpeg", ".png": "png", ".tif": "tiff", ".jp2": "jp2", ".jpx": "jp2", ".j2k": "jp2"}


def build_image_files(versions: dict[str, str]) -> list[dict]:
    """The image files of corpus_images.py (M07), and the entry of each."""
    import corpus_images
    from PIL import __version__ as pillow, features

    # libtiff's tool states its version on the first line of its usage, on its standard error.
    usage = subprocess.run(["tiffcp", "-h"], capture_output=True, text=True, check=False)
    tool = re.search(r"LIBTIFF, Version ([\d.]+)", usage.stdout + usage.stderr)
    versions["pillow"] = f"Pillow {pillow} (libtiff {features.version('libtiff')})"
    versions["openjpeg"] = f"OpenJPEG {features.version('jpg_2000')} via Pillow {pillow}"
    versions["tiffcp"] = f"tiffcp, LibTIFF {tool.group(1) if tool else 'of an unknown version'}"

    entries = []

    def record(name: str, data: bytes, **fields) -> None:
        path = ROOT / IMAGE_FOLDER / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        entries.append(make_entry(path, format=IMAGE_FORMATS[path.suffix], useCase="scan", **fields))

    for name, title, producer, features_shown, data in corpus_images.generated_images():
        record(name, data, title=title, producer=versions[producer], origin="generated", license="MIT (our own source)",
               features=features_shown)

    source = ROOT / corpus_images.EXAMINER_SCAN
    for name, title, producer, features_shown, transformation, data in corpus_images.scanned_images(source):
        record(name, data, title=title, producer=versions[producer], origin="derived",
               license="Public domain (derived from a document of the Board of Governors of the Federal Reserve System)",
               derivedFrom=derivation(source, transformation), features=features_shown)
    return entries


def refresh_images() -> int:
    """
    Rebuilds the image files alone (`--images`), and records what Pillow reads in every committed image, those of a third
    party included: no other verdict is heard again, and nothing else is rebuilt.
    """
    manifest = read_manifest()
    versions = dict(manifest.get("producers", {}))
    built = build_image_files(versions)
    documents = replace_entries(manifest["documents"], built, lambda entry: is_ours(entry) and is_image(entry))
    refresh_verdicts([entry for entry in documents if is_image(entry) and not is_remote(entry)])
    write_manifest(versions, documents)
    return 0


def refresh_damaged() -> int:
    """
    Rebuilds the damaged copies of other producers' documents and the damaged signed twin alone (`--damaged`), from
    the committed originals, and replaces their entries where the manifest holds them: nothing else is rebuilt.
    """
    manifest = read_manifest()
    documents = manifest["documents"]
    versions = dict(manifest.get("producers", {}))
    damaged = build_damaged_documents(documents, versions)
    # An entry this script wrote whose file is gone — a copy renamed or dropped, its old file deleted by hand — goes too.
    written = {entry["file"] for entry in damaged}
    write_manifest(versions, replace_entries(
        documents, damaged,
        lambda entry: is_ours(entry) and (entry["file"] in written or (
            entry["file"].startswith(DAMAGED_PREFIX) and not (ROOT / entry["file"]).exists()))))
    return 0


def replace_entries(documents: list[dict], built: list[dict], replaced) -> list[dict]:
    """
    The manifest's entries with those `replaced` selects replaced by `built`, where the first of them stood, so that a
    partial rebuild keeps the order a full one writes; after the entries this script writes when none stood yet.
    """
    position = next((index for index, entry in enumerate(documents) if replaced(entry)), None)
    kept = [entry for entry in documents if not replaced(entry)]
    if position is None:
        position = next((index for index, entry in enumerate(kept) if not is_ours(entry)), len(kept))
    return kept[:position] + built + kept[position:]


def main() -> int:
    if "--signed" in sys.argv[1:]:
        return refresh_signed()
    if "--damaged" in sys.argv[1:]:
        return refresh_damaged()
    if "--committed-only" in sys.argv[1:]:
        return refresh_committed()
    if "--remote" in sys.argv[1:]:
        return refresh_remote()
    if "--forms" in sys.argv[1:]:
        return refresh_forms()
    if "--links" in sys.argv[1:]:
        return refresh_links()
    if "--metadata" in sys.argv[1:]:
        return refresh_metadata()
    if "--pieces" in sys.argv[1:]:
        return refresh_pieces()
    if "--typography" in sys.argv[1:]:
        return refresh_typography()
    if "--paged-media" in sys.argv[1:]:
        return refresh_paged()
    if "--letterhead" in sys.argv[1:]:
        return refresh_letterhead()
    if "--geometry" in sys.argv[1:]:
        return refresh_geometry()
    if "--qr-bills" in sys.argv[1:]:
        return refresh_qr_bills()
    if "--annotations" in sys.argv[1:]:
        return refresh_annotations()
    if "--images" in sys.argv[1:]:
        return refresh_images()

    if not shutil.which("tiffcp"):
        raise RuntimeError("libtiff's tiffcp is required to build the corpus")
    weasyprint_version()

    manifest = read_manifest()
    kept = [entry for entry in manifest["documents"] if not is_ours(entry)]
    refresh_verdicts([entry for entry in kept if not is_remote(entry)])
    clear_generated_documents(kept)

    versions = producer_versions()
    entries: list[dict] = []

    def record(path: Path, table: bool = False, **fields) -> None:
        entries.append(make_entry(path, table, **fields))

    invoice = DOCUMENTS / "invoice" / "chromium-invoice-fr.pdf"
    build_with_chromium(SOURCES / "invoice-fr.html", invoice)
    record(invoice, title="French invoice, VAT breakdown, accented text", useCase="invoice",
           producer=versions.get("chromium", "chromium"), origin="generated", license="MIT (our own source)",
           table=True, features=["type0-subset"],
           expect={"pages": page_count(invoice), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "textContains": ["Facture", "Total TTC", "TVA"]})

    lo_invoice = DOCUMENTS / "invoice" / "libreoffice-invoice-fr.pdf"
    build_with_libreoffice(SOURCES / "invoice-fr.html", lo_invoice)
    record(lo_invoice, title="Same invoice through a different producer", useCase="invoice",
           producer=versions.get("libreoffice", "libreoffice"), origin="generated",
           license="MIT (our own source)", table=True, features=["type1-and-truetype"],
           expect={"pages": page_count(lo_invoice), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "textContains": ["Facture"]})

    rl_invoice = DOCUMENTS / "invoice" / "reportlab-invoice.pdf"
    build_reportlab_invoice(rl_invoice)
    record(rl_invoice, title="Invoice from a third writer", useCase="invoice",
           producer=versions["reportlab"], origin="generated", license="MIT (our own source)",
           table=True, features=["standard-14-fonts"],
           expect={"pages": page_count(rl_invoice), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "textContains": ["AD CODICEM"]})

    report = DOCUMENTS / "report" / "chromium-report-fr.pdf"
    build_with_chromium(SOURCES / "report-fr.html", report)
    record(report, title="Multi-page audit report: contents, tables, two-column annex", useCase="report",
           producer=versions.get("chromium", "chromium"), origin="generated", license="MIT (our own source)",
           table=True, features=["internal-links", "two-column-text"],
           expect={"pages": page_count(report), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "textContains": ["Sommaire", "Tableau des mesures", "Annexe"]})

    lo_report = DOCUMENTS / "report" / "libreoffice-report-fr.pdf"
    build_with_libreoffice(SOURCES / "report-fr.html", lo_report)
    record(lo_report, title="Same report through a different producer", useCase="report",
           producer=versions.get("libreoffice", "libreoffice"), origin="generated",
           license="MIT (our own source)", table=True, features=["repeated-table-headers", "two-column-text"],
           expect={"pages": page_count(lo_report), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "textContains": ["Sommaire"]})

    contract = DOCUMENTS / "contract" / "chromium-contract-fr.pdf"
    build_with_chromium(SOURCES / "contract-fr.html", contract)
    record(contract, title="Service contract, justified body text", useCase="contract",
           producer=versions.get("chromium", "chromium"), origin="generated", license="MIT (our own source)",
           table=True, features=[],
           expect={"pages": page_count(contract), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "textContains": ["Article 1", "Droit applicable"]})

    attached = DOCUMENTS / "invoice" / "qpdf-invoice-with-facturx-xml.pdf"
    derive_with_attachment(invoice, attached, b"""<?xml version="1.0" encoding="UTF-8"?>
<rsm:CrossIndustryInvoice xmlns:rsm="urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100">
  <rsm:ExchangedDocument><ram:ID>F-2026-0481</ram:ID></rsm:ExchangedDocument>
</rsm:CrossIndustryInvoice>
""")
    record(attached, title="Invoice carrying an embedded Factur-X XML attachment", useCase="invoice",
           producer=versions["qpdf"], origin="derived", license="MIT (derived from our own document)",
           derivedFrom=derivation(invoice, derive_with_attachment),
           table=True, features=["embedded-file"],
           expect={"pages": page_count(attached), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "attachments": ["factur-x.xml"]})

    form = DOCUMENTS / "form" / "reportlab-subscription-form.pdf"
    build_reportlab_form(form)
    record(form, title="Interactive subscription form with text fields and a checkbox", useCase="form",
           producer=versions["reportlab"], origin="generated", license="MIT (our own source)",
           features=["acroform", "widget-annotations"],
           expect={"pages": page_count(form), "clean": True, "indexRebuilt": False, "requiredDiagnostics": []})
    entries.extend(build_filled_forms(form, versions))

    scan = DOCUMENTS / "scan" / "reportlab-scanned-receipt.pdf"
    build_reportlab_scan(scan)
    record(scan, title="Image-only page, as a scanner produces", useCase="scan",
           producer=versions["reportlab"], origin="generated", license="MIT (our own source)",
           features=["dct-image", "no-text"],
           expect={"pages": page_count(scan), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "hasExtractableText": False})

    archival = DOCUMENTS / "archival" / "libreoffice-report-pdfa2b.pdf"
    build_with_libreoffice(SOURCES / "report-fr.html", archival, pdf_a=True)
    record(archival, title="Archival export of the report, claiming PDF/A-2b", useCase="archival",
           producer=versions.get("libreoffice", "libreoffice"), origin="generated",
           license="MIT (our own source)", features=["pdf-a-2b", "xmp-metadata", "output-intent",
                                                     "embedded-fonts", "repeated-table-headers", "two-column-text"],
           expect={"pages": page_count(archival), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "claimsConformance": "PDF/A-2b"})

    linearized = DOCUMENTS / "archival" / "qpdf-linearized-report.pdf"
    derive_linearized(report, linearized)
    record(linearized, title="Linearized report, laid out for fast web viewing", useCase="report",
           producer=versions["qpdf"], origin="derived", license="MIT (derived from our own document)",
           derivedFrom=derivation(report, derive_linearized),
           features=["linearized", "hint-stream"],
           expect={"pages": page_count(linearized), "clean": True, "indexRebuilt": False, "requiredDiagnostics": []})

    objstm = DOCUMENTS / "report" / "qpdf-objstm-report.pdf"
    derive_object_streams(report, objstm)
    record(objstm, title="Report rewritten with every object packed into object streams", useCase="report",
           producer=versions["qpdf"], origin="derived", license="MIT (derived from our own document)",
           derivedFrom=derivation(report, derive_object_streams),
           features=[],
           expect={"pages": page_count(objstm), "clean": True, "indexRebuilt": False, "requiredDiagnostics": []})

    encrypted = DOCUMENTS / "secured" / "qpdf-invoice-aes256.pdf"
    derive_encrypted(invoice, encrypted, "corpus")
    record(encrypted, title="Invoice encrypted with AES-256", useCase="invoice",
           producer=versions["qpdf"], origin="derived", license="MIT (derived from our own document)",
           derivedFrom=derivation(invoice, derive_encrypted),
           features=["encryption-aes256"],
           expect={"pages": page_count(encrypted, "corpus"), "encrypted": True, "password": "corpus",
                   "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   # Encrypted, its streams are left by the content rules, which say so (ADR 57).
                   "findings": ["stream.checked-in-part"]})

    stress_pages = 1000
    stress = DOCUMENTS / "stress" / f"reportlab-journal-{stress_pages}-pages.pdf"
    build_reportlab_stress(stress, stress_pages)
    record(stress, title=f"Operations journal of {stress_pages} pages", useCase="report",
           producer=versions["reportlab"], origin="generated", license="MIT (our own source)",
           features=["many-pages", "shared-resources"],
           expect={"pages": stress_pages, "clean": True, "indexRebuilt": False, "requiredDiagnostics": []})

    original = invoice.read_bytes()
    for name, (damage, expected_codes, rebuild, findings) in DAMAGES.items():
        damaged = DOCUMENTS / "damaged" / f"invoice-{name}.pdf"
        damaged.parent.mkdir(parents=True, exist_ok=True)
        damaged.write_bytes(damage(original))

        # What a damaged file still contains is established by an independent tool, never by our own
        # reader: an expectation derived from the code under test proves nothing.
        recovered = referee_page_count(damaged)
        accepted = referee_check_succeeds(damaged)

        expect = {"pages": recovered, "clean": False, "indexRebuilt": rebuild, "requiredDiagnostics": expected_codes}
        if findings:
            expect["findings"] = findings
        expect["refereeCheckSucceeds"] = accepted

        record(damaged, title=f"Invoice damaged on purpose: {name.replace('-', ' ')}", useCase="invoice",
               producer=versions.get("chromium", "chromium"), origin="derived",
               license="MIT (derived from our own document)", derivedFrom=derivation(invoice, damage),
               features=[f"damage-{name}"], expect=expect)

    entries.extend(build_signed_documents(contract, versions))
    entries.extend(build_damaged_documents(entries + kept, versions))
    entries.extend(build_link_documents(versions))
    entries.append(build_metadata_document(versions))
    entries.extend(build_image_files(versions))
    entries.extend(build_piece_documents(versions))
    entries.extend(build_typography_documents(versions))
    entries.extend(build_paged_documents(versions))
    entries.append(build_letterhead_document())
    entries.extend(build_geometry_documents(versions))
    entries.append(build_qr_bill_document())
    entries.extend(build_annotated_documents(versions))

    # Every other document comes last, untouched but for the referee's verdict: it cannot be regenerated,
    # only attributed.
    entries.extend(kept)
    write_manifest(versions, entries)
    return 0


if __name__ == "__main__":
    sys.exit(main())
