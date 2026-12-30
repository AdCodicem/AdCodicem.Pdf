"""Two barcode decoders as referees: what a scanner reads on each page of a document.

Run inside the barcode referee container (BarcodeRefereeContainer.cs); the answer is one JSON document on standard output, read by
BarcodeReferee.cs. Nothing here is the library's code.

    read PDF DPI...    every page rendered by poppler's pdftoppm and by MuPDF's mutool draw at each resolution, in grays with smoothed
                       edges, and read by zxing-cpp and by zbar: for each rendering its rasterizer, its resolution, its page from 1,
                       each code zxing-cpp found, its symbology, its AIM identifier, its bytes in hexadecimal, and the level of
                       correction, the version and the mask it says it has, empty for a symbology without; and the bytes
                       of all zbar found, null for no code
"""

import json
import os
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor

import zxingcpp
from PIL import Image


def poppler(pdf, dpi, folder):
    subprocess.run(["pdftoppm", "-gray", "-r", dpi, pdf, f"{folder}/page"], check=True)


def mupdf(pdf, dpi, folder):
    subprocess.run(["mutool", "draw", "-q", "-c", "gray", "-r", dpi, "-o", f"{folder}/page-%d.pgm", pdf], check=True)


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
                for (page, _), one, other in zip(pages, pool.map(zxing, paths), pool.map(zbar, paths)):
                    answers.append({"rasterizer": name, "resolution": int(dpi), "page": page, "zxing": one, "zbar": other})
    return answers


if __name__ == "__main__":
    command, *arguments = sys.argv[1:]
    if command != "read":
        sys.exit(f"unknown command {command}")
    json.dump(read(arguments[0], arguments[1:]), sys.stdout)
