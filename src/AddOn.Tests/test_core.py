"""Root Builder Profiles' file work (Runner.Core/AddOn/core.py) in a scratch folder: no Mod Organizer, no game, nothing of the PC's own.

    python src/AddOn.Tests/test_core.py
"""

import importlib.util
import json
import os
import shutil
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("core", HERE.parent / "Runner.Core" / "AddOn" / "core.py")
core = importlib.util.module_from_spec(spec)
spec.loader.exec_module(core)


class Case(unittest.TestCase):
    def setUp(self):
        self.top = Path(tempfile.mkdtemp(prefix="root builder pröfiles "))
        self.game, self.mods, self.over, self.rb = (self.top / n for n in ("Game", "mods", "overwrite", "rb"))
        for d in (self.game / "Data", self.mods, self.over, self.rb):
            d.mkdir(parents=True)
        self.write(self.game / "SkyrimSE.exe", "the game")
        self.live, self.said, self.recycled = False, [], []
        self.real = core.recycle, core.runner_running
        core.recycle = self.bin
        core.runner_running = lambda: False
        self.core = self.make()

    def tearDown(self):
        core.recycle, core.runner_running = self.real
        shutil.rmtree(self.top, ignore_errors=True)

    def make(self):
        return core.Core(self.game, self.over, self.mods, self.rb, self.top / "state", ["Saves", "Data", "Data Files"], say=self.said.append, running=lambda: self.live)

    def bin(self, paths):
        paths = list(paths)
        self.recycled += [p.name for p in paths]
        for p in paths:
            p.unlink()
        return True

    @staticmethod
    def write(path, text):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        return path

    def text(self, *parts):
        return self.top.joinpath(*parts).read_text(encoding="utf-8")

    def snapshot(self, *names):
        self.write(self.rb / "GameData.json", json.dumps({n.lower(): {} for n in names}))


class Changes(Case):
    def test_a_profiles_new_files_go_into_its_own_mod(self):
        self.write(self.mods / "Preset" / "Root" / "readme.txt", "x")
        self.write(self.over / "Root" / "old.txt", "there before")
        self.assertTrue(self.core.first_start())
        self.write(self.over / "Root" / "enbseries" / "bloom.fx", "changed")
        self.write(self.over / "Root" / "new.log", "new")
        mod, moved, created = self.core.move_changes("Mine", ["Preset"])
        self.assertEqual(("Root Changes - Mine", 2, True), (mod, moved, created))
        self.assertEqual("changed", self.text("mods", mod, "Root", "enbseries", "bloom.fx"))
        self.assertEqual("there before", self.text("overwrite", "Root", "old.txt"), "what stood there at the first start stays")
        self.assertFalse((self.over / "Root" / "enbseries").exists(), "no empty folder is left")
        self.assertEqual(["Mine", mod], self.core.tick_owed(), "the new mod's tick is owed until it is done")
        self.core.tick_done()
        self.assertIsNone(self.make().tick_owed())

    def test_the_players_file_changed_since_is_taken_along(self):
        self.write(self.mods / "Preset" / "Root" / "readme.txt", "x")
        old = self.write(self.over / "Root" / "old.txt", "before")
        self.core.first_start()
        old.write_text("changed by the game", encoding="utf-8")
        mod, moved, _ = self.core.move_changes("Mine", ["Preset"])
        self.assertEqual(1, moved)
        self.assertEqual("changed by the game", self.text("mods", mod, "Root", "old.txt"))

    def test_what_is_not_the_profiles_change_is_set_aside_and_never_lost(self):
        self.write(self.mods / "Other ENB" / "Root" / "d3d11.dll", "enb")
        self.write(self.mods / "Preset" / "Root" / "readme.txt", "x")
        self.core.first_start()
        self.write(self.over / "Root" / "d3d11.dll", "enb")
        self.write(self.over / "Root" / "enblocal.ini", "written by an enb")
        mod, moved, _ = self.core.move_changes("Mine", ["Preset"])
        self.assertEqual((None, 0), (mod, moved))
        self.assertEqual(2, self.core.last_leftovers)
        box = next(p for p in (self.mods / core.LEFTOVERS).iterdir() if p.is_dir())
        self.assertEqual({"d3d11.dll", "enblocal.ini"}, {p.name for p in box.iterdir()})
        self.assertFalse((self.mods / core.LEFTOVERS / "Root").exists(), "nothing of it is ever deployed")

    def test_with_the_ticked_mods_unknown_only_copies_are_set_aside(self):
        self.core.first_start()
        self.write(self.over / "Root" / "enblocal.ini", "x")
        self.assertEqual(1, self.core.move_changes("Mine", None)[1])


    def test_a_file_held_open_does_not_keep_the_others_back(self):
        self.write(self.mods / "Preset" / "Root" / "readme.txt", "x")
        self.core.first_start()
        for name in ("a.log", "b.log", "c.log"):
            self.write(self.over / "Root" / name, name)
        with open(self.over / "Root" / "a.log", "a", encoding="utf-8"):
            mod, moved, _ = self.core.move_changes("Mine", ["Preset"])
            if os.name == "nt":
                self.assertEqual(2, moved, "Windows holds an open file where it is")
                self.assertTrue(any("a.log" in line and "next look" in line for line in self.said))
        self.core.move_changes("Mine", ["Preset"])
        for name in ("a.log", "b.log", "c.log"):
            self.assertEqual(name, self.text("mods", mod, "Root", name))


class Presets(Case):
    def test_a_preset_in_the_game_folder_moves_into_a_mod(self):
        self.write(self.game / "enbseries.ini", "mine")
        self.write(self.game / "enbseries" / "a.fx", "fx")
        self.write(self.game / "Data" / "enbseries.ini", "not at the top")
        self.write(self.rb / "Backup" / "enbseries.ini", "mine")
        self.snapshot("enbseries.ini", "skyrimse.exe")
        known, strays = self.core.scan_game([])
        self.assertEqual((["enbseries.ini"], ["enbseries\\a.fx"]), (list(known), list(strays)))
        created, copied = self.core.adopt({**known, **strays}, "My Preset", reset_snapshot=True)
        self.assertTrue(created)
        self.assertEqual("mine", self.text("mods", "My Preset", "Root", "enbseries.ini"))
        self.assertEqual("fx", self.text("mods", "My Preset", "Root", "enbseries", "a.fx"))
        self.assertFalse((self.game / "enbseries.ini").exists())
        self.assertFalse((self.game / "enbseries").exists())
        self.assertEqual("the game", self.text("Game", "SkyrimSE.exe"))
        self.assertFalse((self.rb / "GameData.json").exists(), "the old snapshot would bring the preset back")
        self.assertTrue(any(p.name.startswith("GameData before") for p in self.rb.iterdir()), "and it is set aside, never deleted")

    def test_nothing_is_judged_while_files_are_deployed_or_the_game_runs(self):
        self.write(self.game / "d3d11.dll", "x")
        self.live = True
        self.assertEqual(({}, {}), self.core.scan_game([]))
        with self.assertRaises(RuntimeError):
            self.core.adopt({"d3d11.dll": self.game / "d3d11.dll"}, "M")
        self.live = False
        self.write(self.rb / "BuildData.json", "{}")
        self.assertEqual(({}, {}), self.core.scan_game([]))
        with self.assertRaises(RuntimeError):
            self.core.adopt({"d3d11.dll": self.game / "d3d11.dll"}, "M")
        self.assertEqual("x", self.text("Game", "d3d11.dll"))

    def test_a_ticked_mods_own_file_is_no_stray(self):
        self.write(self.game / "enblocal.ini", "changed by the player")
        self.write(self.mods / "ENB" / "Root" / "enblocal.ini", "as the mod has it")
        self.assertEqual(({}, {}), self.core.scan_game(["ENB"]))
        self.assertEqual(["enblocal.ini"], list(self.core.scan_game([])[1]))

    def test_a_copy_of_a_mods_file_is_removed_and_never_adopted(self):
        dll = self.write(self.game / "dxgi.dll", "dxvk")
        self.write(self.mods / "DXVK" / "Root" / "dxgi.dll", "dxvk")
        files = {"dxgi.dll": dll}
        self.assertEqual({"dxgi.dll": "DXVK"}, self.core.copies_of_mod_roots(files))
        with self.assertRaises(RuntimeError):
            self.core.adopt(files, "Preset")
        self.assertEqual(1, self.core.remove_copies(files))
        self.assertFalse(dll.exists())
        self.assertEqual("dxvk", self.text("mods", "DXVK", "Root", "dxgi.dll"))

    def test_a_file_that_changed_since_is_never_removed(self):
        dll = self.write(self.game / "dxgi.dll", "dxvk")
        self.write(self.mods / "DXVK" / "Root" / "dxgi.dll", "dxvk")
        dll.write_text("mine", encoding="utf-8")
        with self.assertRaises(RuntimeError):
            self.core.remove_copies({"dxgi.dll": dll})
        self.assertEqual("mine", self.text("Game", "dxgi.dll"))

    def test_a_mod_that_holds_another_file_there_is_refused_whole(self):
        ini, fx = self.write(self.game / "enbseries.ini", "mine"), self.write(self.game / "enblocal.ini", "local")
        self.write(self.mods / "Theirs" / "Root" / "enbseries.ini", "theirs")
        with self.assertRaises(RuntimeError):
            self.core.adopt({"enbseries.ini": ini, "enblocal.ini": fx}, "Theirs")
        self.assertEqual("theirs", self.text("mods", "Theirs", "Root", "enbseries.ini"))
        self.assertFalse((self.mods / "Theirs" / "Root" / "enblocal.ini").exists(), "nothing of a refused set is copied")
        self.assertTrue(ini.exists() and fx.exists())

    def test_a_bin_that_refuses_leaves_the_files_where_they_are(self):
        ini = self.write(self.game / "enbseries.ini", "mine")
        core.recycle = lambda paths: False
        with self.assertRaises(RuntimeError):
            self.core.adopt({"enbseries.ini": ini}, "Preset")
        self.assertEqual("mine", self.text("Game", "enbseries.ini"))
        # the second try, the bin working again: the copy made before is the same file and no clash
        core.recycle = self.bin
        self.core.adopt({"enbseries.ini": ini}, "Preset")
        self.assertEqual("mine", self.text("mods", "Preset", "Root", "enbseries.ini"))
        self.assertFalse(ini.exists())

    def test_the_games_own_files_are_never_a_preset(self):
        for name in core.NEVER_MOVE:
            self.write(self.game / name, "x")
        self.snapshot(*core.NEVER_MOVE)
        self.assertEqual(({}, {}), self.core.scan_game([]))


    def test_what_root_builder_leaves_out_is_left_alone(self):
        for name in ("enblocal.ini", "reshade.ini", "dxgi.dll"):
            self.write(self.game / name, name)
        self.write(self.game / "enbcache" / "a" / "x.bin", "x")
        self.write(self.game / "enbseries" / "y.fx", "y")
        self.write(self.game / "Other tool" / "enbseries" / "z.fx", "z")
        def left(*exclusions):
            self.core = core.Core(self.game, self.over, self.mods, self.rb, self.top / "state", exclusions, running=lambda: False)
            return sorted(self.core.scan_game([])[1])
        everything = ["dxgi.dll", "enbcache\\a\\x.bin", "enblocal.ini", "enbseries\\y.fx", "reshade.ini"]
        self.assertEqual(everything, left("Data"))
        self.assertEqual(["dxgi.dll", "enbseries\\y.fx"], left("*.ini", "ENBCache"))
        self.assertEqual(["enblocal.ini", "enbseries\\y.fx", "reshade.ini"], left("enbcache/a", "r:.*\\.dll$"))
        self.assertEqual(everything, left("r:("), "a pattern that is none leaves nothing out")

    def test_the_whole_game_folder_is_not_listed(self):
        self.write(self.game / "enbseries.ini", "x")
        self.write(self.game / "Another game" / "deep" / "file.txt", "x")
        seen, walk = [], os.walk
        os.walk = lambda top, *a, **k: seen.append(str(top)) or walk(top, *a, **k)
        try:
            self.assertEqual(1, len(self.core.game_preset_files()))
        finally:
            os.walk = walk
        self.assertEqual([], seen)

    def test_a_snapshot_that_holds_something_else_is_none(self):
        for text in ("[]", "null", "", "{"):
            self.write(self.rb / "GameData.json", text)
            self.assertIsNone(self.core.rb_game_files())


class Small(Case):
    def test_a_state_that_does_not_read_is_no_state(self):
        for text in ("", "{", "[1]", "null", '"x"', '{"legacy": null}', '{"tick": 5}'):
            self.write(self.top / "state" / "state.json", text)
            self.write(self.over / "Root" / "a.txt", "x")
            self.write(self.mods / "Preset" / "Root" / "readme.txt", "x")
            c = self.make()
            c.first_start()
            c.finish_reset()
            c.tick_owed()
            c.move_changes("Mine", ["Preset"])

    def test_the_data_folder_is_root_builders_own(self):
        self.assertEqual("DGamesSkyrim_SE", core.path_safe("D:/Games/Skyrim SE"))
        self.assertEqual("1_6_1170_0", core.path_safe("1.6.1170.0"))


if __name__ == "__main__":
    os.chdir(tempfile.gettempdir())
    unittest.main()
