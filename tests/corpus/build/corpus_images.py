"""The image files build_corpus.py writes (M07): `python3 build_corpus.py --images`.

Each is made from our own drawing, or from a scan the corpus holds, by the libraries that write such files everywhere:
libjpeg-turbo, libpng's peer in Pillow, OpenJPEG and libtiff through Pillow, and libtiff's own `tiffcp`, which writes what
Pillow cannot ask for - tiles, separate planes, BigTIFF, the other bit order. Where no library here writes a shape real
files have - a photograph with no JFIF segment, an Adobe YCCK file, a JPX brand -, the container is edited around the
library's own compressed data, and the function that does it says so. What an entry expects is what Pillow reads in the
file written (record_image in build_corpus.py), never what this module meant to write.

The same pins give the same bytes: nothing here reads a clock or a random source.
"""

from __future__ import annotations

import io
import struct
import subprocess
import tempfile
from pathlib import Path

from PIL import Image, ImageCms, ImageDraw, ImageFont, PngImagePlugin, TiffImagePlugin

DRAWING = (480, 320)
# The EXIF tags the photographs carry, and no other: neither a device, nor a date, nor a position.
ORIENTATION, X_RESOLUTION, Y_RESOLUTION, RESOLUTION_UNIT = 0x0112, 0x011A, 0x011B, 0x0128
# What undoes each EXIF orientation: applied to the upright drawing, it gives the pixels a camera held that way stores.
STORED = {
    1: None,
    2: Image.Transpose.FLIP_LEFT_RIGHT,
    3: Image.Transpose.ROTATE_180,
    4: Image.Transpose.FLIP_TOP_BOTTOM,
    5: Image.Transpose.TRANSPOSE,
    6: Image.Transpose.ROTATE_90,
    7: Image.Transpose.TRANSVERSE,
    8: Image.Transpose.ROTATE_270,
}


def drawing(size: tuple[int, int] = DRAWING) -> Image.Image:
    """Our own picture, whose every rotation and mirror image looks different: a colored corner each, and words."""
    width, height = size
    image = Image.new("RGB", size)
    image.putdata([(60 + 150 * y // height, 120 + 100 * x // width, 220 - 120 * y // height)
                   for y in range(height) for x in range(width)])
    draw = ImageDraw.Draw(image)
    side = height // 6
    draw.rectangle((0, 0, side, side), fill=(220, 30, 30))
    draw.rectangle((width - side, 0, width, side), fill=(30, 160, 60))
    draw.rectangle((0, height - side, side, height), fill=(30, 60, 200))
    draw.rectangle((width - side, height - side, width, height), fill=(240, 200, 20))
    draw.ellipse((width // 2, height // 3, width // 2 + side, height // 3 + side), fill=(255, 250, 230))
    draw.text((side + 8, 8), "TOP LEFT", fill="white", font=ImageFont.load_default(height // 9))
    draw.text((side + 8, height - side), "AdCodicem", fill="white", font=ImageFont.load_default(height // 9))
    return image


def saved(image: Image.Image, form: str, **options) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, form, **options)
    return buffer.getvalue()


# ------------------------------------------------------------------------------------------------- JPEG


def segments(data: bytes) -> tuple[list[tuple[int, bytes]], bytes]:
    """A JPEG's marker segments before its first scan, each a marker and its content, and the rest from that scan on."""
    found, position = [], 2
    while data[position + 1] != 0xDA:
        length = struct.unpack(">H", data[position + 2:position + 4])[0]
        found.append((data[position + 1], data[position + 4:position + 2 + length]))
        position += 2 + length
    return found, data[position:]


def joined(found: list[tuple[int, bytes]], rest: bytes) -> bytes:
    head = b"".join(struct.pack(">BBH", 0xFF, marker, len(content) + 2) + content for marker, content in found)
    return b"\xff\xd8" + head + rest


def oriented(orientation: int, dpi: int | None = None) -> tuple[Image.Image, bytes]:
    """The drawing as a camera held that way stores it, and the EXIF that says so."""
    image = drawing()
    if STORED[orientation] is not None:
        image = image.transpose(STORED[orientation])
    exif = Image.Exif()
    exif[ORIENTATION] = orientation
    if dpi is not None:
        exif[X_RESOLUTION] = exif[Y_RESOLUTION] = float(dpi)
        exif[RESOLUTION_UNIT] = 2
    return image, exif.tobytes()


def jpeg_with_density(orientation: int) -> bytes:
    """A JFIF density of 300 dots per inch beside the orientation, as a scanner or an editor writes it."""
    image, exif = oriented(orientation)
    return saved(image, "JPEG", quality=80, dpi=(300, 300), exif=exif)


def jpeg_without_jfif(orientation: int) -> bytes:
    """EXIF alone, as a telephone or a camera writes it: Pillow's JFIF segment is taken out."""
    image, exif = oriented(orientation, dpi=72)
    found, rest = segments(saved(image, "JPEG", quality=80, exif=exif))
    return joined([segment for segment in found if segment[0] != 0xE0], rest)


def jpeg_density(unit: int, x: int, y: int) -> bytes:
    """The JFIF segment's density unit and values rewritten: 0 is an aspect ratio, 2 dots per centimeter."""
    found, rest = segments(saved(drawing(), "JPEG", quality=80))
    return joined([(marker, content[:7] + struct.pack(">BHH", unit, x, y) + content[12:]) if marker == 0xE0
                   else (marker, content) for marker, content in found], rest)


def cmyk_drawing() -> Image.Image:
    """The drawing in four inks, the black taken out of the three others in full."""
    cyan, magenta, yellow = (band.point(lambda value: 255 - value) for band in drawing().split())
    inks = list(zip(cyan.getdata(), magenta.getdata(), yellow.getdata()))
    image = Image.new("CMYK", DRAWING)
    image.putdata([(c - k, m - k, y - k, k) for c, m, y in inks for k in (min(c, m, y),)])
    return image


def jpeg_ycck() -> bytes:
    """
    An Adobe YCCK file, as Photoshop writes a CMYK photograph: the three inks stored as YCbCr and the black inverted, the
    APP14 transform 2. Pillow writes its four components as given, inverted, under transform 0: it is given the YCCK ones,
    inverted beforehand, and the transform is set after.
    """
    cyan, magenta, yellow, black = cmyk_drawing().split()
    luma = Image.merge("RGB", (cyan, magenta, yellow)).convert("YCbCr")
    given = Image.merge("CMYK", (*(band.point(lambda value: 255 - value) for band in luma.split()), black))
    found, rest = segments(saved(given, "JPEG", quality=85, subsampling=0))
    return joined([(marker, content[:11] + b"\x02") if marker == 0xEE else (marker, content)
                   for marker, content in found], rest)


def srgb_profile(padding: int = 0) -> bytes:
    """
    LittleCMS's sRGB profile, its creation date fixed; with padding, a private tag of that many bytes more, which the ICC
    allows, so that it takes several APP2 segments as a press profile does.
    """
    data = bytearray(ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes())
    data[24:36] = struct.pack(">6H", 2026, 1, 1, 0, 0, 0)
    data[84:100] = bytes(16)
    if padding == 0:
        return bytes(data)
    count = struct.unpack(">I", data[128:132])[0]
    table, body = data[132:132 + 12 * count], data[132 + 12 * count:]
    moved = b"".join(struct.pack(">4sII", signature, offset + 12, size)
                     for signature, offset, size in struct.iter_unpack(">4sII", table))
    private = b"data" + bytes(4) + struct.pack(">I", 1) + filler(padding - 12)
    whole = (data[:128] + struct.pack(">I", count + 1) + moved
             + struct.pack(">4sII", b"adcd", len(data) + 12, len(private)) + body + private)
    whole[0:4] = struct.pack(">I", len(whole))
    return bytes(whole)


def filler(length: int) -> bytes:
    """Bytes that say nothing and are the same on every run."""
    return bytes((index * 73 + (index >> 8) * 151) & 0xFF for index in range(length))


# -------------------------------------------------------------------------------------------------- PNG


def png_with(**options) -> bytes:
    return saved(drawing(), "PNG", **options)


def png_animated() -> bytes:
    """Three frames, the first the default image a reader that knows no animation shows."""
    small = drawing((240, 160))
    others = [small.transpose(Image.Transpose.ROTATE_180), small.transpose(Image.Transpose.FLIP_LEFT_RIGHT)]
    return saved(small, "PNG", save_all=True, append_images=others, duration=200)


def png_with_exif(orientation: int) -> bytes:
    image, exif = oriented(orientation)
    return saved(image, "PNG", exif=exif, dpi=(150, 150))


def png_chroma() -> bytes:
    """gAMA and cHRM, which a page cannot carry without an ICC profile: they are to be reported, not applied."""
    info = PngImagePlugin.PngInfo()
    info.add(b"gAMA", struct.pack(">I", 45455))
    info.add(b"cHRM", struct.pack(">8I", 31270, 32900, 64000, 33000, 30000, 60000, 15000, 6000))
    return saved(drawing((240, 160)), "PNG", pnginfo=info)


# ------------------------------------------------------------------------------------------------- TIFF


def scan_pages(source: Path, count: int) -> list[Image.Image]:
    """The bilevel pages a committed scan holds, as pikepdf decodes them."""
    import pikepdf

    with pikepdf.open(source) as pdf:
        return [pikepdf.PdfImage(next(iter(page.get_images().values()))).as_pil_image().convert("1")
                for page in list(pdf.pages)[:count]]


def tiff_of(frames: list[Image.Image], compression: str, tags: dict | None = None, dpi: int = 300, **options) -> bytes:
    """
    A TIFF of those frames as Pillow's libtiff writes it, a bilevel one MinIsWhite as scanners write it, unless `tags`
    says otherwise.
    """
    info = TiffImagePlugin.ImageFileDirectory_v2()
    if frames[0].mode == "1":
        info[262] = 0
    for tag, value in (tags or {}).items():
        info[tag] = value
    return saved(frames[0], "TIFF", save_all=True, append_images=frames[1:], compression=compression, tiffinfo=info,
                 dpi=(dpi, dpi), **options)


def tiff_min_is_black(frames: list[Image.Image]) -> bytes:
    """The photometric interpretation fax viewers get wrong: 0 is black in the bits the strips decode to."""
    return tiff_of(frames, "group4", {262: 1})


def tiffcp(frames: list[Image.Image], *options: str) -> bytes:
    """A TIFF of those frames as libtiff's own tool writes it, under those options."""
    with tempfile.TemporaryDirectory() as directory:
        source, target = Path(directory) / "source.tif", Path(directory) / "target.tif"
        source.write_bytes(tiff_of(frames, "raw"))
        subprocess.run(["tiffcp", *options, str(source), str(target)], check=True, capture_output=True, timeout=120)
        return target.read_bytes()


def tiff_with_thumbnail(frames: list[Image.Image]) -> bytes:
    """Each page followed by a reduced-resolution copy (NewSubfileType 1), as some scanning software writes them."""
    with tempfile.TemporaryDirectory() as directory:
        target = Path(directory) / "target.tif"
        for frame in frames:
            for number, image in enumerate((frame, frame.convert("L").reduce(16))):
                part = Path(directory) / "part.tif"
                part.write_bytes(tiff_of([image], "group4" if number == 0 else "tiff_lzw", {254: number},
                                         dpi=300 if number == 0 else 19))
                subprocess.run(["tiffcp", *(["-a"] if target.exists() else []), str(part), str(target)],
                               check=True, capture_output=True, timeout=120)
        return target.read_bytes()


# --------------------------------------------------------------------------------------------- JPEG 2000


def box(kind: bytes, content: bytes) -> bytes:
    return struct.pack(">I4s", len(content) + 8, kind) + content


def boxes(data: bytes) -> list[tuple[bytes, bytes]]:
    found, position = [], 0
    while position < len(data):
        length, kind = struct.unpack(">I4s", data[position:position + 8])
        end = position + length if length else len(data)
        found.append((kind, data[position + 8:end]))
        position = end
    return found


def jp2(image: Image.Image, resolution: tuple[bytes, int] | None = None, jpx: bool = False) -> bytes:
    """
    A JP2 file as OpenJPEG writes it through Pillow. OpenJPEG writes no resolution: one, in dots per inch, is added as a
    `res ` superbox holding the box named, `resc` (capture) or `resd` (display). With `jpx`, the file type box takes the
    JPX brand of ISO/IEC 15444-2, JP2 still among those it is compatible with, and a reader requirements box follows it,
    as Acrobat and Kakadu write a file that needs nothing past Part 1.
    """
    written = []
    for kind, content in boxes(saved(image, "JPEG2000", quality_mode="rates", quality_layers=[12], irreversible=True)):
        if kind == b"ftyp" and jpx:
            written.append((kind, b"jpx " + bytes(4) + b"jpx jp2 jpxb"))
            # One mask byte; to understand it fully and to display it, standard feature 5: Part 1 without extensions.
            written.append((b"rreq", bytes((1, 0x80, 0x80)) + struct.pack(">HHBH", 1, 5, 0x80, 0)))
            continue
        if kind == b"jp2h" and resolution is not None:
            name, dpi = resolution
            # Dots per meter: the numerator over 127, times ten to the second power - 100 / 2.54 to the inch, exactly.
            content += box(b"res ", box(name, struct.pack(">4H2b", dpi * 50, 127, dpi * 50, 127, 2, 2)))
        written.append((kind, content))
    return b"".join(box(kind, content) for kind, content in written)


def codestream(image: Image.Image) -> bytes:
    return saved(image, "JPEG2000", no_jp2=True, quality_mode="rates", quality_layers=[12], irreversible=True)


# -------------------------------------------------------------------------------------------- The files

EXAMINER_SCAN = "vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf"


def generated_images():
    """Each file made from our own drawing: its name, what it is, its producer, its features and its bytes."""
    drawn = drawing()
    pillow, tool = "pillow", "tiffcp"

    held = {1: "upright", 2: "mirrored", 3: "upside down", 4: "upside down and mirrored", 5: "on its side and mirrored",
            6: "turned a quarter", 7: "on its other side and mirrored", 8: "turned three quarters"}
    for orientation, how in held.items():
        yield (f"pillow-photo-jfif-orientation-{orientation}.jpg", f"JPEG stored {how}: EXIF orientation {orientation} "
               "beside a JFIF density of 300 dpi", pillow, ["exif-orientation", "jfif-density"],
               jpeg_with_density(orientation))
    for orientation, how in held.items():
        yield (f"pillow-photo-exif-orientation-{orientation}.jpg", f"JPEG stored {how}: EXIF orientation {orientation} "
               "and no JFIF segment, as a telephone writes it", pillow, ["exif-orientation", "no-jfif"],
               jpeg_without_jfif(orientation))
    yield ("pillow-photo-no-density.jpg", "JPEG whose JFIF density unit is 0 with a 1 by 2 aspect ratio: no resolution",
           pillow, ["jfif-aspect-ratio"], jpeg_density(0, 1, 2))
    yield ("pillow-photo-dots-per-centimeter.jpg", "JPEG whose JFIF density is 118 dots per centimeter", pillow,
           ["jfif-density", "dots-per-centimeter"], jpeg_density(2, 118, 118))
    yield ("pillow-photo-grayscale.jpg", "Grayscale JPEG at 200 dpi", pillow, ["grayscale", "jfif-density"],
           saved(drawn.convert("L"), "JPEG", quality=80, dpi=(200, 200)))
    yield ("pillow-photo-progressive.jpg", "Progressive JPEG", pillow, ["progressive"],
           saved(drawn, "JPEG", quality=80, progressive=True, dpi=(150, 150)))
    yield ("pillow-photo-cmyk.jpg", "CMYK JPEG with an Adobe marker, transform 0, its inks stored inverted", pillow,
           ["cmyk", "adobe-app14"], saved(cmyk_drawing(), "JPEG", quality=85, dpi=(300, 300)))
    yield ("pillow-photo-ycck.jpg", "YCCK JPEG with an Adobe marker, transform 2, its inks stored inverted", pillow,
           ["ycck", "adobe-app14"], jpeg_ycck())
    yield ("pillow-photo-icc-three-chunks.jpg", "JPEG whose ICC profile, sRGB with a private tag, takes three APP2 "
           "segments", pillow, ["icc-profile", "icc-multi-chunk"],
           saved(drawn, "JPEG", quality=80, dpi=(300, 300), icc_profile=srgb_profile(150_000)))

    yield ("pillow-drawing-icc.png", "RGB PNG at 300 dpi with an sRGB ICC profile", pillow, ["icc-profile", "phys"],
           png_with(dpi=(300, 300), icc_profile=srgb_profile()))
    yield ("pillow-drawing-chromaticities.png", "RGB PNG with a gamma and chromaticities, and no profile", pillow,
           ["gama", "chrm"], png_chroma())
    yield ("pillow-drawing-animated.png", "Animated PNG of three frames, whose default image is the first", pillow,
           ["animated-png"], png_animated())
    yield ("pillow-drawing-exif-orientation-8.png", "PNG at 150 dpi whose eXIf chunk gives orientation 8", pillow,
           ["exif-orientation", "phys"], png_with_exif(8))

    pages = [drawn, drawn.transpose(Image.Transpose.ROTATE_180)]
    gray, palette = drawn.convert("L"), drawn.quantize(64, dither=Image.Dither.NONE)
    rows = ("-s", "-r", "64")
    for name, title, features, frames, options in (
        ("lzw-predictor", "RGB TIFF of two frames, LZW with the horizontal predictor", ["lzw", "predictor-2"], pages,
         ("-c", "lzw:2", *rows)),
        ("lzw", "RGB TIFF, LZW without a predictor", ["lzw"], pages[:1], ("-c", "lzw", *rows)),
        ("deflate-predictor", "RGB TIFF of two frames, Deflate with the horizontal predictor",
         ["deflate", "predictor-2"], pages, ("-c", "zip:2", *rows)),
        ("deflate-one-strip", "RGB TIFF, Deflate, the whole image in one strip", ["deflate", "single-strip"], pages[:1],
         ("-c", "zip", "-s", "-r", "320")),
        ("packbits", "Grayscale TIFF, PackBits", ["packbits", "grayscale"], [gray], ("-c", "packbits", *rows)),
        ("uncompressed", "Grayscale TIFF, uncompressed", ["uncompressed", "grayscale"], [gray], ("-c", "none", *rows)),
        ("jpeg-ycbcr", "TIFF of two frames holding YCbCr JPEG strips and their shared tables",
         ["jpeg-in-tiff", "ycbcr", "jpeg-tables"], pages, ("-c", "jpeg:80", *rows)),
        ("jpeg-rgb", "TIFF holding JPEG strips in RGB", ["jpeg-in-tiff", "jpeg-tables"], pages[:1],
         ("-c", "jpeg:r:80", *rows)),
        ("palette", "Palette TIFF, LZW", ["lzw", "palette"], [palette], ("-c", "lzw", *rows)),
        ("cmyk", "CMYK TIFF, Deflate with the horizontal predictor", ["deflate", "predictor-2", "cmyk"],
         [cmyk_drawing()], ("-c", "zip:2", *rows)),
        ("separate-planes", "RGB TIFF whose three planes are stored apart", ["lzw", "predictor-2", "separate-planes"],
         pages[:1], ("-c", "lzw:2", "-p", "separate", *rows)),
        ("tiles", "RGB TIFF in tiles of 128 by 128", ["deflate", "predictor-2", "tiles"], pages[:1],
         ("-c", "zip:2", "-t", "-w", "128", "-l", "128")),
        ("big-endian", "Big-endian RGB TIFF", ["lzw", "predictor-2", "big-endian"], pages[:1],
         ("-c", "lzw:2", "-B", *rows)),
        ("bigtiff", "BigTIFF", ["lzw", "predictor-2", "bigtiff"], pages[:1], ("-c", "lzw:2", "-8", *rows)),
    ):
        yield f"tiffcp-drawing-{name}.tif", title, tool, features, tiffcp(frames, *options)
    turned = oriented(6)[0]
    yield ("pillow-drawing-orientation-6.tif", "RGB TIFF stored turned a quarter, its orientation tag 6", pillow,
           ["deflate", "tiff-orientation"], tiff_of([turned], "tiff_adobe_deflate", {274: 6, 317: 2}))
    yield ("pillow-drawing-icc.tif", "RGB TIFF with an sRGB ICC profile", pillow, ["deflate", "icc-profile"],
           tiff_of([drawn], "tiff_adobe_deflate", {317: 2}, icc_profile=srgb_profile()))
    deep = Image.new("I;16", DRAWING)
    deep.putdata([value * 257 for value in gray.getdata()])
    yield ("pillow-drawing-gray-16.tif", "Grayscale TIFF of 16 bits a sample, Deflate", pillow,
           ["deflate", "grayscale", "16-bit"], tiff_of([deep], "tiff_adobe_deflate"))

    yield ("openjpeg-drawing.jp2", "JPEG 2000 file, RGB, with no resolution", "openjpeg", ["jpx-image"], jp2(drawn))
    yield ("openjpeg-drawing-capture-resolution.jp2", "JPEG 2000 file whose capture resolution is 300 dpi", "openjpeg",
           ["jpx-image", "jp2-resolution"], jp2(drawn, (b"resc", 300)))
    transparent = drawn.copy()
    transparent.putalpha(Image.linear_gradient("L").resize(DRAWING))
    yield ("openjpeg-drawing-alpha.jp2", "JPEG 2000 file with an opacity channel", "openjpeg", ["jpx-image", "alpha"],
           jp2(transparent))
    yield ("openjpeg-drawing-grayscale.jp2", "Grayscale JPEG 2000 file", "openjpeg", ["jpx-image", "grayscale"],
           jp2(gray))
    yield ("openjpeg-drawing.jpx", "JPEG 2000 file branded JPX, with a reader requirements box", "openjpeg",
           ["jpx-image", "jpx-brand"], jp2(drawn, jpx=True))
    yield "openjpeg-drawing.j2k", "Raw JPEG 2000 codestream", "openjpeg", ["jpx-image", "raw-codestream"], codestream(drawn)


def scanned_images(source: Path):
    """
    Each multi-page TIFF made from the pages of a committed scan: its name, what it is, its producer, its features, the
    function that made it and its bytes.
    """
    pages = scan_pages(source, 4)
    two = pages[:2]
    for name, title, features, frames, compression, tags in (
        ("g4", "four pages, CCITT Group 4", ["ccitt-g4"], pages, "group4", None),
        ("g3-1d", "two pages, CCITT Group 3 one-dimensional", ["ccitt-g3-1d"], two, "group3", None),
        ("g3-2d", "two pages, CCITT Group 3 two-dimensional", ["ccitt-g3-2d"], two, "group3", {292: 1}),
        ("modified-huffman", "two pages, CCITT Modified Huffman (compression 2)", ["ccitt-modified-huffman"], two,
         "tiff_ccitt", None),
    ):
        yield (f"pillow-examiner-guidance-{name}.tif", f"Scanned guidance as a TIFF: {title}", "pillow",
               ["multi-frame", *features], tiff_of, tiff_of(frames, compression, tags))
    for name, title, features, options in (
        ("g3-fill-bits", "CCITT Group 3, end-of-line codes aligned on bytes", ["ccitt-g3-1d", "g3-fill-bits"],
         ("-c", "g3:1d:fill")),
        ("g4-strips", "CCITT Group 4 in strips of 256 rows", ["ccitt-g4", "multi-strip"],
         ("-c", "g4", "-s", "-r", "256")),
        ("g4-fill-order-2", "CCITT Group 4, bits stored from the lowest", ["ccitt-g4", "fill-order-2"],
         ("-c", "g4", "-f", "lsb2msb")),
        ("g4-tiles", "CCITT Group 4 in tiles of 512 by 512", ["ccitt-g4", "tiles"],
         ("-c", "g4", "-t", "-w", "512", "-l", "512")),
        ("packbits", "PackBits", ["packbits"], ("-c", "packbits", "-s", "-r", "256")),
        ("lzw", "LZW", ["lzw"], ("-c", "lzw", "-s", "-r", "256")),
    ):
        yield (f"tiffcp-examiner-guidance-{name}.tif", f"Scanned guidance as a TIFF: two pages, {title}", "tiffcp",
               ["multi-frame", *features], tiffcp, tiffcp(two, *options))
    yield ("pillow-examiner-guidance-min-is-black.tif", "Scanned guidance as a TIFF: two pages, CCITT Group 4, "
           "MinIsBlack", "pillow", ["multi-frame", "ccitt-g4", "min-is-black"], tiff_min_is_black,
           tiff_min_is_black(two))
    yield ("tiffcp-examiner-guidance-thumbnails.tif", "Scanned guidance as a TIFF: two pages, each followed by its "
           "reduced-resolution copy", "tiffcp", ["multi-frame", "ccitt-g4", "reduced-resolution-frame"],
           tiff_with_thumbnail, tiff_with_thumbnail(two))
