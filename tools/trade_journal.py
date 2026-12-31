"""Bounded Windows journal shared by the standalone Trade utilities and Exile Lens."""
from datetime import datetime, timezone
from itertools import count
import json
import msvcrt
import os
from pathlib import Path
import re
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid


LIMIT = 512 * 1024
SESSION = uuid.uuid4().hex
IDS = count(1)


def is_trade(url):
    host = urllib.parse.urlsplit(url).hostname or ""
    return host.rstrip(".") == "pathofexile.com" or host.rstrip(".").endswith(".pathofexile.com")


class Redirects(urllib.request.HTTPRedirectHandler):
    """Keep automatic redirects outside the Trade boundary."""

    def redirect_request(self, req, fp, code, msg, headers, newurl):
        if is_trade(req.full_url) or is_trade(newurl):
            return None
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def folder():
    override = os.environ.get("POE2PRICER_FOLDER")
    if override:
        return Path(override)
    local = os.environ.get("LOCALAPPDATA")
    if not local:
        raise OSError("LOCALAPPDATA is missing")
    return Path(local) / "poe2pricer"


def append(directory, line):
    directory.mkdir(parents=True, exist_ok=True)
    current = directory / "trade-requests.log"
    previous = directory / "trade-requests.previous.log"
    with (directory / "trade-requests.lock").open("a+b") as lock:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        try:
            if previous.exists() and previous.stat().st_size > LIMIT:
                previous.unlink()
            if current.exists():
                size = current.stat().st_size
                if size > LIMIT:
                    current.unlink()
                elif size + len(line) > LIMIT:
                    current.replace(previous)
            with current.open("ab") as stream:
                stream.write(line)
                stream.flush()
                os.fsync(stream.fileno())
        finally:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)


def record(directory, identifier, event, source, step, result=""):
    stamp = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%f0Z")
    line = (f"{stamp} session={SESSION} id={identifier} event={event} "
            f"source={source} step={step} attempt=1{result}\n")
    append(directory, line.encode("utf-8"))


def clean(text):
    line = re.sub(r"[\x00-\x1f\x7f-\x9f\u2028\u2029]+", " ", text)
    return re.sub(r"""(?i)https?://\S+|\S+@\S+|\S+#\d+|(?:authorization|cookie)\s*[:=]\s*(?:bearer\s+|basic\s+)?\S+|(?:bearer|poesessid|token|secret|password|(?:api[_-]?)?key)\b[\s:="']+\S+|[a-z0-9._-]{32,}""",
                  "[redacted]", line)


def catalogue(text):
    """Keep punctuation and known field names even when the last value is incomplete."""
    decoder = json.JSONDecoder()
    parts = []
    offset = 0
    while offset < len(text):
        symbol = text[offset]
        if symbol in "{}:,[]":
            parts.append(symbol)
            offset += 1
        elif symbol.isspace():
            offset += 1
        else:
            try:
                value, offset = decoder.raw_decode(text, offset)
            except ValueError:
                break
            known = value in ("result", "entries", "label", "id", "text", "type", "name", "flags")
            parts.append(json.dumps(value) if known and text[offset:].lstrip().startswith(":") else '"*"')
    return "".join(parts)


def preview(data):
    if data is None:
        return " response=<unavailable>"
    if not data:
        return " response=<empty>"
    text = data[:4096].decode("utf-8", errors="ignore").lstrip()
    if text.startswith(("{", "[")):
        try:
            value = json.loads(text)
            error = value.get("error") if isinstance(value, dict) else None
            if isinstance(error, dict) and isinstance(error.get("message"), str):
                code = error.get("code")
                value = {"error": {"code": code if type(code) is int else None, "message": clean(error["message"])}}
            elif isinstance(value, dict) and isinstance(value.get("result"), list):
                value = {"result": ["*"] * len(value["result"])}
            else:
                return " response=<redacted>"
            text = json.dumps(value, ensure_ascii=False, separators=(",", ":"))
        except (ValueError, RecursionError):
            part = re.match(r'^\{\s*"error"\s*:\s*\{\s*"code"\s*:\s*(-?\d+)\s*,\s*"message"\s*:\s*"([^"\\]*)$', text)
            if part:
                text = '{"error":{"code":' + part[1] + ',"message":"' + clean(part[2])
            elif len(data) > 1024:
                text = catalogue(text)
            else:
                return " response=<unreadable>"
    else:
        text = clean(text)
    encoded = text.encode("utf-8", errors="replace")
    flag = " truncated=true" if max(len(data), len(encoded)) > 1024 else ""
    return flag + " response=" + encoded[:1024].decode("utf-8", errors="ignore")


def peek(error):
    """Keep the original HTTPError readable for the caller."""
    try:
        stream = error.fp
        if stream.seekable():
            offset = stream.tell()
            try:
                return stream.read(4097)
            finally:
                stream.seek(offset)
        if error.code != 429:
            return stream.peek(4097)[:4097]
    except (OSError, ValueError, AttributeError, NotImplementedError):
        return None


def read(request, source, step, timeout=60):
    opener = urllib.request.build_opener(Redirects())
    identifier = next(IDS)
    try:
        directory = folder()
        record(directory, identifier, "start", source, step)
    except OSError as error:
        raise OSError("Trade request blocked: cannot write the journal") from error

    started = time.monotonic_ns()
    status = -2
    data = None
    try:
        with opener.open(request, timeout=timeout) as response:
            data = response.read()
            status = response.status
            return data
    except urllib.error.HTTPError as error:
        status = error.code
        data = peek(error)
        raise
    except KeyboardInterrupt:
        status = -1
        raise
    finally:
        elapsed = (time.monotonic_ns() - started) // 1_000_000
        try:
            detail = preview(data) if status > 0 else ""
            record(directory, identifier, "finish", source, step, f" status={status} elapsed_ms={elapsed}" + detail)
        except OSError:
            # The confirmed start remains authoritative. Never repeat the request.
            pass
