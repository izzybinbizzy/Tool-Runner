"""Both add-ons' Mod Organizer side (Runner.Core/AddOn/init.py: Root Builder Profiles, menu.py: the Tools menu entry and companion)
against a stand-in for Mod Organizer and Qt.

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

timers, boxes = [], []


class Box:
    class StandardButton:
        Yes, No = 1, 2
    answer = 2

    @staticmethod
    def question(_parent, _title, text):
        boxes.append(("question", text))
        return Box.answer

    @staticmethod
    def information(_parent, _title, text):
        boxes.append(("information", text))

    @staticmethod
    def warning(_parent, _title, text):
        boxes.append(("warning", text))


class Asked:
    name = "My Preset"

    @staticmethod
    def getText(*_a):
        return Asked.name, Asked.name is not None


def stand_in():
    """The modules the add-on imports, as far as it uses them."""
    def module(name, **what):
        m = types.ModuleType(name)
        m.__dict__.update(what)
        sys.modules[name] = m
    module("mobase", IPluginTool=object, VersionInfo=lambda *v: v, PluginSetting=lambda *a: a, ModState=types.SimpleNamespace(ACTIVE=2),
           PluginRequirementFactory=types.SimpleNamespace(pluginDependency=lambda names: names))
    module("PyQt6")
    module("PyQt6.QtCore", QCoreApplication=types.SimpleNamespace(translate=lambda _c, text: text),
           QTimer=types.SimpleNamespace(singleShot=lambda ms, fn: timers.append((ms, fn))))
    module("PyQt6.QtWidgets", QInputDialog=Asked, QLineEdit=types.SimpleNamespace(EchoMode=types.SimpleNamespace(Normal=0)), QMessageBox=Box)
    module("PyQt6.QtGui", QIcon=lambda *a: a)


def load(name, file, **where):
    spec = importlib.util.spec_from_file_location(name, ADDON / file, **where)
    m = importlib.util.module_from_spec(spec)
    sys.modules[name] = m
    spec.loader.exec_module(m)
    return m


stand_in()
addon = load("addon", "init.py", submodule_search_locations=[str(ADDON)])
companion = load("companion", "menu.py")
core = sys.modules["addon.core"]


class Organizer:
    """What the add-on asks of Mod Organizer."""

    def __init__(self, top):
        self.top, self.profile, self.on, self.options = top, "Mine", {"Preset"}, {}
        self.enabled, self.lists_broken, self.refreshed = True, False, []

    def profileName(self): return self.profile
    def basePath(self): return str(self.top / "MO2")
    def profilePath(self): return str(self.top / "profiles" / self.profile)
    def overwritePath(self): return str(self.top / "overwrite")
    def modsPath(self): return str(self.top / "mods")
    def pluginDataPath(self): return str(self.top / "data")
    def pluginSetting(self, plugin, key): return self.options.get((plugin, key))
    def isPluginEnabled(self, _name): return self.enabled
    def managedGame(self): return self
    def gameDirectory(self): return types.SimpleNamespace(absolutePath=lambda: str(self.top / "Game"))
    def gameVersion(self): return "1.6.1170"
    def onFinishedRun(self, fn): self.finished = fn
    def onProfileChanged(self, fn): self.switched = fn
    def onUserInterfaceInitialized(self, fn): self.started = fn
    def refresh(self, _save): pass
    def onNextRefresh(self, fn, _now): self.refreshed.append(fn)
    def modList(self): return self

    def allModsByProfilePriority(self):
        if self.lists_broken:
            raise RuntimeError("no list")
        return [p.name for p in (self.top / "mods").iterdir()]

    def state(self, mod): return 2 if mod in self.on else 0

    def setActive(self, mod, on):
        if not (self.top / "mods" / mod).is_dir():
            raise RuntimeError("no such mod")
        (self.on.add if on else self.on.discard)(mod)


class Case(unittest.TestCase):
    def setUp(self):
        self.top = Path(tempfile.mkdtemp(prefix="root builder pröfiles "))
        for d in ("Game", "mods", "overwrite/Root", "data", "profiles/Mine"):
            (self.top / d).mkdir(parents=True)
        self.write("mods/Preset/Root/readme.txt", "x")
        timers.clear()
        boxes.clear()
        Box.answer, Asked.name = Box.StandardButton.No, "My Preset"
        self.game, self.asked = False, 0
        self.kept = core.game_running, core.recycle, addon.runner_running, core.runner_running
        core.game_running = self.game_running
        core.recycle = lambda paths: [p.unlink() for p in list(paths)] is not None
        addon.runner_running = core.runner_running = lambda: self.running_now
        self.running_now = False
        self.mo2 = Organizer(self.top)
        self.plugin = addon.createPlugin()
        self.assertTrue(self.plugin.init(self.mo2))
        self.build = core.rb_data_dir(self.top / "data", str(self.top / "Game"), "1.6.1170") / "BuildData.json"

    def tearDown(self):
        core.game_running, core.recycle, addon.runner_running, core.runner_running = self.kept
        shutil.rmtree(self.top, ignore_errors=True)

    def game_running(self):
        self.asked += 1
        return self.game

    def write(self, rel, text):
        p = self.top / rel
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(text, encoding="utf-8")
        return p

    def tick(self, most=50):
        """The timers that are due now, and those they set, as Qt would run them."""
        for _ in range(most):
            if not timers:
                return
            timers.pop(0)[1]()
        self.fail("the add-on never stopped looking again")

    def log(self):
        return "\n".join(p.read_text(encoding="utf-8") for p in (self.top / "data" / "RootBuilderProfiles").glob("*.txt"))


class Looks(Case):
    def start(self):
        self.mo2.started(None)
        self.tick()

    def test_it_loads_and_says_its_version_once(self):
        self.assertIn("version " + ".".join(map(str, self.plugin.version())), self.log())

    def test_a_clean_game_folder_costs_nothing(self):
        self.start()
        self.assertEqual(([], 0), (boxes, self.asked), "no box, and no program started to look for the game")

    def test_after_a_program_the_new_files_go_to_the_profiles_mod(self):
        self.start()
        self.write("overwrite/Root/new.log", "x")
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.assertTrue((self.top / "mods" / "Root Changes - Mine" / "Root" / "new.log").is_file())
        self.assertEqual(1, len(self.mo2.refreshed))
        self.mo2.refreshed.pop()()
        self.assertIn("Root Changes - Mine", self.mo2.on)
        self.assertEqual([], boxes)

    def test_it_waits_for_root_builders_clear_and_keeps_the_runs_profile(self):
        self.start()
        self.build.parent.mkdir(parents=True, exist_ok=True)
        self.build.write_text("{}")
        self.write("overwrite/Root/new.log", "x")
        self.mo2.finished("tool.exe", 0)
        timers.pop(0)[1]()
        self.assertEqual(3000, timers[0][0], "looked at again shortly")
        self.mo2.profile = "Other"
        self.build.unlink()
        self.tick()
        self.assertTrue((self.top / "mods" / "Root Changes - Mine" / "Root" / "new.log").is_file(), "the run's profile, not the one picked since")
        self.assertIsNone(self.mo2.refreshed[0] if self.mo2.refreshed else None, "and its tick waits for that profile")
        self.mo2.profile = "Mine"
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.mo2.refreshed.pop()()
        self.assertIn("Root Changes - Mine", self.mo2.on)

    def test_a_deploy_that_stays_ends_the_look(self):
        self.start()
        self.build.parent.mkdir(parents=True, exist_ok=True)
        self.build.write_text("{}")
        self.write("overwrite/Root/new.log", "x")
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.assertTrue((self.top / "overwrite" / "Root" / "new.log").is_file())

    def test_a_mod_list_that_does_not_read_moves_nothing(self):
        self.start()
        self.mo2.lists_broken = True
        self.write("overwrite/Root/new.log", "x")
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.assertTrue((self.top / "overwrite" / "Root" / "new.log").is_file())
        self.assertEqual([], boxes)

    def test_turned_off_it_does_nothing(self):
        self.start()
        self.mo2.enabled = False
        self.write("overwrite/Root/new.log", "x")
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.assertTrue((self.top / "overwrite" / "Root" / "new.log").is_file())


class Asks(Case):
    def test_a_preset_is_offered_once_and_a_no_is_kept(self):
        self.write("Game/enbseries.ini", "mine")
        self.mo2.started(None)
        self.tick()
        self.assertEqual(["question"], [b[0] for b in boxes])
        self.mo2.switched("a", "b")
        self.tick()
        self.assertEqual(1, len(boxes), "not asked again")
        self.plugin.display()
        self.assertEqual(2, len(boxes), "the Tools menu asks again")
        self.assertTrue((self.top / "Game" / "enbseries.ini").is_file())

    def test_a_yes_moves_it_and_ticks_the_mod(self):
        self.write("Game/enbseries.ini", "mine")
        Box.answer = Box.StandardButton.Yes
        self.mo2.started(None)
        self.tick()
        self.assertTrue((self.top / "mods" / "My Preset" / "Root" / "enbseries.ini").is_file())
        self.assertFalse((self.top / "Game" / "enbseries.ini").exists())
        self.mo2.refreshed.pop()()
        self.assertIn("My Preset", self.mo2.on)

    def test_no_box_comes_while_a_run_goes(self):
        self.write("Game/enbseries.ini", "mine")
        self.running_now = True
        self.mo2.started(None)
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.assertEqual([], boxes)

    def test_a_failed_look_is_said_and_the_next_one_works(self):
        self.mo2.started(None)
        self.tick()
        self.write("overwrite/Root/new.log", "x")
        real = core.Core.move_changes
        core.Core.move_changes = lambda *_a: 1 / 0
        try:
            self.mo2.finished("tool.exe", 0)
            self.tick()
        finally:
            core.Core.move_changes = real
        self.assertEqual(["warning"], [b[0] for b in boxes])
        self.assertIn("ZeroDivisionError", self.log())
        self.mo2.finished("tool.exe", 0)
        self.tick()
        self.assertTrue((self.top / "mods" / "Root Changes - Mine" / "Root" / "new.log").is_file())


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
