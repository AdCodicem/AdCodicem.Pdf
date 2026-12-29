"""PyMuPDF as a referee: what MuPDF, an engine that shares nothing with ours nor with poppler, reads on each page.

Run inside the Python referee container (PythonRefereeContainer.cs); every answer is one JSON document on standard output.

    words PATH...      for each document, the words of each page, in MuPDF's order
"""

import json
import sys

import pymupdf

pymupdf.TOOLS.mupdf_display_errors(False)
pymupdf.TOOLS.mupdf_display_warnings(False)


def words_of(path):
    with pymupdf.open(path) as document:
        return [[word[4] for word in page.get_text("words")] for page in document]


def main(arguments):
    command, paths = arguments[0], arguments[1:]

    if command != "words":
        raise SystemExit(f"unknown command: {command}")

    print(json.dumps([words_of(path) for path in paths]))


if __name__ == "__main__":
    main(sys.argv[1:])
