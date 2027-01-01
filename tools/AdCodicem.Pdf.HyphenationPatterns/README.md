# AdCodicem.Pdf.HyphenationPatterns

The generator of the hyphenation patterns `AdCodicem.Pdf.Hyphenation` embeds, `src/AdCodicem.Pdf.Hyphenation/Patterns/*.trie.br`, and of the
notices that travel with them, `source/NOTICES.txt`. Both are committed. Not packed, and never run by the build: `HyphenationPatternFileTests`
generates them in memory on every run of the unit suite, and fails unless they are the committed ones.

```bash
dotnet run -c Release --project tools/AdCodicem.Pdf.HyphenationPatterns
```

`source/` holds seven files of <https://github.com/hyphenation/tex-hyphen>, unmodified, at the commit `source/commit.txt` names. Each opens with its
copyright and its license, which were read before it was committed; the root `NOTICE` names them.

To move to another commit, or to carry another language: copy the files, read the license each states, write the commit in `commit.txt` and in
`NOTICE`, the hashes in `HyphenationPatternFileTests`, and for a language its row in `HyphenationLanguages.Shipped`, with the minima its header
states; then generate. hyph-utf8 holds files under copyleft licenses as well: those are not carried.
