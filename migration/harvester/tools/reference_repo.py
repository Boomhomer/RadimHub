"""Verify the reference checkout and import only the verified project sources."""

import hashlib
import importlib.abc
import importlib.machinery
import importlib.util
import json
import os
import subprocess
import sys
from contextlib import contextmanager
from pathlib import Path, PurePosixPath

KIT = Path(__file__).resolve().parents[1]
REFERENCE = "f23e2f1e6ee7dd28963e20384fda2a238d32b7ce"
ENTRY = "image_fetcher_xlsx"
PACKAGE = "filedownload"
SCOPES = (f"{ENTRY}.py", PACKAGE, ":(top,glob)*.py")
SUFFIXES = tuple(importlib.machinery.all_suffixes()) + (".pyw", ".pyd", ".so")


class ReferenceError(ValueError):
    """The migration tool cannot establish reference provenance."""


def git_output(repo, *args):
    env = {key: value for key, value in os.environ.items() if not key.startswith("GIT_")}
    env["GIT_NO_REPLACE_OBJECTS"] = "1"
    return subprocess.run(
        ["git", "-C", str(repo), *args], env=env, capture_output=True, check=True,
    ).stdout


def verify_metadata(kit, reference):
    data = {}
    for member in ("source_catalog.json", "expected/reference.json"):
        try:
            document = json.loads((kit / member).read_text(encoding="utf-8"))
        except (OSError, ValueError) as exc:
            raise ReferenceError(f"Cannot read reference metadata in {member}: {exc}") from exc
        if not isinstance(document, dict) or document.get("reference_commit") != reference:
            raise ReferenceError(f"Reference commit mismatch in {member}; expected {reference}.")
        data[member] = document
    return data


def git_records(raw):
    for record in raw.decode("utf-8").split("\0"):
        if record:
            info, name = record.split("\t", 1)
            yield name, info.split()


def production_tree(repo, revision):
    return {
        name: (mode, oid)
        for name, (mode, _, oid) in git_records(git_output(repo, "ls-tree", "-r", "-z", revision))
        if name.startswith(f"{PACKAGE}/") or ("/" not in name and name.endswith(".py"))
    }


def checkout_sources(repo, reference):
    try:
        top = Path(os.fsdecode(git_output(repo, "rev-parse", "--show-toplevel").rstrip(b"\r\n")))
        if top.resolve() != repo:
            raise ReferenceError("Specify the root of the reference Git working tree.")
    except (OSError, subprocess.CalledProcessError) as exc:
        raise ReferenceError("Reference repository path is not a Git working tree root.") from exc

    try:
        kind = git_output(repo, "cat-file", "-t", reference).strip()
    except subprocess.CalledProcessError as exc:
        raise ReferenceError(f"Reference commit {reference} is unavailable in this repository.") from exc
    if kind != b"commit":
        raise ReferenceError(f"Reference object {reference} is not a Git commit.")

    expected = production_tree(repo, reference)
    if not {f"{ENTRY}.py", f"{PACKAGE}/__init__.py"} <= expected.keys():
        raise ReferenceError("Reference commit lacks the FileDownload entry point or package.")
    committed = production_tree(repo, "HEAD")
    for name in sorted(expected.keys() | committed.keys()):
        if expected.get(name) != committed.get(name):
            raise ReferenceError(f"Production path differs from reference in HEAD: {name}")
    index = {}
    for name, (mode, oid, stage) in git_records(git_output(repo, "ls-files", "--stage", "-z", "--", *SCOPES)):
        if stage != "0":
            raise ReferenceError(f"Unmerged production path: {name}")
        index[name] = (mode, oid)
    for name in sorted(expected.keys() | index.keys()):
        if expected.get(name) != index.get(name):
            raise ReferenceError(f"Production path differs from reference in the Git index: {name}")

    def check_member(path):
        name = path.relative_to(repo).as_posix()
        if path.is_file() and path.name.lower().endswith(SUFFIXES) and name not in expected:
            raise ReferenceError(f"Unexpected production Python module: {name}")

    for path in repo.iterdir():
        if path.name.casefold() == ENTRY and path.is_dir():
            raise ReferenceError(f"Unexpected production Python package: {path.name}")
        check_member(path)
    package = repo / PACKAGE
    if package.resolve() != package:
        raise ReferenceError(f"Redirected production directory: {PACKAGE}")
    for folder, dirs, files in os.walk(package):
        parent = Path(folder)
        for directory in dirs:
            path = parent / directory
            if path.resolve() != path:
                raise ReferenceError(f"Redirected production directory: {path.relative_to(repo).as_posix()}")
        if "__pycache__" in dirs:
            dirs.remove("__pycache__")
        for file in files:
            check_member(parent / file)

    object_format = git_output(repo, "rev-parse", "--show-object-format").decode().strip()
    sources = {}
    for name, (mode, oid) in expected.items():
        path = repo / name
        if mode not in {"100644", "100755"} or path.resolve() != path or not path.is_file():
            raise ReferenceError(f"Missing, redirected or unsupported production path: {name}")
        content = path.read_bytes()
        variants = (content, content.replace(b"\r\n", b"\n")) if path.suffix == ".py" else (content,)
        if not any(hashlib.new(object_format, f"blob {len(value)}\0".encode() + value).hexdigest() == oid
                   for value in variants):
            raise ReferenceError(f"Production working file differs from reference: {name}")
        if path.suffix == ".py":
            parts = PurePosixPath(name).with_suffix("").parts
            package_init = parts[-1] == "__init__"
            module = ".".join(parts[:-1] if package_init else parts)
            sources[module] = (path, content, package_init)
    return sources


def is_project(name):
    return name in {ENTRY, PACKAGE} or name.startswith((f"{ENTRY}.", f"{PACKAGE}."))


class VerifiedSourceLoader(importlib.machinery.SourceFileLoader):
    def __init__(self, module, path, source):
        super().__init__(module, str(path))
        self.source = source

    def get_code(self, fullname):
        return self.source_to_code(self.source, self.path)


class VerifiedProjectFinder(importlib.abc.MetaPathFinder):
    def __init__(self, sources):
        self.sources = sources

    def find_spec(self, fullname, path=None, target=None):
        if not is_project(fullname):
            return None
        if fullname not in self.sources:
            raise ModuleNotFoundError(f"Project module is absent from the verified reference: {fullname}", name=fullname)
        source_path, content, package_init = self.sources[fullname]
        loader = VerifiedSourceLoader(fullname, source_path, content)
        locations = [str(source_path.parent)] if package_init else None
        return importlib.util.spec_from_file_location(
            fullname, source_path, loader=loader, submodule_search_locations=locations,
        )


@contextmanager
def verified_project(repo, kit=KIT, reference=REFERENCE):
    """Check all production bytes before admitting imports under project names."""
    repo = repo.resolve()
    verify_metadata(kit, reference)
    try:
        sources = checkout_sources(repo, reference)
    except (OSError, subprocess.CalledProcessError) as exc:
        raise ReferenceError(f"Cannot verify reference checkout: {exc}") from exc
    preloaded = sorted(name for name in sys.modules if is_project(name))
    if preloaded:
        raise ReferenceError(f"Project module was imported before reference verification: {preloaded[0]}")
    finder = VerifiedProjectFinder(sources)
    sys.meta_path.insert(0, finder)
    try:
        yield repo
    finally:
        sys.meta_path.remove(finder)
        for name in list(sys.modules):
            if is_project(name):
                del sys.modules[name]
