# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
"""The companion (Runner.Core/AddOn/menu.py) with the real Qt - its watcher of the questions' folder, its timer, the menu's icon - and a
stand-in for Mod Organizer. Needs PyQt6 (pip install PyQt6).

    python src/AddOn.Tests/test_with_qt.py ["Tool Runner.exe"]
"""

import os
import shutil
import sys
import tempfile
import time
import types
from pathlib import Path

mobase = types.ModuleType("mobase")
mobase.IPluginTool = object
mobase.VersionInfo = lambda *a: a
mobase.ModState = types.SimpleNamespace(ACTIVE=2)
mobase.PluginState = types.SimpleNamespace(ACTIVE=2, INACTIVE=1)
sys.modules["mobase"] = mobase

from PyQt6.QtCore import QTimer  # noqa: E402
from PyQt6.QtWidgets import QApplication  # noqa: E402

app = QApplication([])
source = Path(__file__).resolve().parent.parent / "Runner.Core" / "AddOn" / "menu.py"
menu = {"__name__": "menu"}
exec(compile(source.read_text(encoding="utf-8"), str(source), "exec"), menu)
top = tempfile.mkdtemp(prefix="companion qt ä ")


class Organizer:
    def __init__(self): self.on, self.later = {"A"}, []
    def pluginDataPath(self): return top
    def basePath(self): return top
    def profileName(self): return "Mine"
    def modList(self): return self
    def pluginList(self): return types.SimpleNamespace(pluginNames=lambda: [])
    def allMods(self): return ["A", "B"]
    def state(self, mod): return 2 if mod in self.on else 0
    def setActive(self, mod, on): (self.on.add if on else self.on.discard)(mod)
    def onNextRefresh(self, fn, _now): self.later.append(fn)
    def refresh(self, _save): QTimer.singleShot(300, self.later.pop())


def until(cond, limit):
    """Qt's own loop turned until it is so; how long that took"""
    begun = time.monotonic()
    while time.monotonic() - begun < limit and not cond():
        app.processEvents()
        time.sleep(0.002)
    return time.monotonic() - begun


entry = menu["Entry"]()
entry.init(Organizer())
folder = os.path.join(top, "ToolRunner")


def ask(ask_id, what, answer, within):
    # (as the program writes it: whole at once, by a rename)
    part, done = os.path.join(folder, "part"), os.path.join(folder, f"done {ask_id}.txt")
    with open(part, "w", encoding="utf-8", newline="") as f:
        f.write(f"{what}\n{top}\nMine")
    os.replace(part, os.path.join(folder, f"ask {ask_id}.txt"))
    took = until(lambda: os.path.exists(done), 10)
    got = Path(done).read_text(encoding="utf-8") if os.path.exists(done) else None
    print(f"  {what!r}: {got!r} after {took * 1000:.0f} ms")
    assert got == answer and took < within, f"expected {answer!r} within {within} s"


try:
    # heard by the watcher at once, never only by the slow look every two seconds
    ask(1, "ping", "ok", 1)
    ask(2, "set 0 A", "set 0 was 1", 1)
    ask(3, "set 1 B", "set 1 was 0", 1)
    ask(4, "refresh", "ok", 2)
    ask(5, "refresh keep", "kept", 2)
    # the folder taken away: made again at the slow look, and heard in again
    shutil.rmtree(folder)
    until(lambda: os.path.isdir(folder), 6)
    ask(6, "ping", "ok", 3)
    if len(sys.argv) > 1:
        menu["PROGRAM"] = os.path.abspath(sys.argv[1])
        icon = entry.icon()
        plain = menu["QIcon"](menu["PROGRAM"]).pixmap(32, 32).isNull()
        print(f"  the program's icon: {icon.pixmap(32, 32).width()} pixels wide; read as a picture it is {'none' if plain else 'one'}")
        assert not icon.isNull() and not icon.pixmap(32, 32).isNull(), "the menu shows the program's icon"
    print("the companion with the real Qt: as it should be")
finally:
    entry._timer.stop()
    shutil.rmtree(top, True)
