#!/usr/bin/env python3
"""Measures adpdf against the command-line PDF tools other projects ship, and says what each output kept.

Two parts, each optional:

* Timing. Each tool runs the same job on the same corpus files — print the page count, merge a case file, keep every other
  page, turn the first page, repair a damaged file — a warm-up run then --runs measured runs, each its own process, so that
  what a script or a pipeline pays is measured: the start of the process, the reading, the writing. The wall time is the
  median of the runs; the peak resident memory is the highest of the runs, as GNU time reports it (`time` package). adpdf runs three
  ways: the dotnet tool as it is packed (JIT), the same program compiled ahead of time to ReadyToRun beside its IL, and the
  Native AOT binary CI publishes. A tool that is not on the PATH is left out and listed as such.

* Fidelity. Every output, the in-process benchmarks' (--export, written by `dotnet run ... -- --export DIR`) and the
  command-line tools', is read with pikepdf: its pages, outline items, links, widgets, form fields, structure tree, page
  labels, named destinations and size, and whether `qpdf --check` finds it sound. A faster merge that drops the bookmarks
  is not the same merge, and the table says so beside the time.

Nothing here is run by the test suite: the numbers depend on the machine, and the comparison workflow publishes them with
the runner, the date and the versions they were measured with.

    python3 compare.py --out DIR --adpdf-jit DIR1 --adpdf-r2r DIR2 --adpdf-aot DIR3 [--runs N] [--export DIR]
    python3 compare.py --out DIR --export DIR --no-timing          fidelity of the in-process outputs alone
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import signal
import statistics
import subprocess
import sys
import time
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[3]
CORPUS = REPOSITORY / "tests" / "corpus"

# The documents of the in-process benchmarks (ComparisonDocuments.cs), under the same short names.
DOCUMENTS = {
    "invoice-1p": "documents/invoice/chromium-invoice-fr.pdf",
    "report-3p": "documents/report/libreoffice-report-fr.pdf",
    "form-10p": "vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf",
    "tagged-21p": "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf",
    "journal-1000p": "documents/stress/reportlab-journal-1000-pages.pdf",
}
PAGES = {"invoice-1p": 1, "report-3p": 3, "form-10p": 10, "tagged-21p": 21, "journal-1000p": 1000}
DAMAGED = {
    "invoice-no-xref-1p": "documents/damaged/invoice-no-xref.pdf",
    "report-shifted-3p": "documents/damaged/libreoffice-report-fr-shifted-offsets.pdf",
    "cfr-damaged-19p": "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf",
    "word-damaged-33p": "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
}
MERGE_SETS = {
    "4-docs-35p": ["invoice-1p", "report-3p", "form-10p", "tagged-21p"],
    "5-docs-1035p": ["invoice-1p", "report-3p", "form-10p", "tagged-21p", "journal-1000p"],
}

# qpdf ends with 3 when it wrote its output with warnings: a repaired file always does.
SUCCESS = {"qpdf": {0, 3}}


def odd_pages(count: int) -> list[int]:
    """The pages 1, 3, 5… of a document of count pages: every other page, the first kept."""
    return list(range(1, count + 1, 2))


def jobs(adpdf: dict[str, list[str]]) -> list[dict]:
    """Every job of the timing part, one per scenario, input and tool, as the command that runs it with {out} to fill."""
    result: list[dict] = []

    def add(scenario: str, item: str, tool: str, command: list[str]) -> None:
        result.append({"scenario": scenario, "input": item, "tool": tool, "command": command})

    for variant, prefix in adpdf.items():
        add("startup", "-", variant, [*prefix, "--version"])
    add("startup", "-", "qpdf", ["qpdf", "--version"])
    add("startup", "-", "mutool", ["mutool", "-v"])
    add("startup", "-", "pdfcpu", ["pdfcpu", "version"])
    add("startup", "-", "pdftk", ["pdftk", "--version"])

    for name, relative in DOCUMENTS.items():
        path = str(CORPUS / relative)
        odd = ",".join(str(page) for page in odd_pages(PAGES[name]))

        for variant, prefix in adpdf.items():
            add("info", name, variant, [*prefix, "info", path, "--json"])
            add("split", name, variant, [*prefix, "pages", path, "-o", "{out}", "select", odd])
            add("rotate", name, variant, [*prefix, "pages", path, "-o", "{out}", "rotate", "1"])
            add("rotate-incremental", name, variant, [*prefix, "pages", path, "-o", "{out}", "rotate", "1", "--incremental"])
        add("info", name, "qpdf", ["qpdf", "--show-npages", path])
        add("info", name, "mutool", ["mutool", "show", path, "trailer/Root/Pages/Count"])
        add("info", name, "pdfcpu", ["pdfcpu", "info", path])
        add("info", name, "pdftk", ["pdftk", path, "dump_data"])
        add("split", name, "qpdf", ["qpdf", path, "--pages", ".", "1-z:odd", "--", "{out}"])
        add("split", name, "mutool", ["mutool", "merge", "-o", "{out}", path, odd])
        add("split", name, "pdfcpu", ["pdfcpu", "trim", "-p", "odd", path, "{out}"])
        add("split", name, "pdftk", ["pdftk", path, "cat", "1-endodd", "output", "{out}"])
        add("rotate", name, "qpdf", ["qpdf", path, "{out}", "--rotate=+90:1"])
        add("rotate", name, "pdfcpu", ["pdfcpu", "rotate", "-p", "1", path, "90", "{out}"])
        add("rotate", name, "pdftk", ["pdftk", path, "rotate", "1east", *(["2-end"] if PAGES[name] > 1 else []), "output", "{out}"])

    for name, members in MERGE_SETS.items():
        paths = [str(CORPUS / DOCUMENTS[member]) for member in members]

        for variant, prefix in adpdf.items():
            add("merge", name, variant, [*prefix, "merge", "-o", "{out}", *paths])
        add("merge", name, "qpdf", ["qpdf", "--empty", "--pages", *paths, "--", "{out}"])
        add("merge", name, "mutool", ["mutool", "merge", "-o", "{out}", *paths])
        add("merge", name, "pdfcpu", ["pdfcpu", "merge", "{out}", *paths])
        add("merge", name, "pdftk", ["pdftk", *paths, "cat", "output", "{out}"])
        add("merge", name, "pdfunite", ["pdfunite", *paths, "{out}"])

    for name, relative in DAMAGED.items():
        path = str(CORPUS / relative)

        for variant, prefix in adpdf.items():
            add("repair", name, variant, [*prefix, "repair", path, "-o", "{out}", "--mode", "rebuild"])
            add("repair-conservative", name, variant, [*prefix, "repair", path, "-o", "{out}"])
        add("repair", name, "qpdf", ["qpdf", path, "{out}"])
        add("repair", name, "mutool", ["mutool", "clean", path, "{out}"])
        add("repair", name, "pdfcpu", ["pdfcpu", "optimize", path, "{out}"])
        add("repair", name, "pdftk", ["pdftk", path, "output", "{out}"])

    return result


GNU_TIME = "/usr/bin/time"

# A run that takes longer than this has hung, on a damaged file or waiting for input it will never get: it counts as
# failed rather than holding the job until its own limit, which would lose every result already measured.
RUN_TIMEOUT_SECONDS = 300


def run_once(command: list[str], report: Path) -> tuple[float, int | None, int | str]:
    """
    Runs the command once and gives its wall time in seconds, its peak resident memory in KiB (None when GNU time wrote
    none) and its exit code, or "timeout".

    The command runs under GNU time, which forks it and reads its peak: a process this script started itself would carry
    this script's own peak, which the kernel counts when the child replaces its image, as a floor of about 16 MiB.
    """
    report.unlink(missing_ok=True)
    start = time.perf_counter()

    # A session of its own, so that a run that hangs is killed with the tool GNU time started, not GNU time alone.
    process = subprocess.Popen([GNU_TIME, "-f", "%M", "-o", str(report), *command], stdin=subprocess.DEVNULL,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, start_new_session=True)

    try:
        status: int | str = process.wait(timeout=RUN_TIMEOUT_SECONDS)
    except subprocess.TimeoutExpired:
        os.killpg(process.pid, signal.SIGKILL)
        process.wait()
        return time.perf_counter() - start, None, "timeout"

    elapsed = time.perf_counter() - start
    lines = report.read_text(encoding="utf-8").split() if report.exists() else []
    return elapsed, int(lines[-1]) if lines and lines[-1].isdigit() else None, status


def timing(adpdf: dict[str, list[str]], runs: int, outputs: Path, partial: Path) -> list[dict]:
    """
    Runs every job whose tool is present, a warm-up then the measured runs, and keeps the last output of each. The rows
    measured so far are written to `partial` after each job, so that a job stopped by its time limit keeps them.
    """
    results: list[dict] = []

    for job in jobs(adpdf):
        executable = job["command"][0]

        if shutil.which(executable) is None and not Path(executable).exists():
            results.append({**job, "skipped": f"{executable} is not installed"})
            continue

        folder = outputs / job["scenario"] / job["input"]
        folder.mkdir(parents=True, exist_ok=True)
        out = folder / f"{job['tool']}.pdf"
        command = [str(out) if part == "{out}" else part for part in job["command"]]
        accepted = SUCCESS.get(job["tool"], {0})
        times: list[float] = []
        peaks: list[int] = []
        code: int | str = 0

        for attempt in range(runs + 1):
            out.unlink(missing_ok=True)
            elapsed, peak, code = run_once(command, outputs / "time.txt")

            if code not in accepted:
                break

            if attempt > 0:
                times.append(elapsed)

                if peak is not None:
                    peaks.append(peak)

        writes = "{out}" in job["command"]
        failed = code not in accepted or (writes and (not out.exists() or out.stat().st_size == 0))
        entry = {k: v for k, v in job.items() if k != "command"}
        entry["command"] = " ".join(command).replace(str(REPOSITORY) + "/", "")

        if failed:
            entry["failed"] = "timed out" if code == "timeout" else f"exit code {code}"
        elif len(peaks) < len(times):
            entry["failed"] = "GNU time wrote no peak memory"
        else:
            entry["median_ms"] = round(statistics.median(times) * 1000, 2)
            entry["min_ms"] = round(min(times) * 1000, 2)
            entry["peak_rss_mib"] = round(max(peaks) / 1024, 1)

            if writes:
                entry["file"] = str(out)
                entry["bytes"] = out.stat().st_size

        results.append(entry)
        partial.write_text(json.dumps({"timing": results, "fidelity": []}, indent=2), encoding="utf-8")
        print(f"{job['scenario']:<20} {job['input']:<20} {job['tool']:<12} "
              + (entry.get("failed") or f"{entry['median_ms']:>10.1f} ms {entry['peak_rss_mib']:>8.1f} MiB"), flush=True)

    return results


def outline_count(pdf) -> int:
    """Counts the outline items, walked from /First and /Next with a visited set, as a hostile outline asks."""
    root = pdf.Root.get("/Outlines")
    seen: set = set()
    count = 0
    stack = [root.get("/First")] if root is not None else []

    while stack:
        item = stack.pop()

        if item is None or not hasattr(item, "objgen") or item.objgen in seen or len(seen) > 100_000:
            continue

        seen.add(item.objgen)
        count += 1
        stack.append(item.get("/Next"))
        stack.append(item.get("/First"))

    return count


def name_tree_count(node, depth: int = 0) -> int:
    """Counts the keys of a name tree, its depth bounded."""
    if node is None or depth > 32:
        return 0

    names = node.get("/Names")
    total = len(names) // 2 if names is not None else 0

    for kid in node.get("/Kids") or []:
        total += name_tree_count(kid, depth + 1)

    return total


def fidelity(path: Path) -> dict:
    """What a PDF holds that a merge or an extraction may keep or drop, and whether qpdf finds it sound."""
    import pikepdf

    try:
        check = subprocess.run(["qpdf", "--check", str(path)], capture_output=True, text=True, stdin=subprocess.DEVNULL,
                               timeout=RUN_TIMEOUT_SECONDS)
        verdict = {0: "ok", 3: "warnings"}.get(check.returncode, "errors")
    except subprocess.TimeoutExpired:
        verdict = "timed out"

    facts: dict = {"bytes": path.stat().st_size, "qpdf_check": verdict}

    try:
        with pikepdf.open(path) as pdf:
            links = widgets = 0

            for page in pdf.pages:
                for annotation in page.obj.get("/Annots") or []:
                    subtype = annotation.get("/Subtype")
                    links += subtype == "/Link"
                    widgets += subtype == "/Widget"

            form = pdf.Root.get("/AcroForm")
            fields = 0

            if form is not None:
                stack = list(form.get("/Fields") or [])
                seen: set = set()

                while stack:
                    field = stack.pop()

                    if not hasattr(field, "objgen") or field.objgen in seen:
                        continue

                    seen.add(field.objgen)
                    kids = [kid for kid in field.get("/Kids") or [] if "/T" in kid]
                    fields += not kids
                    stack.extend(kids)

            names = pdf.Root.get("/Names")
            dests = name_tree_count(names.get("/Dests")) if names is not None else 0
            dests += len(pdf.Root.get("/Dests").keys()) if pdf.Root.get("/Dests") is not None else 0
            facts.update({
                "pages": len(pdf.pages),
                "outline_items": outline_count(pdf),
                "links": links,
                "widgets": widgets,
                "form_fields": fields,
                "structure_tree": "/StructTreeRoot" in pdf.Root,
                "page_labels": "/PageLabels" in pdf.Root,
                "named_destinations": dests,
            })
    except Exception as error:  # noqa: BLE001 - a file pikepdf cannot open is a finding, recorded as such
        facts["unreadable"] = f"{type(error).__name__}: {error}"

    return facts


def fidelity_rows(timed: list[dict], export: Path | None) -> list[dict]:
    """The fidelity of every output written: the in-process benchmarks' exported files, then the command-line tools'."""
    rows: list[dict] = []

    if export is not None:
        for entry in json.loads((export / "export.json").read_text(encoding="utf-8")):
            row = {"origin": "in-process", "scenario": entry["scenario"], "input": entry["input"], "tool": entry["library"]}
            row.update(fidelity(export / entry["file"]) if entry["file"] else {"failed": entry["error"]})
            rows.append(row)

    for entry in timed:
        if "file" in entry:
            row = {"origin": "cli", "scenario": entry["scenario"], "input": entry["input"], "tool": entry["tool"]}
            row.update(fidelity(Path(entry["file"])))
            rows.append(row)

    return rows


def cell(text: str) -> str:
    """A message on one line and at most 120 characters, so that it stays one cell of a table."""
    flat = " ".join(str(text).split()).replace("|", "\\|")
    return flat if len(flat) <= 120 else flat[:117] + "..."


def markdown(timed: list[dict], rows: list[dict]) -> str:
    """The results as the tables the report quotes."""
    lines = ["# Command-line and fidelity comparison", ""]

    if timed:
        lines += ["## Command-line timing", "", "| Scenario | Input | Tool | Median (ms) | Min (ms) | Peak RSS (MiB) | Output (bytes) |",
                  "|---|---|---|---:|---:|---:|---:|"]

        for entry in timed:
            if "skipped" in entry:
                continue

            if "failed" in entry:
                lines.append(f"| {entry['scenario']} | {entry['input']} | {entry['tool']} | {cell(entry['failed'])} | | | |")
            else:
                lines.append(f"| {entry['scenario']} | {entry['input']} | {entry['tool']} | {entry['median_ms']:.1f} | "
                             f"{entry['min_ms']:.1f} | {entry['peak_rss_mib']:.1f} | {entry.get('bytes', '')} |")

        lines.append("")

    if rows:
        lines += ["## Fidelity of the outputs", "",
                  "| Origin | Scenario | Input | Tool | Pages | Outline | Links | Widgets | Fields | Structure | Labels | Dests | Bytes | qpdf --check |",
                  "|---|---|---|---|---:|---:|---:|---:|---:|---|---|---:|---:|---|"]

        for row in rows:
            if "failed" in row or "unreadable" in row:
                lines.append(f"| {row['origin']} | {row['scenario']} | {row['input']} | {row['tool']} | "
                             f"{cell(row.get('failed') or row.get('unreadable'))} | | | | | | | | | |")
                continue

            lines.append(f"| {row['origin']} | {row['scenario']} | {row['input']} | {row['tool']} | {row['pages']} | "
                         f"{row['outline_items']} | {row['links']} | {row['widgets']} | {row['form_fields']} | "
                         f"{'yes' if row['structure_tree'] else '—'} | {'yes' if row['page_labels'] else '—'} | "
                         f"{row['named_destinations']} | {row['bytes']} | {row['qpdf_check']} |")

    return "\n".join(lines) + "\n"


def adpdf_command(folder: str | None) -> list[str] | None:
    """The command that runs the adpdf of a published folder: its apphost, which a dotnet tool's shim also runs."""
    if folder is None:
        return None

    executable = Path(folder) / ("adpdf.exe" if os.name == "nt" else "adpdf")

    if not executable.exists():
        sys.exit(f"{executable} does not exist: publish adpdf there first (see the README).")

    return [str(executable)]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--out", required=True, type=Path, help="the folder the outputs and the results are written in")
    parser.add_argument("--adpdf-jit", help="the folder of adpdf published framework-dependent, as the dotnet tool runs")
    parser.add_argument("--adpdf-r2r", help="the folder of adpdf published framework-dependent with ReadyToRun")
    parser.add_argument("--adpdf-aot", help="the folder of adpdf published with Native AOT")
    parser.add_argument("--runs", type=int, default=10, help="measured runs of each job, after one warm-up (10)")
    parser.add_argument("--export", type=Path, help="the folder `dotnet run ... -- --export` wrote the in-process outputs in")
    parser.add_argument("--no-timing", action="store_true", help="checks the fidelity of the in-process outputs alone")
    arguments = parser.parse_args()

    if arguments.runs < 1:
        parser.error("--runs must be at least 1")

    adpdf = {
        name: command
        for name, command in (("adpdf-jit", adpdf_command(arguments.adpdf_jit)),
                              ("adpdf-r2r", adpdf_command(arguments.adpdf_r2r)),
                              ("adpdf-aot", adpdf_command(arguments.adpdf_aot)))
        if command is not None
    }
    arguments.out.mkdir(parents=True, exist_ok=True)
    timed: list[dict] = []

    if not arguments.no_timing:
        if not Path(GNU_TIME).exists():
            sys.exit(f"{GNU_TIME} does not exist: install GNU time (the `time` package), which measures each run's peak memory.")

        timed = timing(adpdf, arguments.runs, arguments.out / "outputs", arguments.out / "results.json")

    rows = fidelity_rows(timed, arguments.export)
    (arguments.out / "results.json").write_text(json.dumps({"timing": timed, "fidelity": rows}, indent=2), encoding="utf-8")
    (arguments.out / "results.md").write_text(markdown(timed, rows), encoding="utf-8")
    print(f"Results in {arguments.out / 'results.md'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
