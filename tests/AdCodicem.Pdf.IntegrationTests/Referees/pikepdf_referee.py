"""pikepdf as a referee: graph isomorphism, version, extension level, XMP and object values.

Run inside the Python referee container (PythonRefereeContainer.cs); every answer is one JSON document on standard
output, read by PikepdfReferee.cs. Nothing here is the library's code: it is qpdf's reading, through pikepdf.

    isomorphic A B [without-metadata]
                       whether the object graphs of A and B, walked from their trailers, are isomorphic, with what qpdf
                       repaired in each to read it; without-metadata leaves out the trailer's /Info and the catalog's
                       /Metadata, which a save that carried /Info into XMP rewrote
    readable PATH      whether qpdf can open PATH at all, and what it said if not
    describe PATH      the header version, the extension level and the XMP packet's properties
    object PATH N G    object N G's value, in qpdf's JSON (version 2), dereferenced one level
    revision PATH [PASSWORD]
                       a revision's copy opened on its own: its pages, the object numbers its index holds, what qpdf
                       repaired
    differences A B [PASSWORD]
                       the objects two revisions' copies differ by, both opened with the password
    pages PATH         each page once qpdf has pushed the attributes it inherits down onto it: its object, its /MediaBox,
                       /CropBox, /BleedBox, /TrimBox, /ArtBox and /Rotate as numbers, /UserUnit, and its /Resources'
                       object and keys
    pages-of PATH...   what pages says, for each document named, in order
    rewrite SRC DST    qpdf's own full rewrite of SRC into DST, objects renumbered and streams copied as stored: a writer
                       we did not write, whose output the isomorphism must accept where qpdf changes nothing
    marked-content PATH
                       every marked-content identifier of the pages' content streams and of the form XObjects they paint,
                       followed to the element the parent tree names for it, and whether the structure tree, walked from
                       its root, reaches it from that element, once
    artifacts PATH     for each page, its /MediaBox and /Rotate, and what its content marks as an /Artifact: the /Type, the /Subtype
                       and the edges it is /Attached to, null where it says none, and the numbers of the forms drawn within; and
                       what qpdf repaired
    attachments LIST   for each document LIST names, one path a line, the files it carries at every level, in the order
                       the library lists them: the /EmbeddedFiles name tree's, the catalog's /AF not in it, then page by
                       page its /AF, its FileAttachment annotations and their /AF; each with its key, file name, MIME
                       type, relationship, whether it is associated, and the SHA-256 of the bytes qpdf decodes
    fields PATH        each field qpdf lists, those with a widget, in its order: its fully qualified name, and its type
                       and value as it inherits them, the value in qpdf's JSON (version 2)
    navigation PATH... for each document, where its bookmarks and links lead: every outline item depth first, with its
                       title, depth and the page it opens; every link annotation of every page, with the page it opens or
                       the URI it follows; each page's /Rotate; and the problems qpdf's --check finds in it
    annotation-ties PATH...
                       for each document, every annotation its pages list, with its page, subtype and author; what still
                       names an annotation no page lists: an annotation's /Popup, /IRT or /Parent, and an object reference
                       of the structure tree or the parent tree's element of one; the parent tree's entries that no page,
                       form or annotation has the key of; and how many problems qpdf's --check finds
    signature-dictionaries PATH...
                       for each document, how many signature dictionaries its objects hold, direct ones included, whatever
                       reaches them
    unreferenced PATH...
                       for each document, the fonts and XObjects of its pages, and of the forms they give, that qpdf's
                       remove_unreferenced_resources takes out, and how many it leaves
    remote-links PATH... for each document, every link annotation whose action opens another file: its page, the file and
                       the name it opens there; the page each name of the document's own name tree opens; and the problems
    annotations LIST   for each document LIST names, one path a line, every annotation of every page's /Annots: its page,
                       object, subtype, rectangle put in order, flags, author, contents, popup, what it answers and how, and
                       the name of its layer
    annotation-counts LIST
                       for each document LIST names, how many annotations of each subtype its pages list, or why pikepdf
                       does not read it
    tagged-annotations PATH...
                       for each document, every annotation the pages list: its page, its subtype, its /Contents, the type of
                       the structure element that the parent tree gives for its /StructParent, reached from the root and
                       holding an object reference to it, null where there is none, and the page's /Tabs
    content PATH... [--page N]
                       for each document, for each page, what parse_content_stream reads its content as: how many
                       operations, a digest of them written one a line (_operation_lines), and what a walk of them leaves
                       open; or why pikepdf cannot parse it. With --page, that page's lines themselves, and its content
                       as qpdf decodes it, in base 64
"""

import base64
import hashlib
import json
import os
import re
import struct
import sys
import tempfile

import pikepdf

# Every value stays a pikepdf object: an integer the file holds indirectly must not come back as a Python int that has
# forgotten it was indirect.
pikepdf.set_object_conversion_mode("explicit")

# The trailer entries that make the document's graph: /Size, /Prev, /XRefStm and /ID describe the file a writer made,
# and a cross-reference stream's own entries (/Type, /W, /Index, /Filter, /Length) come along in qpdf's trailer.
GRAPH_ROOTS = ("/Root", "/Info", "/Encrypt")


# What ISO 32000-2, 7.2.3 names white space.
WHITE_SPACE = b"\0\t\n\f\r "


def is_null(value):
    """A reference to an object that does not exist is the null object (ISO 32000-2, 7.3.10)."""
    return value is None or value._type_code == pikepdf.ObjectType.null


def open_saying(path, password=""):
    """Opens a document, with what qpdf printed on standard error while it opened it.

    qpdf says some things about a file through its warnings, which get_warnings() returns, and some on standard error
    alone: a page tree's kid that names no object is said there, the same kid naming an object whose value is null as a
    warning. Both are what qpdf found wrong, and both count.
    """
    with tempfile.TemporaryFile() as captured:
        saved = os.dup(2)
        os.dup2(captured.fileno(), 2)
        try:
            pdf = pikepdf.open(path, password=password)
        finally:
            os.dup2(saved, 2)
            os.close(saved)
        captured.seek(0)
        said = [line.strip() for line in captured.read().decode(errors="replace").splitlines() if line.strip()]
    return pdf, said


def kind(value):
    return value._type_code


def isomorphic(path_a, path_b, without_metadata=False):
    """Walks both graphs in step, pairing each indirect object of A with one of B, one to one.

    Two graphs are isomorphic when such a pairing exists under which every pair of objects has the same type and the
    same value: names, strings and stream data compared byte for byte (stream data encoded, as stored), numbers by
    value and type, a stream's dictionary without /Length. An object direct on one side and indirect on the other is a
    difference; a null is a null however it is reached. The walk keeps its own stack: a chain 100,000 objects long
    needs no recursion.
    """
    a, said_a = open_saying(path_a)
    b, said_b = open_saying(path_b)
    with a, b:
        answer = walk(a, b, without_metadata)
        # qpdf repairs what it can without failing — a table whose offsets are wrong is rebuilt, a stream's length
        # recovered —, and the graph it then serves may be the right one: what it had to repair is part of the answer,
        # gathered once every object the table lists is read, the ones outside the graph included — an older
        # revision's objects an update keeps.
        for pdf in (a, b):
            for _ in pdf.objects:
                pass
        answer["warningsA"] = said_a + a.get_warnings()
        answer["warningsB"] = said_b + b.get_warnings()
        return answer


def walk(a, b, without_metadata=False):
    """The isomorphism's walk over two open documents."""
    forward = {}
    backward = {}
    stack = []
    for key in GRAPH_ROOTS:
        if without_metadata and key == "/Info":
            continue
        # A root that is a dangling reference is a root that does not exist, as any other entry (below).
        in_a = key in a.trailer and not is_null(a.trailer.get(key))
        in_b = key in b.trailer and not is_null(b.trailer.get(key))
        if in_a != in_b:
            return {"isomorphic": False, "objects": len(forward), "difference": f"trailer {key} present on one side only"}
        if in_a:
            stack.append((a.trailer.get(key), b.trailer.get(key), f"trailer{key}"))

    while stack:
        x, y, where = stack.pop()
        if is_null(x) or is_null(y):
            if not (is_null(x) and is_null(y)):
                return difference(forward, where, "null on one side only")
            continue
        if x.is_indirect != y.is_indirect:
            return difference(forward, where, "direct on one side, indirect on the other")
        if x.is_indirect:
            gx = x.objgen
            gy = y.objgen
            if gx in forward or gy in backward:
                if forward.get(gx) != gy or backward.get(gy) != gx:
                    return difference(forward, where, f"{gx} pairs with {forward.get(gx)} and {gy} with {backward.get(gy)}")
                continue
            forward[gx] = gy
            backward[gy] = gx
        # The catalog is the object the trailer's /Root names, reached first along that path.
        skipped = ("/Metadata",) if without_metadata and where == "trailer/Root" else ()
        reason = compare(x, y, where, stack, skipped)
        if reason is not None:
            return difference(forward, where, reason)

    return {"isomorphic": True, "objects": len(forward), "difference": None}


def compare(x, y, where, stack, skipped=()):
    """Compares one pair's own value, pushing the pairs it contains; returns the difference, or None."""
    tx = kind(x)
    if tx != kind(y):
        return f"{tx.name} against {kind(y).name}"
    if tx == pikepdf.ObjectType.boolean:
        return None if x.as_bool() == y.as_bool() else f"{x.as_bool()} against {y.as_bool()}"
    if tx == pikepdf.ObjectType.integer:
        return None if x.as_int() == y.as_int() else f"{x.as_int()} against {y.as_int()}"
    if tx == pikepdf.ObjectType.real:
        return None if x.as_decimal() == y.as_decimal() else f"{x.as_decimal()} against {y.as_decimal()}"
    if tx == pikepdf.ObjectType.name_:
        # A name's bytes, as qpdf writes them back: its own spelling may escape bytes another writer does not.
        a = x.unparse(resolved=True)
        b = y.unparse(resolved=True)
        return None if a == b else f"{a!r} against {b!r}"
    if tx == pikepdf.ObjectType.string:
        return None if bytes(x) == bytes(y) else f"{bytes(x)!r} against {bytes(y)!r}"
    if tx == pikepdf.ObjectType.array:
        if len(x) != len(y):
            return f"{len(x)} items against {len(y)}"
        for index in range(len(x)):
            stack.append((x[index], y[index], f"{where}[{index}]"))
        return None
    if tx in (pikepdf.ObjectType.dictionary, pikepdf.ObjectType.stream):
        # Through items(), not get(): a key whose bytes are not UTF-8 comes back as text that get() cannot take back.
        # An entry whose value is null is an entry that does not exist (ISO 32000-2, 7.3.7), which a writer may drop.
        entries_x = {key: value for key, value in x.items() if not is_null(value) and key not in skipped}
        entries_y = {key: value for key, value in y.items() if not is_null(value) and key not in skipped}
        if tx == pikepdf.ObjectType.stream:
            entries_x.pop("/Length", None)
            entries_y.pop("/Length", None)
            if x.read_raw_bytes() != y.read_raw_bytes():
                return "stream data differ"
        if entries_x.keys() != entries_y.keys():
            return f"keys {sorted(entries_x.keys() ^ entries_y.keys())!r} on one side only"
        for key in sorted(entries_x):
            stack.append((entries_x[key], entries_y[key], f"{where}{key}"))
        return None
    if tx == pikepdf.ObjectType.null:
        return None
    return f"an object of type {tx.name}, which no file holds"


def difference(forward, where, reason):
    return {"isomorphic": False, "objects": len(forward), "difference": f"{where}: {reason}"}


def describe(path):
    pdf, said = open_saying(path)
    with pdf:
        properties = {}
        with pdf.open_metadata(set_pikepdf_as_editor=False, update_docinfo=False) as metadata:
            for key in metadata:
                value = metadata[key]
                properties[key] = sorted(value) if isinstance(value, set) else value
        return {
            "version": pdf.pdf_version,
            "extensionLevel": pdf.extension_level,
            "xmp": properties,
            "warnings": said + pdf.get_warnings(),
        }


def readable(path):
    """Whether qpdf opens the file at all: a file it cannot open is one a referee cannot judge, never a failure."""
    try:
        with pikepdf.open(path):
            return {"readable": True, "reason": None}
    except pikepdf.PdfError as error:
        return {"readable": False, "reason": str(error)}


def object_value(path, number, generation):
    with pikepdf.open(path) as pdf:
        value = pdf.get_object((number, generation))
        return {"json": json.loads(value.to_json(dereference=True))}


def rewrite(source, destination):
    with pikepdf.open(source) as pdf:
        pdf.save(
            destination,
            stream_decode_level=pikepdf.StreamDecodeLevel.none,
            compress_streams=False,
            fix_metadata_version=False,
            deterministic_id=True,
        )
    return {"written": destination}


def revision(path, password=""):
    """A revision's copy as qpdf opens it on its own, with its password: its pages, the numbers its index holds in use, what
    qpdf repaired."""
    pdf, said = open_saying(path, password)
    with pdf:
        numbers = sorted(
            {number for (number, _), entry in pdf.get_xref_table().items() if entry.type in (1, 2) and number > 0}
        )
        return {"pages": len(pdf.pages), "objects": numbers, "warnings": said + pdf.get_warnings()}


def _numbers(value):
    """An array of numbers as floats, or None when the value is missing, null, or not an array of numbers only."""
    if is_null(value) or not isinstance(value, pikepdf.Array):
        return None
    numbers = []
    for item in value:
        if is_null(item) or item._type_code not in (pikepdf.ObjectType.integer, pikepdf.ObjectType.real):
            return None
        numbers.append(float(item))
    return numbers


def _number(value):
    if is_null(value) or value._type_code not in (pikepdf.ObjectType.integer, pikepdf.ObjectType.real):
        return None
    return {"integer": value._type_code == pikepdf.ObjectType.integer, "value": float(value)}


def pages(path):
    """Each page as qpdf lists it once it has pushed the inherited attributes down (pikepdf's page list does so)."""
    pdf, said = open_saying(path)
    with pdf:
        listed = []
        for page in pdf.pages:
            obj = page.obj
            resources = obj.get("/Resources")
            if is_null(resources) or not isinstance(resources, pikepdf.Dictionary):
                resources_answer = None
            else:
                resources_answer = {
                    "object": list(resources.objgen) if resources.is_indirect else None,
                    "keys": sorted(str(key) for key in resources.keys()),
                }
            listed.append({
                "object": list(obj.objgen) if obj.is_indirect else None,
                "mediaBox": _numbers(obj.get("/MediaBox")),
                "cropBox": _numbers(obj.get("/CropBox")),
                "bleedBox": _numbers(obj.get("/BleedBox")),
                "trimBox": _numbers(obj.get("/TrimBox")),
                "artBox": _numbers(obj.get("/ArtBox")),
                "rotate": _number(obj.get("/Rotate")),
                "userUnit": _number(obj.get("/UserUnit")),
                "resources": resources_answer,
            })
        return {"pages": listed, "warnings": said + pdf.get_warnings()}


def fields(path):
    """Each field qpdf's form helper lists — a field with a widget —, its name, type and value as it inherits them."""
    pdf, said = open_saying(path)
    with pdf:
        listed = []
        for field in pdf.acroform.fields:
            value = field.value
            listed.append({
                "name": str(field.fully_qualified_name),
                "type": str(field.field_type),
                "value": None if is_null(value) else json.loads(value.to_json(dereference=True)),
            })
        return {"fields": listed, "warnings": said + pdf.get_warnings()}


def _value(value):
    """An object's value in qpdf's JSON, references inside it as `n g R`; a scalar pikepdf hands back as Python, typed."""
    if isinstance(value, pikepdf.Object):
        return value.to_json(dereference=True)
    return f"{type(value).__name__}:{value}"


def _entries(dictionary):
    return {key: _value(entry) if not isinstance(entry, pikepdf.Object) else entry.to_json(dereference=False)
            for key, entry in dictionary.items() if key != "/Length"}


def _container(value):
    return isinstance(value, pikepdf.Stream) and value.get("/Type") in (pikepdf.Name.ObjStm, pikepdf.Name.XRef)


def _same(older, newer):
    """Whether two definitions are the same value: a stream by its dictionary, its bytes, then what they decode to."""
    if isinstance(older, pikepdf.Stream) and isinstance(newer, pikepdf.Stream):
        if _entries(older.stream_dict) != _entries(newer.stream_dict):
            return False
        if older.read_raw_bytes() == newer.read_raw_bytes():
            return True
        try:
            return older.read_bytes() == newer.read_bytes()
        except pikepdf.PdfError:
            return False
    return _value(older) == _value(newer)


def differences(older_path, newer_path, password=""):
    """The objects two revisions' copies differ by: added or changed in the newer, freed from the older.

    Containers — object streams, cross-reference streams — are compared by what they hold. An object the newer copy
    indexes inside the older copy's bytes, which the older copy alone does not index — Word's layout, its stream named only
    by the next revision's /XRefStm — makes the older copy no faithful reading of its revision: it is counted in `hidden`.
    """
    older, said_older = open_saying(older_path, password)
    newer, said_newer = open_saying(newer_path, password)
    with older, newer:
        older_table = {number: (key, entry) for key, entry in older.get_xref_table().items()
                       for number in [key[0]] if entry.type in (1, 2) and number > 0}
        newer_xref = newer.get_xref_table()
        newer_table = {key[0]: (key, entry) for key, entry in newer_xref.items() if entry.type in (1, 2) and key[0] > 0}
        streams = {key[0]: entry.offset for key, entry in newer_xref.items() if entry.type == 1}
        length = os.path.getsize(older_path)
        differing, freed, hidden = [], [], 0
        for number, (key, entry) in newer_table.items():
            value = newer.get_object(key)
            if _container(value):
                continue
            if number not in older_table:
                place = entry.offset if entry.type == 1 else streams.get(entry.obj_stream_number, -1)
                if 0 <= place < length:
                    hidden += 1
                else:
                    differing.append(number)
                continue
            older_key, _ = older_table[number]
            previous = older.get_object(older_key)
            if older_key[1] != key[1] or _container(previous) or not _same(previous, value):
                differing.append(number)
        for number, (key, _) in older_table.items():
            if number not in newer_table and not _container(older.get_object(key)):
                freed.append(number)
        warnings = said_older + said_newer + older.get_warnings() + newer.get_warnings()
        return {"differing": sorted(differing), "freed": sorted(freed), "hidden": hidden, "warnings": warnings}


def _parent_tree(root):
    """The parent tree's entries, key to value, its kids walked once each."""
    entries, pending, seen = {}, [root.get("/ParentTree")], set()
    while pending:
        node = pending.pop()
        if is_null(node) or not isinstance(node, pikepdf.Dictionary):
            continue
        if node.is_indirect:
            if node.objgen in seen:
                continue
            seen.add(node.objgen)
        nums = node.get("/Nums")
        if isinstance(nums, pikepdf.Array):
            for i in range(0, len(nums) - 1, 2):
                entries.setdefault(int(nums[i]), nums[i + 1])
        kids = node.get("/Kids")
        if isinstance(kids, pikepdf.Array):
            pending.extend(kids)
    return entries


def _reached(root):
    """Each (holder, MCID) the structure tree reaches, with the elements it is reached from, in a walk of its root.

    A holder is a page, or the form XObject an MCR's /Stm names; an element is its object number and generation, or None
    when it is written directly in its parent, which no parent tree can name.
    """
    reached, pending, seen = {}, [(root.get("/K"), None, None)], set()
    while pending:
        value, element, page = pending.pop()
        if is_null(value):
            continue
        if isinstance(value, pikepdf.Array):
            pending.extend((kid, element, page) for kid in reversed(list(value)))
            continue
        if value._type_code == pikepdf.ObjectType.integer:
            if page is not None:
                reached.setdefault((page, int(value)), []).append(element)
            continue
        if not isinstance(value, pikepdf.Dictionary):
            continue
        kind = value.get("/Type")
        if kind == pikepdf.Name("/MCR"):
            named = value.get("/Stm") if "/Stm" in value else value.get("/Pg")
            holder = named.objgen if isinstance(named, pikepdf.Object) and named.is_indirect else page
            if holder is not None and "/MCID" in value:
                reached.setdefault((holder, int(value.MCID)), []).append(element)
            continue
        if kind == pikepdf.Name("/OBJR"):
            continue
        if value.is_indirect:
            if value.objgen in seen:
                continue
            seen.add(value.objgen)
        own = value.get("/Pg")
        pending.append((value.get("/K"), value.objgen if value.is_indirect else None,
                        own.objgen if isinstance(own, pikepdf.Dictionary) and own.is_indirect else page))
    return reached


def _marks(stream, resources, holder, visiting, found):
    """The MCIDs a content stream marks, with their holder: a form XObject with /StructParents holds its own."""
    for operands, operator in pikepdf.parse_content_stream(stream):
        name = str(operator)
        if name in ("BDC", "DP") and len(operands) == 2:
            properties = operands[1]
            if isinstance(properties, pikepdf.Name) and isinstance(resources, pikepdf.Dictionary):
                properties = resources.get("/Properties", pikepdf.Dictionary()).get(properties)
            if isinstance(properties, pikepdf.Dictionary) and "/MCID" in properties:
                found.append((holder, int(properties.MCID)))
        elif name == "Do" and isinstance(resources, pikepdf.Dictionary):
            xobject = resources.get("/XObject", pikepdf.Dictionary()).get(operands[0])
            if isinstance(xobject, pikepdf.Stream) and xobject.get("/Subtype") == pikepdf.Name("/Form") \
                    and xobject.objgen not in visiting:
                own = xobject.objgen if "/StructParents" in xobject else holder
                _marks(xobject, xobject.get("/Resources", resources), own, visiting | {xobject.objgen}, found)


def marked_content(path):
    """Every MCID the content streams mark, followed to its element through the parent tree, then to the tree's walk."""
    pdf, said = open_saying(path)
    with pdf:
        root = pdf.Root.get("/StructTreeRoot")
        if not isinstance(root, pikepdf.Dictionary):
            return {"marked": 0, "unnamed": [], "unreached": [], "twice": [], "dangling": [], "warnings": said + pdf.get_warnings()}
        tree = _parent_tree(root)
        reached = _reached(root)
        marked, unnamed, unreached, twice, held = 0, [], [], [], set()
        for page in pdf.pages:
            found = []
            _marks(page.obj, page.obj.get("/Resources"), page.obj.objgen, frozenset(), found)
            for holder, mcid in found:
                marked += 1
                held.add((holder, mcid))
                where = f"{holder[0]} {holder[1]} R, MCID {mcid}"
                owner = page.obj if holder == page.obj.objgen else pdf.get_object(holder)
                key = owner.get("/StructParents")
                value = tree.get(int(key)) if key is not None else None
                if not isinstance(value, pikepdf.Array) or mcid >= len(value) or is_null(value[mcid]):
                    unnamed.append(where)
                    continue
                elements = reached.get((holder, mcid), [])
                if len(elements) > 1:
                    twice.append(where)
                if value[mcid].objgen not in elements:
                    unreached.append(where)
        dangling = [f"{holder[0]} {holder[1]} R, MCID {mcid}" for holder, mcid in reached if (holder, mcid) not in held]
        return {"marked": marked, "unnamed": unnamed, "unreached": unreached, "twice": twice, "dangling": dangling,
                "warnings": said + pdf.get_warnings()}


def _artifacts_of(page):
    """What the content of a page marks as artifacts, in its order."""
    found, open_marks = [], []
    for operands, operator in pikepdf.parse_content_stream(page):
        name = str(operator)
        if name in ("BMC", "BDC"):
            artifact = None
            if operands[0] == pikepdf.Name("/Artifact"):
                said = operands[1] if name == "BDC" else pikepdf.Dictionary()
                said = said if isinstance(said, pikepdf.Dictionary) else page.obj.Resources.Properties[said]
                artifact = {"type": str(said["/Type"]) if "/Type" in said else None,
                            "subtype": str(said["/Subtype"]) if "/Subtype" in said else None,
                            "attached": [str(edge) for edge in said.get("/Attached", [])],
                            "forms": []}
                found.append(artifact)
            open_marks.append(artifact)
        elif name == "EMC":
            open_marks.pop()
        elif name == "Do" and (within := next(filter(None, reversed(open_marks)), None)) is not None:
            within["forms"].append(page.obj.Resources.XObject[operands[0]].objgen[0])
    return found


def artifacts(path):
    """What each page marks as no part of the document, with its size and the way up it is shown."""
    pdf, said = open_saying(path)
    with pdf:
        return {"pages": [{"box": [float(edge) for edge in page.mediabox], "rotate": int(page.obj.get("/Rotate", 0)), "artifacts": _artifacts_of(page)}
                          for page in pdf.pages],
                "warnings": said + pdf.get_warnings()}


def _text(value):
    """A text string as text, or None for a value that is none."""
    if is_null(value) or not isinstance(value, pikepdf.String):
        return None
    return str(value)


def _file_entry(spec, level, page, key, associated):
    """One attachment: what its file specification says, and the SHA-256 of its bytes as qpdf decodes them."""
    name = None
    for entry in ("/UF", "/F", "/Unix", "/Mac", "/DOS"):
        name = _text(spec.get(entry))
        if name is not None:
            break
    embedded = spec.get("/EF")
    stream = None
    if isinstance(embedded, pikepdf.Dictionary):
        for entry in ("/F", "/UF"):
            candidate = embedded.get(entry)
            if isinstance(candidate, pikepdf.Stream):
                stream = candidate
                break
    mime = None
    digest = None
    if stream is not None:
        subtype = stream.get("/Subtype")
        mime = str(subtype)[1:] if isinstance(subtype, pikepdf.Name) else None
        digest = hashlib.sha256(stream.read_bytes()).hexdigest()
    relationship = spec.get("/AFRelationship")
    return {
        "level": level,
        "page": page,
        "key": key,
        "fileName": name if name is not None else (key or ""),
        "mimeType": mime,
        "relationship": str(relationship)[1:] if isinstance(relationship, pikepdf.Name) else None,
        "associated": associated,
        "sha256": digest,
    }


def _af(holder):
    """The file specifications an /AF array lists, each once."""
    listed = []
    seen = set()
    array = holder.get("/AF")
    if not isinstance(array, pikepdf.Array):
        return listed
    for item in array:
        if not isinstance(item, pikepdf.Dictionary):
            continue
        identity = item.objgen if item.is_indirect else id(item)
        if identity not in seen:
            seen.add(identity)
            listed.append(item)
    return listed


def _identity(spec):
    return spec.objgen if spec.is_indirect else ("direct", spec.unparse())


def attachments_of(path):
    """The files a document carries, at every level, as qpdf reads them."""
    pdf, said = open_saying(path)
    with pdf:
        listed = []
        root = pdf.Root
        catalog_af = _af(root)
        associated = {_identity(spec) for spec in catalog_af}
        keyed = set()
        names = root.get("/Names")
        if isinstance(names, pikepdf.Dictionary) and isinstance(names.get("/EmbeddedFiles"), pikepdf.Dictionary):
            tree = pikepdf.NameTree(names.EmbeddedFiles)
            for key in tree.keys():
                spec = tree[key]
                if not isinstance(spec, pikepdf.Dictionary):
                    continue
                keyed.add(_identity(spec))
                listed.append(_file_entry(spec, "Document", None, str(key), _identity(spec) in associated))
        for spec in catalog_af:
            if _identity(spec) not in keyed:
                listed.append(_file_entry(spec, "Document", None, None, True))
        for index, page in enumerate(pdf.pages):
            obj = page.obj
            for spec in _af(obj):
                listed.append(_file_entry(spec, "Page", index, None, True))
            annotations = obj.get("/Annots")
            if not isinstance(annotations, pikepdf.Array):
                continue
            for annotation in annotations:
                if not isinstance(annotation, pikepdf.Dictionary):
                    continue
                spec = annotation.get("/FS")
                if annotation.get("/Subtype") == pikepdf.Name.FileAttachment and isinstance(spec, pikepdf.Dictionary):
                    listed.append(_file_entry(spec, "Page", index, None, False))
                for spec in _af(annotation):
                    listed.append(_file_entry(spec, "Annotation", index, None, True))
        return {"attachments": listed, "warnings": said + pdf.get_warnings()}


def attachments(list_path):
    """The attachments of each document a list file names, one path a line: one run of the container for them all."""
    answers = {}
    with open(list_path, encoding="utf-8") as listed:
        for line in listed:
            path = line.strip()
            if not path:
                continue
            try:
                answers[path] = attachments_of(path)
            except pikepdf.PdfError as error:
                # A document qpdf cannot open, or whose pages it cannot list, the referee cannot judge.
                answers[path] = {"error": str(error)}
    return {"documents": answers}


def _object(value):
    return value.objgen[0] if isinstance(value, pikepdf.Object) and value.objgen[0] > 0 else None


def _layer(group):
    """The name of a layer, or of the only one a membership without an expression names."""
    if not isinstance(group, pikepdf.Dictionary):
        return None
    members = group.get("/OCGs")
    if members is None:
        return _text(group.get("/Name"))
    if isinstance(members, pikepdf.Array):
        members = members[0] if len(members) == 1 else None
    if "/VE" in group or str(group.get("/P", "/AnyOn")) not in ("/AnyOn", "/AllOn") or not isinstance(members, pikepdf.Dictionary):
        return None
    return _text(members.get("/Name"))


def _annotations_of(path):
    pdf, _ = open_saying(path)
    with pdf:
        listed = []
        for index, page in enumerate(pdf.pages):
            annotations = page.obj.get("/Annots")
            if not isinstance(annotations, pikepdf.Array):
                continue
            for annotation in annotations:
                if not isinstance(annotation, pikepdf.Dictionary):
                    continue
                rectangle = annotation.get("/Rect")
                corners = [float(value) for value in rectangle] if isinstance(rectangle, pikepdf.Array) and len(rectangle) == 4 else None
                listed.append({
                    "page": index,
                    "object": _object(annotation),
                    "subtype": str(annotation.get("/Subtype", "/"))[1:],
                    "area": corners and [min(corners[0], corners[2]), min(corners[1], corners[3]), max(corners[0], corners[2]), max(corners[1], corners[3])],
                    "flags": int(annotation.get("/F", 0)),
                    "by": _text(annotation.get("/T")),
                    "contents": _text(annotation.get("/Contents")),
                    "popup": _object(annotation.get("/Popup")),
                    "answers": _object(annotation.get("/IRT")),
                    "relation": str(annotation.get("/RT", "/R"))[1:],
                    "layer": _layer(annotation.get("/OC")),
                })
        return {"annotations": listed}


def annotations(list_path):
    """The annotations of each document a list file names, one path a line: one run of the container for them all."""
    with open(list_path, encoding="utf-8") as listed:
        return {"documents": [_annotations_of(line.strip()) for line in listed if line.strip()]}


def _annotation_counts_of(path):
    counts = {}
    try:
        pdf, _ = open_saying(path)
        with pdf:
            for page in pdf.pages:
                annotations = page.obj.get("/Annots")
                if not isinstance(annotations, pikepdf.Array):
                    continue
                for annotation in annotations:
                    if isinstance(annotation, pikepdf.Dictionary):
                        subtype = str(annotation.get("/Subtype", "/"))[1:]
                        counts[subtype] = counts.get(subtype, 0) + 1
    except Exception as error:  # pylint: disable=broad-except
        # One file qpdf cannot read, whatever it raises, leaves the others counted: the caller judges which may be one.
        return {"unread": f"{type(error).__name__}: {error}"}
    return {"counts": counts}


def annotation_counts(list_path):
    """How many annotations of each subtype each document a list file names has, as build_corpus.py records them, or why it is not read."""
    with open(list_path, encoding="utf-8") as listed:
        return {"documents": [_annotation_counts_of(line.strip()) for line in listed if line.strip()]}


def _named_destinations(pdf):
    """The named destinations a document holds: name objects in the catalog's /Dests, strings in its name tree."""
    names, strings = {}, {}
    dests = pdf.Root.get("/Dests")
    if isinstance(dests, pikepdf.Dictionary):
        for key in dests.keys():
            names[key] = dests[key]
    tree = pdf.Root.get("/Names")
    if isinstance(tree, pikepdf.Dictionary) and isinstance(tree.get("/Dests"), pikepdf.Dictionary):
        for key, value in pikepdf.NameTree(tree.get("/Dests")).items():
            strings.setdefault(key, value)
    return names, strings


def _page_of(destination, pages, names, strings):
    """The page index a destination opens — explicit, named, or a dictionary's /D —, or None for none."""
    for _ in range(4):
        if is_null(destination):
            return None
        code = destination._type_code
        if code == pikepdf.ObjectType.name_:
            destination = names.get(str(destination))
        elif code == pikepdf.ObjectType.string:
            destination = strings.get(str(destination))
        elif code == pikepdf.ObjectType.dictionary:
            destination = destination.get("/D")
        elif code == pikepdf.ObjectType.array:
            if len(destination) == 0:
                return None
            target = destination[0]
            if target._type_code == pikepdf.ObjectType.integer:
                return int(target)
            return pages.get(target.objgen) if target.is_indirect else None
        else:
            return None
    return None


def _go_to(action):
    if isinstance(action, pikepdf.Dictionary) and action.get("/S") == pikepdf.Name.GoTo:
        return action.get("/D")
    return None


def _navigation_of(path):
    pdf, said = open_saying(path)
    with pdf:
        pages = {page.obj.objgen: index for index, page in enumerate(pdf.pages)}
        names, strings = _named_destinations(pdf)
        outline, visited, stack = [], set(), []
        root = pdf.Root.get("/Outlines")
        if isinstance(root, pikepdf.Dictionary) and not is_null(root.get("/First")):
            stack.append((root.get("/First"), 0))
        while stack:
            item, depth = stack.pop()
            if is_null(item) or not isinstance(item, pikepdf.Dictionary) or (item.is_indirect and item.objgen in visited):
                continue
            if item.is_indirect:
                visited.add(item.objgen)
            destination = item.get("/Dest")
            if is_null(destination):
                destination = _go_to(item.get("/A"))
            outline.append({"title": _text(item.get("/Title")) or "", "depth": depth,
                            "page": _page_of(destination, pages, names, strings)})
            stack.append((item.get("/Next"), depth))
            stack.append((item.get("/First"), depth + 1))
        links, rotations = [], []
        for page in pdf.pages:
            rotate = _number(page.obj.get("/Rotate"))
            rotations.append(int(rotate["value"]) if rotate else 0)
            listed = []
            annotations = page.obj.get("/Annots")
            for annotation in annotations if isinstance(annotations, pikepdf.Array) else []:
                if not isinstance(annotation, pikepdf.Dictionary) or annotation.get("/Subtype") != pikepdf.Name.Link:
                    continue
                action = annotation.get("/A")
                if isinstance(action, pikepdf.Dictionary) and action.get("/S") == pikepdf.Name.URI:
                    listed.append({"page": None, "uri": _text(action.get("/URI")) or ""})
                    continue
                destination = annotation.get("/Dest")
                if is_null(destination):
                    destination = _go_to(action)
                listed.append({"page": _page_of(destination, pages, names, strings), "uri": None})
            links.append(listed)
        return {"outline": outline, "links": links, "rotations": rotations,
                "problems": len(pdf.check_pdf_syntax()), "warnings": said + pdf.get_warnings()}


def navigation(paths):
    """Where each document's bookmarks and links lead, read by qpdf: what a merge must keep, shifted by its part's offset."""
    return {"documents": [_navigation_of(path) for path in paths]}


def _object_references(root):
    """Each object reference the structure tree reaches, as (the element that holds it, the object it names)."""
    found, pending, seen = [], [(root.get("/K"), None)], set()
    while pending:
        value, element = pending.pop()
        if isinstance(value, pikepdf.Array):
            pending.extend((kid, element) for kid in value)
        elif isinstance(value, pikepdf.Dictionary):
            if value.get("/Type") == pikepdf.Name("/OBJR"):
                found.append((element, value.get("/Obj")))
                continue
            if value.is_indirect:
                if value.objgen in seen:
                    continue
                seen.add(value.objgen)
            pending.append((value.get("/K"), value.objgen))
    return found


def _annotation_ties_of(path):
    pdf, said = open_saying(path)
    with pdf:
        listed, annotations = set(), []
        for index, page in enumerate(pdf.pages):
            array = page.obj.get("/Annots")
            for annotation in array if isinstance(array, pikepdf.Array) else []:
                if not isinstance(annotation, pikepdf.Dictionary):
                    continue
                if annotation.is_indirect:
                    listed.add(annotation.objgen)
                subtype = annotation.get("/Subtype")
                annotations.append((annotation, {"page": index, "subtype": str(subtype)[1:] if subtype is not None else None,
                                                 "author": _text(annotation.get("/T"))}))
        dangling, keys = [], set()
        for annotation, _ in annotations:
            if "/StructParent" in annotation:
                keys.add(int(annotation.StructParent))
            for name in ("/Popup", "/IRT", "/Parent"):
                # A widget's /Parent is its field.
                named = annotation.get(name) if annotation.get("/Subtype") != pikepdf.Name.Widget else None
                if isinstance(named, pikepdf.Object) and named.is_indirect and named.objgen not in listed:
                    dangling.append(f"{name} of {annotation.objgen}")
        unowned = 0
        root = pdf.Root.get("/StructTreeRoot")
        if isinstance(root, pikepdf.Dictionary):
            for element, named in _object_references(root):
                if is_null(named) or (named.get("/Type") == pikepdf.Name.Annot and named.objgen not in listed):
                    dangling.append(f"object reference of {element}")
            for obj in pdf.objects:
                if isinstance(obj, (pikepdf.Dictionary, pikepdf.Stream)):
                    keys.update(int(obj[name]) for name in ("/StructParents", "/StructParent") if name in obj)
            unowned = sum(key not in keys for key in _parent_tree(root))
        return {"annotations": [described for _, described in annotations], "dangling": dangling, "unowned": unowned,
                "problems": len(pdf.check_pdf_syntax()), "warnings": said + pdf.get_warnings()}


def annotation_ties(paths):
    """The annotations of each document, and what names one no page lists: what taking some out must leave nothing of."""
    return {"documents": [_annotation_ties_of(path) for path in paths]}


def _signature_dictionaries_of(path):
    count = 0
    with pikepdf.open(path) as pdf:
        # An indirect object is one of pdf.objects: what refers to it does not enter it again.
        stack = [(value, True) for value in pdf.objects]
        while stack:
            value, top = stack.pop()
            if not isinstance(value, pikepdf.Object) or (value.is_indirect and not top):
                continue
            if isinstance(value, (pikepdf.Dictionary, pikepdf.Stream)):
                if "/ByteRange" in value or value.get("/Type") in (pikepdf.Name.Sig, pikepdf.Name.DocTimeStamp):
                    count += 1
                stack.extend((entry, False) for _, entry in value.items())
            elif isinstance(value, pikepdf.Array):
                stack.extend((entry, False) for entry in value)
    return count


def signature_dictionaries(paths):
    """How many signature dictionaries each document holds: a copy of pages, whose bytes no signature covers, holds none."""
    return {"documents": [_signature_dictionaries_of(path) for path in paths]}


def _resource_names(pdf):
    """The names of the fonts and XObjects each page gives, and each form reached from one, once: what qpdf may take out."""
    names, seen = set(), set()
    stack = [(f"page {index}", page.obj) for index, page in enumerate(pdf.pages)]
    while stack:
        holder, value = stack.pop()
        resources = value.get("/Resources")
        if not isinstance(resources, pikepdf.Dictionary):
            continue
        for category in ("/Font", "/XObject"):
            entries = resources.get(category)
            if not isinstance(entries, pikepdf.Dictionary):
                continue
            for name, entry in entries.items():
                names.add(f"{holder} {category}{name}")
                if isinstance(entry, pikepdf.Stream) and entry.get("/Subtype") == pikepdf.Name.Form and entry.objgen not in seen:
                    seen.add(entry.objgen)
                    stack.append((f"form {entry.objgen[0]}", entry))
    return names


def unreferenced(paths):
    """What qpdf finds no content to use, by taking it out: an extraction that prunes leaves it nothing."""
    documents = []
    for path in paths:
        with pikepdf.open(path) as pdf:
            before = _resource_names(pdf)
            pdf.remove_unreferenced_resources()
            after = _resource_names(pdf)
            documents.append({"removed": sorted(before - after), "kept": len(after), "warnings": pdf.get_warnings()})
    return {"documents": documents}


def _remote_links_of(path):
    pdf, said = open_saying(path)
    with pdf:
        pages = {page.obj.objgen: index for index, page in enumerate(pdf.pages)}
        names, strings = _named_destinations(pdf)
        links = []
        for index, page in enumerate(pdf.pages):
            annotations = page.obj.get("/Annots")
            for annotation in annotations if isinstance(annotations, pikepdf.Array) else []:
                if not isinstance(annotation, pikepdf.Dictionary) or annotation.get("/Subtype") != pikepdf.Name.Link:
                    continue
                action = annotation.get("/A")
                if isinstance(action, pikepdf.Dictionary) and action.get("/S") == pikepdf.Name.GoToR:
                    specification = action.get("/F")
                    if isinstance(specification, pikepdf.Dictionary):
                        specification = specification.get("/UF") or specification.get("/F")
                    links.append({"page": index, "file": _text(specification), "name": _text(action.get("/D"))})
        named = {key: _page_of(value, pages, names, strings) for key, value in strings.items()}
        return {"links": links, "names": named, "problems": len(pdf.check_pdf_syntax()), "warnings": said + pdf.get_warnings()}


def remote_links(paths):
    """Each document's links to another file, by name, and the page each name of its own name tree opens."""
    return {"documents": [_remote_links_of(path) for path in paths]}


def _held_objects(root):
    """Each object that an object reference of the structure tree names, with the element the reference is in, in a walk of its root."""
    held, pending, seen = {}, [(root.get("/K"), None)], set()
    while pending:
        value, element = pending.pop()
        if isinstance(value, pikepdf.Array):
            pending.extend((kid, element) for kid in value)
        elif isinstance(value, pikepdf.Dictionary):
            if value.get("/Type") == pikepdf.Name.OBJR:
                held.setdefault(value.Obj.objgen, []).append(element)
            elif value.is_indirect and value.objgen not in seen:
                seen.add(value.objgen)
                pending.append((value.get("/K"), value.objgen))
    return held


def _tagged_annotations_of(path):
    pdf, said = open_saying(path)
    with pdf:
        root = pdf.Root.get("/StructTreeRoot")
        tree, held = ({}, {}) if root is None else (_parent_tree(root), _held_objects(root))
        listed = []
        for index, page in enumerate(pdf.pages):
            tabs = page.obj.get("/Tabs")
            for annotation in page.obj.get("/Annots", []):
                element = tree.get(int(annotation.get("/StructParent", -1)))
                holds = element is not None and held.get(annotation.objgen) == [element.objgen]
                listed.append({"page": index, "subtype": str(annotation.Subtype)[1:], "contents": _text(annotation.get("/Contents")),
                               "element": str(element.S)[1:] if holds else None, "tabs": None if tabs is None else str(tabs)[1:]})
        return {"annotations": listed, "problems": pdf.check_pdf_syntax() + said + pdf.get_warnings()}


def tagged_annotations(paths):
    """Each document's annotations and the place each has in the logical structure."""
    return {"documents": [_tagged_annotations_of(path) for path in paths]}


def _bits(value):
    """A number's bits as a double's, which nothing rounds nor formats."""
    return struct.pack(">d", float(value)).hex()


def _name(written):
    """A name as qpdf writes it, its bytes in hexadecimal: text would not tell a byte from the UTF-8 it may spell."""
    return "/" + re.sub(rb"#([0-9a-fA-F]{2})", lambda escape: bytes([int(escape[1], 16)]), written[1:]).hex()


def _key(key):
    """A dictionary's key: pikepdf gives its bytes as UTF-8, each one that is none a surrogate."""
    return "/" + key[1:].encode("utf-8", "surrogateescape").hex()


def _operand(value):
    """An operand, in a notation of its own the library's test writes the same: kind, then value."""
    if value is None or value is True or value is False:
        return {None: "null", True: "true", False: "false"}[value]
    kind = value._type_code
    if kind == pikepdf.ObjectType.null:
        return "null"
    if kind == pikepdf.ObjectType.boolean:
        return "true" if bool(value) else "false"
    if kind in (pikepdf.ObjectType.integer, pikepdf.ObjectType.real):
        return "n" + _bits(value)
    if kind == pikepdf.ObjectType.name_:
        return _name(value.unparse())
    if kind == pikepdf.ObjectType.string:
        return "s" + bytes(value).hex()
    if kind == pikepdf.ObjectType.array:
        return "[" + " ".join(_operand(item) for item in value) + "]"
    if kind == pikepdf.ObjectType.dictionary:
        return "<" + " ".join(sorted(_key(key) + " " + _operand(item) for key, item in value.items() if not is_null(item))) + ">"
    raise ValueError(f"an operand of type {kind}")


def _operation_lines(page):
    """A page's operations, one a line: its operands, then its operator; an inline image's entries and data, then BI."""
    for instruction in pikepdf.parse_content_stream(page):
        if isinstance(instruction, pikepdf.ContentStreamInlineImage):
            image = instruction.iimage
            # qpdf counts the white space before EI in the data, whatever the image says of its length.
            entries = _operand(image.obj).replace("/" + b"L".hex() + " ", "/" + b"Length".hex() + " ")
            yield f"{entries} {image._data._inline_image_raw_bytes().rstrip(WHITE_SPACE).hex()} BI"
        else:
            yield " ".join([*(_operand(operand) for operand in instruction.operands), str(instruction.operator)])


def _balance(lines):
    """What the operations leave open, walked: the restores and marked-content ends nothing of them answers, the saves and
    marked contents left open, whether the end lies in a text object, and whether a cm outside every save transforms the rest."""
    restores = saves = ends = marks = 0
    in_text = transforms = False
    for line in lines:
        operator = line.rsplit(" ", 1)[-1]
        if operator == "q":
            saves += 1
        elif operator == "Q":
            saves, restores = (saves - 1, restores) if saves else (0, restores + 1)
        elif operator == "cm":
            transforms = transforms or saves == 0
        elif operator in ("BT", "ET"):
            in_text = operator == "BT"
        elif operator in ("BMC", "BDC"):
            marks += 1
        elif operator == "EMC":
            marks, ends = (marks - 1, ends) if marks else (0, ends + 1)
    return [restores, saves, int(in_text), ends, marks, int(transforms)]


def _content_of(path):
    try:
        with pikepdf.open(path) as pdf:
            answers = []
            for page in pdf.pages:
                try:
                    lines = list(_operation_lines(page))
                except Exception as error:  # pylint: disable=broad-except
                    answers.append({"refused": f"{type(error).__name__}: {error}"})
                    continue
                digest = hashlib.sha256("\n".join(lines).encode("latin-1", "backslashreplace")).hexdigest()
                answers.append({"operations": len(lines), "digest": digest, "balance": _balance(lines)})
            return {"pages": answers}
    except (pikepdf.PdfError, pikepdf.PasswordError) as error:
        return {"refused": str(error)}


def content(arguments):
    """What pikepdf reads the content of each page as, or, with --page N, the operations of that page."""
    if "--page" in arguments:
        with pikepdf.open(arguments[0]) as pdf:
            page = pdf.pages[int(arguments[2])]
            contents = page.obj.Contents
            streams = contents if isinstance(contents, pikepdf.Array) else [contents]
            data = b"\n".join(stream.read_bytes() for stream in streams)
            return {"lines": list(_operation_lines(page)), "data": base64.b64encode(data).decode("ascii")}
    return {"documents": [_content_of(path) for path in arguments]}


def main(arguments):
    command = arguments[0]
    if command == "isomorphic":
        answer = isomorphic(arguments[1], arguments[2], len(arguments) > 3 and arguments[3] == "without-metadata")
    elif command == "readable":
        answer = readable(arguments[1])
    elif command == "describe":
        answer = describe(arguments[1])
    elif command == "object":
        answer = object_value(arguments[1], int(arguments[2]), int(arguments[3]))
    elif command == "differences":
        answer = differences(arguments[1], arguments[2], arguments[3] if len(arguments) > 3 else "")
    elif command == "revision":
        answer = revision(arguments[1], arguments[2] if len(arguments) > 2 else "")
    elif command == "pages":
        answer = pages(arguments[1])
    elif command == "pages-of":
        answer = {"documents": [pages(path) for path in arguments[1:]]}
    elif command == "rewrite":
        answer = rewrite(arguments[1], arguments[2])
    elif command == "marked-content":
        answer = marked_content(arguments[1])
    elif command == "artifacts":
        answer = artifacts(arguments[1])
    elif command == "attachments":
        answer = attachments(arguments[1])
    elif command == "fields":
        answer = fields(arguments[1])
    elif command == "navigation":
        answer = navigation(arguments[1:])
    elif command == "annotation-ties":
        answer = annotation_ties(arguments[1:])
    elif command == "signature-dictionaries":
        answer = signature_dictionaries(arguments[1:])
    elif command == "unreferenced":
        answer = unreferenced(arguments[1:])
    elif command == "remote-links":
        answer = remote_links(arguments[1:])
    elif command == "annotations":
        answer = annotations(arguments[1])
    elif command == "annotation-counts":
        answer = annotation_counts(arguments[1])
    elif command == "tagged-annotations":
        answer = tagged_annotations(arguments[1:])
    elif command == "content":
        answer = content(arguments[1:])
    else:
        raise SystemExit(f"unknown command {command}")
    json.dump(answer, sys.stdout)


if __name__ == "__main__":
    main(sys.argv[1:])
