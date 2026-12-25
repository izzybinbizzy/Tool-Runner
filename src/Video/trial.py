# A look at the desktop of the machine a video is recorded on: its size, what a folder looks like, and how many pictures a second it gives
import ctypes, os, subprocess, sys, time
out = sys.argv[1]
os.makedirs(out, exist_ok=True)
u = ctypes.windll.user32
u.SetProcessDPIAware()


class DevMode(ctypes.Structure):
	_fields_ = [("name", ctypes.c_wchar * 32), ("spec", ctypes.c_ushort), ("driver", ctypes.c_ushort), ("size", ctypes.c_ushort), ("extra", ctypes.c_ushort), ("fields", ctypes.c_uint),
		("x", ctypes.c_int), ("y", ctypes.c_int), ("turn", ctypes.c_uint), ("fixed", ctypes.c_uint), ("color", ctypes.c_short), ("duplex", ctypes.c_short), ("yres", ctypes.c_short),
		("tt", ctypes.c_short), ("collate", ctypes.c_short), ("form", ctypes.c_wchar * 32), ("pixels", ctypes.c_ushort), ("bits", ctypes.c_uint), ("width", ctypes.c_uint),
		("height", ctypes.c_uint), ("flags", ctypes.c_uint), ("rate", ctypes.c_uint), ("rest", ctypes.c_uint * 8)]


mode = DevMode()
mode.size = ctypes.sizeof(DevMode)
sizes, i = set(), 0
while u.EnumDisplaySettingsW(None, i, ctypes.byref(mode)):
	sizes.add((mode.width, mode.height, mode.rate))
	i += 1
print("offered:", sorted(sizes))
mode.width, mode.height, mode.fields = 1920, 1080, 0x80000 | 0x100000
print("set 1920 x 1080:", u.ChangeDisplaySettingsW(ctypes.byref(mode), 0), "now", u.GetSystemMetrics(0), u.GetSystemMetrics(1))
subprocess.Popen(["explorer.exe", os.path.expanduser("~\\Downloads")])
time.sleep(8)


def grab(name, *more):
	t = time.time()
	r = subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "gdigrab", *more, os.path.join(out, name)], capture_output=True, text=True, check=False)
	print(name, f"{time.time() - t:.1f} s", r.stderr[-400:])


grab("desktop.png", "-draw_mouse", "0", "-i", "desktop", "-frames:v", "1")
for rate in (60, 120):
	grab(f"{rate}.mp4", "-framerate", str(rate), "-draw_mouse", "0", "-i", "desktop", "-t", "4", "-fps_mode", "passthrough", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "12")
