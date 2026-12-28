"""Online music discovery for the jukebox.

Searches OpenGameArt (CC0 music only), downloads long tracks into the game's music
folder and keeps a source/licence ledger in sources.json. Dependency-free (stdlib);
durations are measured by the caller (pygame can decode the files) or estimated from
file size when not available.
"""
from __future__ import annotations

import hashlib
import html
import io
import json
import os
import re
import sys
import time
import urllib.parse
import urllib.request
import zipfile
import threading
from dataclasses import dataclass, field

USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) TheForgottenPath-Jukebox/1.0"
OGA = "https://opengameart.org"
AUDIO_EXT = (".ogg", ".mp3", ".wav")
# Minimum duration (seconds) to accept a track; tracks are tried longest-first.
MIN_DURATION = 70.0
# Keywords used to find varied CC0 tracks (battle, exploration, ambient, ...).
KEYWORDS = [
    "battle", "boss", "dungeon", "fantasy", "adventure", "ambient", "forest",
    "theme", "rpg", "orchestral",
]


@dataclass
class Candidate:
    title: str
    slug: str
    url: str
    files: list[tuple[str, str]] = field(default_factory=list)  # (file url, display name)
    author: str = ""
    license: str = ""
    size_hint: int = 0


def _get(url: str, timeout: float = 30) -> bytes:
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read()


def _text(url: str, timeout: float = 30) -> str:
    return _get(url, timeout).decode("utf-8", "replace")


def _plain(fragment: str) -> str:
    txt = re.sub(r"<[^>]+>", " ", fragment)
    return re.sub(r"\s+", " ", html.unescape(txt)).strip()


def search_candidates(keywords: list[str] | None = None, max_pages: int = 1) -> list[Candidate]:
    """Returns OpenGameArt CC0 music candidates in a keyword-diversified order."""
    keywords = keywords or KEYWORDS
    by_slug: dict[str, Candidate] = {}
    order: list[str] = []
    for kw in keywords:
        for page in range(max_pages):
            q = urllib.parse.urlencode({
                "keys": kw,
                "field_art_tags_tid_op": "or",
                "field_art_type_tid[0]": "12",        # Music
                "sort_by": "count",
                "sort_order": "DESC",
                "field_art_licenses_tid[0]": "4",     # CC0
                "items_per_page": "48",
                "page": str(page),
            }, quote_via=urllib.parse.quote)
            url = f"{OGA}/art-search-advanced?{q}"
            try:
                page_html = _text(url)
            except Exception as exc:  # network wobble: try next keyword/page
                print(f"[fetcher] search failed for {kw} p{page}: {exc}")
                continue
            found = re.findall(r'href="(/content/[^"]+)"[^>]*>([^<]{2,120})<', page_html)
            if not found:
                break
            for slug, title in found:
                if slug == "/content/faq" or slug in by_slug:
                    continue
                cand = Candidate(html.unescape(title).strip(), slug, OGA + slug)
                by_slug[slug] = cand
                order.append(slug)
            time.sleep(0.25)
    return [by_slug[s] for s in order]


def parse_content_page(cand: Candidate) -> Candidate:
    """Reads licence/files/author of a content page (fills the candidate)."""
    page = _text(cand.url)
    m = re.search(r'field-name-field-art-licenses.*?<div class="field-items">(.*?)</div>\s*</div>\s*</div>', page, re.S)
    cand.license = _plain(m.group(1)) if m else ""
    m = re.search(r'field-name-field-art-attribution.*?<div class="field-items">(.*?)</div>\s*</div>\s*</div>', page, re.S)
    cand.author = _plain(m.group(1))[:200] if m else ""
    for fm in re.finditer(r'<span class="file">(.*?)</span>', page, re.S):
        seg = fm.group(1)
        href = re.search(r'href="([^"]+)"', seg)
        if not href:
            continue
        link = html.unescape(href.group(1))
        plain = _plain(seg)
        size = 0
        sm = re.search(r"([0-9.]+)\s*(K|M)?[bB]", plain)
        if sm:
            val = float(sm.group(1))
            size = int(val * (1024 * 1024 if sm.group(2) == "M" else 1024 if sm.group(2) == "K" else 1))
        cand.files.append((link, plain))
        cand.size_hint = max(cand.size_hint, size)
    return cand


def _is_cc0(lic: str) -> bool:
    return "CC0" in lic.upper().replace("-", "")


def _safe_name(name: str) -> str:
    name = os.path.basename(name.replace("\\", "/"))
    name = re.sub(r"[^A-Za-z0-9._ -]", "_", name).strip()
    return name or "track"


def _unique_path(music_dir: str, name: str) -> str:
    base, ext = os.path.splitext(name)
    path = os.path.join(music_dir, name)
    n = 2
    while os.path.exists(path):
        path = os.path.join(music_dir, f"{base}_{n}{ext}")
        n += 1
    return path


def _write_track(music_dir: str, name: str, data: bytes) -> str | None:
    """Writes one audio file; converts WAV/FLAC only if the extension is supported."""
    ext = os.path.splitext(name)[1].lower()
    if ext not in AUDIO_EXT:
        return None
    path = _unique_path(music_dir, _safe_name(name))
    with open(path, "wb") as fh:
        fh.write(data)
    return path


def download_zip_audio(music_dir: str, data: bytes) -> list[str]:
    added: list[str] = []
    try:
        zf = zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile:
        return added
    with zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            ext = os.path.splitext(info.filename)[1].lower()
            if ext not in AUDIO_EXT:
                continue
            # Skip tiny filler tracks: long tracks are usually > 500 KB.
            if ext != ".wav" and info.file_size < 400_000:
                continue
            try:
                blob = zf.read(info)
            except Exception:
                continue
            path = _write_track(music_dir, os.path.basename(info.filename), blob)
            if path:
                added.append(path)
    return added


def _load_ledger(music_dir: str) -> dict:
    ledger_path = os.path.join(music_dir, "jukebox_sources.json")
    try:
        with open(ledger_path, "r", encoding="utf-8") as fh:
            return json.load(fh)
    except Exception:
        return {"tracks": {}}


def _save_ledger(music_dir: str, ledger: dict) -> None:
    ledger_path = os.path.join(music_dir, "jukebox_sources.json")
    with open(ledger_path, "w", encoding="utf-8") as fh:
        json.dump(ledger, fh, ensure_ascii=False, indent=1)


def estimate_duration(path: str) -> float:
    """Approximate duration in seconds without decoding the audio (stdlib only)."""
    try:
        ext = os.path.splitext(path)[1].lower()
        if ext == ".ogg":
            with open(path, "rb") as fh:
                data = fh.read()
            i = data.find(b"\x01vorbis")
            if i < 0:
                return 0.0
            rate = int.from_bytes(data[i + 12:i + 16], "little")
            k = data.rfind(b"OggS")
            if k < 0 or rate <= 0:
                return 0.0
            granule = int.from_bytes(data[k + 6:k + 14], "little", signed=True)
            return max(0.0, granule / rate)
        if ext == ".wav":
            import wave
            with wave.open(path, "rb") as w:
                return w.getnframes() / float(w.getframerate() or 1)
        if ext == ".mp3":
            data = open(path, "rb").read()
            # Strip ID3v2
            off = 0
            if data[:3] == b"ID3" and len(data) > 10:
                size = ((data[6] & 0x7F) << 21) | ((data[7] & 0x7F) << 14) | ((data[8] & 0x7F) << 7) | (data[9] & 0x7F)
                off = 10 + size
            # Find first frame sync
            i = off
            n = len(data)
            while i + 4 < n and not (data[i] == 0xFF and (data[i + 1] & 0xE0) == 0xE0):
                i += 1
            if i + 4 >= n:
                return 0.0
            b1, b2, b3 = data[i + 1], data[i + 2], data[i + 3]
            version = (b1 >> 3) & 3          # 3 = MPEG1, 2 = MPEG2, 0 = MPEG2.5
            layer = (b1 >> 1) & 3            # 1 = Layer III
            bitrate_idx = (b2 >> 4) & 0xF
            sr_idx = (b2 >> 2) & 0x3
            if bitrate_idx in (0, 15) or sr_idx == 3 or layer == 0:
                return 0.0
            br_table = {
                3: {1: [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448],
                    2: [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384],
                    1: [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320]},
                2: {1: [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],
                    2: [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]},
                0: {1: [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],
                    2: [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]},
            }
            table = br_table.get(3 if version == 3 else (2 if version == 2 else 0), br_table[0]).get(layer)
            if not table:
                return 0.0
            bitrate = table[bitrate_idx] * 1000.0
            sr_table = {3: [44100, 48000, 32000], 2: [22050, 24000, 16000], 0: [11025, 12000, 8000]}
            sr = sr_table[3 if version == 3 else (2 if version == 2 else 0)][sr_idx]
            # Xing/Info VBR header in the first frame
            j = data.find(b"Xing", i, i + 512)
            if j < 0:
                j = data.find(b"Info", i, i + 512)
            if j >= 0:
                flags = int.from_bytes(data[j + 4:j + 8], "big")
                if flags & 1:
                    frames = int.from_bytes(data[j + 8:j + 12], "big")
                    spf = 1152 if version == 3 else 576
                    return frames * spf / float(sr)
            if bitrate <= 0:
                return 0.0
            return max(0.0, (n - i) * 8.0 / bitrate)
    except Exception:
        return 0.0
    return 0.0

def existing_audio(music_dir: str) -> list[str]:
    try:
        return [f for f in os.listdir(music_dir) if f.lower().endswith(AUDIO_EXT)]
    except FileNotFoundError:
        return []


def _safe_download_name(link: str) -> str:
    raw = os.path.basename(link.split("?")[0])
    return _safe_name(urllib.parse.unquote(raw)) or "track"


def fetch_more(music_dir: str, target: int = 50, measure=None,
               log=print, should_stop=None, min_duration: float = MIN_DURATION,
               max_seconds: float = 600.0) -> list[str]:
    """Downloads CC0 tracks until the music folder contains `target` audio files.

    Pages are parsed and files downloaded concurrently (ThreadPoolExecutor); only tracks
    whose measured duration is at least `min_duration` seconds are kept (prefers long,
    several-minute pieces). Staged files are moved into `music_dir` only while the target
    is not yet reached, so the folder never exceeds `target`.
    """
    import concurrent.futures as cf
    import tempfile
    os.makedirs(music_dir, exist_ok=True)
    measure = measure or estimate_duration
    ledger = _load_ledger(music_dir)
    tracks = ledger.setdefault("tracks", {})
    seen_slugs = ledger.setdefault("seen_slugs", [])
    added: list[str] = []
    started = time.time()

    def count() -> int:
        return len(existing_audio(music_dir))

    def _file_hash(path: str) -> str:
        h = hashlib.sha1()
        try:
            with open(path, "rb") as fh:
                for chunk in iter(lambda: fh.read(1 << 20), b""):
                    h.update(chunk)
        except OSError:
            return ""
        return h.hexdigest()

    # Content hashes of the tracks already present: never add an identical track twice
    # (same content under another filename/URL).
    existing_hashes = {_file_hash(os.path.join(music_dir, n)) for n in existing_audio(music_dir)}
    existing_hashes.discard("")

    def out_of_time() -> bool:
        return time.time() - started > max_seconds or bool(should_stop and should_stop())

    if count() >= target:
        return added
    log(f"[fetcher] {count()}/{target} tracks; searching OpenGameArt CC0 music...")
    try:
        cands = search_candidates()
    except Exception as exc:
        log(f"[fetcher] search impossible: {exc}")
        return added
    log(f"[fetcher] {len(cands)} candidate packs found; scanning pages...")

    # Phase 1: parse content pages concurrently (8 at a time), keep CC0 ones with files.
    jobs: list[tuple[str, Candidate, str]] = []
    with cf.ThreadPoolExecutor(max_workers=8) as ex:
        i = 0
        while i < len(cands) and len(jobs) < 500 and not out_of_time():
            batch = cands[i:i + 16]
            i += 16
            futures = [(c, ex.submit(parse_content_page, c)) for c in batch]
            for c, fut in futures:
                try:
                    cand = fut.result()
                except Exception:
                    continue
                if not _is_cc0(cand.license) or cand.slug in seen_slugs:
                    continue
                seen_slugs.append(cand.slug)
                for link, _name in cand.files:
                    low = link.split("?")[0].lower()
                    if low.endswith(AUDIO_EXT):
                        jobs.append(("audio", cand, link))
                    # Zip archives are deliberately skipped: large packs stalled the pool
                    # with very slow downloads; individual audio files are fast and reliable.
    # Packs likely to hold many tracks first (music packs / OST / albums), then the
    # individual audio files, then the other zip archives.
    def _job_priority(j):
        kind, cand, link = j
        title = cand.title.lower()
        if kind == "zip" and any(w in title for w in ("pack", "ost", "album", "collection", "music")):
            return 0
        return 1 if kind == "audio" else 2
    jobs.sort(key=_job_priority)
    log(f"[fetcher] {len(jobs)} files to try ({len(seen_slugs)} pages seen)")
    if not jobs or out_of_time():
        _save_ledger(music_dir, ledger)
        log(f"[fetcher] done: {count()}/{target} tracks ({len(added)} added)")
        return added

    # Phase 2: download files to a staging dir and measure, concurrently.
    staging = tempfile.mkdtemp(prefix="jb_stage_", dir=os.path.dirname(os.path.abspath(music_dir)))
    stop_flag = threading.Event()

    def download_and_measure(job: tuple[str, Candidate, str]):
        """Returns list of (staged_path, duration, candidate) for acceptable audio files."""
        kind, cand, link = job
        if stop_flag.is_set():
            return []
        out: list[tuple[str, float, Candidate]] = []
        base = _safe_download_name(link)
        try:
            data = _get(link, timeout=40 if kind == "audio" else 100)
        except Exception:
            return []
        if kind == "audio":
            ext = os.path.splitext(base)[1].lower()
            if ext != ".wav" and len(data) < 600_000:
                return []
            slug_id = cand.slug.rsplit("/", 1)[-1]
            staged = os.path.join(staging, f"{slug_id}__{base}")
            try:
                with open(staged, "wb") as fh:
                    fh.write(data)
                dur = 0.0
                try:
                    dur = float(measure(staged) or 0.0)
                except Exception:
                    dur = 0.0
                if dur >= min_duration:
                    out.append((staged, dur, cand))
                else:
                    os.remove(staged)
            except OSError:
                pass
            return out
        # zip: extract audio members into staging
        try:
            zf = zipfile.ZipFile(io.BytesIO(data))
        except Exception:
            return []
        with zf:
            for info in zf.infolist():
                if info.is_dir():
                    continue
                ext = os.path.splitext(info.filename)[1].lower()
                if ext not in AUDIO_EXT:
                    continue
                if ext != ".wav" and info.file_size < 500_000:
                    continue
                try:
                    blob = zf.read(info)
                except Exception:
                    continue
                slug_id = cand.slug.rsplit("/", 1)[-1]
                staged = os.path.join(staging, f"{slug_id}__{_safe_name(os.path.basename(info.filename))}")
                try:
                    with open(staged, "wb") as fh:
                        fh.write(blob)
                    dur = 0.0
                    try:
                        dur = float(measure(staged) or 0.0)
                    except Exception:
                        dur = 0.0
                    if dur >= min_duration:
                        out.append((staged, dur, cand))
                    else:
                        os.remove(staged)
                except OSError:
                    pass
        return out

    with cf.ThreadPoolExecutor(max_workers=24) as ex:
        pending: set = set()
        job_iter = iter(jobs)
        exhausted = False
        while not exhausted or pending:
            while not exhausted and len(pending) < 36 and count() < target and not out_of_time():
                try:
                    job = next(job_iter)
                except StopIteration:
                    exhausted = True
                    break
                pending.add(ex.submit(download_and_measure, job))
            if not pending:
                break
            done, pending = cf.wait(pending, return_when=cf.FIRST_COMPLETED)
            for fut in done:
                try:
                    results = fut.result()
                except Exception:
                    results = []
                for staged, dur, cand in results:
                    if count() >= target:
                        try:
                            os.remove(staged)
                        except OSError:
                            pass
                        continue
                    base = os.path.basename(staged)
                    display = base.split("__", 1)[1] if "__" in base else base
                    digest = _file_hash(staged)
                    if digest in existing_hashes:
                        try:
                            os.remove(staged)
                        except OSError:
                            pass
                        continue
                    existing_hashes.add(digest)
                    dst = _unique_path(music_dir, display)
                    try:
                        os.replace(staged, dst)
                    except OSError:
                        continue
                    tracks[os.path.basename(dst)] = {
                        "title": cand.title, "source": cand.url,
                        "author": cand.author, "license": cand.license,
                        "duration": dur, "added": time.strftime("%Y-%m-%d %H:%M:%S"),
                    }
                    added.append(dst)
                    _save_ledger(music_dir, ledger)
                    log(f"[fetcher] + {os.path.basename(dst)} ({dur:0} s) [{count()}/{target}]")
            if count() >= target or out_of_time():
                stop_flag.set()
                for fut in pending:
                    fut.cancel()
                # let in-flight complete then exit loop
                if count() >= target:
                    break
    _save_ledger(music_dir, ledger)
    try:
        for name in os.listdir(staging):
            os.remove(os.path.join(staging, name))
        os.rmdir(staging)
    except OSError:
        pass
    log(f"[fetcher] done: {count()}/{target} tracks ({len(added)} added)")
    return added


if __name__ == "__main__":
    # CLI: python music_fetcher.py <music_dir> [target]
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "assets", "audio", "music")
    goal = int(sys.argv[2]) if len(sys.argv) > 2 else 50
    fetch_more(os.path.abspath(folder), goal)