#!/usr/bin/env python3
"""Compare real CLI output across implementations and an optional baseline.

Build tests/ParityDriver (C#) and sus_corpus_driver (C++) first. No third-party
Python packages are required. Input chart files are never modified.
"""
import argparse
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import re
import subprocess
import time

MODES = {
    "default": [], "mirror": ["--mirror"], "combo": ["--combo"],
    "mirror-combo": ["--mirror", "--combo"], "combo-count": ["--combo-count"],
    "no-pair": ["--no-pair"], "repository": ["--repository"],
    "combo16": ["--combo", "--combo-beat", "16"],
}
DIFFICULTIES = {"easy", "normal", "hard", "expert", "master", "append"}


def differences(a, b, path="$", fields=None, samples=None):
    if a == b:
        return
    if isinstance(a, dict) and isinstance(b, dict):
        for key in sorted(a.keys() | b.keys()):
            differences(a.get(key), b.get(key), path + "." + key, fields, samples)
        return
    if isinstance(a, list) and isinstance(b, list):
        if len(a) != len(b):
            differences(len(a), len(b), path + ".length", fields, samples)
        for index, (left, right) in enumerate(zip(a, b)):
            differences(left, right, f"{path}[{index}]", fields, samples)
        return
    fields[re.sub(r"\[\d+\]", "[]", path)] += 1
    if len(samples) < 8:
        samples.append({"field": path, "before": a, "after": b})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--scores", type=Path, required=True)
    parser.add_argument("--cpp", type=Path, required=True, help="sus_corpus_driver")
    parser.add_argument("--csharp", type=Path, required=True, help="ParityDriver.dll")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--baseline-cpp", type=Path)
    parser.add_argument("--baseline-csharp", type=Path)
    parser.add_argument("--wasm", type=Path, help="Optional browser sus_to_json_wasm.js (default/combo/count modes)")
    parser.add_argument("--masterdata", type=Path, help="Optional official musicDifficulties.json")
    parser.add_argument("--modes", default=",".join(MODES))
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    paths = sorted(p for p in args.scores.glob("*/*") if p.is_file()
                   and (p.name in DIFFICULTIES or p.suffix == ".txt" and p.stem in DIFFICULTIES))
    if not paths:
        parser.error("No chart files found")
    modes = args.modes.split(",")
    if any(mode not in MODES for mode in modes):
        parser.error("Unknown mode")
    cases = [(p.resolve(), mode) for mode in modes for p in paths]
    manifest = args.out / "manifest.tsv"
    manifest.write_text("".join("\t".join([str(p), *MODES[mode]]) + "\n" for p, mode in cases))
    (args.out / "sources.json").write_text(json.dumps([
        {"path": str(p), "sha256": hashlib.sha256(p.read_bytes()).hexdigest()} for p in paths
    ], indent=2))
    commands = {"csharp": [args.dotnet, str(args.csharp)], "cpp": [str(args.cpp)]}
    if args.wasm:
        if any(m not in ("default", "combo", "combo-count") for m in modes):
            parser.error("WASM ABI only exposes default/combo/combo-count")
        commands["wasm"] = ["node", str(Path(__file__).with_name("wasm_corpus_driver.mjs")), str(args.wasm)]
    if args.baseline_cpp and args.baseline_csharp:
        commands.update({"before_csharp": [args.dotnet, str(args.baseline_csharp)],
                         "before_cpp": [str(args.baseline_cpp)]})
    children = {name: subprocess.Popen([*cmd, str(manifest)], stdout=subprocess.PIPE,
                                       text=True, encoding="utf-8") for name, cmd in commands.items()}
    stats = defaultdict(Counter)
    fields = defaultdict(Counter)
    changes = []
    errors = []
    expected_counts = {(r["musicId"], r["musicDifficulty"]): r["totalNoteCount"]
                       for r in json.loads(args.masterdata.read_text())} if args.masterdata else {}
    official_mismatches = []
    official_checked = 0
    start = time.monotonic()
    try:
        for index, (path, mode) in enumerate(cases):
            outputs = {}
            raw = {}
            for name, child in children.items():
                line = child.stdout.readline()
                if not line:
                    raise RuntimeError(f"{name} exited before case {index}: {child.poll()}")
                status, _, payload = line.rstrip("\n").partition("\t")
                raw[name] = line
                if status != "OK":
                    outputs[name] = {"auditError": payload}
                    errors.append({"engine": name, "path": str(path), "mode": mode, "error": payload})
                else:
                    outputs[name] = json.loads(payload)
            stats[mode]["cases"] += 1
            comparisons = [("csharp_vs_cpp", "csharp", "cpp")]
            if "wasm" in outputs:
                comparisons.append(("csharp_vs_wasm", "csharp", "wasm"))
            if mode == "combo-count" and re.fullmatch(r"\d+_01", path.parent.name):
                expected = expected_counts.get((int(path.parent.name.split("_")[0]), path.stem))
                if expected is not None:
                    official_checked += 1
                    if outputs["csharp"] != expected:
                        official_mismatches.append({"chart": path.parent.name + "/" + path.name,
                                                    "expected": expected, "actual": outputs["csharp"]})
            if "before_cpp" in outputs:
                comparisons += [("baseline_csharp_vs_cpp", "before_csharp", "before_cpp"),
                                ("csharp_before_after", "before_csharp", "csharp"),
                                ("cpp_before_after", "before_cpp", "cpp")]
            for label, left, right in comparisons:
                equal = outputs[left] == outputs[right]
                stats[mode][label + ("_equal" if equal else "_different")] += 1
                if equal:
                    stats[mode][label + "_byte_equal"] += raw[left] == raw[right]
                    continue
                samples = []
                differences(outputs[left], outputs[right], fields=fields[mode + "/" + label], samples=samples)
                changes.append({"chart": path.parent.name + "/" + path.name,
                                "mode": mode, "comparison": label, "examples": samples})
                if label == "csharp_vs_cpp" and stats[mode][label + "_different"] <= 5:
                    for name in (left, right):
                        (args.out / f"mismatch-{index}-{name}.json").write_text(
                            json.dumps(outputs[name], ensure_ascii=False, indent=2))
            if (index + 1) % 1000 == 0:
                print(json.dumps({"done": index + 1, "total": len(cases), "mode": mode,
                                  "seconds": round(time.monotonic() - start, 1), "stats": stats[mode]}), flush=True)
        codes = {name: child.wait() for name, child in children.items()}
        report = {"chart_count": len(paths), "case_count": len(cases), "modes": modes,
                  "stats": stats, "changed_fields": fields, "changes": changes,
                  "errors": errors, "return_codes": codes, "seconds": time.monotonic() - start}
        report.update(official_combo_checked=official_checked, official_combo_mismatches=official_mismatches)
        (args.out / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2))
        print(json.dumps({"chart_count": len(paths), "case_count": len(cases), "stats": stats,
                          "error_count": len(errors), "seconds": round(report["seconds"], 1)}), flush=True)
        return int(any(s["csharp_vs_cpp_different"] or s["csharp_vs_wasm_different"] for s in stats.values())
                   or any(e["engine"] in ("csharp", "cpp", "wasm") for e in errors) or any(codes.values()))
    finally:
        for child in children.values():
            if child.poll() is None:
                child.terminate()
                child.wait()


if __name__ == "__main__":
    raise SystemExit(main())
