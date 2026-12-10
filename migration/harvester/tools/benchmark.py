"""Measure FileDownload with synthetic inputs and mocked transport."""
import argparse
import gc
import importlib.metadata
import json
import logging
import platform
import statistics
import tempfile
import time
import tracemalloc
from pathlib import Path
from unittest.mock import patch

from reference import png, response, workbook
from reference_repo import KIT, REFERENCE, ReferenceError, verified_project


def measure(action, repeats):
    elapsed = []
    units = action()
    for _ in range(repeats):
        gc.collect()
        started = time.perf_counter()
        if action() != units:
            raise RuntimeError("Workload result changed")
        elapsed.append(time.perf_counter() - started)
    gc.collect()
    tracemalloc.start()
    try:
        if action() != units:
            raise RuntimeError("Traced workload result changed")
        _, peak = tracemalloc.get_traced_memory()
    finally:
        tracemalloc.stop()
    return {"units": units, "seconds": [round(value, 6) for value in elapsed],
            "median_seconds": round(statistics.median(elapsed), 6),
            "peak_python_traced_bytes": peak}


def workload(root, nrows, delay, repeats):
    from filedownload.handlers import shoptet
    from filedownload.image_processor import ImageProcessor
    from filedownload.logging_utils import logger
    from filedownload.utils import is_probably_valid_url
    from filedownload.xlsx_reader import XLSXReader
    from image_fetcher_xlsx import DownloadManager, FileDownloader

    filename = root / "synthetic.xlsx"
    urls = [f"https://download.example/{i}.pdf" for i in range(nrows)]
    rows = [["ID", "EPREL", "URL 1", "URL 2"]]
    rows.extend([f"ID{i:06}", None, url, urls[i % 20]] for i, url in enumerate(urls))
    workbook({"rows": rows}, filename)
    graph = (KIT / "fixtures" / "shoptet.html").read_text(encoding="utf-8")
    page = "https://www.armodd.cz/example/"
    raw_image = png({"mode": "RGBA", "size": [1600, 1200], "rectangle": [50, 50, 1549, 1149],
                     "color": [29, 90, 150, 255]})
    process = ImageProcessor()
    manager = DownloadManager(str(filename), str(root / "out"), str(root / "logs"))
    batch_input = root / "batch.xlsx"
    batch_rows = [["ID", "EPREL", "URL"]]
    batch_rows.extend([f"ID{i:04}", None, urls[i % 128]] for i in range(160))
    workbook({"rows": batch_rows}, batch_input)

    def simulate(workers):
        current = DownloadManager(str(batch_input), str(root / "out"), str(root / "logs"), max_workers=workers)

        def get(url, *args, **kwargs):
            if delay:
                time.sleep(delay)
            reply = response(200, b"synthetic payload", "application/pdf")
            reply.url = url
            return reply

        handlers = list(logger.handlers)
        try:
            with patch.object(FileDownloader, "_load_cookies"), patch.object(FileDownloader, "_warm_host"), \
                    patch("requests.Session.get", new=lambda unused, url, *args, **kwargs: get(url)), \
                    patch.object(current, "_open_output_directory"), patch.object(current, "_open_failure_log"):
                current.run()
        finally:
            for handler in list(logger.handlers):
                if handler not in handlers:
                    logger.removeHandler(handler)
                    handler.close()
        if len(current.results) != 160 or not all(item.success for item in current.results):
            raise RuntimeError("Incomplete simulated batch")
        return len(current.results)

    cases = {
        "xlsx_rows": lambda: len(XLSXReader().read_input_rows(filename)),
        "urls_validated": lambda: sum(map(is_probably_valid_url, urls)),
        "unique_dedup_keys": lambda: len({manager._url_dedup_key(url) for url in urls + urls}),
        "gallery_images_extracted": lambda: sum(len(shoptet.extract_product_gallery_image_urls(page, graph))
                                               for _ in range(1000)),
        "images_converted": lambda: sum(process.process_image(raw_image)[1] for _ in range(16)),
        "batch_1_worker": lambda: simulate(1),
        "batch_5_workers": lambda: simulate(5),
    }
    return {key: measure(action, repeats) for key, action in cases.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=KIT.parents[1])
    parser.add_argument("--rows", type=int, default=10000)
    parser.add_argument("--delay-ms", type=float, default=5)
    parser.add_argument("--repeats", type=int, default=3)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if args.rows < 128 or args.repeats < 1 or args.delay_ms < 0:
        parser.error("Use --rows >= 128, --repeats >= 1 and --delay-ms >= 0")
    logging.disable(logging.CRITICAL)
    try:
        with verified_project(args.repo), tempfile.TemporaryDirectory() as work:
            result = {
                "reference_commit": REFERENCE,
                "python": platform.python_version(),
                "platform": platform.platform(),
                "packages": {name: importlib.metadata.version(name) for name in ("openpyxl", "Pillow", "requests")},
                "parameters": {"rows": args.rows, "mock_delay_ms": args.delay_ms, "repeats": args.repeats,
                               "gallery_passes": 1000, "image_passes": 16, "batch_rows": 160, "unique_batch_urls": 128},
                "measurements": workload(Path(work), args.rows, args.delay_ms / 1000, args.repeats),
            }
    except ReferenceError as exc:
        parser.exit(1, f"Reference verification failed: {exc}\n")
    output = json.dumps(result, indent=2) + "\n"
    if args.output:
        args.output.write_text(output, encoding="utf-8", newline="\n")
    else:
        print(output, end="")


if __name__ == "__main__":
    main()
