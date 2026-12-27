# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
"""Tool Runner's entry in Mod Organizer's Tools menu. Author: izzydoingit.

Opens the program's window on the profile Mod Organizer shows. The program writes the line below when it adds this file; to take the entry
out, delete this file from Mod Organizer's plugins folder.

It is also the companion: a run that keeps Mod Organizer open (an option) writes "ask <id>.txt" into this plugin's data folder, naming the instance and
profile it runs on. Only that Mod Organizer answers. "ping" is answered at once; "refresh" reads the mod and plugin lists back in, without saving them
first, and is answered when that is over; "refresh keep" keeps Mod Organizer's ticks on disk first, reads in, and answers "kept", or
"lost <names>" when a tick it held before was gone after (a change of the player's its own write could not save) - that tick put back in
Mod Organizer itself - "unrestored <names>" naming the ticks Mod Organizer would not take back, "unkept" when the ticks could not be
read or kept (then nothing is read in), or "unread <copy>" when they could not be read after it (the copy stays on disk); "set 1 <mod>" /
"set 0 <mod>" switches that mod on or off in Mod Organizer itself (nothing written under it) and answers how the mod stands now and how
it stood before ("set 1 was 0"). A question nobody waits for
any more (its run was cut off) is taken away unanswered: a mod switched by it, at a later start of Mod Organizer, would be switched for nobody.
"""

import hashlib
import json
import os
import subprocess
import time

import mobase

try:
    from PyQt6.QtCore import QCoreApplication, QFileInfo, QFileSystemWatcher, QTimer
    from PyQt6.QtGui import QIcon
    from PyQt6.QtWidgets import QFileIconProvider, QMessageBox
except ImportError:
    from PyQt5.QtCore import QCoreApplication, QFileInfo, QFileSystemWatcher, QTimer
    from PyQt5.QtGui import QIcon
    from PyQt5.QtWidgets import QFileIconProvider, QMessageBox

PROGRAM = r"@PROGRAM@"
NAME = "Tool Runner"

# it must outlive the Mod Organizer a run closes, should that Mod Organizer sit in a job
BREAKAWAY = 0x01000000
# A question is heard the moment Windows says the folder changed; this slow look is only for a change Windows' notice missed
# (a watcher can lose one) or a folder made again since - well inside the run's five-second wait for a ping
LOOK_EVERY_MS = 2000
# a refresh Mod Organizer never finished is given up after this long, and the next question is heard again
REFRESH_LIMIT_S = 180
# a run waits three minutes for an answer at the most, and takes its question back then
ASK_LIVES_S = 600


class Entry(mobase.IPluginTool):
    def __init__(self):
        super().__init__()
        self._org = None
        self._timer = None
        self._watch = None
        # when the refresh asked for was begun (None: none is going), and the question it answers
        self._refreshing = None
        self._asked = None

    def init(self, organizer):
        self._org = organizer
        self._watch = QFileSystemWatcher()
        self._watch.directoryChanged.connect(lambda _path: self._look())
        self._timer = QTimer()
        self._timer.timeout.connect(self._look)
        self._timer.start(LOOK_EVERY_MS)
        self._watched()
        return True

    def _watched(self):
        """the questions' folder made when it is not there, and watched (again, after it was taken away and made anew)"""
        folder = self._folder()
        try:
            os.makedirs(folder, exist_ok=True)
        except OSError:
            return
        if self._watch is not None and folder not in self._watch.directories():
            self._watch.addPath(folder)

    def _folder(self):
        return os.path.join(self._org.pluginDataPath(), "ToolRunner")

    def _answer(self, ask_id, text="ok"):
        done = os.path.join(self._folder(), f"done {ask_id}.txt")
        with open(done + ".part", "w", encoding="utf-8") as f:
            f.write(text)
        os.replace(done + ".part", done)

    def _set(self, flag, mod):
        """the mod switched on ("1") or off in Mod Organizer itself; the answer is how it stands afterwards and how it stood
        before (Mod Organizer's list, which a tick reaches before the profile's file does)"""
        mods = self._org.modList()
        try:
            was = bool(mods.state(mod) & mobase.ModState.ACTIVE)
            mods.setActive(mod, flag == "1")
            on = bool(mods.state(mod) & mobase.ModState.ACTIVE)
        except Exception:
            return "set ?"
        return f"set {1 if on else 0} was {1 if was else 0}"

    def _states(self):
        """every mod's and plugin's tick as Mod Organizer holds it now (None: it could not be read)"""
        try:
            mods = self._org.modList()
            plugins = self._org.pluginList()
            states = {"mod " + m: bool(mods.state(m) & mobase.ModState.ACTIVE) for m in mods.allMods()}
            states.update({"plugin " + p: plugins.state(p) == mobase.PluginState.ACTIVE for p in plugins.pluginNames()})
            return states
        except Exception:
            return None

    def _put_back(self, before, lost):
        """each tick named in lost set again as it stood before, in Mod Organizer itself (mods first, so a plugin a mod brings
        is listed again when its tick is set); the ticks that do not read back so - each tick set on its own, so one Mod
        Organizer refuses never counts against another that took (all of them only when the lists cannot be read at all)"""
        try:
            mods = self._org.modList()
            plugins = self._org.pluginList()
        except Exception:
            return list(lost)
        for key in sorted(lost, key=lambda k: not k.startswith("mod ")):
            kind, name = key.split(" ", 1)
            try:
                if kind == "mod":
                    mods.setActive(name, before[key])
                else:
                    plugins.setState(name, mobase.PluginState.ACTIVE if before[key] else mobase.PluginState.INACTIVE)
            except Exception:
                pass
        now = self._states()
        return list(lost) if now is None else [k for k in lost if now.get(k) != before[k]]

    def _kept_tag(self):
        """this Mod Organizer's instance and profile, so a kept copy belongs to the one it was made in (one plugins folder
        serves every instance and profile of an install)"""
        key = os.path.normcase(os.path.normpath(self._org.basePath())) + "\n" + self._org.profileName()
        return hashlib.sha1(key.encode("utf-8")).hexdigest()[:12]

    @staticmethod
    def _keep(path, states):
        """the ticks written to the copy at path, whole or not at all; whether they were"""
        try:
            with open(path + ".part", "w", encoding="utf-8") as f:
                json.dump(states, f)
            os.replace(path + ".part", path)
            return True
        except OSError:
            return False

    def _drop_kept(self, own, on_disk):
        """the asker's own copy, and every copy of this instance and profile whose ticks were put back AND are read off disk
        now (on_disk: what the read-in just read from the files) - each copy's own ticks compared, never taken on its name;
        a copy with a tick not on disk, one that cannot be read, or another Mod Organizer's, stays"""
        tag = self._kept_tag()
        try:
            names = [n for n in os.listdir(self._folder()) if n.startswith(f"kept {tag} ") and n.endswith(" back.json")]
        except OSError:
            names = []
        for path in [own] + [os.path.join(self._folder(), n) for n in names]:
            if path != own:
                try:
                    with open(path, encoding="utf-8") as f:
                        saved = json.load(f)
                except (OSError, ValueError):
                    continue
                # every tick of the copy read back off disk as it holds it: one missing from the files is no proof
                if not isinstance(saved, dict) or not all(k in on_disk and on_disk[k] == v for k, v in saved.items()):
                    continue
            try:
                os.remove(path)
            except OSError:
                pass

    @staticmethod
    def _names(keys):
        """the ticks for an answer: the first ten, then how many more"""
        shown = list(keys[:10]) + ([f"{len(keys) - 10} more"] if len(keys) > 10 else [])
        return "|".join(shown)

    def _mine(self, base, profile):
        here = os.path.normcase(os.path.normpath(self._org.basePath()))
        # (a profile is a folder: Windows tells no "default" from a "Default")
        return here == os.path.normcase(os.path.normpath(base)) and os.path.normcase(profile) == os.path.normcase(self._org.profileName())

    def _finished(self, a_id, a_keep, a_before, a_kept):
        if not a_keep:
            self._answer(a_id)
            return
        after = self._states()
        if after is None:
            self._answer(a_id, "unread " + os.path.basename(a_kept))
            return
        # (a mod or plugin gone from the lists - its folder deleted meanwhile - is no tick lost)
        lost = sorted(k for k, v in a_before.items() if k in after and after[k] != v)
        if not lost:
            # the files on disk held all Mod Organizer held: this copy goes, and with it every older copy
            # of this instance and profile whose ticks were put back (those files hold them by now)
            self._drop_kept(a_kept, after)
            self._answer(a_id, "kept")
            return
        # a tick the read-in took out is put back in Mod Organizer itself, which saves it on its own a moment
        # later; the copy is marked put back and stays until a later read-in finds every tick on disk. Ticks
        # that did not take are named apart (only those), so the run never tells the player one is back
        still = self._put_back(a_before, lost)
        if not still:
            try:
                os.replace(a_kept, a_kept[:-len(".json")] + " back.json")
            except OSError:
                pass
            self._answer(a_id, "lost " + self._names(lost))
        else:
            self._answer(a_id, "unrestored " + self._names(still))

    def _look(self):
        self._watched()
        if self._refreshing is not None and time.monotonic() - self._refreshing < REFRESH_LIMIT_S:
            return
        self._refreshing = None
        self._asked = None
        try:
            names = [n for n in os.listdir(self._folder()) if n.startswith("ask ") and n.endswith(".txt")]
        except OSError:
            return
        for name in names:
            ask_id = name[len("ask "):-len(".txt")]
            path = os.path.join(self._folder(), name)
            try:
                with open(path, encoding="utf-8") as f:
                    what, base, profile = f.read().strip().split("\n")
                # another Mod Organizer's question stays for that one to answer
                if not self._mine(base, profile):
                    continue
                stale = time.time() - os.path.getmtime(path) > ASK_LIVES_S
                os.remove(path)
                if stale:
                    continue
                if what in ("refresh", "refresh keep"):
                    self._refreshing = time.monotonic()
                    self._asked = ask_id
                    # "refresh keep": what Mod Organizer holds before it reads the files back in is kept, and compared after. It
                    # writes a pending change first; when that write failed (it shows its error and goes on), the read takes the
                    # change back out - said in the answer, so the run never writes over a change it would lose
                    keep = what == "refresh keep"
                    before = self._states() if keep else None
                    # (kept on disk before the read-in, so a tick it takes out is never only in memory; ticks that cannot be read,
                    # or a copy that cannot be written, mean no read-in at all - the run stops, and nothing of Mod Organizer's changes)
                    kept_file = os.path.join(self._folder(), f"kept {self._kept_tag()} {ask_id}.json")
                    if keep and (before is None or not self._keep(kept_file, before)):
                        self._refreshing = None
                        self._asked = None
                        self._answer(ask_id, "unkept")
                        return

                    def finished(a_id=ask_id, a_keep=keep, a_before=before, a_kept=kept_file):
                        # a refresh given up on (its run has gone) leaves no answer behind
                        if self._asked != a_id:
                            return
                        self._refreshing = None
                        self._asked = None
                        try:
                            self._finished(a_id, a_keep, a_before, a_kept)
                        except OSError:
                            # (no answer: the run waits out its time and says so)
                            pass

                    self._org.onNextRefresh(finished, False)
                    self._org.refresh(False)
                    return
                if what.startswith("set ") and what[4:6] in ("1 ", "0 "):
                    self._answer(ask_id, self._set(what[4], what[6:]))
                    continue
                self._answer(ask_id)
            except Exception:
                # whatever Mod Organizer refused: this question goes unanswered (the run says so), the next one is heard - an error
                # that left this method would end Mod Organizer's timer, or Mod Organizer
                self._refreshing = None

    def name(self):
        return NAME

    def displayName(self):
        return NAME

    def author(self):
        return "izzydoingit"

    def description(self):
        return self.tr("Opens Tool Runner on this profile.")

    def tooltip(self):
        return self.description()

    def version(self):
        return mobase.VersionInfo(1, 0, 0)

    def settings(self):
        return []

    def icon(self):
        # the program's own icon as Windows shows it (Qt reads no picture out of an .exe itself: the menu had an empty place there)
        try:
            return QFileIconProvider().icon(QFileInfo(PROGRAM))
        except Exception:
            return QIcon()

    def tr(self, text):
        return QCoreApplication.translate("ToolRunner", text)

    def display(self):
        if not os.path.exists(PROGRAM):
            QMessageBox.warning(None, NAME, self.tr("The program was moved or removed. Add this entry again from its Settings, or delete toolrunner.py from Mod Organizer's plugins folder."))
            return
        args = [PROGRAM, "--for-profile", self._org.profileName(), "--mo2", QCoreApplication.applicationFilePath(), "--base", self._org.basePath()]
        try:
            subprocess.Popen(args, cwd=os.path.dirname(PROGRAM), close_fds=True, creationflags=subprocess.CREATE_NO_WINDOW | BREAKAWAY)
        except OSError:
            # a job that allows no breakaway
            try:
                subprocess.Popen(args, cwd=os.path.dirname(PROGRAM), close_fds=True, creationflags=subprocess.CREATE_NO_WINDOW)
            except OSError as e:
                # (blocked by an antivirus program, or damaged: said, not left to Mod Organizer as an error of its own)
                QMessageBox.warning(None, NAME, self.tr("Windows could not start the program:") + f" {e.strerror or e}")


def createPlugin():
    return Entry()
