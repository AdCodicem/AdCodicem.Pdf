"""pyHanko as a referee: what each embedded signature's byte range covers.

Run inside the Python referee container (PythonRefereeContainer.cs); the answer is one JSON document on standard
output, read by PyHankoReferee.cs. No trust is needed and none is checked: evaluate_signature_coverage() says how much
of the file a signature's /ByteRange covers — its entire revision, the entire file, a block from the start, or nothing
it can vouch for —, which is what an incremental update must leave as it was.

    coverage PATH      each embedded signature, in the file's order: its field, its byte range, its coverage
    revisions PATH     how many revisions pyHanko's cross-reference reader counts (XRefCache.total_revisions)
    signatures PATH [PASSWORD]
                       each signature field's value, decrypted with PASSWORD when the file is encrypted: its field, the
                       revision it closes (signed_revision) and its coverage (evaluate_signature_coverage()), each null
                       where pyHanko cannot tell it
    modifications PATH each embedded signature's field and the level of what follows it under the default difference
                       policy (evaluate_modifications), or SUSPICIOUS where it finds a change it cannot explain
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


def signatures(path, password=""):
    import logging

    from pyhanko.pdf_utils import generic
    from pyhanko.pdf_utils.crypt import AuthStatus
    from pyhanko.sign.fields import enumerate_sig_fields
    from pyhanko.sign.validation.pdf_embedded import EmbeddedPdfSignature

    logging.getLogger("pyhanko").setLevel(logging.CRITICAL)
    with open(path, "rb") as stream:
        reader = PdfFileReader(stream, strict=False)
        if reader.encrypted and reader.decrypt(password.encode("utf-8")).status == AuthStatus.FAILED:
            raise SystemExit(f"the password does not open {path}")
        found = []
        for name, _, field in enumerate_sig_fields(reader, filled_status=True):
            field = field.get_object()
            reference = field.raw_get("/V")
            item = {"field": name, "revision": None, "coverage": None}
            if isinstance(reference, generic.IndirectObject):
                item["revision"] = reader.xrefs.get_last_change(reference.reference)
            try:
                signature = EmbeddedPdfSignature(reader, field, name)
                item["revision"] = signature.signed_revision
                item["coverage"] = signature.evaluate_signature_coverage().name
            except Exception:  # pyHanko refuses what it cannot parse: that refusal is its answer
                pass
            found.append(item)
        return {"signatures": found}


def modifications(path):
    from pyhanko.sign.diff_analysis import DEFAULT_DIFF_POLICY
    from pyhanko.sign.diff_analysis.policy_api import SuspiciousModification

    with open(path, "rb") as stream:
        reader = PdfFileReader(stream, strict=False)
        signatures = []
        for signature in reader.embedded_signatures:
            signature.coverage = signature.evaluate_signature_coverage()
            result = signature.evaluate_modifications(DEFAULT_DIFF_POLICY)
            level = "SUSPICIOUS" if isinstance(result, SuspiciousModification) else result.modification_level.name
            signatures.append({"field": signature.field_name, "level": level})
        return {"signatures": signatures}


def main(arguments):
    command = arguments[0]
    if command == "coverage":
        answer = coverage(arguments[1])
    elif command == "revisions":
        answer = revisions(arguments[1])
    elif command == "signatures":
        answer = signatures(arguments[1], arguments[2] if len(arguments) > 2 else "")
    elif command == "modifications":
        answer = modifications(arguments[1])
    else:
        raise SystemExit(f"unknown command {command}")
    json.dump(answer, sys.stdout)


if __name__ == "__main__":
    main(sys.argv[1:])
