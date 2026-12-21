#!/usr/bin/env python3
"""Analyze uploaded Xshell HLS/SCS originals. Does not modify the files."""
from __future__ import annotations

import hashlib
import json
import os
import re
import sys
from collections import OrderedDict

ROOT = os.environ.get("NCURITY_REPO", "/workspace")
REF = os.path.join(ROOT, "references/xshell")
OUT = sys.argv[1] if len(sys.argv) > 1 else "/tmp/ncurity-phase0/out"
os.makedirs(OUT, exist_ok=True)

FILES = [
    "Ejes.hls",
    "New Highlight Set (Sample).hls",
    "SJSONG_Black 1.scs",
    "White on Black.scs",
    "XTerm.scs",
]
SCS_KEYS = [
    "text", "text(bold)", "background",
    "black", "black(bold)", "red", "red(bold)", "green", "green(bold)",
    "yellow", "yellow(bold)", "blue", "blue(bold)", "magenta", "magenta(bold)",
    "cyan", "cyan(bold)", "white", "white(bold)",
]
KEYWORD_FIELDS = [
    "Keyword", "Description", "Enable", "UseRegex", "CaseSens", "TermBackColor",
    "TextColorIndex", "BackColorIndex", "Bold", "Italic", "Underline", "Strikeout",
]


def sha256(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        h.update(fh.read())
    return h.hexdigest()


def read_utf16le(path: str) -> tuple[bytes, str, bool]:
    data = open(path, "rb").read()
    bom = data[:2] == b"\xff\xfe"
    text = data[2:].decode("utf-16-le") if bom else data.decode("utf-16-le")
    return data, text, bom


def parse_ini(text: str) -> OrderedDict[str, list[tuple[str, str]]]:
    sections: OrderedDict[str, list[tuple[str, str]]] = OrderedDict()
    current = None
    for raw in text.splitlines():
        if not raw:
            continue
        if raw.startswith("[") and raw.endswith("]"):
            current = raw[1:-1]
            sections[current] = []
            continue
        if current is None or "=" not in raw:
            continue
        key, value = raw.split("=", 1)
        sections[current].append((key, value))
    return sections


def section_map(entries: list[tuple[str, str]]) -> dict[str, str]:
    return {k: v for k, v in entries}


def keyword_number(name: str) -> int | None:
    m = re.fullmatch(r"Keyword_(\d+)", name)
    return int(m.group(1)) if m else None


def find_literal(text: str, keyword: str, case_sens: bool) -> list[tuple[int, int]]:
    hay = text if case_sens else text.lower()
    needle = keyword if case_sens else keyword.lower()
    hits = []
    start = 0
    while True:
        idx = hay.find(needle, start)
        if idx < 0:
            break
        hits.append((idx, idx + len(keyword)))
        start = idx + 1
    return hits


def apply_original(text: str, keywords: list[dict]) -> list[dict]:
    taken = [False] * len(text)
    spans = []
    # Xshell order is keyword number order as stored; later rules should not rewrite earlier matches
    # unless we observe otherwise. Record first-match-wins in file order.
    for kw in keywords:
        if kw["Enable"] != "1":
            continue
        pattern = kw["Keyword"]
        if kw["UseRegex"] == "1":
            flags = 0 if kw["CaseSens"] == "1" else re.IGNORECASE
            try:
                matches = list(re.finditer(pattern, text, flags))
            except re.error as exc:
                spans.append({"keyword": pattern, "error": str(exc)})
                continue
            ranges = [(m.start(), m.end()) for m in matches if m.end() > m.start()]
        else:
            ranges = find_literal(text, pattern, kw["CaseSens"] == "1")
        for start, end in ranges:
            if any(taken[start:end]):
                continue
            for i in range(start, end):
                taken[i] = True
            spans.append({
                "n": kw["n"],
                "pattern": pattern,
                "text": text[start:end],
                "start": start,
                "end": end,
            })
    return spans


def main() -> int:
    report: dict = {"files": {}, "notes": []}
    lines: list[str] = []

    def log(msg: str) -> None:
        print(msg)
        lines.append(msg)

    for name in FILES:
        path = os.path.join(REF, name)
        if not os.path.isfile(path):
            log(f"FAIL  missing {path}")
            return 1
        data, text, bom = read_utf16le(path)
        sections = parse_ini(text)
        info = {
            "path": path,
            "size": len(data),
            "sha256": sha256(path),
            "utf16le_bom": bom,
            "section_order": list(sections.keys()),
        }
        log(f"FILE {name} size={len(data)} sha256={info['sha256']} bom={bom}")
        log("  sections: " + ", ".join(sections.keys()))

        if name.endswith(".hls"):
            kws = []
            for sec, entries in sections.items():
                n = keyword_number(sec)
                if n is None:
                    continue
                fields = section_map(entries)
                missing = [f for f in KEYWORD_FIELDS if f not in fields]
                extra = [k for k, _ in entries if k not in KEYWORD_FIELDS]
                kws.append({"n": n, **fields, "missing_fields": missing, "extra_fields": extra})
            kws.sort(key=lambda x: x["n"])
            info_sec = section_map(sections.get("info", []))
            colors_sec = section_map(sections.get("Colors", []))
            palette = colors_sec.get("Colors", "").split(",") if colors_sec.get("Colors") else []
            info.update({
                "version": info_sec.get("Version"),
                "count": info_sec.get("Count"),
                "keyword_count": len(kws),
                "info_is_last": list(sections.keys())[-1] == "info",
                "colors_section_index": list(sections.keys()).index("Colors") if "Colors" in sections else None,
                "info_section_index": list(sections.keys()).index("info") if "info" in sections else None,
                "palette": palette,
                "keywords": kws,
            })
            log(f"  Version={info['version']} Count={info['count']} parsed={len(kws)} info_last={info['info_is_last']}")
            log(f"  palette_count={len(palette)} palette={palette}")
            for kw in kws:
                log(
                    "  KW {n}: Keyword={Keyword!r} Desc={Description!r} Enable={Enable} UseRegex={UseRegex} "
                    "CaseSens={CaseSens} TermBackColor={TermBackColor} Text={TextColorIndex} Back={BackColorIndex} "
                    "Bold={Bold} Italic={Italic} Underline={Underline} Strikeout={Strikeout}".format(**kw)
                )
                if kw["missing_fields"]:
                    log("    missing " + ",".join(kw["missing_fields"]))
        else:
            scheme = section_map(sections.get("Color Scheme", []))
            missing = [k for k in SCS_KEYS if k not in scheme]
            extra = [k for k in scheme if k not in SCS_KEYS]
            info.update({
                "keys": scheme,
                "key_count": len(scheme),
                "missing_keys": missing,
                "extra_keys": extra,
            })
            log(f"  scs_keys={len(scheme)} missing={missing} extra={extra}")
            for key in SCS_KEYS:
                log(f"  {key}={scheme.get(key)}")
        report["files"][name] = info

    ejes = report["files"]["Ejes.hls"]["keywords"]
    samples = [
        "Pool member Active",
        "Pool member Inactive",
        "status Up now",
        "status Down now",
        "link UP",
        "link DOWN",
        "address 10.0.0.1/24",
        "address 10.0.0x1",
        "state enable",
        "state enabled",
        "state Disabled",
        "Create object",
        "Delete object",
        "color Green",
        "color green.",
    ]
    log("MATCH original Ejes rules, first match wins, no auto-fix, no extra boundaries")
    match_results = {}
    for sample in samples:
        spans = apply_original(sample, ejes)
        match_results[sample] = spans
        shown = ", ".join(f"{s.get('text')!r}#{s.get('n')}" for s in spans) or "(none)"
        log(f"  {sample!r} -> {shown}")

    # Explicit original-rule observations
    inactive = apply_original("Inactive", ejes)
    active_inside = any(s.get("text", "").lower() == "active" for s in inactive)
    log(("FAIL" if active_inside else "PASS") + f"  original-ejes-inactive-substring: Inactive matches={inactive}")
    enabled = apply_original("enabled", ejes)
    log(f"INFO  original-ejes-enabled: {enabled}")
    weird_ip = apply_original("10.0.0x1", ejes)
    log(f"INFO  original-ejes-unescaped-dot-ip: {weird_ip}")

    report["ejes_match_samples"] = match_results
    report["notes"].append("RGB vs BGR and index-to-palette mapping were not confirmed against real Xshell output.")
    report["notes"].append("Original files were not modified.")

    with open(os.path.join(OUT, "xshell-analysis.json"), "w", encoding="utf-8") as fh:
        json.dump(report, fh, ensure_ascii=False, indent=2)
    with open(os.path.join(OUT, "xshell-analysis.txt"), "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines) + "\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
