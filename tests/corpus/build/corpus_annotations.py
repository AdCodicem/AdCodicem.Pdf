"""
The annotations and the layers of M11 that no producer at hand writes by itself: drawn through PyMuPDF, or added key by
key through pikepdf where the specification alone says what a producer would write. `build_corpus.py` calls it.
"""

from __future__ import annotations

import re
from pathlib import Path

NOON = "D:20260302120000Z"

# PDFium's hand-written templates under sources/pdfium/, what each brings, and what the validator finds: their pages have no /Resources.
PDFIUM_TEMPLATES = {
    "annotation_markup_multiline_no_ap": (
        "The four text markups over three lines each, a quadrilateral a line, no appearance",
        ["annotations-without-appearance", "highlight-annotation-quadpoints", "underline-annotation", "squiggly-annotation",
         "strikeout-annotation", "quadpoints-of-several-lines"],
        ["page-tree.resources-missing"]),
    "ink_annot": ("Two inks without appearance, the second's stroke of seven numbers",
                  ["annotations-without-appearance", "ink-annotation", "annotation-odd-coordinates"],
                  ["page-tree.resources-missing"]),
    "line_annot": ("Two lines without appearance, the second of three numbers, its border of two",
                   ["annotations-without-appearance", "line-annotation", "annotation-odd-coordinates"],
                   ["object.key-missing", "page-tree.resources-missing"]),
    "polygon_annot": ("Two polygons without appearance, the second's vertices seven numbers",
                      ["annotations-without-appearance", "polygon-annotation", "annotation-odd-coordinates"],
                  ["page-tree.resources-missing"]),
    "annotation_highlight_rollover_ap": (
        "A highlight with a rollover appearance and no normal one, under an open action that names no object",
        ["highlight-annotation-quadpoints", "appearance-rollover-only", "open-action-dangling"],
        ["object.reference-missing", "object.endobj-missing", "object.key-missing", "page-tree.resources-missing"]),
}


def build_from_pdfium_template(template: Path, target: Path) -> None:
    """
    Expands a template of PDFium's as its own tool does: a header, each object's opening, and the table, the trailer and the
    offset, which are all a hand leaves to compute. The rest is byte for byte what its authors wrote, faults included.
    """
    written = bytearray()
    offsets: dict[int, int] = {}
    for line in template.read_bytes().splitlines(keepends=True):
        opened = re.search(rb"\{\{object (\d+) 0\}\}", line)
        if opened:
            offsets[int(opened[1])] = len(written) + opened.start()
            line = line.replace(opened[0], opened[1] + b" 0 obj")
        elif b"{{header}}" in line:
            line = line.replace(b"{{header}}", b"%PDF-1.7\n%\xa0\xf2\xa4\xf4")
        elif b"{{xref}}" in line:
            table = len(written)
            rows = b"".join(b"%010d 00000 n \n" % offsets[number] for number in range(1, len(offsets) + 1))
            line = b"xref\n0 %d\n0000000000 65535 f \n%s" % (len(offsets) + 1, rows)
        elif b"{{trailer}}" in line:
            line = line.replace(b"{{trailer}}", b"trailer <<\n  /Root 1 0 R\n  /Size %d\n>>" % (len(offsets) + 1))
        elif b"{{startxref}}" in line:
            line = line.replace(b"{{startxref}}", b"startxref\n%d" % table)
        elif b"{{" in line:
            raise ValueError(f"{template.name} has a token this does not expand: {line!r}")
        written += line
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(written)


def derive_annotated_with_pymupdf(source: Path, target: Path) -> None:
    """
    An annotation of each kind PyMuPDF has on the contract's second page, with the appearances MuPDF draws: the four text
    markups, free text plain, turned and as a callout, a line with endings, shapes, ink, a caret, two stamps, a pinned file, a
    redaction not applied, and a note with a reply.
    """
    import io

    import pymupdf
    from PIL import Image

    target.parent.mkdir(parents=True, exist_ok=True)
    red, blue, straw = (0.75, 0, 0), (0, 0.2, 0.7), (1, 0.95, 0.7)

    with pymupdf.open(source) as document:
        page = document[1]
        words = page.get_text("words", sort=True)
        lines: dict[tuple[int, int], pymupdf.Rect] = {}
        for x0, y0, x1, y1, _, block, line, _ in words:
            lines.setdefault((block, line), pymupdf.Rect(x0, y0, x1, y1)).include_rect((x0, y0, x1, y1))
        rows = sorted(lines.values(), key=lambda box: box.y0)
        bottom = rows[-1].y1

        made = [page.add_highlight_annot([box.quad for box in rows[1:3]]), page.add_underline_annot(rows[0]),
                page.add_squiggly_annot(rows[3]), page.add_strikeout_annot(rows[4])]
        made.append(page.add_freetext_annot((60, bottom + 40, 220, bottom + 70), "Texte libre, encadré", fontsize=11, text_color=red,
                                            fill_color=straw, border_width=1))
        made.append(page.add_freetext_annot((230, bottom + 40, 255, bottom + 130), "Tourné", fontsize=11, rotate=90, text_color=blue))
        made.append(page.add_freetext_annot((330, bottom + 40, 520, bottom + 70), "Un appel vers la dernière ligne", fontsize=11,
                                            text_color=blue, border_width=1,
                                            callout=((rows[-1].x1, bottom), (300, bottom + 30), (330, bottom + 55)),
                                            line_end=pymupdf.PDF_ANNOT_LE_OPEN_ARROW))
        line = page.add_line_annot((60, bottom + 160), (220, bottom + 160))
        line.set_line_ends(pymupdf.PDF_ANNOT_LE_CIRCLE, pymupdf.PDF_ANNOT_LE_CLOSED_ARROW)
        line.set_colors(stroke=red, fill=red)
        polyline = page.add_polyline_annot([(60, bottom + 230), (110, bottom + 190), (160, bottom + 230), (210, bottom + 190)])
        polyline.set_line_ends(pymupdf.PDF_ANNOT_LE_BUTT, pymupdf.PDF_ANNOT_LE_DIAMOND)
        polygon = page.add_polygon_annot([(240, bottom + 230), (280, bottom + 180), (320, bottom + 230)])
        polygon.set_border(width=1, clouds=2)
        square = page.add_rect_annot((340, bottom + 180, 420, bottom + 230))
        square.set_border(width=2, dashes=[4, 2])
        square.set_colors(stroke=blue, fill=straw)
        circle = page.add_circle_annot((440, bottom + 180, 520, bottom + 230))
        circle.set_opacity(0.5)
        circle.set_colors(stroke=red, fill=straw)
        made += [line, polyline, polygon, square, circle]
        made.append(page.add_ink_annot([[(60 + 4 * step, bottom + 260 + (step % 4) * 8) for step in range(24)],
                                        [(60, bottom + 300), (152, bottom + 300)]]))
        made.append(page.add_caret_annot((rows[4].x1, rows[4].y0)))
        made.append(page.add_stamp_annot((180, bottom + 250, 330, bottom + 300), stamp=pymupdf.STAMP_Approved))
        image = io.BytesIO()
        Image.radial_gradient("L").resize((64, 64)).save(image, "PNG")
        made.append(page.add_stamp_annot((350, bottom + 250, 400, bottom + 300), stamp=image.getvalue()))
        made.append(page.add_file_annot((420, bottom + 250), "Annexe : néant.\n".encode(), "annexe.txt", ufilename="annexe.txt",
                                        desc="L'annexe", icon="Paperclip"))
        redaction = page.add_redact_annot(rows[5], text="[occulté]", fill=(0, 0, 0), text_color=(1, 1, 1))
        note = page.add_text_annot((545, rows[1].y0), "Durée à confirmer.", icon="Note")
        note.set_popup((400, 500, 560, 580))
        answer = page.add_text_annot((545, rows[1].y0), "Confirmée.", icon="Comment")
        answer.set_irt_xref(note.xref)
        made += [redaction, note, answer]

        for annotation in made:
            information = annotation.info
            annotation.set_info(title="Me Durand" if annotation.xref == answer.xref else "Me Martin", creationDate=NOON, modDate=NOON,
                                content=information["content"])
            # The appearance is drawn again with the colors and borders given since.
            if annotation.type[0] not in (pymupdf.PDF_ANNOT_REDACT, pymupdf.PDF_ANNOT_STAMP):
                annotation.update()
                annotation.set_info(modDate=NOON)
        document.save(target, garbage=3, deflate=True, no_new_id=True)


def derive_review_thread(source: Path, target: Path) -> None:
    """
    A review as ISO 32000-2, 12.5.6.2 and 12.5.6.3 have it, no tool at hand writing one: a remark on the contract's title,
    answered, the answer answered, the states of both models two people gave it, one superseded; and a replacement, a caret
    with the text it strikes out in its group. None has an appearance.
    """
    import pikepdf
    from pikepdf import Array, Dictionary, Name, String

    target.parent.mkdir(parents=True, exist_ok=True)
    martin, durand = "Me Martin", "Me Durand"

    with pikepdf.open(source) as pdf:
        page = pdf.pages[0]
        annotations = page.obj.get("/Annots", Array())

        def add(subtype: str, rect: tuple[float, ...], author: str, name: str, hour: int, **keys):
            annotation = pdf.make_indirect(Dictionary(
                Type=Name.Annot, Subtype=Name("/" + subtype), Rect=Array(rect), P=page.obj, T=String(author), NM=String(name),
                M=String(f"D:20260302{hour:02}0000Z"), CreationDate=String(f"D:20260302{hour:02}0000Z"), **keys))
            annotations.append(annotation)
            return annotation

        title = (192.9, 750.2, 403.4, 766.8)
        quads = Array([title[0], title[3], title[2], title[3], title[0], title[1], title[2], title[1]])
        remark = add("Highlight", title, martin, "remarque", 9, F=4, QuadPoints=quads, C=Array([1, 1, 0]),
                     Contents=String("Le titre doit nommer le client."))
        remark.Popup = add("Popup", (420, 640, 580, 740), martin, "remarque-fenetre", 9, F=28, Parent=remark, Open=False)
        answer = add("Text", title, durand, "reponse", 10, F=28, IRT=remark, Contents=String("Quel client ?"))
        add("Text", title, martin, "reponse-a-la-reponse", 11, F=28, IRT=answer, RT=Name.R, Contents=String("L'Étude Noailles & Associés."))
        # A state is a hidden note that answers what it is about; a person's last one is the one in force.
        for author, name, hour, on, model, state in (
                (durand, "etat-1", 12, remark, "Review", "Rejected"), (durand, "etat-2", 13, remark, "Review", "Accepted"),
                (martin, "etat-3", 14, remark, "Review", "Completed"), (martin, "etat-4", 15, answer, "Marked", "Marked")):
            add("Text", title, author, name, hour, F=30, IRT=on, StateModel=String(model), State=String(state),
                Contents=String(f"{state} set by {author}"))

        word = (63, 682, 141.9, 694.2)
        caret = add("Caret", (138, 680, 146, 688), martin, "remplacement", 16, F=4, IT=Name.Replace, C=Array([0, 0, 1]),
                    RD=Array([0.5, 0.5, 0.5, 0.5]), Contents=String("La société AdCodicem"))
        add("StrikeOut", word, martin, "remplacement-raye", 16, F=4, IT=Name.StrikeOutTextEdit, IRT=caret, RT=Name.Group,
            C=Array([1, 0, 0]), QuadPoints=Array([word[0], word[3], word[2], word[3], word[0], word[1], word[2], word[1]]))
        page.obj.Annots = annotations
        pdf.save(target, deterministic_id=True)


def derive_layered(source: Path, target: Path) -> None:
    """
    The layers of ISO 32000-2, 8.11 no producer at hand writes: visibility expressions, memberships under each policy, radio
    buttons, a locked group, two alternate configurations, an order with labels and children, a group only viewed and one
    only printed. Each line drawn says when it shows; a watermark annotation has a fixed place on paper and shows there alone.
    """
    import pikepdf
    from pikepdf import Array, Dictionary, Name, String

    target.parent.mkdir(parents=True, exist_ok=True)

    with pikepdf.open(source) as pdf:
        page = pdf.pages[1]

        def group(name: str, **usage):
            keys = {"Usage": Dictionary(**usage)} if usage else {}
            return pdf.make_indirect(Dictionary(Type=Name.OCG, Name=String(name), **keys))

        def state(kind: str, value: str) -> Dictionary:
            return Dictionary({f"/{kind}State": Name("/" + value)})

        french, english = group("Français", Language=Dictionary(Lang=String("fr-FR"), Preferred=Name.ON)), group(
            "English", Language=Dictionary(Lang=String("en-US")))
        sizes, details = group("Cotes"), group("Cotes détaillées")
        screen = group("Écran seul", View=state("View", "ON"), Print=state("Print", "OFF"))
        paper = group("Papier seul", View=state("View", "OFF"), Print=state("Print", "ON"))
        locked = group("Fond verrouillé")
        groups = [french, english, sizes, details, screen, paper, locked]

        def member(**keys):
            return pdf.make_indirect(Dictionary(Type=Name.OCMD, **keys))

        shown = [
            ("Fr", french, "Groupe Français, en marche"),
            ("En", english, "Group English, off"),
            ("Si", sizes, "Groupe Cotes, en marche"),
            ("De", details, "Groupe Cotes détaillées, arrêté"),
            ("Sc", screen, "Groupe Écran seul"),
            ("Pa", paper, "Groupe Papier seul"),
            ("Lo", locked, "Groupe Fond verrouillé, en marche"),
            ("V1", member(VE=Array([Name.And, sizes, Array([Name.Not, details])])), "VE : Cotes et non Cotes détaillées, visible"),
            # What a reader that knows no expression takes, /OCGs under /P, says the other way: the expression wins.
            ("V2", member(VE=Array([Name.Or, english, Array([Name.And, details, sizes])]), OCGs=french, P=Name.AnyOn),
             "VE : English, ou les deux Cotes, caché"),
            ("P1", member(OCGs=Array([french, english]), P=Name.AllOn), "AllOn : Français, English, caché"),
            ("P2", member(OCGs=Array([french, english])), "AnyOn, par défaut : Français, English, visible"),
            ("P3", member(OCGs=Array([french, english]), P=Name.AnyOff), "AnyOff : Français, English, visible"),
            ("P4", member(OCGs=Array([french, english]), P=Name.AllOff), "AllOff : Français, English, caché"),
        ]

        font = pdf.make_indirect(Dictionary(Type=Name.Font, Subtype=Name.Type1, BaseFont=Name.Helvetica, Encoding=Name.WinAnsiEncoding))
        page.add_resource(font, Name.Font, name=Name("/Couches"))
        page.obj.Resources.Properties = Dictionary()
        content = [b"q"]
        for index, (name, owner, text) in enumerate(shown):
            page.obj.Resources.Properties[f"/{name}"] = owner
            content.append(b"/OC /%s BDC BT /Couches 10 Tf 1 0 0 1 60 %d Tm (%s) Tj ET EMC" % (
                name.encode(), 420 - 18 * index, text.encode("cp1252")))
        # A section in a section, and a form XObject that is itself on a layer.
        form = pdf.make_stream(b"0.8 0.9 1 rg 0 0 120 40 re f 0 g BT /Couches 9 Tf 6 16 Td (XObject : Cotes) Tj ET", Type=Name.XObject,
                               Subtype=Name.Form, BBox=Array([0, 0, 120, 40]), OC=sizes,
                               Resources=Dictionary(Font=Dictionary(Couches=font)))
        page.add_resource(form, Name.XObject, name=Name("/CoucheX"))
        content += [b"/OC /Fr BDC /OC /De BDC BT /Couches 10 Tf 1 0 0 1 60 170 Tm (Fran\xe7ais, dedans Cotes d\xe9taill\xe9es, cach\xe9) Tj ET EMC EMC",
                    b"q 1 0 0 1 360 380 cm /CoucheX Do Q", b"Q"]
        # Skia scales the page and restores nothing: what it drew is closed before the layers are drawn.
        page.contents_add(pdf.make_stream(b"q"), prepend=True)
        page.contents_add(pdf.make_stream(b"\n".join([b"Q", *content])))

        mark = pdf.make_stream(b"0.75 g BT /Couches 40 Tf 4 12 Td (COPIE) Tj ET", Type=Name.XObject, Subtype=Name.Form,
                               BBox=Array([0, 0, 150, 48]), Resources=Dictionary(Font=Dictionary(Couches=font)))
        annotations = page.obj.get("/Annots", Array())
        # 36: printed, and not viewed. The mark sits a tenth of the paper from its left and bottom edges, whatever the paper.
        annotations.append(pdf.make_indirect(Dictionary(
            Type=Name.Annot, Subtype=Name.Watermark, Rect=Array([60, 90, 210, 138]), F=36, P=page.obj, NM=String("copie"),
            AP=Dictionary(N=mark), FixedPrint=Dictionary(Type=Name.FixedPrint, Matrix=Array([1, 0, 0, 1, 0, 0]), H=0.1, V=0.1))))
        annotations.append(pdf.make_indirect(Dictionary(
            Type=Name.Annot, Subtype=Name.Link, Rect=Array([360, 380, 480, 420]), Border=Array([0, 0, 0]), F=4, P=page.obj, OC=sizes,
            A=Dictionary(S=Name.URI, URI=String("https://example.org/cotes")))))
        page.obj.Annots = annotations

        order = Array([Array([String("Langues"), french, english]), sizes, Array([details]),
                       Array([String("Filigranes"), screen, paper, Array([String("Fond"), locked])])])
        events = Array([Dictionary(Event=Name("/" + event), Category=Array([Name("/" + event)]), OCGs=Array([screen, paper]))
                        for event in ("View", "Print")])
        pdf.Root.OCProperties = Dictionary(
            OCGs=Array(groups),
            D=Dictionary(Name=String("Français"), Creator=String("AdCodicem"), OFF=Array([english, details, paper]), Order=order,
                         RBGroups=Array([Array([french, english])]), Locked=Array([locked]), AS=events, ListMode=Name.AllPages),
            Configs=Array([
                Dictionary(Name=String("English"), BaseState=Name.OFF, ON=Array([english, sizes, screen, locked]), Order=order,
                           RBGroups=Array([Array([french, english])]), Locked=Array([locked]), AS=events),
                Dictionary(Name=String("Toutes les cotes"), BaseState=Name.Unchanged, ON=Array([sizes, details]),
                           Intent=Array([Name.View, Name.Design]))]))
        pdf.save(target, min_version="1.6", deterministic_id=True)
