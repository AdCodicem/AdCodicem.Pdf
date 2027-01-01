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
    integrity PATH     each embedded signature's field and whether its digest matches the bytes it covers (intact) and
                       its signature value checks against its certificate (valid), trust left aside: a document time
                       stamp is validated as one
    attached PATH      each file of the document's /EmbeddedFiles name tree, as pikepdf reads it, with the integrity of
                       each signature it embeds
    certify PATH P     the file certified at DocMDP P, 1 to 3, in an invisible field, "Certification", with a key made for it, in
                       base64: what a test changes afterwards
    unexplained PATH   for each embedded signature, the numbers of the objects its difference analysis finds changed after
                       it without an explanation: no rule of its default policy explains a change of annotations, so those
                       that change alone are what the update did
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


def integrity(path):
    with open(path, "rb") as stream:
        return {"signatures": validated(PdfFileReader(stream, strict=False))}


def certify(path, permission):
    import base64
    import datetime
    import io

    from asn1crypto import keys, x509
    from cryptography import x509 as certificates
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import ec
    from pyhanko.pdf_utils.incremental_writer import IncrementalPdfFileWriter
    from pyhanko.sign import fields, signers
    from pyhanko_certvalidator.registry import SimpleCertificateStore

    key = ec.generate_private_key(ec.SECP256R1())
    name = certificates.Name([certificates.NameAttribute(certificates.NameOID.COMMON_NAME, "Test signer")])
    now = datetime.datetime.now(datetime.timezone.utc)
    certificate = (
        certificates.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key()).serial_number(1)
        .not_valid_before(now - datetime.timedelta(days=1)).not_valid_after(now + datetime.timedelta(days=1))
        .add_extension(certificates.KeyUsage(True, True, False, False, False, False, False, False, False), critical=True)
        .sign(key, hashes.SHA256()))
    der = serialization.Encoding.DER
    signer = signers.SimpleSigner(
        signing_cert=x509.Certificate.load(certificate.public_bytes(der)),
        signing_key=keys.PrivateKeyInfo.load(key.private_bytes(der, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())),
        cert_registry=SimpleCertificateStore())
    meta = signers.PdfSignatureMetadata(field_name="Certification", md_algorithm="sha256", certify=True, docmdp_permissions=fields.MDPPerm(int(permission)))
    with open(path, "rb") as stream:
        writer = IncrementalPdfFileWriter(io.BytesIO(stream.read()), strict=False)
    signed = signers.sign_pdf(writer, meta, signer=signer, new_field_spec=fields.SigFieldSpec(sig_field_name="Certification"))
    return {"file": base64.b64encode(signed.getvalue()).decode("ascii")}


def unexplained(path):
    import re

    from pyhanko.sign.diff_analysis import DEFAULT_DIFF_POLICY
    from pyhanko.sign.diff_analysis.policy_api import SuspiciousModification

    with open(path, "rb") as stream:
        signatures = []
        for signature in PdfFileReader(stream, strict=False).embedded_signatures:
            signature.coverage = signature.evaluate_signature_coverage()
            result = signature.evaluate_modifications(DEFAULT_DIFF_POLICY)
            found = re.findall(r"Reference\(idnum=(\d+)", str(result)) if isinstance(result, SuspiciousModification) else []
            signatures.append({"field": signature.field_name, "objects": sorted({int(number) for number in found})})
        return {"signatures": signatures}


def attached(path):
    import io

    import pikepdf

    found = []
    with pikepdf.open(path) as pdf:
        for name, attachment in sorted(pdf.attachments.items()):
            data = attachment.get_file().read_bytes()
            found.append({"name": name, "length": len(data), "signatures": validated(PdfFileReader(io.BytesIO(data), strict=False))})
    return {"attachments": found}


def validated(reader):
    import logging

    from pyhanko.sign.validation import validate_pdf_signature, validate_pdf_timestamp
    from pyhanko_certvalidator import ValidationContext

    # No trust root and no fetching: what is checked is the digest of the bytes covered and the signature value.
    logging.getLogger("pyhanko").setLevel(logging.CRITICAL)
    logging.getLogger("pyhanko_certvalidator").setLevel(logging.CRITICAL)
    signatures = []
    for signature in reader.embedded_signatures:
        context = ValidationContext(allow_fetching=False)
        if signature.sig_object.get("/Type") == "/DocTimeStamp":
            status = validate_pdf_timestamp(signature, validation_context=context)
        else:
            status = validate_pdf_signature(signature, signer_validation_context=context)
        signatures.append({"field": signature.field_name, "intact": bool(status.intact), "valid": bool(status.valid)})
    return signatures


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
    elif command == "integrity":
        answer = integrity(arguments[1])
    elif command == "attached":
        answer = attached(arguments[1])
    elif command == "certify":
        answer = certify(arguments[1], arguments[2])
    elif command == "unexplained":
        answer = unexplained(arguments[1])
    else:
        raise SystemExit(f"unknown command {command}")
    json.dump(answer, sys.stdout)


if __name__ == "__main__":
    main(sys.argv[1:])
