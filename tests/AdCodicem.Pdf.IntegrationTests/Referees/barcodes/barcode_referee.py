"""Three barcode decoders as referees, what a scanner reads on each page of a document, and an encoder of payment codes.

Run inside the barcode referee container (BarcodeRefereeContainer.cs); the answer is one JSON document on standard output, read by
BarcodeReferee.cs. Nothing here is the library's code.

    read PDF DPI...    every page rendered by poppler's pdftoppm and by MuPDF's mutool draw at each resolution, in grays with smoothed
                       edges, and read by zxing-cpp and by zbar: for each rendering its rasterizer, its resolution, its page from 1,
                       each code zxing-cpp found, its symbology, its AIM identifier, its bytes in hexadecimal, and the level of
                       correction, the version and the mask it says it has, empty for a symbology without, and whether
                       it stands upright; and the bytes of all zbar found, null for no code; and,
                       where zxing-cpp found a Data Matrix, the bytes of the one libdmtx's dmtxread found, null for none
    first DPI,DPI... PDF...    the first page of each document, as read does but by zxing-cpp alone: for each document, its renderings
    dark PDF X Y W H   the first page as poppler renders it at 508 dpi, 20 pixels to the millimeter, cut to the rectangle, in millimeters from
                       its top left corner: a line of 1 and 0 for each row, 1 for a pixel under half white
    sepa TRANSFERS     the code segno makes of each SEPA credit transfer of a JSON file, an array of the arguments of its make_epc_qr, in
                       UTF-8, read by zxing-cpp: its bytes in hexadecimal
"""

import io
import json
import os
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor

import segno.helpers
import zxingcpp
from PIL import Image


def poppler(pdf, dpi, folder, first=False):
    subprocess.run(["pdftoppm", "-gray", "-r", dpi, *(["-l", "1"] if first else []), pdf, f"{folder}/page"], check=True)


def mupdf(pdf, dpi, folder, first=False):
    # mutool draws every page and gives 1 where a content or a font it read has a fault, as those of some received documents do; the caller
    # counts the pages.
    run = subprocess.run(["mutool", "draw", "-q", "-c", "gray", "-r", dpi, "-o", f"{folder}/page-%d.pgm", pdf, *(["1"] if first else [])], check=False)
    if run.returncode not in (0, 1):
        raise RuntimeError(f"mutool gave {run.returncode} for {pdf}")


def zxing(path):
    with Image.open(path) as image:
        found = zxingcpp.read_barcodes(image.convert("L"))
    return [
        {
            "symbology": str(code.format),
            "identifier": code.symbology_identifier,
            "bytes": bytes(code.bytes).hex(),
            "level": code.ec_level or "",
            "version": str((code.extra or {}).get("Version", "")),
            "mask": str((code.extra or {}).get("DataMask", "")),
            # The angle comes from the corners found, a degree off on the smallest codes.
            "upright": (code.rotation + 45) % 360 < 90,
        }
        for code in found
    ]


def zbar(path):
    # Binary, so that a control is written as it was read, which leaves the symbology out and writes nothing between two codes. Exit code 4
    # is no code found.
    run = subprocess.run(["zbarimg", "--quiet", "--nodbus", "-Sbinary", path], stdout=subprocess.PIPE, check=False)
    if run.returncode not in (0, 4):
        raise RuntimeError(f"zbarimg gave {run.returncode} for {path}")
    return run.stdout.hex() if run.returncode == 0 else None


def dmtx(path):
    # Exit code 1 is no code found, once the time is up: it looks no farther than the first. An FNC1, which GS1
    # data alone has, is written as a group separator: it is left out otherwise, or read as another character.
    run = subprocess.run(["dmtxread", "--gs1=29", "--stop-after=1", "--milliseconds=20000", path], stdout=subprocess.PIPE, check=False)
    if run.returncode not in (0, 1):
        raise RuntimeError(f"dmtxread gave {run.returncode} for {path}")
    return run.stdout.hex() if run.returncode == 0 else None


def read(pdf, resolutions):
    answers = []
    with tempfile.TemporaryDirectory() as root, ThreadPoolExecutor(os.cpu_count()) as pool:
        for name, render in (("poppler", poppler), ("mupdf", mupdf)):
            for dpi in resolutions:
                folder = f"{root}/{name}-{dpi}"
                os.mkdir(folder)
                render(pdf, dpi, folder)
                pages = sorted((int(file.rsplit("-", 1)[1].split(".")[0]), f"{folder}/{file}") for file in os.listdir(folder))
                paths = [path for _, path in pages]
                ones = list(pool.map(zxing, paths))
                matrices = [any(code["symbology"] == "Data Matrix" for code in one) for one in ones]
                thirds = pool.map(lambda path, matrix: dmtx(path) if matrix else None, paths, matrices)
                for (page, _), one, other, third in zip(pages, ones, pool.map(zbar, paths), thirds):
                    answers.append({"rasterizer": name, "resolution": int(dpi), "page": page, "zxing": one, "zbar": other, "dmtx": third})
    return answers


def dark(pdf, *rectangle):
    x, y, width, height = (str(round(20 * float(side))) for side in rectangle)
    command = ["pdftoppm", "-l", "1", "-r", "508", "-gray", "-x", x, "-y", y, "-W", width, "-H", height, pdf]
    with Image.open(io.BytesIO(subprocess.run(command, check=True, capture_output=True).stdout)) as image:
        pixels = image.tobytes()
        return ["".join("1" if pixel < 128 else "0" for pixel in pixels[row:row + image.width]) for row in range(0, len(pixels), image.width)]


def sepa(path):
    answers = []
    with open(path, encoding="utf-8") as file:
        transfers = json.load(file)
    for transfer in transfers:
        image = io.BytesIO()
        segno.helpers.make_epc_qr(**transfer, encoding="utf-8").save(image, kind="png", scale=4)
        with Image.open(image) as code:
            # Of any symbology, a false linear code would be found among the modules at times.
            [found] = zxingcpp.read_barcodes(code.convert("L"), formats=zxingcpp.BarcodeFormat.QRCode)
        answers.append(bytes(found.bytes).hex())
    return answers


def first(pdf, resolutions):
    answers = []
    for name, render in (("poppler", poppler), ("mupdf", mupdf)):
        for dpi in resolutions:
            with tempfile.TemporaryDirectory() as folder:
                render(pdf, dpi, folder, first=True)
                answers += [{"rasterizer": name, "resolution": int(dpi), "page": 1, "zxing": zxing(f"{folder}/{file}")} for file in os.listdir(folder)]
    return answers


if __name__ == "__main__":
    command, *arguments = sys.argv[1:]
    if command == "read":
        answer = read(arguments[0], arguments[1:])
    elif command == "first":
        with ThreadPoolExecutor(os.cpu_count()) as pool:
            answer = list(pool.map(lambda pdf: first(pdf, arguments[0].split(",")), arguments[1:]))
    elif command == "dark":
        answer = dark(*arguments)
    elif command == "sepa":
        answer = sepa(arguments[0])
    else:
        sys.exit(f"unknown command {command}")
    json.dump(answer, sys.stdout)
