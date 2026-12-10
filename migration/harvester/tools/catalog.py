"""Build the baseline catalogue from production profiles and reviewed route metadata."""
import argparse
import ast
import io
import json
import re
import zipfile
from pathlib import Path

from reference_repo import KIT, REFERENCE, ReferenceError, git_output, verified_project

FIELDS = {
    "id", "name", "type", "domains", "paths", "code", "recognition", "mechanism",
    "order", "filtering", "normalization", "fallbacks", "authentication",
    "dependencies", "limitations", "tests", "fixtures", "reference_commit",
    "python_verification", "csharp_status", "csharp_change", "parity_status",
    "parity_evidence", "complexity", "extractor",
}


def build(repo):
    from filedownload import config
    from filedownload.handlers import catalogue, input_galleries

    with zipfile.ZipFile(io.BytesIO(git_output(repo, "archive", "--format=zip", REFERENCE, "tests"))) as archive:
        tests = {
            name: archive.read(name).decode("utf-8-sig")
            for name in sorted(archive.namelist()) if re.fullmatch(r"tests/test_[^/]+\.py", name)
        }
    meta = json.loads((KIT / "catalog_routes.json").read_text(encoding="utf-8"))
    sources = []
    input_kinds = {(host, path): kind for host, path, _, kind in input_galleries.PROFILES}
    domains_in_tests = {
        file: set(re.findall(r"(?<=://)[\w.-]+", body.lower()))
        for file, body in tests.items()
    }

    def add(source_id, name, category, domains, paths, code, rule, mechanism,
            normalization, fallbacks, auth, dependencies, limits, extractor,
            order, filtering):
        candidates = [
            file for file, hosts in domains_in_tests.items()
            if hosts.intersection(set(domains) | {"www." + domain for domain in domains})
        ]
        fixtures = []
        fixture_sources = {
            "gallery.hyundai-electronics.sk": "fixtures/shopify.json",
            "gallery.shoptet.armodd.cz": "fixtures/shoptet.html",
            "gallery.samsung": "fixtures/scenarios.json",
            "eprel": "fixtures/scenarios.json",
            "http": "fixtures/scenarios.json",
            "gallery.estore.asus.com": "tests/fixtures/asus_estore_gallery.json",
            "gallery.liebherr": "tests/fixtures/liebherr_gallery.json",
        }
        if source_id in fixture_sources:
            fixtures.append(fixture_sources[source_id])
        sources.append(dict(
            id=source_id, name=name, type=category, domains=domains, paths=paths, code=code,
            recognition=rule, mechanism=mechanism, order=order, filtering=filtering,
            normalization=normalization, fallbacks=fallbacks, authentication=auth,
            dependencies=dependencies, limitations=limits, tests=candidates, fixtures=fixtures,
            reference_commit=REFERENCE,
            python_verification={"implementation": "present", "offline_test_candidates": bool(candidates),
                                 "live_verified_on": None},
            csharp_status="not_started", csharp_change=None, parity_status="unverified",
            parity_evidence=[], complexity="high" if fallbacks or auth != "public" else "medium",
            extractor=extractor,
        ))

    mechanisms = meta["mechanisms"]
    chrome_hosts = set(meta["chrome_hosts"])
    excluded = set(meta["no_generic_browser"])
    for host, pattern, label, route in catalogue.PROFILES:
        kind = input_kinds.get((host, pattern), route)
        suffix = meta["profile_ids"].get(label, kind)
        source_id = "gallery." + host if sum(row[0] == host for row in catalogue.PROFILES) == 1 else f"gallery.{host}.{suffix}"
        code = ["filedownload/handlers/catalogue.py::profile",
                "filedownload/handlers/catalogue.py::request_url",
                "filedownload/handlers/catalogue.py::extract_product_gallery_image_urls",
                "filedownload/services/product_galleries.py::ProductGalleriesService.download_catalogue_gallery"]
        if route == "input_gallery":
            code.append("filedownload/handlers/input_galleries.py::extract_gallery")
        elif route in meta["parser_modules"]:
            module, symbol = meta["parser_modules"][route]
            code.append(f"filedownload/handlers/{module}.py::{symbol}")
        fallbacks = []
        if host in chrome_hosts or route in {"drmax", "mironet", "sony", "input_gallery"}:
            fallbacks.append("Optional Chrome HTTP client for route-specific conditions")
        if route not in excluded:
            fallbacks.append("Optional Playwright on empty extraction except HTTP 404")
        fallbacks.extend(meta["fallbacks"].get(host, []))
        dependencies = ["requests"]
        if any("Playwright" in item for item in fallbacks):
            dependencies.append("Playwright/Chromium")
        if any("Chrome HTTP" in item for item in fallbacks):
            dependencies.append("curl_cffi")
        mechanism, order, filtering, normalization = mechanisms.get(kind, mechanisms["default"])
        add(source_id, label, "gallery", [host], [pattern], code,
            "HTTP(S), lowercase hostname after stripping leading www.; re.fullmatch on path. First matching profile wins.",
            mechanism, meta["normalization"].get(host, normalization), fallbacks,
            "optional local cookies" if host == "bol.com" else "public",
            dependencies, meta["limitations"].get(host, ["Gallery availability depends on current site markup or API"]), kind, order, filtering)

    for entry in meta["routes"]:
        (source_id, label, category, hosts, paths, code, mechanism, order,
         filtering, normalization, fallbacks, auth, dependencies, limits, extractor) = entry
        if isinstance(hosts, str):
            hosts = sorted(getattr(config, hosts))
        if category == "gallery" and source_id.split(".")[-1] in meta["predicate_modules"]:
            module = source_id.split(".")[-1]
            code = [f"filedownload/handlers/{module}.py::{symbol}" for symbol in code]
        if source_id in {"gallery.shoptet", "gallery.remax"}:
            for host in sorted({value.removeprefix("www.") for value in hosts}):
                aliases = [value for value in hosts if value.removeprefix("www.") == host]
                add(f"{source_id}.{host}", f"{label} · {host}", category, aliases, paths, code,
                    "Host-specific branch of the referenced gallery predicate.",
                    mechanism, normalization, fallbacks, auth, dependencies, limits, extractor, order, filtering)
        else:
            add(source_id, label, category, hosts, paths, code,
                "See referenced route predicate for exact scheme, host, path and query conditions.",
                mechanism, normalization, fallbacks, auth, dependencies, limits, extractor, order, filtering)

    return {
        "schema_version": 1,
        "reference_repository": "Boomhomer/FileDownload",
        "reference_commit": REFERENCE,
        "counts": counts_for(sources),
        "sources": sources,
    }


def validate_code(data, repo):
    modules = {}
    for row in data["sources"]:
        for reference in row["code"]:
            name, symbol = reference.split("::", 1)
            if name not in modules:
                modules[name] = ast.parse((repo / name).read_text(encoding="utf-8-sig"))
            node = modules[name]
            for component in symbol.split("."):
                node = next((child for child in node.body if getattr(child, "name", None) == component), None)
                if node is None:
                    raise ValueError(f"{row['id']} references absent symbol {reference}")


def counts_for(sources):
    hosts = {domain.removeprefix("www.").split(":")[0] for source in sources
             for domain in source["domains"] if "*" not in domain}
    return {"sources": len(sources), "named_hosts": len(hosts)}


def validate(data):
    ids = set()
    if data["schema_version"] != 1 or data["reference_commit"] != REFERENCE:
        raise ValueError("Unsupported schema or incorrect reference")
    if data["counts"] != counts_for(data["sources"]):
        raise ValueError("Catalogue counts differ")
    for row in data["sources"]:
        source_id = row["id"]
        if set(row) != FIELDS or source_id in ids or not re.fullmatch(r"[a-z0-9][a-z0-9._-]+", source_id):
            raise ValueError(f"Bad or duplicate source entry: {source_id}")
        ids.add(source_id)
        for key in ("domains", "paths", "code", "fallbacks", "dependencies", "limitations",
                    "tests", "fixtures", "parity_evidence"):
            if not isinstance(row[key], list) or not all(isinstance(item, str) and item for item in row[key]):
                raise ValueError(f"Bad {key} in {source_id}")
        for key in ("name", "type", "recognition", "mechanism", "order", "filtering",
                    "normalization", "authentication", "csharp_status", "parity_status", "complexity", "extractor"):
            if not isinstance(row[key], str) or not row[key]:
                raise ValueError(f"Missing {key} in {source_id}")
        if row["reference_commit"] != data["reference_commit"] or not row["code"] or not row["paths"]:
            raise ValueError(f"Missing reference or source rules in {source_id}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, help="FileDownload checkout at the reference production snapshot")
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    destination = KIT / "source_catalog.json"
    if args.write and not args.repo:
        parser.error("--write requires --repo")
    if args.repo:
        try:
            with verified_project(args.repo) as repo:
                data = build(repo)
                validate(data)
                validate_code(data, repo)
        except ReferenceError as exc:
            parser.exit(1, f"Reference verification failed: {exc}\n")
        if args.write:
            destination.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
        elif json.loads(destination.read_text(encoding="utf-8")) != data:
            raise ValueError("Catalogue differs from the reference code/metadata")
    else:
        data = json.loads(destination.read_text(encoding="utf-8"))
        validate(data)
    print(data["counts"])


if __name__ == "__main__":
    main()
