"""The Forgotten Path — Jukebox.

Small Windows desktop app (tkinter) to listen to the game's music folder, vote for
tracks (Coeur = like, Pouce en bas = dislike) and let the pool refresh itself:
  * votes are stored in votes.json next to this script (persist across launches);
  * on exit, disliked tracks are deleted and new CC0 tracks are searched online
    (OpenGameArt, long tracks first) until the folder holds about 50 tracks.

Audio playback: pygame-ce (SDL_mixer), installed in the GLOBAL Python 3 (py -m pip install
pygame-ce). The launcher (jukebox.cmd) runs it with the global pythonw; no virtual environment.
"""
from __future__ import annotations

import json
import os
import queue
import sys
import threading
import time
import tkinter as tk
from dataclasses import dataclass
from tkinter import messagebox, ttk

try:
    import pygame
except ImportError:  # pragma: no cover
    pygame = None  # type: ignore

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_DIR = os.path.dirname(SCRIPT_DIR)
MUSIC_DIR = os.environ.get("JUKEBOX_MUSIC_DIR") or os.path.join(PROJECT_DIR, "assets", "audio", "music")
VOTES_PATH = os.environ.get("JUKEBOX_VOTES_PATH") or os.path.join(SCRIPT_DIR, "votes.json")
AUDIO_EXT = (".ogg", ".mp3", ".wav", ".flac")
TARGET_COUNT = 50

# Colours (dark theme)
BG = "#1e2228"
PANEL = "#272c34"
FG = "#e8e6e3"
MUTED = "#9aa3ad"
ACCENT = "#5fb4ff"
LIKE = "#ff5f7a"
DISLIKE = "#ffb347"
SELECT_BG = "#34495e"


@dataclass
class Track:
    path: str
    name: str
    duration: float = 0.0
    liked: bool = False
    disliked: bool = False


def list_audio_files(folder: str) -> list[str]:
    try:
        names = [n for n in os.listdir(folder) if n.lower().endswith(AUDIO_EXT)]
    except FileNotFoundError:
        return []
    return sorted(names, key=lambda n: n.lower())


def format_time(seconds: float) -> str:
    if not seconds or seconds <= 0:
        return "--:--"
    m, s = divmod(int(seconds), 60)
    return f"{m}:{s:02d}"


class JukeboxApp:
    def __init__(self, root: tk.Tk, music_dir: str = MUSIC_DIR, votes_path: str = VOTES_PATH) -> None:
        self.root = root
        self.music_dir = music_dir
        self.votes_path = votes_path
        self.tracks: list[Track] = []
        self.by_iid: dict[str, Track] = {}
        self.votes: dict[str, str] = {}
        self.current_iid: str | None = None
        self.current_track: Track | None = None
        self.paused = False
        self.audio_ready = False
        self.progress = 0.0
        self.play_started_at = 0.0
        self._ended_at: float | None = None
        self._load_votes()
        self._init_audio()
        self._build_ui()
        self._load_tracks()
        self._tick()

    # ------------------------------------------------------------------ storage
    def _load_votes(self) -> None:
        try:
            with open(self.votes_path, "r", encoding="utf-8") as fh:
                data = json.load(fh)
            if isinstance(data, dict):
                self.votes = {str(k): str(v) for k, v in data.items() if v in ("like", "dislike")}
        except (FileNotFoundError, ValueError):
            self.votes = {}

    def _save_votes(self) -> bool:
        try:
            os.makedirs(os.path.dirname(os.path.abspath(self.votes_path)), exist_ok=True)
            with open(self.votes_path, "w", encoding="utf-8") as fh:
                json.dump(self.votes, fh, ensure_ascii=False, indent=1, sort_keys=True)
            return True
        except OSError as exc:
            print("Could not save votes:", exc)
            return False

    # -------------------------------------------------------------------- audio
    def _init_audio(self) -> None:
        if pygame is None:
            return
        try:
            pygame.mixer.init()
            pygame.mixer.music.set_volume(0.85)
            self.audio_ready = True
        except Exception as exc:  # pragma: no cover
            print("Audio init failed:", exc)

    def _measure(self, path: str) -> float:
        if not self.audio_ready:
            return 0.0
        try:
            snd = pygame.mixer.Sound(path)
            return float(snd.get_length())
        except Exception:
            return 0.0

    # ----------------------------------------------------------------------- ui
    def _build_ui(self) -> None:
        self.root.title("The Forgotten Path — Jukebox")
        self.root.geometry("860x620")
        self.root.minsize(640, 420)
        self.root.configure(bg=BG)
        try:
            self.root.iconname("Jukebox")
        except Exception:
            pass

        style = ttk.Style(self.root)
        try:
            style.theme_use("clam")
        except tk.TclError:
            pass
        style.configure("Treeview", background=PANEL, fieldbackground=PANEL, foreground=FG,
                        rowheight=26, borderwidth=0, font=("Segoe UI", 10))
        style.map("Treeview", background=[("selected", SELECT_BG)], foreground=[("selected", "#ffffff")])
        style.configure("Treeview.Heading", background="#333a44", foreground=FG, relief="flat",
                        font=("Segoe UI Semibold", 10))
        style.configure("TFrame", background=BG)
        style.configure("TLabel", background=BG, foreground=FG, font=("Segoe UI", 10))
        style.configure("Muted.TLabel", foreground=MUTED)

        header = ttk.Label(self.root, text="♪  The Forgotten Path — Jukebox",
                           font=("Segoe UI Semibold", 16), foreground=ACCENT)
        header.pack(anchor="w", padx=14, pady=(10, 2))
        self.subtitle = ttk.Label(self.root, text="", style="Muted.TLabel")
        self.subtitle.pack(anchor="w", padx=16, pady=(0, 8))

        # Now playing bar
        now_frame = tk.Frame(self.root, bg=PANEL, highlightthickness=0)
        now_frame.pack(fill="x", padx=12, pady=(0, 8))
        self.now_label = tk.Label(now_frame, text="▶  Aucune musique — double-cliquez sur une piste",
                                  bg=PANEL, fg=FG, font=("Segoe UI", 11), anchor="w")
        self.now_label.pack(side="left", padx=12, pady=8, fill="x", expand=True)
        self.time_label = tk.Label(now_frame, text="", bg=PANEL, fg=MUTED, font=("Consolas", 10))
        self.time_label.pack(side="right", padx=12)

        # List
        list_frame = tk.Frame(self.root, bg=BG)
        list_frame.pack(fill="both", expand=True, padx=12)
        cols = ("name", "duration", "liked", "disliked")
        self.tree = ttk.Treeview(list_frame, columns=cols, show="headings", selectmode="browse")
        self.tree.heading("name", text="Musique")
        self.tree.heading("duration", text="Durée")
        self.tree.heading("liked", text="♥")
        self.tree.heading("disliked", text="👎")
        self.tree.column("name", width=520, anchor="w")
        self.tree.column("duration", width=70, anchor="center")
        self.tree.column("liked", width=50, anchor="center")
        self.tree.column("disliked", width=50, anchor="center")
        vsb = ttk.Scrollbar(list_frame, orient="vertical", command=self.tree.yview)
        self.tree.configure(yscrollcommand=vsb.set)
        self.tree.pack(side="left", fill="both", expand=True)
        vsb.pack(side="right", fill="y")
        self.tree.tag_configure("playing", background="#2f4a3d", foreground="#ffffff")
        self.tree.tag_configure("disliked", foreground="#ffb347")
        self.tree.bind("<Double-1>", self._on_double_click)
        self.tree.bind("<Return>", lambda _e: self._play_selected())

        # Buttons
        buttons = tk.Frame(self.root, bg=BG)
        buttons.pack(fill="x", padx=12, pady=10)
        self.like_btn = tk.Button(buttons, text="♥  Cœur", command=self._toggle_like, bg="#3a2230", fg=FG,
                                  activebackground=LIKE, relief="flat", font=("Segoe UI Semibold", 11),
                                  padx=14, pady=6, cursor="hand2")
        self.like_btn.pack(side="left")
        self.dislike_btn = tk.Button(buttons, text="👎  Pouce en bas", command=self._toggle_dislike, bg="#3a3022",
                                     fg=FG, activebackground=DISLIKE, relief="flat",
                                     font=("Segoe UI Semibold", 11), padx=14, pady=6, cursor="hand2")
        self.dislike_btn.pack(side="left", padx=(8, 0))
        self.stop_btn = tk.Button(buttons, text="■  Arrêter", command=self._stop, bg="#333a44", fg=FG,
                                  activebackground="#56616e", relief="flat", font=("Segoe UI", 10),
                                  padx=12, pady=6, cursor="hand2")
        self.stop_btn.pack(side="right")
        self.pause_btn = tk.Button(buttons, text="⏸  Pause", command=self._toggle_pause, bg="#333a44", fg=FG,
                                   activebackground="#56616e", relief="flat", font=("Segoe UI", 10),
                                   padx=12, pady=6, cursor="hand2")
        self.pause_btn.pack(side="right", padx=(0, 8))

        self.status = ttk.Label(self.root, text="", style="Muted.TLabel")
        self.status.pack(anchor="w", padx=16, pady=(0, 8))

        self.root.protocol("WM_DELETE_WINDOW", self._on_close)

    # ------------------------------------------------------------------ tracks
    def _load_tracks(self) -> None:
        self.tree.delete(*self.tree.get_children())
        self.by_iid.clear()
        self.tracks.clear()
        names = list_audio_files(self.music_dir)
        for name in names:
            path = os.path.join(self.music_dir, name)
            duration = self._measure(path)
            vote = self.votes.get(name, "")
            track = Track(path=path, name=name, duration=duration,
                          liked=vote == "like", disliked=vote == "dislike")
            self.tracks.append(track)
            iid = self.tree.insert("", "end", values=self._row_values(track))
            self.by_iid[iid] = track
            self._apply_row_style(iid, track)
        self._update_subtitle()
        self.root.title(f"The Forgotten Path — Jukebox ({len(self.tracks)} musiques)")

    def _row_values(self, t: Track) -> tuple[str, str, str, str]:
        return (t.name, format_time(t.duration), "♥" if t.liked else "", "👎" if t.disliked else "")

    def _apply_row_style(self, iid: str, t: Track) -> None:
        tags: list[str] = []
        if self.current_iid == iid and self.current_track is t:
            tags.append("playing")
        elif t.disliked:
            tags.append("disliked")
        self.tree.item(iid, tags=tags)

    def _update_row(self, iid: str) -> None:
        t = self.by_iid[iid]
        self.tree.item(iid, values=self._row_values(t))
        self._apply_row_style(iid, t)

    def _update_subtitle(self) -> None:
        n_like = sum(1 for t in self.tracks if t.liked)
        n_dis = sum(1 for t in self.tracks if t.disliked)
        self.subtitle.config(text=f"{len(self.tracks)} musiques  ·  ♥ {n_like} aimées  ·  👎 {n_dis} détestées "
                                  f"(supprimées à la fermeture)  ·  double-clic pour écouter")

    # ----------------------------------------------------------------- playback
    def _selected_track(self) -> tuple[str | None, Track | None]:
        sel = self.tree.selection()
        if not sel:
            return None, None
        return sel[0], self.by_iid.get(sel[0])

    def _on_double_click(self, event) -> None:
        iid = self.tree.identify_row(event.y)
        if iid:
            self.tree.selection_set(iid)
            self._play_track(iid)

    def _play_selected(self) -> None:
        iid, _ = self._selected_track()
        if iid:
            self._play_track(iid)

    def _play_track(self, iid: str) -> None:
        t = self.by_iid.get(iid)
        if t is None or not self.audio_ready:
            return
        try:
            pygame.mixer.music.stop()
            pygame.mixer.music.load(t.path)
            pygame.mixer.music.set_volume(0.85)
            pygame.mixer.music.play()
        except Exception as exc:
            self.status.config(text=f"Lecture impossible : {exc}")
            return
        old = self.current_iid
        self.current_iid = iid
        self.current_track = t
        self.paused = False
        self.pause_btn.config(text="⏸  Pause")
        self.progress = 0.0
        self.play_started_at = time.monotonic()
        self._ended_at = None
        if old and old in self.by_iid:
            self._apply_row_style(old, self.by_iid[old])
        self._apply_row_style(iid, t)
        self.tree.see(iid)
        self.now_label.config(text=f"▶  {t.name}")
        self.time_label.config(text=f"0:00 / {format_time(t.duration)}")
        self.status.config(text=f"En lecture : {t.name}")

    def _toggle_pause(self) -> None:
        if not self.audio_ready or self.current_track is None:
            return
        if self.paused:
            pygame.mixer.music.unpause()
            self.paused = False
            self.pause_btn.config(text="⏸  Pause")
            self.now_label.config(text=f"▶  {self.current_track.name}")
        else:
            pygame.mixer.music.pause()
            self.paused = True
            self.pause_btn.config(text="▶  Reprendre")
            self.now_label.config(text=f"⏸  {self.current_track.name}")

    def _stop(self) -> None:
        if self.audio_ready:
            pygame.mixer.music.stop()
        self.paused = False
        self.pause_btn.config(text="⏸  Pause")
        old = self.current_iid
        self.current_iid = None
        self.current_track = None
        if old and old in self.by_iid:
            self._apply_row_style(old, self.by_iid[old])
        self.now_label.config(text="■  Arrêté — double-cliquez sur une piste")
        self.time_label.config(text="")

    def _tick(self) -> None:
        """Updates the progress display and auto-advances at the end of a track."""
        try:
            if self.audio_ready and self.current_track is not None and not self.paused:
                if self.current_track.duration > 0:
                    try:
                        self.progress = pygame.mixer.music.get_pos() / 1000.0
                    except Exception:
                        self.progress = 0.0
                    if self.progress < 0:
                        self.progress = 0.0
                    self.time_label.config(
                        text=f"{format_time(self.progress)} / {format_time(self.current_track.duration)}")
                if not pygame.mixer.music.get_busy() and time.monotonic() - self.play_started_at > 1.0:
                    if self._ended_at is None:
                        self._ended_at = time.monotonic()
                    elif time.monotonic() - self._ended_at > 0.4:
                        self._ended_at = None
                        self._play_next_after_end()
        except Exception:
            pass
        self.root.after(200, self._tick)

    def _play_next_after_end(self) -> None:
        # Advance to the next track in list order (wrapping).
        if not self.by_iid:
            self._stop()
            return
        order = list(self.tree.get_children())
        if not order:
            self._stop()
            return
        if self.current_iid in order:
            idx = order.index(self.current_iid)
            nxt = order[(idx + 1) % len(order)]
        else:
            nxt = order[0]
        self._play_track(nxt)

    # -------------------------------------------------------------------- votes
    def _toggle_like(self) -> None:
        iid, t = self._selected_track()
        if t is None:
            t = self.current_track
            iid = self.current_iid
        if t is None or iid is None:
            self.status.config(text="Sélectionnez une musique pour voter.")
            return
        t.liked = not t.liked
        if t.liked:
            t.disliked = False
        if t.liked:
            self.votes[t.name] = "like"
        else:
            self.votes.pop(t.name, None)
        self._save_votes()
        self._update_row(iid)
        self._update_subtitle()
        self.status.config(text=("♥ Aimée : " if t.liked else "♥ retirée : ") + t.name)

    def _toggle_dislike(self) -> None:
        iid, t = self._selected_track()
        if t is None:
            t = self.current_track
            iid = self.current_iid
        if t is None or iid is None:
            self.status.config(text="Sélectionnez une musique pour voter.")
            return
        t.disliked = not t.disliked
        if t.disliked:
            t.liked = False
        if t.disliked:
            self.votes[t.name] = "dislike"
        else:
            self.votes.pop(t.name, None)
        self._save_votes()
        self._update_row(iid)
        self._update_subtitle()
        self.status.config(text=("👎 Notée à supprimer : " if t.disliked else "👎 retirée : ") + t.name)

    # ---------------------------------------------------------------- on close
    def _on_close(self) -> None:
        if getattr(self, "_refreshing", False):
            return
        self._refreshing = True
        # Stop playback before touching files.
        try:
            if self.audio_ready:
                pygame.mixer.music.stop()
                pygame.mixer.music.unload()
        except Exception:
            pass
        self._refreshing = True
        self._show_refresh_window()

    def _delete_disliked(self) -> list[str]:
        removed: list[str] = []
        for name, vote in list(self.votes.items()):
            if vote != "dislike":
                continue
            path = os.path.join(self.music_dir, name)
            try:
                if os.path.exists(path):
                    os.remove(path)
                removed.append(name)
            except OSError:
                pass
        # Also delete any file currently flagged in the list (in case votes were dirty).
        for t in self.tracks:
            if t.disliked and os.path.exists(t.path):
                try:
                    os.remove(t.path)
                    removed.append(t.name)
                except OSError:
                    pass
        # Remove the votes of the deleted tracks. The "like" votes are kept in memory and
        # stay in votes.json untouched (disliked entries are simply ignored on next load).
        for name in removed:
            self.votes.pop(name, None)
        # Keep only the remaining votes (likes for existing tracks; dislikes without a
        # file entry are dropped).
        self.votes = {k: v for k, v in self.votes.items() if v == "like" or os.path.exists(os.path.join(self.music_dir, k))}
        try:
            self._save_votes()
        except OSError:
            pass
        ledger_path = os.path.join(self.music_dir, "jukebox_sources.json")
        try:
            with open(ledger_path, "r", encoding="utf-8") as fh:
                ledger = json.load(fh)
            for name in removed:
                ledger.get("tracks", {}).pop(name, None)
            with open(ledger_path, "w", encoding="utf-8") as fh:
                json.dump(ledger, fh, ensure_ascii=False, indent=1)
        except Exception:
            pass
        return removed

    def _show_refresh_window(self) -> None:
        win = tk.Toplevel(self.root)
        win.title("Mise à jour de la playlist")
        win.configure(bg=BG)
        win.geometry("560x300")
        win.transient(self.root)
        win.protocol("WM_DELETE_WINDOW", lambda: None)
        tk.Label(win, text="Fermeture du jukebox", bg=BG, fg=FG,
                 font=("Segoe UI Semibold", 13)).pack(anchor="w", padx=14, pady=(12, 4))
        msg = tk.Label(win, text="Suppression des morceaux détestés et recherche de nouvelles musiques...",
                       bg=BG, fg=MUTED, justify="left", wraplength=520)
        msg.pack(anchor="w", padx=14, pady=(0, 8))
        log_box = tk.Text(win, height=10, bg=PANEL, fg=FG, relief="flat", font=("Consolas", 9))
        log_box.pack(fill="both", expand=True, padx=14, pady=(0, 8))
        status = tk.Label(win, text="", bg=BG, fg=ACCENT)
        status.pack(anchor="w", padx=14, pady=(0, 10))
        self._refresh_win = win
        self._refresh_log = log_box
        self._refresh_status = status
        self._refresh_result: dict = {}
        self._refresh_queue: queue.Queue = queue.Queue()
        self._refresh_done = False
        rem_worker = threading.Thread(target=self._refresh_worker, daemon=True)
        rem_worker.start()
        self.root.after(150, lambda: self._poll_refresh(win, status, log_box))

    def _refresh_worker(self) -> None:
        result: dict = {"removed": [], "added": [], "error": None}
        try:
            result["removed"] = self._delete_disliked()
            self._refresh_queue.put(f"Supprimés : {', '.join(result['removed']) or 'aucun'}")
            self._refresh_queue.put(("status", f"Suppression : {len(result['removed'])} morceau(x)"))
            # Search online for replacements: the fetch runs in a detached background
            # process, so it keeps filling the music folder (~50 tracks) after the jukebox
            # window has closed. Its progress is written to assets/audio/music/jukebox_fetch.log.
            try:
                if os.environ.get("JUKEBOX_NO_FETCH") == "1":
                    self._refresh_queue.put("Recherche en ligne désactivée (JUKEBOX_NO_FETCH=1)")
                else:
                    import subprocess
                    script = os.path.join(SCRIPT_DIR, "music_fetcher.py")
                    log_path = os.path.join(self.music_dir, "jukebox_fetch.log")
                    with open(log_path, "a", encoding="utf-8") as lf:
                        lf.write(f"\n--- {time.strftime('%Y-%m-%d %H:%M:%S')} : remplissage vers {TARGET_COUNT} musiques ---\n")
                        lf.flush()
                        flags = 0
                        if os.name == "nt":
                            flags = subprocess.CREATE_NEW_PROCESS_GROUP | subprocess.CREATE_NO_WINDOW
                        subprocess.Popen(
                            [sys.executable, "-B", "-u", script, self.music_dir, str(TARGET_COUNT)],
                            stdout=lf, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                            creationflags=flags, close_fds=True)
                    self._refresh_queue.put("Recherche en ligne lancée en arrière-plan (OpenGameArt, CC0, musiques longues).")
                    self._refresh_queue.put("La playlist se complète jusqu'à ~50 musiques ; journal : assets/audio/music/jukebox_fetch.log")
                result["added"] = []
                result["background"] = True
            except Exception as exc:  # offline, etc.
                result["error"] = str(exc)
                self._refresh_queue.put(f"Recherche en ligne impossible : {exc}")
        finally:
            self._refresh_queue.put(("done", result))

    def _poll_refresh(self, win: tk.Toplevel, status: tk.Label, log_box: tk.Text) -> None:
        try:
            while True:
                item = self._refresh_queue.get_nowait()
                if isinstance(item, tuple):
                    if item[0] == "status":
                        status.config(text=item[1])
                    elif item[0] == "done":
                        self._refresh_result = item[1]
                        self._finish_close(win, status, log_box, item[1])
                        return
                else:
                    log_box.insert("end", str(item) + "\n")
                    log_box.see("end")
        except queue.Empty:
            pass
        if win.winfo_exists():
            self.root.after(150, lambda: self._poll_refresh(win, status, log_box))

    def _finish_close(self, win: tk.Toplevel, status: tk.Label, log_box: tk.Text, result: dict) -> None:
        removed = result.get("removed", [])
        added = result.get("added", [])
        count = len(list_audio_files(self.music_dir))
        summary = f"{len(removed)} supprimé(s) · {count} musiques dans le dossier"
        if result.get("background"):
            summary += "\nRecherche de nouvelles musiques lancée en arrière-plan (objectif ~50)."
        if result.get("error"):
            summary += "\nRecherche en ligne : " + str(result["error"])
        log_box.insert("end", "\n" + summary + "\n")
        log_box.see("end")
        status.config(text="Terminé.")
        win.title("Mise à jour terminée")
        tk.Button(win, text="Fermer le jukebox", command=self._really_close, bg=ACCENT, fg="#000000",
                  relief="flat", font=("Segoe UI Semibold", 10), padx=16, pady=4).pack(pady=(0, 12))
        win.protocol("WM_DELETE_WINDOW", self._really_close)

    def _really_close(self) -> None:
        try:
            if self.audio_ready:
                pygame.mixer.music.stop()
        except Exception:
            pass
        self.root.destroy()


def main() -> None:
    root = tk.Tk()
    JukeboxApp(root)
    root.mainloop()


if __name__ == "__main__":
    main()
