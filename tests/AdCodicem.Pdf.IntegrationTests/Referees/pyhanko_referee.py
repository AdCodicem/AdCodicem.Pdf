"""pyHanko as a referee: what each embedded signature's byte range covers.

Run inside the Python referee container (PythonRefereeContainer.cs); the answer is one JSON document on standard
output, read by PyHankoReferee.cs. No trust is needed and none is checked: evaluate_signature_coverage() says how much
of the file a signature's /ByteRange covers — its entire revision, the entire file, a block from the start, or nothing
it can vouch for —, which is what an incremental update must leave as it was.

    coverage PATH      each embedded signature, in the file's order: its field, its byte range, its coverage
    revisions PATH     how many revisions pyHanko's cross-reference reader counts (XRefCache.total_revisions)
"""

import json
import sys

from pyhanko.pdf_utils.reader import PdfFileReader


def coverage(path):
    with open(path, "rb") as stream:
        reader = PdfFileReader(stream, strict=False)
        signatures = []
        for signature in reader.embedded_signatures:
            signatures.append(
                {
                    "field": signature.field_name,
                    "byteRange": [int(value) for value in signature.sig_object["/ByteRange"]],
                    "coverage": signature.evaluate_signature_coverage().name,
                }
            )
        return {"signatures": signatures}


def revisions(path):
    with open(path, "rb") as stream:
        reader = PdfFileReader(stream, strict=False)
        return {"revisions": reader.xrefs.total_revisions}


def main(arguments):
    command = arguments[0]
    if command == "coverage":
        answer = coverage(arguments[1])
    elif command == "revisions":
        answer = revisions(arguments[1])
    else:
        raise SystemExit(f"unknown command {command}")
    json.dump(answer, sys.stdout)


if __name__ == "__main__":
    main(sys.argv[1:])
