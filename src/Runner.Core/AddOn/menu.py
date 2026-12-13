"""Tool Runner's entry in Mod Organizer's Tools menu. Author: izzydoingit.

Opens the program's window on the profile Mod Organizer shows. The program writes the line below when it adds this file; to take the entry
out, delete this file from Mod Organizer's plugins folder.

It is also the companion: a run that keeps Mod Organizer open (an option) writes "ask <id>.txt" into this plugin's data folder, naming the instance and
profile it runs on. Only that Mod Organizer answers. "ping" is answered at once; "refresh" reads the mod and plugin lists back in, without saving them
first, and is answered when that is over; "set 1 <mod>" / "set 0 <mod>" switches that mod on or off in Mod Organizer itself (nothing written under it)
and answers how the mod stands now and how it stood before ("set 1 was 0").
"""

import os
import subprocess
import time

import mobase

try:
    from PyQt6.QtCore import QCoreApplication, QFileSystemWatcher, QTimer
    from PyQt6.QtGui import QIcon
    from PyQt6.QtWidgets import QMessageBox
except ImportError:
    from PyQt5.QtCore import QCoreApplication, QFileSystemWatcher, QTimer
    from PyQt5.QtGui import QIcon
    from PyQt5.QtWidgets import QMessageBox

PROGRAM = r"@PROGRAM@"
NAME = "Tool Runner"

# it must outlive the Mod Organizer a run closes, should that Mod Organizer sit in a job
BREAKAWAY = 0x01000000
# A question is heard the moment Windows says the folder changed; this slow look is only for a change Windows' notice missed
# (a watcher can lose one) or a folder made again since - well inside the run's five-second wait for a ping
LOOK_EVERY_MS = 2000
# a refresh Mod Organizer never finished is given up after this long, and the next question is heard again
REFRESH_LIMIT_S = 180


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

    def _mine(self, base, profile):
        here = os.path.normcase(os.path.normpath(self._org.basePath()))
        return here == os.path.normcase(os.path.normpath(base)) and profile == self._org.profileName()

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
                os.remove(path)
                if what == "refresh":
                    self._refreshing = time.monotonic()
                    self._asked = ask_id

                    def finished(a_id=ask_id):
                        # a refresh given up on (its run has gone) leaves no answer behind
                        if self._asked != a_id:
                            return
                        self._refreshing = None
                        self._asked = None
                        self._answer(a_id)

                    self._org.onNextRefresh(finished, False)
                    self._org.refresh(False)
                    return
                if what.startswith("set ") and what[4:6] in ("1 ", "0 "):
                    self._answer(ask_id, self._set(what[4], what[6:]))
                    continue
                self._answer(ask_id)
            except Exception:
                # whatever Mod Organizer refused: this question goes unanswered (the run says so), the next one is heard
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
        return QIcon(PROGRAM)

    def tr(self, text):
        return QCoreApplication.translate("ToolRunner", text)

    def display(self):
        if not os.path.exists(PROGRAM):
            QMessageBox.warning(None, NAME, self.tr("The program was moved or removed. Add this entry again from its Settings."))
            return
        args = [PROGRAM, "--for-profile", self._org.profileName(), "--mo2", QCoreApplication.applicationFilePath(), "--base", self._org.basePath()]
        try:
            subprocess.Popen(args, cwd=os.path.dirname(PROGRAM), close_fds=True, creationflags=subprocess.CREATE_NO_WINDOW | BREAKAWAY)
        except OSError:
            # a job that allows no breakaway
            subprocess.Popen(args, cwd=os.path.dirname(PROGRAM), close_fds=True, creationflags=subprocess.CREATE_NO_WINDOW)


def createPlugin():
    return Entry()
