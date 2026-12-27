# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
"""The companion's Mod Organizer side (Runner.Core/AddOn/menu.py: the Tools menu entry that answers a run) against a stand-in for
Mod Organizer and Qt.

    python src/AddOn.Tests/test_plugin.py
"""

import importlib.util
import os
import shutil
import sys
import tempfile
import types
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
ADDON = HERE.parent / "Runner.Core" / "AddOn"


class Watcher:
    """Windows' notice that a folder changed: here it never comes, the slow look is called by hand"""
    def __init__(self, *_a): self._dirs = []
    def directories(self): return self._dirs
    def addPath(self, path): self._dirs.append(path); return True


# what a message box said
said = []


def stand_in():
    """The modules the add-on imports, as far as it uses them."""
    def module(name, **what):
        m = types.ModuleType(name)
        m.__dict__.update(what)
        sys.modules[name] = m
    module("mobase", IPluginTool=object, VersionInfo=lambda *v: v, PluginSetting=lambda *a: a,
           ModState=types.SimpleNamespace(ACTIVE=2), PluginState=types.SimpleNamespace(ACTIVE=2))
    module("PyQt6")
    module("PyQt6.QtCore", QCoreApplication=types.SimpleNamespace(translate=lambda _c, text: text, applicationFilePath=lambda: "MO2.exe"),
           QFileInfo=lambda p: p, QFileSystemWatcher=Watcher,
           QTimer=types.SimpleNamespace(singleShot=lambda _ms, _fn: None))
    module("PyQt6.QtWidgets", QMessageBox=types.SimpleNamespace(warning=lambda *a: said.append(a[2])),
           QFileIconProvider=lambda: types.SimpleNamespace(icon=lambda info: ("icon of", info)))
    module("PyQt6.QtGui", QIcon=lambda *a: a)


def load(name, file):
    spec = importlib.util.spec_from_file_location(name, ADDON / file)
    m = importlib.util.module_from_spec(spec)
    sys.modules[name] = m
    spec.loader.exec_module(m)
    return m


stand_in()
companion = load("companion", "menu.py")


class Organizer:
    """What the companion asks of Mod Organizer."""

    def __init__(self, top):
        self.top, self.profile, self.on, self.refreshed = top, "Mine", {"Preset"}, []

    def profileName(self): return self.profile
    def basePath(self): return str(self.top / "MO2")
    def pluginDataPath(self): return str(self.top / "data")
    def refresh(self, _save): pass
    def onNextRefresh(self, fn, _now): self.refreshed.append(fn)
    def modList(self): return self
    def pluginList(self): return types.SimpleNamespace(pluginNames=lambda: [])
    def allMods(self): return [p.name for p in (self.top / "mods").iterdir()]
    def allModsByProfilePriority(self): return self.allMods()
    def state(self, mod): return 2 if mod in self.on else 0

    def setActive(self, mod, on):
        if not (self.top / "mods" / mod).is_dir():
            raise RuntimeError("no such mod")
        (self.on.add if on else self.on.discard)(mod)
        return True


class Case(unittest.TestCase):
    def setUp(self):
        self.top = Path(tempfile.mkdtemp(prefix="companion pröfiles "))
        self.addCleanup(shutil.rmtree, self.top, True)
        for d in ("mods/Preset", "data"):
            (self.top / d).mkdir(parents=True)
        self.mo2 = Organizer(self.top)

    def write(self, name, text):
        p = self.top / name
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(text, encoding="utf-8")
        return p


class Companion(Case):
    def setUp(self):
        super().setUp()
        self.folder = self.top / "data" / "ToolRunner"
        self.folder.mkdir(parents=True)
        self.entry = companion.createPlugin()
        self.entry._org = self.mo2

    def ask(self, what, ask_id="1", base=None, profile="Mine", age=0):
        p = self.write(f"data/ToolRunner/ask {ask_id}.txt", "\n".join((what, base or str(self.top / "MO2"), profile)))
        if age:
            os.utime(p, (p.stat().st_mtime - age,) * 2)

    def answer(self, ask_id="1"):
        p = self.folder / f"done {ask_id}.txt"
        return p.read_text(encoding="utf-8") if p.is_file() else None

    def test_a_question_is_answered_and_taken_away(self):
        self.ask("ping")
        self.entry._look()
        self.assertEqual("ok", self.answer())
        self.assertEqual(["done 1.txt"], [p.name for p in self.folder.iterdir()])

    def test_anothers_question_stays(self):
        self.ask("ping", "1", profile="Other")
        self.ask("ping", "2", base=str(self.top / "Another MO2"))
        self.entry._look()
        self.assertEqual({"ask 1.txt", "ask 2.txt"}, {p.name for p in self.folder.iterdir()})

    def test_a_profile_is_a_folder_whatever_its_letters_case(self):
        # (os.path.normcase as Windows has it, wherever this runs)
        import ntpath
        self.addCleanup(setattr, companion.os.path, "normcase", companion.os.path.normcase)
        companion.os.path.normcase = ntpath.normcase
        self.ask("ping", profile="mINE")
        self.entry._look()
        self.assertEqual("ok", self.answer())
        self.ask("ping", "2", profile="Mine 2")
        self.entry._look()
        self.assertIsNone(self.answer("2"))

    def test_the_menu_shows_the_programs_own_icon(self):
        self.assertEqual(("icon of", companion.PROGRAM), self.entry.icon())

    def test_a_program_windows_will_not_start_is_said(self):
        there = self.write("Tool Runner.exe", "")
        self.addCleanup(setattr, companion, "PROGRAM", companion.PROGRAM)
        companion.PROGRAM = str(there)
        tries = []

        def refused(args, **kw):
            tries.append((args, kw.get("creationflags")))
            raise OSError(5, "Access is denied")
        self.addCleanup(setattr, companion, "subprocess", companion.subprocess)
        companion.subprocess = types.SimpleNamespace(Popen=refused, CREATE_NO_WINDOW=0x08000000)
        said.clear()
        self.entry.display()
        self.assertEqual([0x09000000, 0x08000000], [t[1] for t in tries], "once out of the job, once inside it")
        self.assertEqual(["Windows could not start the program: Access is denied"], said)
        self.assertEqual([str(there), "--for-profile", "Mine", "--mo2", "MO2.exe", "--base", self.mo2.basePath()], tries[0][0])
        companion.PROGRAM = str(self.top / "gone.exe")
        self.entry.display()
        self.assertEqual(2, len(tries), "one that is gone is not tried")
        self.assertIn("moved or removed", said[-1])
        self.assertIn("delete toolrunner.py from Mod Organizer's plugins folder", said[-1], "and how to be rid of the entry")

    def test_nothing_a_question_holds_ends_the_plugin(self):
        import random
        rnd = random.Random(7)
        words = ["ping", "refresh", "refresh keep", "set 1 Preset", "set 0 ", "set 2 x", "set 1 ..\\..", "", "\0", "ä日本", "set 1 " + "x" * 9000, "refresh keep now"]
        for i in range(400):
            parts = [rnd.choice(words), rnd.choice([str(self.top / "MO2"), "", "\0", "x"]), rnd.choice(["Mine", "", "Mine\n", "\0"])]
            raw = "\n".join(parts).encode("utf-8")
            if rnd.random() < .3:
                raw = bytes(rnd.randrange(256) if rnd.random() < .1 else b for b in raw)
            (self.folder / f"ask {i}.txt").write_bytes(raw)
            self.entry._look()
            while self.mo2.refreshed:
                self.mo2.refreshed.pop()()
        self.ask("ping", "last")
        self.entry._look()
        self.assertEqual("ok", self.answer("last"))

    def test_a_mod_is_switched_and_said_as_it_stands(self):
        self.ask("set 0 Preset")
        self.entry._look()
        self.assertEqual("set 0 was 1", self.answer())
        self.assertNotIn("Preset", self.mo2.on)
        self.ask("set 1 not there")
        self.entry._look()
        self.assertEqual("set ?", self.answer())

    def test_a_question_nobody_waits_for_switches_nothing(self):
        self.ask("set 0 Preset", age=companion.ASK_LIVES_S + 60)
        self.entry._look()
        self.assertIn("Preset", self.mo2.on)
        self.assertEqual([], list(self.folder.iterdir()))

    def test_a_refresh_is_answered_at_its_end(self):
        self.ask("refresh")
        self.entry._look()
        self.assertIsNone(self.answer())
        self.ask("ping", "2")
        self.entry._look()
        self.assertIsNone(self.answer("2"), "nothing else is answered meanwhile")
        self.mo2.refreshed.pop()()
        self.entry._look()
        self.assertEqual(("ok", "ok"), (self.answer(), self.answer("2")))

    def test_a_refresh_that_never_ends_is_given_up(self):
        self.ask("refresh")
        self.entry._look()
        self.entry._refreshing -= companion.ASK_LIVES_S + 1
        self.ask("ping", "2")
        self.entry._look()
        self.assertEqual("ok", self.answer("2"))

    def test_a_question_half_written_is_left_for_the_next_look(self):
        self.write("data/ToolRunner/ask 1.txt", "ping\n")
        self.entry._look()
        self.ask("ping")
        self.entry._look()
        self.assertEqual("ok", self.answer())


if __name__ == "__main__":
    os.chdir(tempfile.gettempdir())
    unittest.main()
