"""Pillow as a referee: what an image file holds.

Run inside the Python referee container (PythonRefereeContainer.cs); the answer is one JSON document on standard output,
read by PillowReferee.cs. Nothing here is the library's code: it is Pillow's reading.

    frames LIST        for each file LIST names, one path a line, each frame's size as stored, mode, resolution in dots per
                       inch and orientation, null where the file states none - the first image alone of a file that is no
                       TIFF -; or null when Pillow reads no image in it
    upright LIST       for each file LIST names after the first, the largest mean difference of a channel, out of 255,
                       between its first image and that of the first file, each turned as its orientation says
    shown LIST         for each line of LIST - an image file, the number of a frame of it from 0, and a page rendered at one
                       pixel for each of the frame's, parted by tabs -, the largest mean difference of a channel, out of 255,
                       between the frame turned as its orientation says and the page, each averaged over squares of 4 pixels,
                       a renderer drawing an image up to a pixel off
    rendered LIST      for each pair of paths LIST gives, a tab between them, an image file and a rendering of it on a
                       white page, SCALE pixels for one of its own: the largest difference of a channel, out of 255, at the
                       middle of each pixel; or null when Pillow reads no image in the file
"""

import json
import sys

from PIL import Image, ImageChops, ImageOps, ImageStat

WIDTH, HEIGHT, ORIENTATION, X_RESOLUTION, Y_RESOLUTION = 256, 257, 274, 282, 283

# A renderer rounds the edges of an image to pixels of its page, one too many at times: the middles stay its own.
SCALE = 8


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


def upright(path, number=0):
    with Image.open(path) as image:
        if number:
            image.seek(number)
        image.load()
        if image.mode == "I;16":
            # Pillow cuts samples of 16 bits at 255 rather than scale them.
            image = Image.frombytes("L", image.size, image.tobytes()[1::2])
        return ImageOps.exif_transpose(image).convert("RGB")


def difference(first, other):
    return 255.0 if other.size != first.size else max(ImageStat.Stat(ImageChops.difference(first, other)).mean)


def shown(line):
    path, number, page = line.split("\t")
    return difference(upright(path, int(number)).reduce(4), upright(page).reduce(4))


def on_white(path):
    """The first image turned as its orientation says, on white, 8 bits a channel, or None."""
    try:
        with Image.open(path) as image:
            image.load()
            image = ImageOps.exif_transpose(image)
    except (OSError, SyntaxError, ValueError):
        return None
    clear = image.info.get("transparency")
    if image.mode.startswith("I"):
        # Sixteen bits of gray, which Pillow would clip to white: the high byte, as it gives a color of sixteen.
        gray = [value >> 8 for value in image.get_flattened_data()]
        alpha = [0 if value == clear else 255 for value in image.get_flattened_data()]
        image, mask = Image.new("L", image.size), Image.new("L", image.size)
        image.putdata(gray)
        mask.putdata(alpha)
        image.putalpha(mask)
    white = Image.new("RGBA", image.size, "white")
    white.alpha_composite(image.convert("RGBA"))
    return white.convert("RGB")


def rendered(path, rendering):
    expected = on_white(path)
    if expected is None:
        return None
    with Image.open(rendering) as image:
        shown = image.convert("RGB")
    if shown.size != (expected.width * SCALE, expected.height * SCALE):
        return 255
    shown = shown.transform(expected.size, Image.Transform.AFFINE, (SCALE, 0, 0, 0, SCALE, 0), Image.Resampling.NEAREST)
    return max(high for _, high in ImageChops.difference(expected, shown).getextrema())


def main():
    command, listed = sys.argv[1:]
    with open(listed, encoding="utf-8") as lines:
        paths = lines.read().splitlines()
    if command == "frames":
        answer = [frames(path) for path in paths]
    elif command == "upright":
        first = upright(paths[0])
        answer = [difference(first, upright(path)) for path in paths[1:]]
    elif command == "shown":
        answer = [shown(line) for line in paths]
    elif command == "rendered":
        answer = [rendered(*path.split("\t")) for path in paths]
    else:
        raise SystemExit(f"unknown command: {command}")
    json.dump(answer, sys.stdout)


main()
