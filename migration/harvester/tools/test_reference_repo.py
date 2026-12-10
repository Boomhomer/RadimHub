"""Offline provenance and import tests using disposable synthetic Git repositories."""

import importlib
import json
import py_compile
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from reference_repo import KIT, REFERENCE, ReferenceError, git_output, verified_project


class ReferenceRepoTests(unittest.TestCase):
    def setUp(self):
        work = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        self.repo = work / "repo"
        self.repo.mkdir()
        self.git("init", "--quiet")
        self.git("config", "user.name", "Synthetic test")
        self.git("config", "user.email", "test@example.invalid")
        self.git("config", "core.autocrlf", "false")
        self.entry = self.repo / "image_fetcher_xlsx.py"
        self.entry.write_text("from filedownload import VALUE\n", encoding="utf-8")
        package = self.repo / "filedownload"
        package.mkdir()
        self.module = package / "__init__.py"
        self.module.write_text('VALUE = "reference"\n', encoding="utf-8")
        (self.repo / ".gitignore").write_text("ignored.py\n__pycache__/\n", encoding="utf-8")
        self.commit("Synthetic reference")
        self.reference = self.git("rev-parse", "HEAD").decode().strip()
        self.kit = work / "kit"
        (self.kit / "expected").mkdir(parents=True)
        for file in ("source_catalog.json", "expected/reference.json"):
            (self.kit / file).write_text(
                json.dumps({"reference_commit": self.reference}), encoding="utf-8",
            )

    def git(self, *args):
        return git_output(self.repo, *args)

    def commit(self, message):
        self.git("add", "-A")
        self.git("-c", "commit.gpgsign=false", "-c", "core.hooksPath=.git/no-hooks",
                 "commit", "--quiet", "-m", message)

    def project(self, repo=None, reference=None):
        return verified_project(repo or self.repo, self.kit, reference or self.reference)

    def test_reference_checkout(self):
        with self.project():
            module = importlib.import_module("image_fetcher_xlsx")
            self.assertEqual(module.VALUE, "reference")
            self.assertEqual(Path(module.__file__), self.entry)
        self.assertNotIn("image_fetcher_xlsx", sys.modules)

    def test_kit_and_test_commits_above_reference(self):
        kit_doc = self.repo / "migration" / "harvester" / "README.md"
        kit_doc.parent.mkdir(parents=True)
        kit_doc.write_text("Kit-only change", encoding="utf-8")
        self.commit("Kit above reference")
        with self.project():
            self.assertEqual(importlib.import_module("filedownload").VALUE, "reference")
        tests = self.repo / "tests"
        tests.mkdir()
        (tests / "test_new.py").write_text("# Synthetic test-only change\n", encoding="utf-8")
        self.commit("Test above reference")
        with self.project():
            self.assertEqual(importlib.import_module("filedownload").VALUE, "reference")

    def test_modified_production_file_even_if_git_ignores_stat_changes(self):
        self.git("update-index", "--assume-unchanged", "image_fetcher_xlsx.py")
        self.entry.write_text('raise RuntimeError("unverified source executed")\n', encoding="utf-8")
        with self.assertRaisesRegex(ReferenceError, r"working file differs.*image_fetcher_xlsx.py"):
            with self.project():
                importlib.import_module("image_fetcher_xlsx")

    def test_staged_production_change(self):
        self.module.write_text('VALUE = "staged"\n', encoding="utf-8")
        self.git("add", "filedownload/__init__.py")
        with self.assertRaisesRegex(ReferenceError, "Git index"):
            with self.project():
                self.fail("Reference guard admitted a staged change")

    def test_committed_change_even_if_index_is_back_at_reference(self):
        self.module.write_text('VALUE = "different commit"\n', encoding="utf-8")
        self.commit("Changed production")
        self.git("restore", "--source", self.reference, "--staged", "--worktree", "filedownload")
        with self.assertRaisesRegex(ReferenceError, "differs from reference in HEAD"):
            with self.project():
                self.fail("Reference guard admitted different committed content")

    def test_untracked_production_module(self):
        (self.module.parent / "extra.py").write_text("# untracked\n", encoding="utf-8")
        with self.assertRaisesRegex(ReferenceError, r"Unexpected production Python module: filedownload/extra.py"):
            with self.project():
                self.fail("Reference guard admitted an untracked module")

    def test_ignored_root_module(self):
        (self.repo / "ignored.py").write_text("# ignored\n", encoding="utf-8")
        with self.assertRaisesRegex(ReferenceError, "Unexpected production Python module: ignored.py"):
            with self.project():
                self.fail("Reference guard admitted an ignored module")

    def test_invalid_repo_and_nested_path(self):
        for path in (self.repo / "missing", self.module.parent):
            with self.subTest(path=path.name):
                with self.assertRaisesRegex(ReferenceError, r"Git working tree|reference Git working tree"):
                    with self.project(repo=path):
                        self.fail("Reference guard admitted an invalid repository path")

    def test_missing_reference_commit(self):
        other = self.repo.parent / "other-repo"
        other.mkdir()
        git_output(other, "init", "--quiet")
        with self.assertRaisesRegex(ReferenceError, "unavailable"):
            with self.project(repo=other):
                self.fail("Reference guard admitted a missing commit")

    def test_metadata_mismatch_in_each_document(self):
        for name in ("source_catalog.json", "expected/reference.json"):
            with self.subTest(name=name):
                doc = self.kit / name
                original = doc.read_bytes()
                doc.write_text('{"reference_commit": "different"}', encoding="utf-8")
                with self.assertRaisesRegex(ReferenceError, f"Reference commit mismatch in {name}"):
                    with self.project():
                        self.fail("Reference guard admitted mislabeled metadata")
                doc.write_bytes(original)

    def test_verified_sources_override_shadow_paths_and_skip_bytecode(self):
        foreign = self.repo.parent / "foreign"
        foreign.mkdir()
        (foreign / self.entry.name).write_text('raise RuntimeError("foreign module executed")', encoding="utf-8")
        (foreign / "filedownload.py").write_text('raise RuntimeError("foreign package executed")', encoding="utf-8")
        cache = Path(importlib.util.cache_from_source(str(self.module)))
        py_compile.compile(str(foreign / "filedownload.py"), cfile=str(cache), doraise=True,
                           invalidation_mode=py_compile.PycInvalidationMode.UNCHECKED_HASH)
        old_bytes = cache.read_bytes()
        with patch.object(sys, "path", [str(foreign), *sys.path]), self.project():
            self.assertEqual(importlib.import_module("image_fetcher_xlsx").VALUE, "reference")
            with self.assertRaisesRegex(ModuleNotFoundError, "absent from the verified reference"):
                importlib.import_module("filedownload.extra")
        self.assertEqual(cache.read_bytes(), old_bytes)

    def test_preloaded_module_is_rejected(self):
        with patch.dict(sys.modules, {"image_fetcher_xlsx": object()}):
            with self.assertRaisesRegex(ReferenceError, "imported before reference verification"):
                with self.project():
                    self.fail("Reference guard admitted a cached module")

    def test_rejected_commands_preserve_outputs_and_never_import_production(self):
        tools = self.kit / "tools"
        tools.mkdir()
        for name in ("reference.py", "benchmark.py", "catalog.py"):
            shutil.copyfile(KIT / "tools" / name, tools / name)
        shared = (KIT / "tools" / "reference_repo.py").read_text(encoding="utf-8")
        (tools / "reference_repo.py").write_text(shared.replace(REFERENCE, self.reference), encoding="utf-8")

        sentinel = self.repo.parent / "imported"
        self.entry.write_text(
            f"from pathlib import Path\nPath({str(sentinel)!r}).touch()\n", encoding="utf-8",
        )
        self.module.write_text(self.entry.read_text(encoding="utf-8"), encoding="utf-8")
        candidate = self.kit / "candidate.json"
        measurements = self.kit / "benchmark_results.json"
        for output in (candidate, measurements):
            output.write_bytes(b"existing reviewed output")
        catalogue = self.kit / "source_catalog.json"
        original_catalogue = catalogue.read_bytes()
        for tool, arguments in (
            ("reference.py", []),
            ("reference.py", ["--candidate", str(candidate)]),
            ("benchmark.py", ["--output", str(measurements)]),
            ("catalog.py", ["--write"]),
        ):
            with self.subTest(tool=tool, arguments=arguments):
                result = subprocess.run(
                    [sys.executable, "-E", "-s", str(tools / tool), "--repo", str(self.repo), *arguments],
                    cwd=self.kit, capture_output=True,
                )
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(b"Production working file differs from reference", result.stderr)
                self.assertFalse(sentinel.exists())
                self.assertEqual(candidate.read_bytes(), b"existing reviewed output")
                self.assertEqual(measurements.read_bytes(), b"existing reviewed output")
                self.assertEqual(catalogue.read_bytes(), original_catalogue)


if __name__ == "__main__":
    unittest.main()
