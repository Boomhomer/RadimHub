"""Build, validate and export the portable Harvester Migration Kit."""
import argparse
import hashlib
import json
import re
import stat
import zipfile
from pathlib import Path, PurePosixPath

from catalog import validate
from reference_repo import KIT, REFERENCE, verify_metadata


FILES = frozenset({
    ".gitattributes", "README.md", "AUDIT.md", "ARCHITECTURE_MAPPING.md",
    "OUTPUT_CONTRACT.md", "TEST_COVERAGE.md", "MIGRATION_PLAN.md", "BENCHMARK.md",
    "REVIEW_FINDINGS.md",
    "benchmark_results.json", "source_catalog.json", "catalog_routes.json", "parity_rules.json",
    "fixtures/failures.txt", "fixtures/scenarios.json", "fixtures/shopify.json",
    "fixtures/shoptet.html", "fixtures/workbook.json", "fixtures/workbook.xlsx", "expected/reference.json",
    "tools/benchmark.py", "tools/catalog.py", "tools/kit.py", "tools/reference.py",
    "tools/reference_repo.py", "tools/test_reference_repo.py",
})
MANIFEST = "manifest.json"
LIMITATIONS = [
    "The inherited Python regression result includes one obsolete Samsung SK expectation (HV-R07).",
    "Portable references are synthetic and cover representative cases.",
    "Current external service behavior, credentials and browser deployment require separate qualification.",
    "The benchmark reports traced Python allocations, not native working set.",
]


def file_for(name):
    relative = PurePosixPath(name)
    if name not in FILES | {MANIFEST} or relative.as_posix() != name:
        raise ValueError(f"Unexpected package member: {name}")
    current = KIT
    for part in relative.parts:
        current /= part
        if current.is_symlink() or current.resolve() != current:
            raise ValueError(f"Package member resolves through a link: {name}")
    if not current.is_file():
        raise ValueError(f"Missing package member: {name}")
    return current


def read_json(name):
    return json.loads(file_for(name).read_text(encoding="utf-8"))


def manifest_data():
    file_for("source_catalog.json")
    file_for("expected/reference.json")
    metadata = verify_metadata(KIT, REFERENCE)
    catalogue = metadata["source_catalog.json"]
    validate(catalogue)
    for source in catalogue["sources"]:
        for fixture in source["fixtures"]:
            if fixture.startswith("fixtures/"):
                file_for(fixture)
    reference = metadata["expected/reference.json"]
    parity = read_json("parity_rules.json")
    benchmark = read_json("benchmark_results.json")
    if any(item["reference_commit"] != REFERENCE for item in (parity, benchmark)):
        raise ValueError("Reference commits disagree")
    case_ids = set()
    for case in reference["cases"]:
        key = case["id"]
        if key in case_ids or not re.fullmatch(r"[a-z0-9._-]+", key):
            raise ValueError(f"Bad or duplicate case ID: {key}")
        case_ids.add(key)
        if not case["input"].startswith("fixtures/") or not case["order"] or not isinstance(case["expected"], dict):
            raise ValueError(f"Bad reference case: {key}")
        file_for(case["input"])
        if "scenario" in case and case["scenario"] not in read_json(case["input"]):
            raise ValueError(f"Missing fixture scenario: {key}")
    rule_ids = set()
    for rule in parity["rules"]:
        key = rule["id"]
        if key in rule_ids or not set(rule["python_cases"]).issubset(case_ids):
            raise ValueError(f"Bad shared parity rule: {key}")
        rule_ids.add(key)

    files = []
    for name in sorted(FILES):
        member = file_for(name)
        files.append({"path": name, "sha256": hashlib.sha256(member.read_bytes()).hexdigest()})
    return {
        "format_version": 1,
        "reference_repository": "Boomhomer/FileDownload",
        "reference_commit": REFERENCE,
        "catalog_schema_version": catalogue["schema_version"],
        "counts": {**catalogue["counts"], "fixture_files": sum(name.startswith("fixtures/") for name in FILES),
                   "reference_cases": len(case_ids), "shared_rules": len(rule_ids)},
        "limitations": LIMITATIONS,
        "files": files,
    }


def export(path, data):
    if path == KIT or KIT in path.parents:
        raise ValueError("Write the ZIP outside the kit folder")
    members = {entry["path"]: file_for(entry["path"]).read_bytes() for entry in data["files"]}
    for entry in data["files"]:
        if hashlib.sha256(members[entry["path"]]).hexdigest() != entry["sha256"]:
            raise ValueError(f"Concurrent file modification: {entry['path']}")
    members[MANIFEST] = file_for(MANIFEST).read_bytes()
    if json.loads(members[MANIFEST]) != data:
        raise ValueError("Concurrent manifest modification")
    with zipfile.ZipFile(path, "x", compression=zipfile.ZIP_DEFLATED) as archive:
        for name, content in sorted(members.items()):
            info = zipfile.ZipInfo(name)
            info.create_system = 3
            info.external_attr = (stat.S_IFREG | 0o644) << 16
            archive.writestr(info, content, compress_type=zipfile.ZIP_DEFLATED)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=["validate", "refresh", "export"])
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if args.command == "export" and not args.output:
        parser.error("export requires --output")
    data = manifest_data()
    if args.command == "refresh":
        (KIT / MANIFEST).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n",
                                    encoding="utf-8", newline="\n")
    else:
        if read_json(MANIFEST) != data:
            raise ValueError("Manifest differs. Review changed files before running refresh.")
        if args.command == "export":
            export(args.output.resolve(), data)
    print(data["counts"])


if __name__ == "__main__":
    main()
