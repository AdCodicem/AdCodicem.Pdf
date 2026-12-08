#!/usr/bin/env python3
"""Builds the test corpus from real PDF producers.

The corpus is committed, not generated at test time: producer output changes with producer version, and a
suite that shifts underneath you is worse than no suite. Run this script deliberately, review the diff,
and record the producer versions it prints in the manifest.

Producers used:
  * Chromium (Skia PDF backend)  - classic cross-reference tables, Type0 subsets, internal links
  * LibreOffice                  - classic cross-reference tables, a different font pipeline, PDF/A export
  * ReportLab                    - a third writer, plus AcroForms and image-only pages
  * qpdf via pikepdf             - encryption, linearization, object-stream rewrites, attachments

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
                                               run fetch_remote.py first; needs qpdf and requirements.txt

The referees are qpdf, whose `qpdf --check` is the verdict the integration tests hold every document to, and, from
M04, pyHanko, pinned in requirements.txt: its count of revisions and, for each signature, the revision it closes, its
coverage and the modification level of what follows (referee_signatures). No expectation comes from our own reader.
"""

from __future__ import annotations

import json
import os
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


def build_with_libreoffice(source: Path, target: Path, pdf_a: bool = False) -> None:
    target.parent.mkdir(parents=True, exist_ok=True)
    convert_to = "pdf"
    if pdf_a:
        # SelectPdfVersion 2 is PDF/A-2b in the LibreOffice export filter.
        convert_to = 'pdf:writer_pdf_Export:{"SelectPdfVersion":{"type":"long","value":2}}'

    with tempfile.TemporaryDirectory() as outdir:
        profile = Path(outdir) / "profile"
        run([
            "soffice",
            "--headless",
            f"-env:UserInstallation={profile.as_uri()}",
            "--convert-to", convert_to,
            "--infilter=HTML (StarWriter)",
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


# ------------------------------------------------------------------------------------------ damage


def damage_remove_xref(data: bytes) -> bytes:
    """Cut everything from the cross-reference table onwards: the index is simply gone."""
    index = data.rfind(b"\nxref")
    if index < 0:
        index = data.rfind(b"startxref")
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


# What pyHanko's revisions and signatures are called in the manifest, and why the library's differ where they do. The
# disagreements are computed from pyHanko's own sections and the file's %%EOF markers, never from our reader.
LINEARIZED_PAIR = (
    "pyHanko counts the first-page section of a linearized file as a revision of its own; the same save wrote it and"
    " the main section it names by /Prev, and the %%EOF after its trailer ends nothing (ISO 32000-1, Annex F): one"
    " revision")
# A linearization dictionary is the first object of the file (ISO 32000-1, F.2): within its first kilobyte.
LINEARIZED = re.compile(rb"/Linearized" + NAME_END)


def library_revisions(data: bytes, starts: list[int]) -> tuple[list[int], list[str]]:
    """
    The library's revision for each of pyHanko's, oldest first, and the reasons the two numberings differ (M04, The
    revision history): a linearized file's first-page section and its main section are one revision. pyHanko's first
    revision is the main section, whose first-page section, written before it in the file, comes second.
    """
    linearized = (len(starts) > 1 and starts[1] < starts[0] and LINEARIZED.search(data[:1024]) is not None)
    if not linearized:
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


def modification_level(result) -> dict:
    """pyHanko's difference analysis, in its words: a level, or SUSPICIOUS and its message."""
    from pyhanko.sign.diff_analysis.policy_api import SuspiciousModification

    if isinstance(result, SuspiciousModification):
        return {"modificationLevel": "SUSPICIOUS", "modificationNote": str(result) or type(result).__name__}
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
    add_disagreement(item, groups, reasons)
    return item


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
        item["disagreement"] = {"revision": groups[revision], "reason": "; ".join(reasons)}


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
    """Writes pyHanko's revisions and signatures into the entry's expectation, replacing what an earlier run wrote."""
    expect = entry.setdefault("expect", {})
    for key in SIGNATURE_EXPECTATIONS:
        expect.pop(key, None)
    expect.update(referee_signatures(path, expect.get("password")))


def read_manifest() -> dict:
    """
    The manifest as committed. It is the only record of the entries this script does not build, so a missing
    one is an error, never an empty corpus to start again from.
    """
    return json.loads(MANIFEST.read_text(encoding="utf-8"))


def derivation(source: Path, transformation) -> dict:
    """Where a derived variant comes from: its source document and the function of this script that makes it."""
    return {"file": str(source.relative_to(ROOT)).replace(os.sep, "/"), "transformation": transformation.__name__}


def is_ours(entry: dict) -> bool:
    return entry.get("builtBy") == BUILT_BY


def is_remote(entry: dict) -> bool:
    return entry.get("origin") == "remote"


def refresh_verdicts(entries: list[dict]) -> None:
    """
    Gives each document the referees' verdicts: qpdf's, recorded by the same command the integration tests run, and
    pyHanko's revisions and signatures.
    """
    for entry in entries:
        path = ROOT / entry["file"]
        if not path.exists():
            raise FileNotFoundError(f"{entry['file']} is in the manifest, but not in tests/corpus")
        entry.setdefault("expect", {})["refereeCheckSucceeds"] = referee_check_succeeds(path)
        record_signatures(entry, path)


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
    committed = [path for path in ROOT.rglob("*.pdf")
                 if not {"private", "remote"} & set(path.relative_to(ROOT).parts)]
    total = sum(path.stat().st_size for path in committed)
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


def refresh_remote() -> int:
    """
    Records the referee's verdict on each remote document, from the file fetch_remote.py put in remote/. The
    verdict is written by this script, with the command the integration tests run, for the same reason as
    everywhere else in the corpus: an expectation nobody observed proves nothing.
    """
    manifest = read_manifest()
    remote = [entry for entry in manifest["documents"] if is_remote(entry)]
    fetched = [entry for entry in remote if (ROOT / entry["file"]).exists()]
    refresh_verdicts(fetched)
    write_manifest(manifest.get("producers", {}), manifest["documents"])

    for entry in remote:
        if entry not in fetched:
            print(f"not fetched, verdict left as it was: {entry['file']}")
    print(f"{len(fetched)} of {len(remote)} remote documents checked by the referee")
    return 1 if len(fetched) < len(remote) else 0


def main() -> int:
    if "--committed-only" in sys.argv[1:]:
        return refresh_committed()
    if "--remote" in sys.argv[1:]:
        return refresh_remote()

    manifest = read_manifest()
    kept = [entry for entry in manifest["documents"] if not is_ours(entry)]
    refresh_verdicts([entry for entry in kept if not is_remote(entry)])
    clear_generated_documents(kept)

    versions = producer_versions()
    entries: list[dict] = []

    def record(path: Path, table: bool = False, **fields) -> None:
        entry = {"file": str(path.relative_to(ROOT)).replace(os.sep, "/"), "builtBy": BUILT_BY}
        entry.update(fields)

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
        record_signatures(entry, path)

        entries.append(entry)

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
           expect={"pages": page_count(form), "clean": True, "indexRebuilt": False, "requiredDiagnostics": [],
                   "formFields": ["nom", "prenom", "societe", "courriel", "newsletter"]})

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

    # Every other document comes last, untouched but for the referee's verdict: it cannot be regenerated,
    # only attributed.
    entries.extend(kept)
    write_manifest(versions, entries)
    return 0


if __name__ == "__main__":
    sys.exit(main())
