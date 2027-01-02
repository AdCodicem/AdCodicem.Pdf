# Milestone reviews

One report per adversarial review ([ADR 46](../adr/0046-every-milestone-ends-with-an-adversarial-review.md)).
Every milestone ends with a review, run by a session that worked on none of it, as
[`docs/milestone-review.md`](../milestone-review.md) describes. Each report lists every finding, the attempt
to refute it, its verdict and what became of it, and what each axis examined and found sound.

| Milestone | Date | Kept | Fixed in the review | Filed | Issue |
|---|---|---|---|---|---|
| [M01 — Object model and tolerant reading](M01.md), after the fact | 2026-10-01 | 23 | 9 | 14, in 12 issues: 9 under M02, 1 under M03, 1 under M23, 1 under none | [#136] |
| [M02 — Document validation](M02.md) | 2026-12-05 | 57 | 35 | 20, in 16 issues: 4 under M02, 9 under M23, 3 under none; 2 more recorded on open issues | [#137] |
| [M03 — Writing and round-trip fidelity](M03.md) | 2026-12-07 | 70 | 34 | 35, in 7 issues: 27 in 5 under M03, 5 in 1 under M23, 3 in 1 under M14; 1 more recorded on an open issue | [#609] |
| [M04 — Revisions and signature coverage](M04.md) | 2026-12-09 | 46 | 22 | 24, in 7 issues: 17 in 5 under M04, 7 in 2 under M23 | [#706] |
| [M05 — Repair](M05.md) | 2026-12-10 | 39 | 10 | 26, in 13 issues: 23 in 12 under M05, 3 in 1 under M23; 2 more recorded on open issues | [#793] |
| [M06 — Pages and case-file assembly](M06.md) | 2026-12-17 | 19 | 7, and the trivial parts of 5 more | 10, in 10 issues: 8 under M06, 2 under M23 | [#892] |
| [M07 — Case-file completion](M07.md) | 2026-12-24 | 29 | 15 | 13, in 13 issues: 8 under M07, 5 under M23; 1 more recorded on an open issue | [#1123] |
| [M08 — Fonts, text and content streams](M08.md) | 2026-12-29 | 29 | 21 | 8, in 8 issues under M08; 1 more recorded on an open issue | [#1252] |
| [M09 — Content on existing documents](M09.md) | 2026-12-30 | 48 | 27 | 20, in 10 issues: 19 in 9 under M09, 1 under M23; 1 more recorded on an open issue | [#1327] |
| [M10 — Barcodes](M10.md) | 2026-12-31 | 35 | 24, and the texts of one more | 11, in 6 issues under M10 | [#1409] |
| [M11 — Annotations and optional content](M11.md) | 2026-12-31 | 77 | 38, and the texts of two more | 37, in 9 issues under M11; 2 more recorded on an open issue | [#1446] |
| [M12.1 — The CSS engine](M12.1.md) | 2027-01-02 | 48 | 18, and the texts of two more; 2 more fixed on `main` during it | 27, in 8 issues under M12; 1 more recorded on an open issue | [#1525] |
| [M12.2 — Block and inline layout, text and pagination](M12.2.md) | 2027-01-02 | 34 | 9, and the texts of four more | 22, in 9 issues under M12; 2 in one under M23; 1 more recorded on an open issue | [#1547] |

M01's review was done after the fact, under M02, which waited on the nine issues it filed there. M02's own review
filed four more under it, [#574] to [#577], and the maintainer's answer to its R-03 a fifth, [#591]; the milestone
now waits on them. M03's review filed five under M03, [#666] to [#670], which it waits on. M04's review filed five under M04, [#757] to [#761], one blocker and three majors among them, which it
waits on. M05's review filed twelve under M05, [#817] to [#828], five majors among them, which it waits on. M11's review filed eight under M11, [#1492] to [#1499], and moved [#1486] there from M23: five blockers and three majors
among them, which it waits on. M12.1's review filed eight under M12, [#1596] to [#1603], two majors among them, and the maintainer's answer to its R-37 a ninth, [#1604]: M12 waits on them. M12.2's review filed nine under M12, [#1628] to [#1636], which hold nine majors: M12 waits on them too.

[#136]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/136
[#137]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/137
[#574]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/574
[#577]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/577
[#591]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/591
[#609]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/609
[#666]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/666
[#670]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/670
[#706]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/706
[#757]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/757
[#761]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/761
[#793]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/793
[#817]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/817
[#828]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/828
[#892]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/892
[#1123]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1123
[#1252]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1252
[#1327]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1327
[#1409]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1409
[#1446]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1446
[#1486]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1486
[#1492]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1492
[#1499]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1499
[#1525]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1525
[#1596]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1596
[#1603]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1603
[#1604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1604
[#1547]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1547
[#1628]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1628
[#1636]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1636
