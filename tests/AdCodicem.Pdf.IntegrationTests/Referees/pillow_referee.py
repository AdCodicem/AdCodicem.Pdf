"""Pillow as a referee: what an image file holds.

Run inside the Python referee container (PythonRefereeContainer.cs); the answer is one JSON document on standard output,
read by PillowReferee.cs. Nothing here is the library's code: it is Pillow's reading.

    frames LIST        for each file LIST names, one path a line, each frame's size as stored, mode, resolution in dots per
                       inch and orientation, null where the file states none - the first image alone of a file that is no
                       TIFF -; or null when Pillow reads no image in it
    upright LIST       for each file LIST names after the first, the largest mean difference of a channel, out of 255,
                       between its first image and that of the first file, each turned as its orientation says
"""

import json
import sys

from PIL import Image, ImageChops, ImageOps, ImageStat

WIDTH, HEIGHT, ORIENTATION, X_RESOLUTION, Y_RESOLUTION = 256, 257, 274, 282, 283


def frames(path):
    try:
        with Image.open(path) as image:
            return [frame(image, number) for number in range(image.n_frames if image.format == "TIFF" else 1)]
    except (OSError, SyntaxError, ValueError):
        return None


def frame(image, number):
    if number:
        image.seek(number)
    if image.format == "TIFF":
        # Decoding a TIFF turns it as its tag says and drops the tag: the values the file holds are read before.
        width, height, orientation = (image.tag_v2.get(tag) for tag in (WIDTH, HEIGHT, ORIENTATION))
    else:
        (width, height), orientation = image.size, image.getexif().get(ORIENTATION)
    image.load()
    # Pillow gives a JPEG or a TIFF that states no resolution one of its own.
    if image.format == "TIFF":
        stated = X_RESOLUTION in image.tag_v2 and Y_RESOLUTION in image.tag_v2
    elif image.format == "JPEG":
        stated = image.info.get("jfif_unit") in (1, 2) or X_RESOLUTION in image.getexif()
    else:
        stated = True
    resolution = [float(value) for value in image.info.get("dpi", ())] if stated else []
    return {
        "width": width, "height": height, "mode": image.mode, "orientation": orientation,
        "resolution": resolution if resolution and min(resolution) > 0 else None,
    }


def upright(path):
    with Image.open(path) as image:
        image.load()
        return ImageOps.exif_transpose(image).convert("RGB")


def main():
    command, listed = sys.argv[1:]
    with open(listed, encoding="utf-8") as lines:
        paths = lines.read().splitlines()
    if command == "frames":
        answer = [frames(path) for path in paths]
    elif command == "upright":
        first = upright(paths[0])
        answer = []
        for path in paths[1:]:
            other = upright(path)
            answer.append(255.0 if other.size != first.size else max(ImageStat.Stat(ImageChops.difference(first, other)).mean))
    else:
        raise SystemExit(f"unknown command: {command}")
    json.dump(answer, sys.stdout)


main()
