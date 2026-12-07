"""A small local web page for confirming scout results. Nothing leaves your machine."""

from __future__ import annotations

import hashlib
import json
import subprocess
import threading
import urllib.parse
import webbrowser
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from .scout import submission

PAGE = Path(__file__).with_name("review.html")
CLIP_SECONDS = 6


class Store:
    def __init__(self, out: Path):
        self.out = out
        self.cache = out / ".cache"
        self.cache.mkdir(parents=True, exist_ok=True)
        self.lock = threading.Lock()

    def scouts(self) -> list[dict]:
        items = []
        for p in sorted(self.out.glob("*.scout.json")):
            data = json.loads(p.read_text())
            data["id"] = p.name.removesuffix(".scout.json")
            items.append(data)
        # Pending first, then by title.
        return sorted(items, key=lambda d: (d.get("status") != "pending", d.get("title", "").lower()))

    def get(self, movie_id: str) -> tuple[Path, dict]:
        if not movie_id.isdigit():
            raise KeyError(movie_id)
        path = self.out / f"{movie_id}.scout.json"
        return path, json.loads(path.read_text())

    def save(self, movie_id: str, credits_start, scenes: list[dict]) -> dict:
        with self.lock:
            path, scout = self.get(movie_id)
            sub = submission(scout, credits_start, scenes)
            (self.out / f"{movie_id}.submission.json").write_text(json.dumps(sub, indent=2) + "\n")
            scout.update(status="saved", reviewed={"creditsStartSec": sub.get("creditsStartSec"), "scenes": sub["scenes"]})
            path.write_text(json.dumps(scout, indent=2) + "\n")
            return sub

    def skip(self, movie_id: str) -> None:
        with self.lock:
            path, scout = self.get(movie_id)
            scout["status"] = "skipped"
            (self.out / f"{movie_id}.submission.json").unlink(missing_ok=True)
            path.write_text(json.dumps(scout, indent=2) + "\n")

    def media(self, movie_id: str, t: float, kind: str) -> Path:
        _, scout = self.get(movie_id)
        t = max(0.0, min(float(t), float(scout["runtimeSec"]) - 0.5))
        key = hashlib.sha1(f"{scout['file']}|{t:.1f}|{kind}".encode()).hexdigest()[:16]
        target = self.cache / f"{key}.{'jpg' if kind == 'frame' else 'mp4'}"
        if not target.exists():
            if kind == "frame":
                cmd = ["ffmpeg", "-v", "error", "-y", "-ss", f"{t:.2f}", "-i", scout["file"], "-frames:v", "1",
                       "-vf", "scale=320:-2,format=yuvj420p", "-q:v", "4", str(target)]
            else:
                start = max(0.0, t - CLIP_SECONDS / 2)
                cmd = ["ffmpeg", "-v", "error", "-y", "-ss", f"{start:.2f}", "-i", scout["file"], "-t", str(CLIP_SECONDS),
                       "-map", "0:v:0", "-map", "0:a:0?", "-vf", "scale=640:-2,format=yuv420p",
                       "-c:v", "libx264", "-preset", "veryfast", "-crf", "28", "-c:a", "aac", "-ac", "2",
                       "-movflags", "+faststart", str(target)]
            subprocess.run(cmd, check=True, timeout=120)
        return target


def handler(store: Store):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):  # quiet
            pass

        def send(self, status: int, body: bytes, content_type: str) -> None:
            self.send_response(status)
            self.send_header("Content-Type", content_type)
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store" if content_type.startswith(("application/json", "text/html")) else "max-age=86400")
            self.end_headers()
            self.wfile.write(body)

        def json(self, value, status: int = 200) -> None:
            self.send(status, json.dumps(value).encode(), "application/json")

        def do_GET(self):
            url = urllib.parse.urlparse(self.path)
            q = dict(urllib.parse.parse_qsl(url.query))
            try:
                if url.path == "/":
                    self.send(200, PAGE.read_bytes(), "text/html; charset=utf-8")
                elif url.path == "/api/movies":
                    self.json(store.scouts())
                elif url.path in ("/api/frame", "/api/clip"):
                    kind = "frame" if url.path == "/api/frame" else "clip"
                    path = store.media(q["id"], float(q["t"]), kind)
                    self.send(200, path.read_bytes(), "image/jpeg" if kind == "frame" else "video/mp4")
                else:
                    self.json({"error": "not found"}, HTTPStatus.NOT_FOUND)
            except (KeyError, ValueError, FileNotFoundError) as e:
                self.json({"error": str(e)}, HTTPStatus.BAD_REQUEST)
            except subprocess.SubprocessError as e:
                self.json({"error": f"ffmpeg failed: {e}"}, HTTPStatus.INTERNAL_SERVER_ERROR)

        def do_POST(self):
            url = urllib.parse.urlparse(self.path)
            try:
                body = json.loads(self.rfile.read(int(self.headers.get("Content-Length", 0))) or b"{}")
                if url.path == "/api/save":
                    self.json(store.save(str(body["id"]), body.get("creditsStartSec"), body.get("scenes", [])))
                elif url.path == "/api/skip":
                    store.skip(str(body["id"]))
                    self.json({"ok": True})
                else:
                    self.json({"error": "not found"}, HTTPStatus.NOT_FOUND)
            except (KeyError, ValueError, TypeError, FileNotFoundError) as e:
                self.json({"error": str(e)}, HTTPStatus.BAD_REQUEST)

    return Handler


def serve(out: Path, port: int, open_browser: bool = True) -> None:
    if not out.exists():
        raise SystemExit(f"{out} doesn't exist. Scan some movies first.")
    server = ThreadingHTTPServer(("127.0.0.1", port), handler(Store(out)))
    url = f"http://127.0.0.1:{port}/"
    print(f"Review page: {url}  (Ctrl+C to stop)")
    if open_browser:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
