// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows.Automation;

namespace ToolRunner.Steps;

// A Delphi check-list (xLODGen's and DynDOLOD's worldspace lists) exposes no tick state to UI Automation. Each row's box is
// read off a picture the list draws of itself (PrintWindow - the window stays where it is), scrolling row by row with list
// messages; a tick is set by selecting the row and sending Space to the list itself (no keyboard focus needed).
public static class CheckList
{
	public static bool[] Ticks(nint a_list, int a_count, CancellationToken a_ct = default)
	{
		using var points = new Native.OwnPoints(a_list);
		var outArr = new bool[a_count];
		// (no row selected: a selected row is drawn in the selection's color, which reads as a ticked box)
		Ask(a_list, Native.LB_SETCURSEL, -1, a_ct);
		Waits.Pause(TimeSpan.FromMilliseconds(150), a_ct);
		// (a press on a row has scrolled the list to it: what shows now begins wherever that left it)
		var pic = Draw(a_list, (int)Ask(a_list, Native.LB_GETTOPINDEX, 0, a_ct), a_count, null, a_ct);
		for (int i = 0; i < a_count; ++i) {
			var r = ItemRect(a_list, i, a_ct);
			if (r.Top < 0 || r.Bottom > pic.Height || r.Height <= 0) {
				pic = ScrollTo(a_list, i, a_count, pic, a_ct);
				r = ItemRect(a_list, i, a_ct);
			}
			var cy = (r.Top + r.Bottom) / 2;
			if (cy < 0 || cy >= pic.Height) {
				throw new StepFailedException($"could not see row {i} of the worldspace list to read its tick");
			}
			outArr[i] = IsTicked(pic, r.Left, cy);
		}
		// (seen to be back at its top: the next look would else begin with a picture of the last page)
		if (Ask(a_list, Native.LB_GETTOPINDEX, 0, a_ct) != 0) {
			ScrollTo(a_list, 0, a_count, pic, a_ct);
		}
		return outArr;
	}

	static Picture ScrollTo(nint a_list, int a_row, int a_count, Picture a_before, CancellationToken a_ct)
	{
		var top = Ask(a_list, Native.LB_GETTOPINDEX, 0, a_ct);
		Ask(a_list, Native.LB_SETTOPINDEX, a_row, a_ct);
		Waits.Pause(TimeSpan.FromMilliseconds(150), a_ct);
		return Draw(a_list, a_row, a_count, Ask(a_list, Native.LB_GETTOPINDEX, 0, a_ct) == top ? null : a_before, a_ct);
	}

	// the list as it looks now. A picture of one single color shows no list: read on, every row of it would be "not ticked" (Looked
	// at again for a while before that is said: Windows gives no picture now and then on a busy PC, and a list that has just come
	// up has drawn nothing yet. One such moment ended the step)
	// The list paints row by row, and its picture can lag behind it: a row not painted yet reads as "not ticked", and the page from
	// before a scroll as the one after it. So a picture counts once two in a row are alike, every row from a_first on is painted in it,
	// and it is another one than a_before (what the list showed before it was scrolled; null: it was not)
	static Picture Draw(nint a_list, int a_first, int a_count, Picture? a_before, CancellationToken a_ct)
	{
		var sw = AwakeClock.Begin();
		Picture? last = null;
		// (so many looks at the least: one that its window held up for longer than all of them together is not the last one)
		for (var looks = 1;; ++looks) {
			var pic = Capture.Client(a_list);
			if (pic is not { Blank: false }) {
				// (hidden with a window the player minimized it draws nothing)
				Native.Unminimize(a_list);
			} else if (last?.Same(pic) == true && a_before?.Same(pic) != true && Painted(a_list, a_first, a_count, pic, a_ct)) {
				return pic;
			}
			last = pic;
			if (sw.Elapsed > Settles && looks >= 10) {
				throw new StepFailedException("could not draw the worldspace list to read its ticks");
			}
			Waits.Pause(TimeSpan.FromMilliseconds(pic is { Blank: false } ? 100 : 250), a_ct);
		}
	}

	// is something drawn in each row that is read from this picture (its box, its name), or is one still plain surface?
	static bool Painted(nint a_list, int a_first, int a_count, Picture a_pic, CancellationToken a_ct)
	{
		for (var i = a_first; i < a_count; ++i) {
			var r = ItemRect(a_list, i, a_ct);
			// (the next pages' rows, and one cut off at the bottom, are read from a later picture; a row taller than the list never is)
			if (i > a_first && r.Bottom > a_pic.Height) {
				break;
			}
			if (!Drawn(a_pic, r)) {
				return false;
			}
		}
		return true;
	}

	static bool Drawn(Picture a_pic, Native.RECT a_row)
	{
		var (left, top) = (Math.Max(0, a_row.Left), Math.Max(0, a_row.Top));
		var (right, bottom) = (Math.Min(a_pic.Width, a_row.Right), Math.Min(a_pic.Height, a_row.Bottom));
		if (left >= right || top >= bottom) {
			return false;
		}
		var surface = Light(a_pic.At(left, top));
		for (var y = top; y < bottom; ++y) {
			for (var x = left; x < right; ++x) {
				if (Math.Abs(Light(a_pic.At(x, y)) - surface) > 90) {
					return true;
				}
			}
		}
		return false;
	}

	static int Light((int R, int G, int B) a_c) => a_c.R + a_c.G + a_c.B;

	// How long the tool's list is asked again before it counts as one that does not answer. A tool whose window hangs fails the step in
	// words instead of holding it (and its deadline) for as long as it hangs; one that stood still for some seconds, on a PC short of
	// memory, ended a run of hours at its first late answer
	static readonly TimeSpan Answers = TimeSpan.FromSeconds(30);

	// a question to the tool's list, or a setting of it that can be sent twice (never a press of a key)
	static nint Ask(nint a_list, uint a_msg, nint a_w, CancellationToken a_ct)
	{
		for (var sw = AwakeClock.Begin();; Waits.Pause(TimeSpan.FromMilliseconds(250), a_ct)) {
			if (Native.TrySend(a_list, a_msg, a_w, 0, out var answer)) {
				return answer;
			}
			if (sw.Elapsed > Answers) {
				throw new StepFailedException("the tool's worldspace list does not answer - its window is not responding");
			}
		}
	}

	// Is the box at the start of a row ticked? a_left: where the row begins, a_y: its middle. How a tick looks is this Windows'
	// own: Windows 11 fills the box with the accent color, Windows 10 draws a dark tick on white, and an accent can be a grey. So
	// two things tell one: color across the box, or anything at all drawn inside its frame - an empty box is one plain surface
	// there, whatever its color. (Told by color alone, every list reads as empty on a Windows 10, and the step ends on ticks it
	// "could not set")
	public static bool IsTicked(Picture a_pic, int a_left, int a_y)
	{
		var colored = 0;
		for (int x = Math.Max(0, a_left + 3); x < Math.Min(a_pic.Width, a_left + 15); ++x) {
			var (r, g, b) = a_pic.At(x, a_y);
			if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 60) {
				++colored;
			}
		}
		if (colored >= 3) {
			return true;
		}
		// the middle of a box 11 points wide and more (it grows to the right and down with the scale), clear of its frame by two
		// points and more on every side
		var box = BoxAt(a_pic, Math.Max(0, a_left), a_y);
		var (least, most) = (255 * 3, 0);
		for (var y = Math.Max(0, a_y - 3); y <= Math.Min(a_pic.Height - 1, a_y + 3); ++y) {
			for (var x = box + 3; x <= Math.Min(a_pic.Width - 1, box + 8); ++x) {
				var (r, g, b) = a_pic.At(x, y);
				(least, most) = (Math.Min(least, r + g + b), Math.Max(most, r + g + b));
			}
		}
		return most - least > 60 * 3;
	}

	// Where a row's box begins: at the first point that is not the row's own surface any more. Each toolkit leaves another gap before it
	// (xLODGen's Delphi list five points, others one or none), and a box looked for at a fixed place had its frame read as a tick,
	// so that every row counted as ticked. None within reach: the row begins inside its box
	static int BoxAt(Picture a_pic, int a_left, int a_y)
	{
		var surface = Light(a_pic.At(Math.Min(a_left, a_pic.Width - 1), a_y));
		for (var x = a_left + 1; x < Math.Min(a_pic.Width, a_left + 8); ++x) {
			if (Math.Abs(Light(a_pic.At(x, a_y)) - surface) > 90) {
				return x;
			}
		}
		return a_left;
	}

	static Native.RECT ItemRect(nint a_list, int a_i, CancellationToken a_ct)
	{
		for (var sw = AwakeClock.Begin();; Waits.Pause(TimeSpan.FromMilliseconds(250), a_ct)) {
			var r = new Native.RECT();
			if (Native.TrySend(a_list, Native.LB_GETITEMRECT, a_i, ref r)) {
				return r;
			}
			if (sw.Elapsed > Answers) {
				throw new StepFailedException("the tool's worldspace list does not answer - its window is not responding");
			}
		}
	}

	// a row is "Tamriel [WRLD:0000003C]": the name a setup gives is what stands before the blank
	static bool Wants(IReadOnlyList<string> a_want, string a_row) =>
		a_want.Count == 0 || a_want.Contains("all", StringComparer.OrdinalIgnoreCase) || a_want.Contains(a_row.Split(' ')[0], StringComparer.OrdinalIgnoreCase);

	// the worldspaces a setup names that the tool does not offer (a slip of the hand, a mod taken out)
	public static List<string> NotOffered(IReadOnlyList<string> a_want, IReadOnlyList<string> a_rows) =>
		a_want.Contains("all", StringComparer.OrdinalIgnoreCase) ? [] : [.. a_want.Where(w => !a_rows.Any(r => r.Split(' ')[0].Equals(w, StringComparison.OrdinalIgnoreCase)))];

	// The worldspaces a step builds, ticked in the tool's list. A name the list lacks is said; with none of them there nothing
	// would be ticked, and the tool would be started on no work at all. Returns how many are ticked
	public static int Worldspaces(RunContext a_ctx, string a_tool, AutomationElement a_list, IReadOnlyList<string> a_want)
	{
		var rows = Rows(a_ctx, a_list);
		var missing = NotOffered(a_want, rows);
		if (missing.Count > 0 && missing.Count == a_want.Count) {
			throw new StepFailedException($"{a_tool} offers none of the worldspaces this step is set to: {string.Join(", ", missing)}");
		}
		if (missing.Count > 0) {
			a_ctx.Log.Warn($"{a_tool} does not offer {string.Join(", ", missing)} - the other worldspaces are built");
			a_ctx.Note($"{a_tool}: not built, since it does not offer them: {string.Join(", ", missing)}");
		}
		Set(a_ctx, a_list, n => Wants(a_want, n));
		return rows.Count(r => Wants(a_want, r));
	}

	// tick exactly the wanted rows; returns how many were toggled; fails when a row would not take its tick
	public static int Set(RunContext a_ctx, AutomationElement a_listElement, Func<string, bool> a_want)
	{
		var hwnd = Uia.WindowOf(a_listElement);
		if (hwnd == 0) {
			throw new StepFailedException("the worldspace list has no window handle");
		}
		return Set(a_ctx, hwnd, Rows(a_ctx, a_listElement), a_want);
	}

	// The list's rows by their names, as many as it says it has. A question the tool did not answer in time gives fewer or none, which
	// reads as "offers none of the worldspaces": asked again for a while before that is taken for the answer
	static List<string> Rows(RunContext a_ctx, AutomationElement a_list)
	{
		var hwnd = Uia.WindowOf(a_list);
		for (var sw = AwakeClock.Begin();; a_ctx.Pause(TimeSpan.FromMilliseconds(500))) {
			var rows = Uia.Rows(a_list);
			if (rows.Count > 0 && (hwnd == 0 || Native.TrySend(hwnd, Native.LB_GETCOUNT, 0, 0, out var count) && rows.Count >= count) || sw.Elapsed > Settles) {
				return rows;
			}
		}
	}

	public static int Set(RunContext a_ctx, nint hwnd, List<string> names, Func<string, bool> a_want)
	{
		var count = (int)Ask(hwnd, Native.LB_GETCOUNT, 0, a_ctx.Cancel);
		// (fewer names than rows: the list did not answer whole. Gone on with, the rows not named would keep whatever tick they
		// have)
		if (count > names.Count) {
			throw new StepFailedException($"could not read the worldspace list ({names.Count} of its {count} rows were named)");
		}
		names = names.Take(count).ToList();
		var changed = 0;
		List<int> wrong() => Ticks(hwnd, names.Count, a_ctx.Cancel) is var t ? [.. Enumerable.Range(0, names.Count).Where(i => t[i] != a_want(names[i]))] : [];
		var bad = wrong();
		// On a busy PC the picture of the list is behind the list: a row read too early is ticked the wrong way round, and one just
		// ticked still looks as it did before. So the list gets time to look right, and only one that stays wrong is set once more
		for (var round = 0; bad.Count > 0 && round < 3; ++round) {
			foreach (var i in bad) {
				Ask(hwnd, Native.LB_SETCURSEL, i, a_ctx.Cancel);
				// (sent once: one that got no answer in time may still be taken, and a second one would take it back. The look below says)
				foreach (var press in new[] { Native.WM_KEYDOWN, Native.WM_CHAR, Native.WM_KEYUP }) {
					Native.TrySend(hwnd, press, Native.VK_SPACE, 0, out _);
				}
				++changed;
				a_ctx.Pause(TimeSpan.FromMilliseconds(80));
			}
			var sw = AwakeClock.Begin();
			do {
				a_ctx.Pause(TimeSpan.FromMilliseconds(400));
				bad = wrong();
			} while (bad.Count > 0 && sw.Elapsed < Settles);
		}
		a_ctx.Log.Detail($"worldspaces: {names.Count(a_want)} of {names.Count} ticked, {changed} changed");
		if (bad.Count > 0) {
			throw new StepFailedException("could not set the worldspace ticks: " + string.Join(", ", bad.Take(5).Select(i => names[i])));
		}
		return changed;
	}

	// how long a list that was just ticked may look as it did before, and one may show nothing at all
	static readonly TimeSpan Settles = TimeSpan.FromSeconds(8);
}
