"""WeasyPrint as a referee of paged media, for WeasyPrintReferee.cs.

    weasyprint_referee.py margins <pages>

The argument is a file of a JSON array of HTML documents. The answer is a JSON array, for each document the array of its pages, each an
object of what each margin box shows, by the name of the box without its `@`: the text of its lines, one space between two.
"""

import json
import sys

from weasyprint import HTML
from weasyprint.formatting_structure import boxes


def text_of(box):
    if isinstance(box, boxes.TextBox):
        return box.text
    if isinstance(box, boxes.LineBox):
        return "".join(text_of(child) for child in box.children).strip()
    return " ".join(filter(None, (text_of(child) for child in getattr(box, "children", ())))) if isinstance(box, boxes.BlockContainerBox) \
        else "".join(text_of(child) for child in getattr(box, "children", ()))


def margins(document):
    # A page's own box is not of the API: it is the tree the PDF is drawn from, which tells the margin boxes apart where a text does not.
    return [{child.at_keyword[1:]: text_of(child) for child in page._page_box.children if isinstance(child, boxes.MarginBox)}
            for page in HTML(string=document).render().pages]


def main(command, path):
    with open(path, encoding="utf-8") as file:
        documents = json.load(file)
    if command != "margins":
        sys.exit(f"no such command: {command}")
    json.dump([margins(document) for document in documents], sys.stdout)


if __name__ == "__main__":
    main(*sys.argv[1:])
