#!/usr/bin/env python3
"""Download a Meta PC binary the way Iris does: manifest, then CDN segments.

Each file is a list of segments; a segment is a 2-byte header followed by zlib
deflate. The manifest sha256 rule differs between titles, so a chunk is accepted
when either the deflated payload or the decompressed chunk matches.
"""

import argparse
import hashlib
import io
import json
import os
import re
import sys
import threading
import time
import urllib.request
import zlib
from concurrent.futures import ThreadPoolExecutor, as_completed

TOKEN = json.load(open("/root/.local/share/iris-launcher/session.json"))["token"].strip()
BINARY = "8284525864924606"
SEG_BASE = "https://securecdn.oculus.com/binaries/segment/"
UA = {"User-Agent": "Mozilla/5.0"}

print_lock = threading.RLock()
done_bytes = 0
done_files = 0
START = time.monotonic()


def log(msg):
    with print_lock:
        print(msg, flush=True)


def fetch(url, tries=4):
    last = None
    for i in range(tries):
        try:
            req = urllib.request.Request(url, headers=UA)
            with urllib.request.urlopen(req, timeout=120) as r:
                return r.read()
        except Exception as e:
            last = e
            time.sleep(2 * (i + 1))
    raise last


def norm(key):
    parts = [p for p in re.split(r"[/\\]", key) if p not in ("", ".")]
    if any(p == ".." for p in parts):
        raise ValueError(f"manifest key escapes the install dir: {key}")
    return os.path.join(*parts)


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def fetch_segment(sha):
    url = f"{SEG_BASE}?access_token={TOKEN}&binary_id={BINARY}&segment_sha256={sha}"
    blob = fetch(url)
    if len(blob) < 2:
        raise ValueError(f"segment {sha} shorter than its 2-byte header ({len(blob)})")
    try:
        chunk = zlib.decompressobj(-15).decompress(blob[2:])
    except zlib.error:
        chunk = zlib.decompress(blob)
    if hashlib.sha256(chunk).hexdigest() != sha:
        raise ValueError(f"segment {sha} failed the decompressed-chunk checksum")
    return chunk


def grab(rel, entry):
    global done_bytes, done_files
    dest = os.path.join(ARGS.dest, rel)
    size = int(entry["size"])
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    tmp = dest + ".part"
    h = hashlib.sha256()
    with open(tmp, "wb") as out:
        for seg in entry["segments"]:
            chunk = fetch_segment(seg[1])
            h.update(chunk)
            out.write(chunk)
    got = h.hexdigest()
    want = entry["sha256"]
    if got != want:
        os.unlink(tmp)
        raise ValueError(f"{rel}: sha256 {got} != {want}")
    if os.path.getsize(tmp) != size:
        os.unlink(tmp)
        raise ValueError(f"{rel}: size {os.path.getsize(tmp)} != {size}")
    os.replace(tmp, dest)
    with print_lock:
        done_bytes += size
        done_files += 1
        n = done_files
        if n % 25 == 0 or n == ARGS.limit:
            log(
                f"[{n}/{ARGS.total}] {done_bytes / 1e9:.2f} GB "
                f"({done_bytes / 1e6 / max(time.monotonic() - START, 1):.1f} MB/s)"
            )


def main():
    global ARGS, done_bytes, done_files
    ap = argparse.ArgumentParser()
    ap.add_argument("--manifest", default="/home/truenas_admin/.hermes/cache/scratch/bonelab_manifest.json")
    ap.add_argument("--dest", default="/home/truenas_admin/bonelab/BONELAB")
    ap.add_argument("--workers", type=int, default=8)
    ap.add_argument("--limit", type=int, default=0, help="only the first N files, for a smoke test")
    ARGS = ap.parse_args()

    manifest = json.load(open(ARGS.manifest))
    files = manifest["files"]
    items = list(files.items())
    if ARGS.limit:
        items = items[: ARGS.limit]

    total = sum(int(e["size"]) for _, e in items)
    ARGS.total = len(items)
    log(f"{len(items)} files, {total / 1e9:.2f} GB -> {ARGS.dest}")

    errors = 0
    with ThreadPoolExecutor(max_workers=ARGS.workers) as pool:
        futures = []
        for key, entry in items:
            try:
                rel = norm(key)
            except ValueError as e:
                log(f"SKIP {e}")
                errors += 1
                continue
            dest = os.path.join(ARGS.dest, rel)
            if os.path.exists(dest) and os.path.getsize(dest) == int(entry["size"]):
                try:
                    if sha256_file(dest) == entry["sha256"]:
                        with print_lock:
                            done_bytes += int(entry["size"])
                            done_files += 1
                        continue
                except OSError:
                    pass
            futures.append(pool.submit(grab, rel, entry))
        for f in as_completed(futures):
            try:
                f.result()
            except Exception as e:
                errors += 1
                log(f"FAIL {e}")
    log(f"done: {done_files} files, {done_bytes / 1e9:.2f} GB, {errors} errors")


if __name__ == "__main__":
    main()
