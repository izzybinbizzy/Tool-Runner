// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

public static class Times
{
	// The time between two clock readings. Two local times taken apart are an hour out across a daylight-saving change (a
	// night run through the hour the clock repeats or skips); the same two instants in UTC are right
	public static TimeSpan Between(DateTime a_from, DateTime a_to) => a_to.ToUniversalTime() - a_from.ToUniversalTime();

	// whose names of days and months the window writes: its language's, English ones until another is in use
	public static System.Globalization.CultureInfo Reader { get; set; } = InvariantCulture;

	// a day and a time: "Fri Dec 25 18:05" in English and in the log, else in that language's own order ("Fr 25. Dez. 18:05")
	public static string Stamp(DateTime a_t, bool a_weekday, System.Globalization.CultureInfo? a_reader = null)
	{
		var c = a_reader ?? Reader;
		var day = c.Equals(InvariantCulture) ? "MMM d" : c.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal);
		return a_t.ToString((a_weekday ? "ddd " : "") + day + " HH:mm", c);
	}

	// whole minutes, never below nothing: 59.6 minutes are 60
	public static long WholeMinutes(TimeSpan a_t) => (long)Math.Round(Math.Max(0, a_t.TotalMinutes), MidpointRounding.AwayFromZero);

	// what one step took, for the log: "8 s" where a tenth of a minute would say next to nothing, else "17.5 min"
	public static string Took(TimeSpan a_t) => a_t.TotalSeconds < 89.5 ? $"{Math.Max(0, a_t.TotalSeconds):0} s" : a_t.TotalMinutes.ToString("0.0", InvariantCulture) + " min";

	// "45 min" / "1 h 05 min", from whole minutes: 59.6 minutes read "1 h 00 min", never "60 min"
	public static string HoursAndMinutes(TimeSpan a_t)
	{
		var minutes = Math.Max(1, WholeMinutes(a_t));
		return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
	}
}
