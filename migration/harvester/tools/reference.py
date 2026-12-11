"""Run offline Python reference cases against reviewed portable expectations."""
import argparse
import io
import json
import logging
import re
import socket
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import Mock, patch

from reference_repo import KIT, ReferenceError, verified_project

FIXTURES = KIT / "fixtures"
EXPECTED = KIT / "expected" / "reference.json"


def text(name):
    return (FIXTURES / name).read_text(encoding="utf-8")


def workbook(spec, path):
    from openpyxl import Workbook

    book = Workbook()
    sheet = book.active
    for row_number, row in enumerate(spec["rows"], 1):
        for column, value in enumerate(row, 1):
            cell = sheet.cell(row_number, column)
            if isinstance(value, dict):
                cell.value = value["label"]
                cell.hyperlink = value["target"]
            else:
                cell.value = value
    book.save(path)
    book.close()


def canonical_workbook(path):
    with tempfile.TemporaryDirectory() as work:
        source = Path(work) / "source.xlsx"
        workbook(json.loads(text("workbook.json")), source)
        with zipfile.ZipFile(source) as incoming, zipfile.ZipFile(
            path, "x", compression=zipfile.ZIP_DEFLATED,
        ) as outgoing:
            for name in sorted(incoming.namelist()):
                payload = incoming.read(name)
                if name == "docProps/core.xml":
                    payload = re.sub(rb"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z",
                                     b"2000-01-01T00:00:00Z", payload)
                info = zipfile.ZipInfo(name)
                info.create_system = 3
                outgoing.writestr(info, payload, compress_type=zipfile.ZIP_DEFLATED)


def png(spec):
    from PIL import Image, ImageDraw

    image = Image.new(spec["mode"], spec["size"])
    ImageDraw.Draw(image).rectangle(spec["rectangle"], fill=tuple(spec["color"]))
    buffer = io.BytesIO()
    image.save(buffer, format="PNG")
    return buffer.getvalue()


def observe(case, work):
    from filedownload.handlers import catalogue, samsung, shoptet
    from filedownload.models import DownloadResult
    from filedownload.xlsx_reader import XLSXReader
    from filedownload.failure_reader import FailureLogReader
    from filedownload.eprel import EPRELDownloader
    from filedownload.image_processor import ImageProcessor
    from image_fetcher_xlsx import DownloadManager, FileDownloader
    from PIL import Image

    key = case["id"]
    fixture = case["input"].split("/")[-1]
    scenario = json.loads(text(fixture))[case["scenario"]] if "scenario" in case else None
    if key == "input.xlsx":
        reader = XLSXReader()
        rows = reader.read_input_rows(str(FIXTURES / fixture))
        return {"rows": [[item, eprel, urls] for item, eprel, urls in rows],
                "warnings": reader.eprel_validation_errors}
    if key == "input.retry":
        reader = FailureLogReader()
        rows = reader.read([FIXTURES / fixture])
        return {"rows": [[item, eprel, urls] for item, eprel, urls in rows],
                "documents": [[item, eprel, sorted(kinds)] for (item, eprel), kinds in reader.document_types.items()]}
    if key == "routing.regions":
        return {"routes": ["samsung" if samsung.is_product_page_url(url) else
                           (catalogue.profile(url) or ("", None))[1] for url in scenario["urls"]]}
    if key == "gallery.shopify":
        url = case["page_url"]
        return {"request_url": catalogue.request_url(url),
                "images": catalogue.extract_product_gallery_image_urls(url, text(fixture))}
    if key == "gallery.shoptet":
        return {"images": shoptet.extract_product_gallery_image_urls(case["page_url"], text(fixture))}
    if key == "image.rgba":
        content, converted = ImageProcessor().process_image(png(scenario))
        with Image.open(io.BytesIO(content)) as result:
            return {"converted": converted, "size": list(result.size), "format": result.format,
                    "mode": result.mode, "center": list(result.getpixel((result.width // 2, result.height // 2)))}
    if key == "eprel.independent":
        session = Mock()
        session.get.side_effect = [response(scenario["label_status"]), response(
            scenario["fiche_status"], scenario["fiche"].encode(), "application/pdf")]
        service = EPRELDownloader(max_retries=1, session=session)
        results = service.download_documents(scenario["item"], scenario["id"], work / "labels", work / "fiches")
        return {"documents": [{"type": row.document_type, "success": row.success,
                               "name": Path(row.final_path).name, "error": row.error,
                               "attempts": row.attempts} for row in results],
                "published": relative_files(work)}
    if key == "dedup.key":
        manager = DownloadManager("synthetic.xlsx", str(work), str(work))
        return {"keys": [manager._url_dedup_key(url) for url in scenario["urls"]]}
    if key == "dedup.batch":
        from filedownload.logging_utils import logger

        filename = work / "synthetic.xlsx"
        workbook(scenario, filename)
        manager = DownloadManager(str(filename), str(work / "out"), str(work / "logs"))

        def download(url, out, stem, item):
            name = f"{stem}.pdf"
            (Path(out) / name).write_bytes(b"synthetic raw bytes")
            return DownloadResult(item, url, name, True, 19, 1)

        original_handlers = list(logger.handlers)
        try:
            with patch.object(FileDownloader, "download_with_retry", side_effect=download) as fetch, \
                    patch.object(manager, "_open_output_directory"), patch.object(manager, "_open_failure_log"):
                manager.run()
        finally:
            for handler in list(logger.handlers):
                if handler not in original_handlers:
                    logger.removeHandler(handler)
                    handler.close()
        return {"downloads": fetch.call_count, "published": relative_files(Path(manager.base_out_dir)),
                "rows": sorted([[r.item_id, r.final_name, r.attempts] for r in manager.results])}

    downloader = FileDownloader()
    if key == "gallery.partial":
        calls = []

        def download(url, out, stem, item):
            index = len(calls)
            calls.append([url, stem])
            success = index not in scenario["fail"]
            if success:
                (Path(out) / f"{stem}.jpg").write_bytes(b"synthetic stand-in")
            return DownloadResult(item, url, f"{stem}.jpg", success, 17 if success else 0, 1,
                                  None if success else "HTTP 503")

        with patch.object(downloader, "download_with_retry", side_effect=download):
            result = downloader.product_galleries._download_product_gallery_images(
                "Synthetic", scenario["url"], scenario["assets"], str(work), "ITEM_1", "ITEM")
        return {"calls": calls, "success": result.success, "name": result.final_name,
                "attempts": result.attempts, "error": result.error, "published": relative_files(work)}
    if key == "http.retry":
        responses = [response(status, scenario["body"].encode(), "application/pdf") for status in scenario["status"]]
        for item in responses:
            item.url = scenario["url"]
        with patch.object(downloader, "_warm_host"), patch.object(
            downloader.session, "get", side_effect=responses,
        ), patch("image_fetcher_xlsx.time.sleep") as sleep:
            result = downloader.download_with_retry(scenario["url"], str(work), "Item", "Item")
        return {"success": result.success, "attempts": result.attempts, "name": result.final_name,
                "delay_seconds": [call.args[0] for call in sleep.call_args_list],
                "published": relative_files(work), "body": (work / result.final_name).read_text()}
    if key == "http.limit":
        with patch("image_fetcher_xlsx.MAX_BYTES", scenario["limit"]):
            try:
                downloader._read_response_bytes(response(200, scenario["body"].encode()))
            except ValueError as exc:
                return {"exception": type(exc).__name__, "message": str(exc)}
        return {"exception": None}
    if key == "archive.zip":
        archive = work / "synthetic.zip"
        with zipfile.ZipFile(archive, "w") as stream:
            for name, content in scenario["files"].items():
                stream.writestr(name, content)
        extracted = work / "extracted"
        count, _ = downloader._extract_zip_to_dir(str(archive), str(extracted), strip_common_root=True)
        return {"count": count, "files": {name: (extracted / name).read_text() for name in relative_files(extracted)}}
    if key == "archive.parent_component":
        archive = work / "synthetic.zip"
        with zipfile.ZipFile(archive, "w") as stream:
            stream.writestr(scenario["name"], "synthetic")
        extracted = work / "extracted"
        downloader._extract_zip_to_dir(str(archive), str(extracted))
        return {"published": relative_files(work)}
    if key == "path.names":
        name = "/".join(scenario["components"])
        destination = downloader._build_safe_drive_file_path(str(work), name)
        return {"relative_path": Path(destination).relative_to(work).as_posix()}
    raise ValueError(f"No implementation for {key}")


def response(status, content=b"", content_type="application/octet-stream"):
    from requests import Response

    item = Response()
    item.status_code = status
    item.headers["Content-Type"] = content_type
    item._content = content
    item._content_consumed = True
    return item


def relative_files(path):
    return sorted(item.relative_to(path).as_posix() for item in path.rglob("*") if item.is_file())


def deny_network(*args, **kwargs):
    raise AssertionError("Offline reference case attempted network access")


def run_case(case):
    from image_fetcher_xlsx import FileDownloader

    guard = Mock(side_effect=deny_network)
    with tempfile.TemporaryDirectory() as work, patch.object(FileDownloader, "_load_cookies"), \
            patch.object(socket.socket, "connect", guard), \
            patch.object(socket.socket, "connect_ex", guard), \
            patch.object(socket, "getaddrinfo", guard):
        observed = observe(case, Path(work))
    guard.assert_not_called()
    return observed


def run_reference(candidate):
    data = json.loads(EXPECTED.read_text(encoding="utf-8"))
    logging.disable(logging.CRITICAL)
    if candidate:
        for case in data["cases"]:
            case["expected"] = run_case(case)
        candidate.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
        return
    suite = unittest.TestSuite()
    for case in data["cases"]:
        def compare(current=case):
            actual = run_case(current)
            unittest.TestCase().assertEqual(current["expected"], actual)

        suite.addTest(unittest.FunctionTestCase(compare, description=case["id"]))
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    if not result.wasSuccessful():
        raise SystemExit(1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=KIT.parents[1])
    outputs = parser.add_mutually_exclusive_group()
    outputs.add_argument("--candidate", type=Path, help="Write observed output for review")
    outputs.add_argument("--workbook-output", type=Path, help="Create synthetic XLSX from its JSON fixture")
    args = parser.parse_args()
    if args.workbook_output:
        canonical_workbook(args.workbook_output)
        return
    if args.candidate and args.candidate.resolve() == EXPECTED.resolve():
        parser.error("Candidate must be separate from reviewed expectations")
    try:
        with verified_project(args.repo):
            run_reference(args.candidate)
    except ReferenceError as exc:
        parser.exit(1, f"Reference verification failed: {exc}\n")


if __name__ == "__main__":
    main()
