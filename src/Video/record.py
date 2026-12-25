# record.py <folder with the program> <where the takes go>: installs the program on this desktop as a player does, with the real mouse, and records it. What
# was done and when goes into take.json beside the recording: the pointer, the pop-ups and the zooms are drawn from that in the cut, so they move smoothly
# whatever this PC's own picture rate is. A scene that cannot be done leaves a picture and the names on the screen, and the next one goes on
import ctypes, json, math, os, random, re, shutil, subprocess, sys, threading, time, traceback, zipfile
import imageio_ffmpeg, uiautomation as ua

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


class CursorInfo(ctypes.Structure):
	_fields_ = [("size", ctypes.c_uint), ("flags", ctypes.c_uint), ("cursor", ctypes.c_void_p), ("x", ctypes.c_int), ("y", ctypes.c_int)]


u.LoadCursorW.restype = ctypes.c_void_p
u.LoadCursorW.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
SHAPES = {u.LoadCursorW(None, n): name for n, name in ((32512, "arrow"), (32513, "text"), (32649, "hand"), (32514, "busy"), (32650, "starting"))}


def shape():
	c = CursorInfo()
	c.size = ctypes.sizeof(c)
	return SHAPES.get(c.cursor, "arrow") if u.GetCursorInfo(ctypes.byref(c)) else "arrow"


class Take:
	def __init__(self, name):
		self.dir = os.path.join(out, name)
		os.makedirs(self.dir, exist_ok=True)
		self.events, self.name, self.path, self.shapes, self.going = [], name, [], [], True
		self.log = open(os.path.join(self.dir, "ffmpeg.txt"), "w", encoding="utf-8")
		self.ff = subprocess.Popen([FF, "-hide_banner", "-y", "-copyts", "-f", "gdigrab", "-framerate", "60", "-draw_mouse", "0", "-i", "desktop", "-vf", "showinfo,setpts=PTS-STARTPTS",
			"-fps_mode", "passthrough", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "10", "-pix_fmt", "yuv420p", os.path.join(self.dir, "take.mkv")], stdin=subprocess.PIPE, stdout=self.log, stderr=self.log)
		time.sleep(2.5)
		self.t0 = time.time()
		self.at = tuple(map(float, ua.GetCursorPos()))
		self.path.append((0.0, *self.at))
		threading.Thread(target=self.watch, daemon=True).start()

	# what the pointer looks like, as Windows changes it (a hand over a link, a bar in a field)
	def watch(self):
		last = None
		while self.going:
			if (now := shape()) != last:
				self.shapes.append((round(self.now(), 3), now))
				last = now
			time.sleep(.015)

	def now(self):
		return time.time() - self.t0

	def note(self, do, **more):
		self.events.append({"t": round(self.now(), 3), "do": do, **more})

	def pop(self, text, at=None, num=None, kind="do", dur=3.4, lead=1.3):
		self.note("pop", text=text, at=rect(at), num=num, kind=kind, dur=dur)
		self.rest(lead)

	def zoom(self, on=None, dur=.8, most=1.8):
		self.note("zoom", on=rect(on), dur=dur, most=most)
		time.sleep(dur)

	def step(self, x, y):
		self.at = (x, y)
		u.SetCursorPos(round(x), round(y))
		self.path.append((round(self.now(), 4), round(x, 2), round(y, 2)))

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
		self.going = False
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


def folder(path):
	os.startfile(path)
	w = ua.WindowControl(searchDepth=1, ClassName="CabinetWClass", RegexName="^" + re.escape(os.path.basename(path)))
	w.Exists(15)
	w.Maximize()
	time.sleep(2)
	return w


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


def scene_page(t, w, table):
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
	names(w, 30)
	picture("net runtime")
	link = next(c for c, _ in ua.WalkControl(table, maxDepth=9) if c.ControlTypeName == "HyperlinkControl" and c.Name == "x64")
	x, y, _, h = rect(table)
	t.zoom([x, y - 130, 620, 260])
	t.pop("Under \".NET Desktop Runtime\" I click x64.", link, "1 of 9", dur=4, lead=1.8)
	t.click(link)
	t.rest(1.4)
	t.zoom(None)
	for _ in range(60):
		if any(f.startswith("windowsdesktop-runtime") and f.endswith(".exe") for f in os.listdir(downloads)):
			break
		time.sleep(1)
	t.rest(2)
	picture("net downloaded")


def scene_installer(t):
	d = ua.WindowControl(searchDepth=1, RegexName="Microsoft Windows Desktop Runtime")
	print("installer:", d.Exists(40))
	t.rest(1)
	t.note("chapter", name="3  Installing it")
	names(d, 10)
	picture("installer")
	t.zoom(d, most=1.6)
	go = d.ButtonControl(RegexName="(?i)^install$")
	t.pop("I open the download and press Install.", go, "2 of 9", dur=3.8, lead=1.6)
	t.click(go)
	close = d.ButtonControl(RegexName="(?i)^close$", searchDepth=8)
	for _ in range(90):
		if close.Exists(1) and close.IsEnabled and not d.ButtonControl(RegexName="(?i)^(install|cancel)$").Exists(.3):
			break
	t.rest(1)
	picture("installer done")
	t.pop("Done. .NET is in.", close, "2 of 9", kind="good", dur=3, lead=1.5)
	t.click(close)
	t.rest(1.2)


def scene_folders(t):
	t.note("chapter", name="3  Installing it")
	w = folder(downloads)
	z = item(w, ZIP[:-4])
	t.rest(1)
	t.zoom([150, 60, 700, 300])
	t.pop("The Tool Runner zip. I downloaded it by hand, not with the mod manager button.", z, "3 of 9", dur=4.6, lead=2)
	t.click(z)
	t.rest(2.2)
	names(w, 14)
	picture("downloads")
	extract = next(c for c in (w.ButtonControl(RegexName="(?i)^extract all"), w.MenuItemControl(RegexName="(?i)^extract all"), w.AppBarButtonControl(RegexName="(?i)^extract all") if hasattr(w, "AppBarButtonControl") else None) if c and c.Exists(3))
	t.pop("Extract all. I don't run it from inside the zip.", extract, "4 of 9", dur=3.6)
	t.click(extract)
	d = ua.WindowControl(searchDepth=1, RegexName="(?i)extract compressed.*")
	print("dialog:", d.Exists(10))
	t.rest(1)
	names(d, 10)
	picture("extract")
	box = d.EditControl()
	t.zoom(None, .5)
	t.zoom(d, most=1.6)
	t.pop("It gets its own folder: C:\\Modding\\Tool Runner.", box, "5 of 9", dur=5)
	t.click(box)
	ua.SendKeys("{Ctrl}a", waitTime=.2)
	t.type("C:\\Modding\\Tool Runner")
	t.rest(.7)
	t.pop("Not in the Skyrim folder. Not inside Mod Organizer.", None, "6 of 9", kind="bad", dur=3.8, lead=3.4)
	t.click(d.ButtonControl(RegexName="(?i)^extract$"))
	t.zoom(None)
	w = ua.WindowControl(searchDepth=1, ClassName="CabinetWClass", RegexName="^Tool Runner")
	print("unpacked:", w.Exists(40))
	t.rest(1.5)
	w.Maximize()
	t.rest(1.5)
	names(w, 14)
	picture("unpacked")
	exe, fonts = item(w, "Tool Runner"), item(w, "Fonts")
	t.zoom([150, 60, 700, 300])
	t.pop("The program and its Fonts folder stay together.", fonts, "7 of 9", dur=3.6, lead=.9)
	t.move(fonts)
	t.rest(1.6)
	t.pop("I start it by itself, not through Mod Organizer.", exe, "8 of 9", dur=3.6)
	t.click(exe, twice=True)
	t.zoom(None)
	t.pop("If Windows warns about a program it doesn't know yet: More info, then Run anyway.", None, None, dur=5.2, lead=.1)
	p = ua.WindowControl(searchDepth=1, RegexName="^Tool Runner$", ClassName="Window")
	if not p.Exists(25):
		p = ua.WindowControl(searchDepth=1, RegexName="^Tool Runner$")
	t.rest(3)
	names(None, 4)
	picture("started")
	p.Maximize()
	t.rest(2.5)
	names(p, 12)
	new = p.ButtonControl(RegexName="New setup")
	t.pop("That's it. Installed!", None, "9 of 9", kind="good", dur=3.6, lead=2.4)
	t.move(new)
	t.rest(2.5)
	picture("program")


def main():
	u.SetProcessDPIAware()
	full_hd()
	os.makedirs(downloads, exist_ok=True)
	shutil.rmtree(r"C:\Modding", ignore_errors=True)
	os.makedirs(r"C:\Modding")
	with zipfile.ZipFile(os.path.join(downloads, ZIP), "w", zipfile.ZIP_DEFLATED) as z:
		for d, _, files in os.walk(program):
			for f in [f for f in files if not f.endswith(".pdb")]:
				z.write(os.path.join(d, f), os.path.relpath(os.path.join(d, f), program))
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

	page = open_page()
	table = page.TableControl(RegexName=".*Desktop Runtime.*")
	print("table:", table.Exists(20), rect(table))
	take("page", scene_page, page, table)
	tidy()
	setup = [f for f in os.listdir(downloads) if f.startswith("windowsdesktop-runtime") and f.endswith(".exe")]
	if setup:
		os.startfile(os.path.join(downloads, setup[0]))
		take("installer", scene_installer)
		# (what the page left there is not part of the next picture)
		os.remove(os.path.join(downloads, setup[0]))
	take("folders", scene_folders)


main()
