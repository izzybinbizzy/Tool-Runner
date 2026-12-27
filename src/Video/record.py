# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
# record.py <folder with the program> <where the takes go> [setup | run | extras]: installs the program on this desktop as a player does, with the real mouse, and records it. What
# was done and when goes into take.json beside the recording: the pointer, the pop-ups and the zooms are drawn from that in the cut, so they move smoothly
# whatever this PC's own picture rate is. A scene that cannot be done leaves a picture and the names on the screen, and the next one goes on.
# It has the PC for itself: C:\Modding is emptied, every folder and browser window closed, the screen's size changed. So it starts on GitHub's PCs alone
import ctypes, json, math, os, random, re, shutil, subprocess, sys, time, traceback, zipfile
if os.environ.get("GITHUB_ACTIONS") != "true":
	sys.exit("record.py empties C:/Modding and closes what is open: it runs on GitHub's PCs alone")
import imageio_ffmpeg, uiautomation as ua
from ctypes import wintypes

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
program, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
u = ctypes.windll.user32
FF = imageio_ffmpeg.get_ffmpeg_exe()
W, H = 1920, 1080
home = os.path.expanduser("~")
downloads = os.path.join(home, "Downloads")
ZIP = "Tool Runner 1.0.zip"
ua.SetGlobalSearchTimeout(8)


class DevMode(ctypes.Structure):
	_fields_ = [("name", ctypes.c_wchar * 32), ("spec", ctypes.c_ushort), ("driver", ctypes.c_ushort), ("size", ctypes.c_ushort), ("extra", ctypes.c_ushort), ("fields", ctypes.c_uint),
		("x", ctypes.c_int), ("y", ctypes.c_int), ("turn", ctypes.c_uint), ("fixed", ctypes.c_uint), ("color", ctypes.c_short), ("duplex", ctypes.c_short), ("yres", ctypes.c_short),
		("tt", ctypes.c_short), ("collate", ctypes.c_short), ("form", ctypes.c_wchar * 32), ("pixels", ctypes.c_ushort), ("bits", ctypes.c_uint), ("width", ctypes.c_uint),
		("height", ctypes.c_uint), ("flags", ctypes.c_uint), ("rate", ctypes.c_uint), ("rest", ctypes.c_uint * 8)]


def full_hd():
	mode = DevMode()
	mode.size = ctypes.sizeof(DevMode)
	mode.width, mode.height, mode.fields = W, H, 0x80000 | 0x100000
	print("screen:", u.ChangeDisplaySettingsW(ctypes.byref(mode), 0), u.GetSystemMetrics(0), "x", u.GetSystemMetrics(1))


def picture(name):
	subprocess.run([FF, "-hide_banner", "-loglevel", "error", "-y", "-f", "gdigrab", "-draw_mouse", "0", "-i", "desktop", "-frames:v", "1", os.path.join(out, name + ".png")], check=False)


def ease(x):
	x = min(1.0, max(0.0, x))
	return x * x * x * (x * (6 * x - 15) + 10)


class Take:
	def __init__(self, name):
		self.dir = os.path.join(out, name)
		os.makedirs(self.dir, exist_ok=True)
		self.events, self.name, self.path, self.shapes, self.over = [], name, [], [(0.0, "arrow")], None
		self.log = open(os.path.join(self.dir, "ffmpeg.txt"), "w", encoding="utf-8")
		self.ff = subprocess.Popen([FF, "-hide_banner", "-y", "-copyts", "-f", "gdigrab", "-framerate", "60", "-draw_mouse", "0", "-i", "desktop", "-vf", "showinfo,setpts=PTS-STARTPTS",
			"-fps_mode", "passthrough", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "10", "-pix_fmt", "yuv420p", os.path.join(self.dir, "take.mkv")], stdin=subprocess.PIPE, stdout=self.log, stderr=self.log)
		time.sleep(2.5)
		self.t0 = time.time()
		self.at = tuple(map(float, ua.GetCursorPos()))
		self.path.append((0.0, *self.at))

	def now(self):
		return time.time() - self.t0

	def note(self, do, **more):
		self.events.append({"t": round(self.now(), 3), "do": do, **more})

	def pop(self, text, at=None, num=None, kind="do", dur=3.4, lead=1.3):
		self.note("pop", text=text, at=rect(at), num=num, kind=kind, dur=dur)
		self.rest(lead)

	def zoom(self, on=None, dur=.8, most=1.8, fill=.62):
		self.note("zoom", on=rect(on), dur=dur, most=most, fill=fill)
		time.sleep(dur)

	def step(self, x, y):
		self.at = (x, y)
		u.SetCursorPos(round(x), round(y))
		self.path.append((round(self.now(), 4), round(x, 2), round(y, 2)))
		# (a PC with no mouse of its own shows no pointer and tells none: a hand over a link, a bar in a field, as Windows has it)
		look = "arrow"
		if self.over:
			(a, b, w, h), there = self.over
			look = there if a <= x <= a + w and b <= y <= b + h else "arrow"
		if look != self.shapes[-1][1]:
			self.shapes.append((round(self.now(), 3), look))

	# one stroke of a hand: off quickly, slower the nearer it gets, on a slight curve, never quite steady
	def stroke(self, q, dur, bend):
		p, began = self.at, time.time()
		dx, dy = q[0] - p[0], q[1] - p[1]
		far = math.hypot(dx, dy)
		a, b = random.uniform(0, 6.28), random.uniform(0, 6.28)
		while (k := (time.time() - began) / dur) < 1:
			e = ease(1 - (1 - k) ** 1.3)
			side = math.sin(math.pi * e ** .85) * bend
			shake = min(1.0, far / 300) * math.sin(math.pi * k) * .9
			self.step(p[0] + dx * e - dy * side + shake * math.sin(a + 21 * k), p[1] + dy * e + dx * side + shake * math.sin(b + 17 * k))
			time.sleep(.004)
		self.step(*q)

	def move(self, to):
		x, y, w, h = rect(to)
		kind = getattr(to, "ControlTypeName", "")
		if kind in ("HyperlinkControl", "EditControl") or not self.over:
			self.over = ((x, y, w, h), "hand" if kind == "HyperlinkControl" else "text" if kind == "EditControl" else "arrow")
		# (somewhere on it, not its middle)
		q = (x + w * random.gauss(.5, .1) if w < 260 else x + random.uniform(60, 150), y + h * min(.75, max(.25, random.gauss(.52, .1))))
		far = math.hypot(q[0] - self.at[0], q[1] - self.at[1])
		if far < 3:
			return
		dur = (.28 + .17 * math.log2(far / max(14, min(w, h, 60)) + 1)) * random.uniform(.92, 1.15)
		bend = random.choice((-1, 1)) * random.uniform(.03, .08)
		if far > 420 and random.random() < .6:
			# (a long way: a little too far or too short, and then put right)
			over = random.uniform(-.03, .035)
			self.stroke((q[0] + (q[0] - self.at[0]) * over + random.uniform(-6, 6), q[1] + (q[1] - self.at[1]) * over + random.uniform(-5, 5)), dur, bend)
			time.sleep(random.uniform(.05, .12))
			self.stroke(q, random.uniform(.2, .32), 0)
		else:
			self.stroke(q, dur, bend)

	# a while of reading or waiting: the hand is not still for long
	def rest(self, seconds):
		until = time.time() + seconds
		while (left := until - time.time()) > 0:
			if left > .9 and random.random() < .45:
				time.sleep(random.uniform(.25, .6))
				self.stroke((min(W - 5, max(5, self.at[0] + random.gauss(0, 9))), min(H - 5, max(5, self.at[1] + random.gauss(0, 7)))), random.uniform(.25, .5), .05)
			else:
				time.sleep(min(left, .5))

	def click(self, on, twice=False):
		self.move(on)
		time.sleep(random.uniform(.18, .42))
		for n in range(2 if twice else 1):
			self.note("click", at=[round(v, 1) for v in self.at], held=round(held := random.uniform(.07, .11), 3), second=bool(n))
			u.mouse_event(2, 0, 0, 0, 0)
			time.sleep(held)
			u.mouse_event(4, 0, 0, 0, 0)
			time.sleep(random.uniform(.08, .11))
		time.sleep(random.uniform(.12, .3))

	def type(self, text):
		for n, c in enumerate(text):
			ua.SendKeys("{Space}" if c == " " else "{" + c + "}" if c in "{}()+^%~" else c, waitTime=0)
			# (letters come quickly, signs are looked for)
			time.sleep(max(.045, random.gauss(.115, .035)) + (random.uniform(.12, .3) if c in ":\\ " else 0))

	def end(self):
		length = self.now()
		time.sleep(.5)
		self.ff.stdin.write(b"q")
		self.ff.stdin.flush()
		self.ff.wait(60)
		self.log.close()
		text = open(os.path.join(self.dir, "ffmpeg.txt"), encoding="utf-8", errors="replace").read()
		times = [int(m) / 1e6 - self.t0 for m in re.findall(r"\bn: *\d+ pts: *(\d+) ", text)]
		json.dump({"file": "take.mkv", "length": round(length, 3), "times": [round(t, 4) for t in times], "events": self.events, "path": self.path, "shapes": self.shapes}, open(os.path.join(self.dir, "take.json"), "w", encoding="utf-8"), indent=1)
		print(self.name, f"{length:.1f} s, {len(times)} pictures, {len(times) / max(1, length):.0f} a second")


def rect(a):
	if a is None or isinstance(a, (tuple, list)):
		return a
	r = a.BoundingRectangle
	return [r.left, r.top, r.right - r.left, r.bottom - r.top]


def names(root=None, depth=9):
	with open(os.path.join(out, "names.txt"), "a", encoding="utf-8") as f:
		f.write(f"\n===== {time.strftime('%H:%M:%S')}\n")
		for c, d in ua.WalkControl(root or ua.GetRootControl(), maxDepth=depth):
			if c.Name or c.AutomationId:
				f.write(f"{'  ' * d}{c.ControlTypeName} \"{c.Name[:70]}\" id={c.AutomationId} {rect(c)}\n")


def item(w, name):
	i = w.ListItemControl(RegexName="^" + re.escape(name))
	i.Exists(8)
	return i


def tidy():
	for w in ua.GetRootControl().GetChildren():
		if w.ClassName in ("ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS"):
			u.ShowWindow(w.NativeWindowHandle, 0)
		elif w.ClassName in ("CabinetWClass", "Chrome_WidgetWin_1"):
			u.PostMessageW(w.NativeWindowHandle, 0x10, 0, 0)


def open_page():
	browser = next(p for p in (r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", r"C:\Program Files\Microsoft\Edge\Application\msedge.exe") if os.path.exists(p))
	subprocess.Popen([browser, "--no-first-run", "--no-default-browser-check", "--force-renderer-accessibility", "--force-device-scale-factor=1.25", "--start-maximized",
		"--user-data-dir=" + os.path.join(os.environ["TEMP"], "browser"), "https://dotnet.microsoft.com/en-us/download/dotnet/10.0"])
	w = ua.WindowControl(searchDepth=1, RegexName=".*NET 10.*")
	print("page:", w.Exists(40))
	time.sleep(5)
	w.Maximize()
	time.sleep(1)
	return w


# the first thing of that name anywhere on the screen, once it is there and can be seen
def find(name, kinds=("ButtonControl",), root=None, seconds=25, good=lambda c: True):
	until = time.time() + seconds
	while True:
		for c, _ in ua.WalkControl(root or ua.GetRootControl(), maxDepth=22):
			if c.ControlTypeName in kinds and re.match(name, c.Name or "", re.I) and rect(c)[2] > 0 and not c.IsOffscreen and good(c):
				return c
		if time.time() > until:
			raise LookupError(f"not on the screen: {name}")
		time.sleep(.4)


def scene(t, w, table):
	t.note("chapter", name="3  Installing it")
	t.rest(.6)
	t.pop("Tool Runner needs .NET. It's free, straight from Microsoft.", None, "1 of 9", dur=4.4, lead=2.6)
	t.move([1300, 640, 10, 10])
	# (a wheel turned by hand: a few clicks, a breath, a few more)
	turn = 0
	while rect(table)[1] > 560 and turn < 30:
		for _ in range(random.randint(2, 4)):
			u.mouse_event(0x800, 0, 0, ctypes.c_uint(-120 & 0xffffffff), 0)
			turn += 1
			time.sleep(random.uniform(.06, .15))
		t.rest(random.uniform(.3, .75))
	t.rest(1)
	link = next(c for c, _ in ua.WalkControl(table, maxDepth=9) if c.ControlTypeName == "HyperlinkControl" and c.Name == "x64")
	x, y, _, h = rect(table)
	t.zoom([x, y - 130, 620, 260])
	t.pop("Under \".NET Desktop Runtime\", click x64.", link, "1 of 9", dur=3.4, lead=1.8)
	t.click(link)
	t.over = None
	t.zoom(None)
	t.note("mark", name="open file")
	opens = find("open file", ("ButtonControl", "HyperlinkControl", "TextControl"), seconds=60)
	t.rest(.8)
	x, y, a, h = rect(opens)
	t.zoom([x - 260, max(0, y - 120), 620, 260], most=1.6)
	t.pop("It's downloaded. Open it.", opens, "2 of 9", dur=3, lead=1.4)
	t.click(opens)
	t.note("mark", name="installer")
	d = ua.WindowControl(searchDepth=1, RegexName="Microsoft Windows Desktop Runtime")
	print("installer:", d.Exists(60))
	t.zoom(None)
	t.note("mark", name="installer there")
	go = find("^install$", root=d)
	t.rest(.5)
	t.zoom(d, most=1.6)
	t.pop("Then press Install.", go, "2 of 9", dur=3.2, lead=1.4)
	t.click(go)
	# (the one below, not the title bar's)
	close = find("^close$", root=d, seconds=120, good=lambda c: rect(c)[1] > rect(d)[1] + 200 and not any(b.Name == "Cancel" for b, _ in ua.WalkControl(d, maxDepth=6)))
	t.rest(1)
	t.pop("Done. .NET is in.", close, "2 of 9", kind="good", dur=2.8, lead=1.5)
	t.click(close)
	t.zoom(None)
	t.rest(.4)
	t.click(find("^close$", root=w, good=lambda c: rect(c)[1] < 70 and rect(c)[0] > W - 160))
	t.rest(.7)

	t.click(find("^file explorer", root=ua.PaneControl(searchDepth=1, ClassName="Shell_TrayWnd")))
	w = ua.WindowControl(searchDepth=1, ClassName="CabinetWClass")
	print("explorer:", w.Exists(20))
	t.rest(1.2)
	t.zoom(w, fill=.94)
	t.click(find("^downloads", ("TreeItemControl",), w))
	z = item(w, ZIP[:-4])
	t.rest(.8)
	t.pop("The Tool Runner zip: downloaded by hand, not with the mod manager button.", z, "3 of 9", dur=4.6, lead=2.2)
	t.click(z)
	t.rest(1.6)
	extract = find("^extract all", ("ButtonControl", "MenuItemControl", "SplitButtonControl"), w)
	t.pop("Extract all. Never run it from inside the zip.", extract, "4 of 9", dur=3.6)
	t.click(extract)
	d = ua.WindowControl(searchDepth=1, RegexName="(?i)extract compressed.*")
	print("dialog:", d.Exists(10))
	t.rest(.8)
	box = d.EditControl()
	t.zoom(d, most=1.6)
	t.pop("It gets a folder for itself: C:\\Modding\\Tool Runner.", box, "5 of 9", dur=5)
	t.click(box)
	ua.SendKeys("{Ctrl}a", waitTime=.2)
	t.type("C:\\Modding\\Tool Runner")
	t.rest(.7)
	t.pop("Not in the Skyrim folder. Not inside Mod Organizer.", None, "6 of 9", kind="bad", dur=3.8, lead=3.4)
	t.click(find("^extract$", root=d))
	t.note("mark", name="unpacking")
	w = ua.WindowControl(searchDepth=1, ClassName="CabinetWClass", RegexName="^Tool Runner")
	print("unpacked:", w.Exists(40))
	exe, fonts = item(w, "Tool Runner"), item(w, "Fonts")
	t.rest(1)
	t.zoom(w, fill=.94)
	t.pop("The program and its Fonts folder stay together.", fonts, "7 of 9", dur=3.6, lead=.9)
	t.move(fonts)
	t.rest(1.6)
	t.pop("Start it by itself, not through Mod Organizer.", exe, "8 of 9", dur=3.6)
	t.click(exe, twice=True)
	t.pop("If Windows warns about a program it doesn't know yet: More info, then Run anyway.", None, None, dur=5.2, lead=.1)
	t.note("mark", name="starting")
	p = ua.WindowControl(searchDepth=1, RegexName="^Tool Runner$", ClassName="Window")
	if not p.Exists(25):
		p = ua.WindowControl(searchDepth=1, RegexName="^Tool Runner$")
	new = find("^new setup", root=p)
	t.note("mark", name="started")
	t.rest(1.2)
	t.zoom(p, fill=.97)
	t.pop("That's it. Installed!", None, "9 of 9", kind="good", dur=3.6, lead=2.4)
	t.move(new)
	t.rest(2.8)


TOOL_RUNNER = r"C:\Modding\Tool Runner\Tool Runner.exe"


def app():
	p = ua.WindowControl(searchDepth=1, RegexName="^Tool Runner$")
	print("program:", p.Exists(40))
	find("^new setup", root=p)
	return p


def edit(name, root):
	return find(name, ("EditControl", "ComboBoxControl"), root)


# chapter 4: the first setup, on the PC Runner.Tests -stage has made ready
def scene_setup(t, p):
	t.note("chapter", name="4  The first setup")
	t.zoom(p, .1, fill=.97)
	t.rest(1)
	new = find("^new setup", root=p)
	t.pop("One setup is one Mod Organizer profile. Make the first one.", new, "1 of 5", dur=4, lead=1.8)
	t.click(new)
	d = find("^new setup$", ("WindowControl",))
	t.rest(.8)
	t.zoom(d, fill=.9)
	browse = find("^browse", root=d)
	t.pop("First, show it your Mod Organizer.", browse, "2 of 5", dur=3.4, lead=1.5)
	t.click(browse)
	t.note("mark", name="file box")
	pick = find("mod organizer|open|select", ("WindowControl",), seconds=20, good=lambda c: c.ClassName == "#32770")
	t.rest(1)
	t.zoom(pick, fill=.86)
	name = find("^file name", ("EditControl",), pick)
	t.click(name)
	t.type("C:\\Modding\\MO2")
	t.rest(.4)
	ua.SendKeys("{Enter}", waitTime=0)
	t.rest(1.2)
	x, y, w, h = rect(pick)
	# (further down the list: the wheel, over it)
	t.move([x + 300, y + 230, 40, 40])
	seen = lambda: [c for c, _ in ua.WalkControl(pick, maxDepth=12) if c.ControlTypeName == "ListItemControl" and re.match("^modorganizer", c.Name, re.I) and not c.IsOffscreen and rect(c)[1] + 26 < y + h - 85]
	for _ in range(12):
		if seen():
			break
		for _ in range(random.randint(1, 3)):
			u.mouse_event(0x800, 0, 0, ctypes.c_uint(-120 & 0xffffffff), 0)
			time.sleep(random.uniform(.07, .15))
		t.rest(random.uniform(.3, .6))
	t.rest(.4)
	t.click(seen()[0], twice=True)
	t.note("mark", name="picked")
	profile = edit("^profile$", d)
	until = time.time() + 20
	while time.time() < until and not profile.IsEnabled:
		time.sleep(.2)
	t.zoom(d, fill=.9)
	t.rest(.5)
	t.pop("The profile is there already. The name too.", profile, "2 of 5", kind="good", dur=3.2, lead=2.4)
	tools = find("^find the tools", root=d, good=lambda c: c.IsEnabled)
	t.pop("Now it looks for your modding tools.", tools, "3 of 5", dur=3.2, lead=1.4)
	t.click(tools)
	t.note("mark", name="looking")
	add = find("^add the ", root=d, seconds=60)
	t.rest(1.2)
	t.zoom(d, fill=.9)
	t.pop("Found! They weren't in Mod Organizer's list yet. One click adds them.", add, "4 of 5", dur=4.6, lead=2.4)
	t.click(add)
	t.rest(2.2)
	make = find("^make the setup", root=d)
	t.pop("And that's the setup.", make, "5 of 5", dur=3, lead=1.3)
	t.click(make)
	t.note("mark", name="making")
	until = time.time() + 40
	while time.time() < until and d.Exists(0, 0):
		time.sleep(.2)
	t.zoom(p, fill=.97)
	t.rest(1.4)
	steps = find("steps", ("ListControl",), p)
	t.pop("Your tools, already in the right order.", steps, None, kind="good", dur=4, lead=1.2)
	t.move(steps)
	t.rest(3)


ANY = ("ButtonControl", "RadioButtonControl", "CheckBoxControl", "TabItemControl", "ListItemControl", "TextControl", "ListControl")


# waited for, off the hand's clock: what was done meanwhile is cut out (or run quicker) in the cut
def until(so, seconds, mark, t):
	t.note("mark", name=mark)
	end = time.time() + seconds
	while time.time() < end:
		if so():
			t.note("mark", name=mark + " over")
			return True
		time.sleep(.5)
	print("never:", mark)
	return False


# what the program says at the moment, all of it
def words(p):
	# (a window that changes while it is read is read again at the next look)
	try:
		return words_now(p)
	except Exception:
		return ""


def words_now(p):
	return " | ".join(c.Name for c, _ in ua.WalkControl(p, maxDepth=18) if c.ControlTypeName in ("TextControl", "ListItemControl") and c.Name and not c.IsOffscreen)


ENDED = r"Finished in|Stopped by a problem|Stopped after"


# a run from its start to its end (what stands there of the one before it is not this one's end)
def ran(t, p, mark, seconds):
	for _ in range(60):
		if not re.search(ENDED, words(p) or "Finished in"):
			break
		time.sleep(.5)
	until(lambda: re.search(ENDED, words(p)), seconds, mark, t)
	return "Finished in" in words(p)


class Entry(ctypes.Structure):
	_fields_ = [("size", wintypes.DWORD), ("usage", wintypes.DWORD), ("pid", wintypes.DWORD), ("heap", ctypes.c_size_t), ("module", wintypes.DWORD), ("threads", wintypes.DWORD),
		("parent", wintypes.DWORD), ("priority", wintypes.LONG), ("flags", wintypes.DWORD), ("file", wintypes.WCHAR * 260)]


# a program of that name ended, if one runs now (taskkill takes longer than some tools work)
def end_at_once(name):
	k = ctypes.WinDLL("kernel32", use_last_error=True)
	k.CreateToolhelp32Snapshot.restype = k.OpenProcess.restype = wintypes.HANDLE
	k.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
	k.Process32FirstW.argtypes = k.Process32NextW.argtypes = [wintypes.HANDLE, ctypes.POINTER(Entry)]
	k.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
	k.CloseHandle.argtypes = [wintypes.HANDLE]
	all_of_them = k.CreateToolhelp32Snapshot(2, 0)
	e = Entry(size=ctypes.sizeof(Entry))
	done, more = False, k.Process32FirstW(all_of_them, ctypes.byref(e))
	while more:
		if e.file.lower() == name:
			p = k.OpenProcess(1, False, e.pid)
			done |= bool(p and k.TerminateProcess(p, 1))
			k.CloseHandle(p)
		more = k.Process32NextW(all_of_them, ctypes.byref(e))
	k.CloseHandle(all_of_them)
	return done


# chapter 5
def scene_look(t, p):
	t.note("chapter", name="5  A look around")
	t.zoom(p, .1, fill=.97)
	t.rest(.8)
	run = find("^run$", root=p)
	x, y, w, h = rect(run)
	t.pop("On the left: run, tools, history and settings.", [x, y, w, h * 4], None, dur=3.8, lead=1.2)
	t.move(run)
	t.rest(.4)
	t.move([x, y + int(h * 3.3), w, h // 2])
	t.rest(1)
	steps = find("steps", ("ListControl",), p)
	switch = find("", ("CheckBoxControl",), steps, good=lambda c: rect(c)[1] > rect(steps)[1] + 50)
	t.pop("These are your tools. The switch turns one off and on.", switch, None, dur=4.6, lead=1.7)
	t.click(switch)
	t.rest(1.3)
	t.click(switch)
	t.rest(1)
	start = find("^start$", root=p)
	t.pop("START runs them all, one after the other.", start, None, dur=3.4, lead=1)
	t.move(start)
	t.rest(1.8)
	log = find("^log$", ANY, p)
	t.pop("Down here is what it's doing, and what it will do.", log, None, dur=3.8, lead=1.3)
	t.click(log)
	t.rest(1)
	t.click(find("^plan$", ANY, p))
	t.rest(2)


# chapter 6
def scene_check(t, p):
	t.note("chapter", name="6  Check first")
	t.zoom(p, .1, fill=.97)
	t.rest(.8)
	check = find("^check$", root=p)
	t.pop("Before the first run, press Check.", check, None, dur=3.2, lead=1.5)
	t.click(check)
	until(lambda: "would stop the run" in words(p) or "Ready -" in words(p), 90, "checking", t)
	t.rest(.8)
	found = find(".*pgpatcher", ("ListItemControl", "TextControl"), p, good=lambda c: rect(c)[0] > rect(p)[0] + 400)
	t.zoom(found, most=1.7, fill=.8)
	t.pop("It found something. It says what's wrong, and what to do.", found, None, dur=5, lead=1.5)
	t.move(found)
	t.rest(4)
	t.zoom(p, fill=.97)
	t.rest(.6)


# chapter 7
def scene_tools(t, p):
	t.note("chapter", name="7  Setting up the tools")
	t.zoom(p, .1, fill=.97)
	t.rest(.5)
	rail = find("^tools$", root=p)
	t.pop("So set that tool up. Tools, on the left.", rail, None, dur=3.2, lead=1.4)
	t.click(rail)
	d = find("^set up the tools$", ("WindowControl",))
	t.rest(1)
	t.zoom(d, fill=.9)
	go = find("^set it up: pgpatcher", root=d)
	t.pop("Each tool opens once, so you can pick its settings.", go, None, dur=3.8, lead=1.6)
	t.click(go)
	opened = lambda: next((w for w in ua.GetRootControl().GetChildren() if re.search("PGPatcher.*Launcher", w.Name or "")), None)
	until(opened, 180, "tool opening", t)
	w = opened()
	t.rest(1.5)
	t.zoom(w, fill=.92)
	t.rest(.5)
	option = find("^parallax", ("CheckBoxControl",), w)
	t.pop("This is PGPatcher itself. Pick what you want.", option, None, dur=4, lead=1.8)
	for name in ("^parallax", "^complex material"):
		c = find(name, ("CheckBoxControl",), w)
		if c.GetTogglePattern().ToggleState == 0:
			t.click(c)
			t.rest(.7)
	# (it will not save without an output folder: Tool Runner's box says which, and copies it)
	copy = find("^copy the folder", root=p, seconds=30)
	t.zoom(p, fill=.97)
	t.pop("It wants an output folder too. Tool Runner says which one.", copy, None, dur=4.4, lead=2.2)
	t.click(copy)
	t.rest(.6)
	x, y, _, _ = rect(w)
	t.click([x + 70, y + 8, 150, 16])
	t.rest(.5)
	t.zoom(w, fill=.92)
	field = find("^location$", ("EditControl",), w, good=lambda c: rect(c)[1] > rect(w)[1] + 400)
	t.pop("Paste it in here.", field, None, dur=2.8, lead=1.2)
	t.click(field)
	ua.SendKeys("{Ctrl}v", waitTime=.2)
	t.rest(1)
	save = find("^save config", root=w)
	t.pop("Save, and close it.", save, None, dur=3, lead=1.2)
	t.click(save)
	t.rest(1)
	picture("pgpatcher")
	names(w, 8)
	t.click(find("^(cancel|close)$", root=w, good=lambda c: rect(c)[1] > rect(w)[1] + 60))
	until(lambda: not opened() and "settings kept" in words(d), 90, "tool closing", t)
	t.zoom(d, fill=.9)
	t.rest(.8)
	t.pop("Done. Every run uses these settings from now on.", find("pgpatcher$", ("TextControl",), d), None, kind="good", dur=3.8, lead=3)
	t.click(find("^close$", root=d, good=lambda c: rect(c)[1] > rect(d)[1] + 100))
	t.zoom(p, fill=.97)
	t.rest(.8)
	check = find("^check$", root=p)
	t.pop("And Check once more.", check, None, dur=2.6, lead=1.1)
	t.click(check)
	until(lambda: "would stop the run" in words(p) or "Ready -" in words(p), 90, "checking", t)
	print("after the tool:", words(p)[-600:])
	t.rest(.5)
	t.pop("All good now.", check, None, kind="good", dur=2.8, lead=2.6)


# chapter 8
def scene_run(t, p):
	t.note("chapter", name="8  The first run")
	t.zoom(p, .1, fill=.97)
	t.rest(.6)
	dry = find("^dry run$", root=p)
	t.pop("A dry run is a rehearsal. Nothing gets changed.", dry, None, dur=3.6, lead=1.7)
	t.click(dry)
	until(lambda: next((1 for c, _ in ua.WalkControl(p, maxDepth=4) if c.ControlTypeName == "WindowControl"), None), 90, "rehearsing", t)
	d = find("", ("WindowControl",), good=lambda c: re.match("what|dry", c.Name or "", re.I))
	t.zoom(d, fill=.9)
	t.pop("It shows everything a real run would do.", None, None, dur=3.6, lead=3)
	picture("dry run")
	t.click(find("^(not now|close|ok)$", root=d, good=lambda c: rect(c)[1] > rect(d)[1] + 100))
	t.zoom(p, fill=.97)
	t.rest(.8)
	start = find("^start$", root=p)
	t.pop("Now for real. START.", start, None, dur=2.8, lead=1.3)
	t.click(start)
	yes = "^(start the run|continue to the run|allow.*|go on.*|yes.*|start.*)$"
	for _ in range(4):
		try:
			b = find(yes, root=p, seconds=25, good=lambda c: (c.GetTopLevelControl() or c).NativeWindowHandle != p.NativeWindowHandle or any(a.ControlTypeName == "WindowControl" and a.NativeWindowHandle != p.NativeWindowHandle for a in above(c)))
		except LookupError:
			break
		box = next(a for a in above(b) if a.ControlTypeName == "WindowControl")
		print("box:", box.Name, "|", b.Name)
		picture("box " + re.sub("[^a-z ]", "", (box.Name or "").lower()))
		t.zoom(box, fill=.9)
		if re.match("start the run", b.Name, re.I):
			t.pop("First the whole plan. Then start it.", b, None, dur=3.4, lead=2)
		t.rest(.5)
		last = re.match("start the run", b.Name, re.I)
		t.click(b)
		t.rest(.6)
		if last:
			break
	t.zoom(p, fill=.97)
	t.pop("Now it works alone. Time for a coffee.", None, None, dur=4, lead=4)
	t.move([rect(p)[0] + 760, rect(p)[1] + 690, 60, 40])
	good = ran(t, p, "running", 900)
	t.rest(1)
	picture("finished")
	print("the run:", words(p)[:900])
	if good:
		t.pop("Done! Every tool ran, and the new files are on in Mod Organizer.", None, None, kind="good", dur=4.4, lead=4)


def above(c):
	while (c := c.GetParentControl()) is not None:
		yield c


# chapter 9: a tool that ends in the middle (ended by hand, here), and on from it
def scene_problem(t, p):
	t.note("chapter", name="9  When something goes wrong")
	t.zoom(p, .1, fill=.97)
	t.rest(.6)
	t.pop("Sometimes a tool crashes. Here one is ended by hand to show it.", None, None, dur=4, lead=2.4)
	t.click(find("^start$", root=p))
	b = find("^start the run$", root=p, seconds=40)
	t.rest(.8)
	t.click(b)
	# (EasyLod's program, in the first moment it is there)
	t.note("mark", name="until it is ended")
	until_then = time.time() + 300
	while time.time() < until_then and not end_at_once("lodlite_cli.exe"):
		time.sleep(.01)
	t.note("mark", name="until it is ended over")
	until(lambda: re.search(ENDED, words(p)), 200, "stopping", t)
	t.rest(1)
	picture("stopped")
	print("the stop:", words(p)[:900])
	t.pop("No drama. It says why, and what to do. The mod list is back as it was.", None, None, dur=5, lead=4)
	again = find("^run again from", root=p)
	t.pop("This carries on from there. What's finished isn't run twice.", again, None, dur=4.2, lead=2)
	t.click(again)
	b = find("^start the run$", root=p, seconds=40)
	t.rest(.8)
	t.click(b)
	good = ran(t, p, "running again", 900)
	t.rest(1)
	picture("finished again")
	print("the run again:", words(p)[:900])
	if good:
		t.pop("And it's done.", None, None, kind="good", dur=2.6, lead=2.6)


# chapter 10
def scene_undo(t, p):
	t.note("chapter", name="10  Undo, and a few extras")
	t.zoom(p, .1, fill=.97)
	t.rest(.5)
	rail = find("^history$", root=p)
	t.pop("Don't like the result? History.", rail, None, dur=3, lead=1.3)
	t.click(rail)
	undo = find("^undo this run", seconds=30)
	t.rest(1)
	t.pop("Undo puts everything back the way it was.", undo, None, dur=3.6, lead=1.7)
	t.click(undo)
	b = find("^undo", seconds=40, good=lambda c: any(a.ControlTypeName == "WindowControl" and re.match("undo", a.Name or "", re.I) for a in above(c)))
	t.rest(1)
	t.click(b)
	until(lambda: "undone" in words(p).lower() or "as it was" in words(p).lower(), 200, "undoing", t)
	t.rest(1)
	picture("undone")
	t.pop("Everything's back.", None, None, kind="good", dur=2.8, lead=2.8)


# the rest of chapter 10: three quick looks
def scene_extras(t, p):
	t.note("chapter", name="10  Undo, and a few extras")
	t.zoom(p, .1, fill=.97)
	box = lambda name: find(name, ("WindowControl",), good=lambda c: rect(c)[2] < 1900)
	try:
		t.click(find("^close$", root=find("^history", ("WindowControl",), seconds=2)))
		t.rest(.8)
	except LookupError:
		pass
	t.pop("Three little extras. Two of them are in Settings.", find("^settings$", root=p), None, dur=3.2, lead=1.5)
	t.click(find("^settings$", root=p))
	w = box("^settings")
	t.rest(.8)
	t.zoom(w, fill=.92)
	page = find("^program$", ("ListItemControl",), w)
	t.click(page)
	t.rest(.8)
	tongue = find("^the window's language", ("ComboBoxControl",), w)
	t.pop("It speaks 13 languages.", tongue, None, dur=3.4, lead=1)
	t.click(tongue)
	t.rest(2.2)
	picture("languages")
	t.click(find("^english$", ("ListItemControl",)))
	t.rest(.6)
	looks = find("^themes$", root=w)
	t.pop("And it comes in other colors.", looks, None, dur=2.8, lead=1.2)
	t.click(looks)
	w = box("^themes")
	t.rest(1)
	t.zoom(w, fill=.92)
	dark = find("^midnight theme", root=w, seconds=30)
	t.click(dark)
	t.zoom(p, fill=.97)
	t.rest(2.2)
	picture("dark")
	names(w, 12)
	t.click(find("^daylight theme", root=w))
	t.rest(1.2)
	t.click(find("^close$", root=w))
	t.rest(.8)
	t.click(find("^close$", root=box("^settings")))
	t.rest(.8)
	small = find("^compact view$", root=p)
	t.pop("Compact view. Tiny, for while it works.", small, None, dur=3.2, lead=1.4)
	t.click(small)
	w = box("^tool runner - compact")
	t.rest(1)
	t.zoom(w, fill=.5)
	t.rest(1.8)
	picture("compact")
	t.click(find("^main window$", root=w))
	t.zoom(find("^tool runner$", ("WindowControl",)), fill=.97)
	t.rest(1.5)


def zip_ready():
	os.makedirs(downloads, exist_ok=True)
	shutil.rmtree(r"C:\Modding", ignore_errors=True)
	os.makedirs(r"C:\Modding")
	with zipfile.ZipFile(os.path.join(downloads, ZIP), "w", zipfile.ZIP_DEFLATED) as z:
		for d, _, files in os.walk(program):
			for f in [f for f in files if not f.endswith(".pdb")]:
				z.write(os.path.join(d, f), os.path.relpath(os.path.join(d, f), program))


def main():
	u.SetProcessDPIAware()
	full_hd()
	print(subprocess.run(["dotnet", "--list-runtimes"], capture_output=True, text=True, check=False).stdout)
	tidy()
	time.sleep(1)
	random.seed(7)
	picture("desktop")
	def take(name, scene, *more):
		t = Take(name)
		try:
			scene(t, *more)
		except Exception:
			traceback.print_exc()
			picture(name + " failed")
			names(None, 12)
		t.end()

	# (the desktop without its icons)
	view = u.FindWindowExW(u.FindWindowW("Progman", None), None, "SHELLDLL_DefView", None)
	u.SendMessageW(view, 0x111, 0x7402, 0)
	if sys.argv[3:] in (["setup"], ["run"], ["extras"]):
		subprocess.Popen([TOOL_RUNNER], cwd=os.path.dirname(TOOL_RUNNER))
		p = app()
		parts = (("setup", scene_setup), ("look", scene_look), ("check", scene_check), ("tools", scene_tools), ("run", scene_run), ("problem", scene_problem), ("undo", scene_undo), ("extras", scene_extras))
		# ("run": on a PC whose tools are set up already, the later chapters alone)
		for name, part in parts if sys.argv[3] == "setup" else (parts[0], parts[-1]) if sys.argv[3] == "extras" else (parts[0], *parts[4:]):
			take(name, part, p)
		return
	zip_ready()
	page = open_page()
	table = page.TableControl(RegexName=".*Desktop Runtime.*")
	print("table:", table.Exists(20), rect(table))
	take("install", scene, page, table)


main()
