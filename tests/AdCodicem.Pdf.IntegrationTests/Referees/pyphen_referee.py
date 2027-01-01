"""Pyphen as a referee of hyphenation, for PyphenRefereeTests.cs.

    pyphen_referee.py <patterns> <left> <right> <words>

The patterns are a file of hyph-utf8, read here on its own and handed to Pyphen in the format of its dictionaries; its exceptions are left
out, which Pyphen has no place for. The words are a file of one word a line. The answer is a JSON array, for each word the array of the
indexes it may be cut at, no fewer than <left> letters from its start and <right> from its end.
"""

import json
import re
import sys
import tempfile

import pyphen


def main(patterns, left, right, words):
    with open(patterns, encoding="utf-8") as file:
        text = re.sub(r"%.*", "", file.read())
    with tempfile.NamedTemporaryFile("w", encoding="utf-8", suffix=".dic") as dictionary:
        dictionary.write("UTF-8\n" + "\n".join(re.search(r"\\patterns\s*\{(.*?)\}", text, re.DOTALL).group(1).split()) + "\n")
        dictionary.flush()
        hyphenation = pyphen.Pyphen(filename=dictionary.name, left=int(left), right=int(right))
        with open(words, encoding="utf-8") as file:
            json.dump([hyphenation.positions(word) for word in file.read().splitlines()], sys.stdout)


if __name__ == "__main__":
    main(*sys.argv[1:])
