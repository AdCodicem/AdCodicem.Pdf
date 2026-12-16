"""Writes the two documents the tutorial "Assemble your first case file" receives: contract.pdf and annex.pdf.

They stand for files received from elsewhere, made by a producer the library does not drive: ReportLab, at the version
the corpus build pins (tests/corpus/build/requirements.txt), in its invariant mode, so that a rebuild writes the same
bytes. The parties and figures are fictitious.

    python3 samples/FirstCaseFile/received.py
"""

from pathlib import Path

from reportlab.lib.pagesizes import A4
from reportlab.lib.units import mm
from reportlab.pdfgen.canvas import Canvas

HERE = Path(__file__).resolve().parent
WIDTH, HEIGHT = A4


def page(canvas: Canvas, heading: str, lines: list[str], footer: str) -> None:
    canvas.setFont("Helvetica-Bold", 16)
    canvas.drawString(25 * mm, HEIGHT - 35 * mm, heading)
    canvas.setFont("Helvetica", 11)
    y = HEIGHT - 50 * mm
    for line in lines:
        canvas.drawString(25 * mm, y, line)
        y -= 7 * mm
    canvas.setFont("Helvetica", 9)
    canvas.drawCentredString(WIDTH / 2, 15 * mm, footer)
    canvas.showPage()


def contract(target: Path) -> None:
    canvas = Canvas(str(target), pagesize=A4, invariant=1)
    canvas.setTitle("Service agreement")
    canvas.setAuthor("Example Freight Ltd")

    page(canvas, "Service agreement", [
        "Between Example Freight Ltd, the customer,",
        "and Sample Warehousing SA, the provider.",
        "",
        "Contents",
        "1. Parties and purpose",
        "2. Services",
        "3. Price and payment",
        "Annex A: Price schedule, attached separately",
    ], "i")

    clauses = [
        ("1. Parties and purpose", [
            "The provider stores and ships the customer's goods from its warehouse,",
            "on the terms of this agreement and of its annex.",
        ]),
        ("2. Services", [
            "Storage on pallets, picking, packing and shipping within two working days",
            "of each order, and a monthly inventory report.",
        ]),
        ("3. Price and payment", [
            "The prices are those of Annex A. The provider invoices each month;",
            "the customer pays within thirty days of the invoice.",
        ]),
    ]
    for number, (heading, lines) in enumerate(clauses, start=1):
        canvas.bookmarkPage(f"clause-{number}")
        canvas.addOutlineEntry(heading, f"clause-{number}", level=0)
        page(canvas, heading, lines, str(number))

    canvas.addPageLabel(0, "ROMAN_LOWER")
    canvas.addPageLabel(1, "ARABIC", 1)
    canvas.save()


def annex(target: Path) -> None:
    canvas = Canvas(str(target), pagesize=A4, invariant=1)
    canvas.setTitle("Annex A: Price schedule")
    canvas.setAuthor("Sample Warehousing SA")

    page(canvas, "Annex A: Price schedule", [
        "Storage, per pallet and month                 12.00 EUR",
        "Picking, per order line                        0.45 EUR",
        "Packing, per parcel                            1.20 EUR",
    ], "A-1")
    page(canvas, "Annex A: Price schedule (continued)", [
        "Shipping, per parcel, domestic                 6.90 EUR",
        "Monthly inventory report                      free",
    ], "A-2")

    canvas.addPageLabel(0, "ARABIC", 1, "A-")
    canvas.save()


if __name__ == "__main__":
    contract(HERE / "contract.pdf")
    annex(HERE / "annex.pdf")
