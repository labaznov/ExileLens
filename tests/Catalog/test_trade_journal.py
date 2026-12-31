"""P8 §§8–9. Exercise the four utility entry points without network access."""
from contextlib import redirect_stdout
from http.client import HTTPMessage
import io
import msvcrt
import os
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch
import urllib.error
import urllib.request
from urllib.response import addinfourl

from tools import catalog_update as catalog
from tools import tablet_mods, waystone_mods


class Site:
    """A synthetic HTTP response below urllib's redirect handling."""

    def __init__(self, folder, status=200, target="https://example.invalid/redirect"):
        self.path = folder / "trade-requests.log"
        self.status = status
        self.target = target
        self.calls = []
        self.before = []

    def open(self, request):
        self.calls.append(request.full_url)
        self.before.append(self.path.read_text().splitlines() if self.path.is_file() else [])
        headers = HTTPMessage()
        if self.status == 302:
            headers["Location"] = self.target
        response = addinfourl(io.BytesIO(b'{"result":[]}'), headers, request.full_url, self.status)
        response.msg = "synthetic"
        return response


class JournalTests(unittest.TestCase):
    """Check only the metadata that may cross the journal boundary."""

    def test_p9_static_values_keep_structure_without_identifiers(self):
        from tools import trade_journal
        data = b'{"result":[{"id":"PRIVATE","entries":[' + b'{"name":"SECRET"},' * 500 + b'{}]}]}'
        line = trade_journal.preview(data)
        self.assertIn('truncated=true response={"result":[', line)
        self.assertNotRegex(line, "PRIVATE|SECRET")
        self.assertLessEqual(len(line.split("response=")[1].encode()), 1024)

    def test_p9_error_message_and_original_response_survive(self):
        body = b'{"error":{"code":2,"message":"Query is too complex. Try again."}}'
        with tempfile.TemporaryDirectory() as root:
            response = urllib.error.HTTPError("https://example.invalid", 400, "bad", HTTPMessage(), io.BytesIO(body))
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=response),
                self.assertRaises(urllib.error.HTTPError) as caught,
            ):
                waystone_mods.trade_ids(None)
            self.assertEqual(caught.exception.read(), body)
            lines = (Path(root) / "trade-requests.log").read_text(encoding="utf-8").splitlines()
            self.assertEqual(len(lines), 2)
            self.assertTrue(lines[1].endswith("response=" + body.decode()))

    def test_p9_long_error_is_bounded_and_masks_private_values(self):
        body = ('{"error":{"code":2,"message":"Bad Sample#71 https://private.test/?token=secret Authorization: Bearer marker ' +
                "я" * 2500 + '"}}').encode()
        with tempfile.TemporaryDirectory() as root:
            response = urllib.error.HTTPError("https://example.invalid", 400, "bad", HTTPMessage(), io.BytesIO(body))
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=response),
                self.assertRaises(urllib.error.HTTPError) as caught,
            ):
                waystone_mods.trade_ids(None)
            self.assertEqual(caught.exception.read(), body)
            line = (Path(root) / "trade-requests.log").read_text(encoding="utf-8").splitlines()[-1]
            self.assertIn("truncated=true response=", line)
            self.assertIn("яя", line)
            self.assertNotRegex(line, "private|Sample|secret|marker|�")
            self.assertLessEqual(len(line.split("response=")[1].encode()), 1024)

    def test_all_four_entries_record_before_http(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root)
            site = Site(folder)
            existing = folder / "existing"
            (existing / "images").mkdir(parents=True)
            (existing / "catalog.json").write_text('{"items":[]}', encoding="utf-8")
            (existing / "recognition-model.json").write_text("{}", encoding="utf-8")
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
                patch.dict(sys.modules, {"PIL": SimpleNamespace(Image=None)}),
                patch.object(sys, "argv", ["catalog_add_game", "--existing", str(existing),
                                            "--out", str(folder / "output"), "--cache", str(folder / "other")]),
                redirect_stdout(io.StringIO()),
            ):
                from tools import catalog_add_game
                catalog.collect(catalog.Fetcher(str(folder / "cache"), False), [], lambda _: None)
                with patch.object(catalog_add_game, "game_uniques", return_value={}):
                    catalog_add_game.main()
                waystone_mods.trade_ids(None)
                tablet_mods.trade_index(None)
            self.assertEqual(len(site.calls), 4)
            self.assertEqual([len(lines) for lines in site.before], [1, 3, 5, 7])
            lines = site.path.read_text().splitlines()
            self.assertEqual(len(lines), 8)
            for index, source in enumerate(("Catalog", "Catalog", "Mods", "Mods")):
                start, finish = lines[2 * index:2 * index + 2]
                step = "Static" if source == "Catalog" else "Stats"
                expected = rf"\d{{4}}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{{7}}Z session=[a-f0-9]{{32}} id=\d+"
                self.assertRegex(start, rf"^{expected} event=start source={source} step={step} attempt=1$")
                self.assertRegex(finish, rf"^{expected} event=finish source={source} step={step} attempt=1 status=200 elapsed_ms=\d+(?:\.\d+)?"+r' response=\{"result":\[\]\}$')
                self.assertEqual(start.split()[1:3], finish.split()[1:3])

    def test_locked_journal_stops_before_transport(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root)
            site = Site(folder)
            site.path.mkdir()
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
            ):
                with self.assertRaisesRegex(OSError, "Trade.*journal"):
                    waystone_mods.trade_ids(None)
            self.assertEqual(site.calls, [])

    def test_redirect_is_one_recorded_attempt(self):
        with tempfile.TemporaryDirectory() as root:
            site = Site(Path(root), 302)
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
            ):
                with self.assertRaises(urllib.error.HTTPError) as error:
                    tablet_mods.trade_index(None)
            self.assertEqual(error.exception.code, 302)
            self.assertEqual(len(site.calls), 1)
            self.assertIn("status=302", site.path.read_text())

    def test_cached_data_and_other_sources_need_no_journal(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root)
            site = Site(folder)
            stats = folder / "stats.json"
            stats.write_text('{"result":[]}')
            fetcher = catalog.Fetcher(root, False)
            (folder / "json" / "data.json").write_text('{"result":[]}')
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
            ):
                waystone_mods.trade_ids(stats)
                tablet_mods.trade_index(stats)
                fetcher.json(catalog.STATIC, "data")
                fetcher.json(catalog.NINJA, "other")
            self.assertEqual(site.calls, [catalog.NINJA])
            self.assertFalse(site.path.exists())

    def test_default_folder_and_rotation(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root) / "poe2pricer"
            folder.mkdir()
            site = Site(folder)
            previous = folder / "trade-requests.previous.log"
            previous.write_bytes(b"old")
            site.path.write_bytes(b"x" * 524288)
            with (
                patch.dict(os.environ, {"LOCALAPPDATA": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
            ):
                waystone_mods.trade_ids(None)
            self.assertEqual(previous.stat().st_size, 524288)
            self.assertLessEqual(site.path.stat().st_size, 524288)
            self.assertEqual(len(site.before[0]), 1)
            self.assertEqual({file.name for file in folder.iterdir()},
                             {"trade-requests.log", "trade-requests.previous.log", "trade-requests.lock"})

    def test_transport_failure_and_cancellation_have_distinct_statuses(self):
        for fault, status in ((TimeoutError("secret"), -2), (KeyboardInterrupt(), -1)):
            with (
                tempfile.TemporaryDirectory() as root,
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=fault),
                patch.object(urllib.request, "_opener", None),
            ):
                with self.assertRaises(type(fault)):
                    waystone_mods.trade_ids(None)
                log = (Path(root) / "trade-requests.log").read_text()
                self.assertIn(f"status={status}", log)
                self.assertNotIn("secret", log)

    def test_lock_on_first_byte_prevents_start(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root)
            site = Site(folder)
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
                (folder / "trade-requests.lock").open("a+b") as lock,
            ):
                lock.seek(0)
                msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
                try:
                    with self.assertRaisesRegex(OSError, "Trade.*journal"):
                        catalog.Fetcher(root, False).json(catalog.STATIC, "test")
                finally:
                    lock.seek(0)
                    msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)
                self.assertEqual(site.calls, [])
                self.assertFalse(site.path.exists())

    def test_finish_failure_does_not_repeat_the_request(self):
        with tempfile.TemporaryDirectory() as root:
            site = Site(Path(root))

            def respond(request):
                response = site.open(request)
                site.path.rename(site.path.with_suffix(".saved"))
                site.path.mkdir()
                return response

            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=respond),
                patch.object(urllib.request, "_opener", None),
            ):
                self.assertEqual(waystone_mods.trade_ids(None), {})
            self.assertEqual(len(site.calls), 1)
            self.assertIn("event=start", site.path.with_suffix(".saved").read_text())

    def test_external_redirect_cannot_bypass_the_trade_journal(self):
        with tempfile.TemporaryDirectory() as root:
            site = Site(Path(root), 302, catalog.STATIC)
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
            ):
                with self.assertRaises(urllib.error.HTTPError):
                    catalog.Fetcher(root, False).json(catalog.NINJA, "other")
            self.assertEqual(site.calls, [catalog.NINJA])
            self.assertFalse(site.path.exists())

    def test_rate_limit_is_recorded_once_without_retry(self):
        with tempfile.TemporaryDirectory() as root:
            site = Site(Path(root), 429)
            with (
                patch.dict(os.environ, {"POE2PRICER_FOLDER": root}, clear=True),
                patch.object(urllib.request.HTTPSHandler, "https_open", side_effect=site.open),
                patch.object(urllib.request, "_opener", None),
            ):
                with self.assertRaises(urllib.error.HTTPError) as error:
                    catalog.Fetcher(root, False).json(catalog.STATIC, "test")
            self.assertEqual(error.exception.code, 429)
            self.assertEqual(len(site.calls), 1)
            self.assertIn("status=429", site.path.read_text())
