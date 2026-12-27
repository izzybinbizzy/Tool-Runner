// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// One catalog of everything the runner itself refuses or fails on, each with what it means and what to do. A refusal's own text
// says what was found ("the game is running (SkyrimSE.exe)"); this says, the same way every time, what a player does about it -
// in the window under a start that was refused, in the simple log, on the command line and in its --json output. The tools' own
// errors are ToolErrors' (read off each tool's documentation); Explain.For asks both.
//
// An entry is found by words its text always holds, so the many places that word a refusal stay as they are. A test reads the
// engine's source and holds every refusal and every stopping finding of the check against this table: a new one without an
// entry fails the build's tests. The codes are for a bug report and the readme, and never change once given.
public static class RunnerErrors
{
	public sealed record Entry(string Code, string[] Any, string What, string Todo);

	static Entry E(string a_code, string a_any, string a_what, string a_todo) => new(a_code, a_any.Split('|'), a_what, a_todo);

	// the entry for what a tool itself said, when nothing closer is known
	public const string ToolsOwnWords = "TR-435";

	// what is met under Wine alone: left out of the list a Windows PC is given
	const string OfWine = "TR-453";

	// the list as it is given out, by its codes (the guide's is made of the same)
	public static IEnumerable<Entry> Listed => All.Where(e => Wine.Here || e.Code != OfWine).OrderBy(e => e.Code, StringComparer.Ordinal);

	public static IReadOnlyList<Entry> All { get; } = [
		// ---- a start that was refused: nothing was touched
		E("TR-101", "another run is going|a run is going - learn", "Only one run, put-back or look at a tool goes at a time.",
			"Wait for the run that is going, or stop it in the window (Stop now), then start again."),
		E("TR-102", "the setup does not read", "The setup file is damaged or is not a setup.",
			"Pick the setup, open Settings and press \"Bring back the copy of ...\": every save keeps one (they are in the data folder's \"Setup backups\"). A file edited by hand must stay valid JSON, with no name written twice in one place."),
		E("TR-103", "is damaged, so it cannot be told whether that run finished", "The record of the last run cannot be read, so the program cannot tell whether the profile was left half switched.",
			"Look at the profile in Mod Organizer: are the expected outputs ticked? Then move that run's folder out of the Runs folder and start again."),
		E("TR-104", "cannot be read right now", "Another program holds the last run's record for a moment (an antivirus, a backup tool).",
			"Try again in a moment. If it keeps happening, leave the program's data folder out of what that other program scans."),
		E("TR-105", "did not finish - put the profile back first", "An earlier run was cut off (a crash, a power cut, the PC switched off) and outputs may still be off.",
			"Press \"Put the profile back\" at the top of the window (command line: restore). Nothing new starts until that is done."),
		E("TR-106", "is left out: this setup is set to a new game", "The save steps are left out while the setup is set to a new game.",
			"Untick \"New game\" beside START to run the clean save or the final save."),
		E("TR-107", "is not a step of this setup|is set to use its old output in this setup|this setup has no such step|is hidden in this setup, so it does not run", "The step asked for is switched off or hidden in this setup, is not in it, or is set to use its old output.",
			"Tick the step in the list, or name one of the steps the message lists. A hidden step is shown again from the list's right-click menu (\"Show hidden steps\", then \"Show this step again\"); one that uses its old output runs again after \"Build it again\"."),
		E("TR-108", "the first step comes after the last one", "The run was asked to go from a step to one that comes before it.",
			"Name the earlier step first, or move the steps in the list."),
		E("TR-109", "the check before the run could not finish", "Something the check must read could not be read (a drive that is not there, a folder with no access).",
			"Read the reason in the message, make that drive or folder reachable, and press Check (F5) to see that it now passes."),
		E("TR-110", "Mod Organizer was not found at|No ModOrganizer.ini beside Mod Organizer|No ModOrganizer.ini in the instance folder", "The setup points at a Mod Organizer that is not there (moved, renamed, or on a drive that is not plugged in).",
			"Open Settings and set Mod Organizer's program and its instance folder again, or make a new setup (New setup)."),
		E("TR-111", "Mod Organizer's program is not set|the MO2 profile is not set|the backup folder is not set|must be a whole path on this PC",
			"The setup is missing a folder or names one that is not a whole path on this PC.", "Open Settings, fill it in with a whole path (a program like D:\\Modding\\MO2\\ModOrganizer.exe, a folder like D:\\Skyrim Backups), and save."),
		E("TR-112", "the setup has no steps|every step is switched off|only the save steps are switched on|uses its old output - nothing would run|and a hidden step does not run", "The setup has nothing to run.",
			"Tick at least one step in the list (for a new game the two save steps are left out, so tick a tool as well). When every ticked step uses its old output, " +
			"select one of them and press \"Build it again\" under the steps: a step set to use its old output does not run. " +
			"A tool that is not in the list: New setup > Find the tools, then make the setup again under the same name (the settings kept from the tools stay)."),
		E("TR-113", "a step is listed twice|is no longer supported - Landscape Fixer replaced it", "The setup's step list holds a step twice, or one that Landscape Fixer replaced.",
			"Make a new setup for the profile (New setup), or take the named step out of the setup file. SnowFixer and AutoBlend were replaced by Landscape Fixer."),
		E("TR-114", "is not a mod's name", "A setting that must be a mod's name holds a path, a character Windows does not allow in a folder name, or a name Mod Organizer never reads as a mod (one that ends in \"backup\" or \"_separator\").",
			"Open Settings and give the step a plain mod name there (one folder name, no \\ / : or \"..\"). A setup file from someone else is brought in with New setup > Import a setup file (or the import command), which checks this."),
		E("TR-115", "the run's log could not be opened|the run's folder could not be written", "The run's folder could not be written (the disk is full, or the data folder lost its access).",
			"Free some room on the disk the program's data folder is on, or move the program to a folder with write access, then start again."),
		E("TR-116", "command ended with exit code|command did not end within|could not start:", "A command this setup runs before or after a run failed.",
			"Open Settings > Advanced > COMMAND LINE (the commands before and after a run), run that command by hand in a command window to see what it says, and fix or remove it."),
		E("TR-117", "stopped before anything was changed", "The run stopped before it switched anything: the mods are as they were.",
			"Read the reason in the message. Nothing needs putting back - fix that and start again."),
		E("TR-118", "holds an entry that is not [plugin, place]|a place is last_master, after:<plugin> or end", "The setup's list of plugin places has an entry that is not a plugin with its place.",
			"Make a new setup (it writes the places the tools ask for), or in the setup's file give each entry of \"placement\" a plugin and its place, like [\"MyPatch.esp\", \"after:Skyrim.esm\"] (the place is last_master, after:<plugin> or end), or take that entry out."),
		E("TR-119", "the setup could not be saved after PGLite switched", "PGLite is ticked, so the PGPatcher step was switched off, and the setup file would not take that change.",
			"Close any program that has the setup file open (an editor), make sure the data folder may be written, then start again."),
		E("TR-120", "the setup's name is not a plain name", "The name inside the setup file holds a folder part or a character Windows does not allow in a folder name; the run's folder is named after it.",
			"Open Settings and give the setup a plain name, or bring a setup file from someone else in with New setup > Import a setup file (or the import command), which gives it one."),
		E("TR-121", "is already on record under this very time", "A run of this setup is on record with the very second this one began. The PC's clock was set back, or it is the hour a daylight-saving change repeats.",
			"Start again in a moment: the run's folder is named by its start time, and an earlier run's record is never written over."),
		E("TR-122", "is damaged: ", "A power cut, a crash or a full disk left one of Mod Organizer's files without what was in it. Nothing was started and the file is as it was found.",
			"Close Mod Organizer and bring the file back from a copy before anything else: from Mod Organizer's backups (the Restore Backup button above its mod list and its plugin list), or from the newest folder of this program's backups " +
			"(Settings > Backups says where), which holds the profile's lists as they were before that run. With no copy, open Mod Organizer, tick the mods and sort the plugins again."),

		// ---- the check before a run: the PC, Mod Organizer, the game
		E("TR-201", "Mod Organizer has no profile", "The profile this setup was made for is no longer in Mod Organizer (renamed or deleted).",
			"Rename the profile back, or make a new setup for the profile in use now (New setup)."),
		E("TR-202", "was started from inside Mod Organizer", "The program is running as one of Mod Organizer's executables, where it cannot close and open Mod Organizer.",
			"Close Tool Runner and start it from Tool Runner.exe or a shortcut to it. (Mod Organizer's Tools menu entry is fine: that one starts it by itself.)"),
		E("TR-203", "the game is running|the game is still running|Skyrim is already running", "Skyrim is open, and the tools and the in-game steps need the game closed.",
			"Close the game, then start again."),
		E("TR-204", "Mod Organizer is downloading", "Mod Organizer is in the middle of a download, and closing it would cut the download off.",
			"Let the download finish (or pause it in Mod Organizer's Downloads tab), then start again."),
		E("TR-205", "not enough room on", "A disk the run writes to has less room than the run needs for its new outputs and for the old ones it keeps.",
			"Free room on that disk, or remove old run backups (Settings > Backups > Keep only the newest now), or point the backups or a tool's output folder at a roomier disk. " +
			"With \"Do not start a run that will not fit on the disk\" switched off in Settings > Run, this is only told."),
		E("TR-206", "this step is not available in this version|switched on is one this version has", "The setup names a step this version of the program does not have.",
			"Update Tool Runner, or untick the step the message names."),
		E("TR-207", "its check could not read a file|its check found a setting of the wrong kind", "A file the step's check needs is locked or missing, or one of its settings holds the wrong kind of value.",
			"The message names the file or the setting: close the program that holds the file, or correct the setting in Settings > Steps."),
		E("TR-208", "Steam is updating or checking Skyrim", "Steam is changing the game's files right now.",
			"Wait until Steam has finished, then start again. A new game version needs a matching SKSE and plugins before the in-game steps can work."),
		E("TR-209", "a Mod Organizer runs that this program cannot read|started as administrator, or by another Windows user", "A Mod Organizer is open that Windows will not let this program look at or close (started as administrator, or by another Windows user).",
			"Close the Mod Organizer that is open by hand, or start both programs the same way (both normally, or both as administrator), then start again."),
		E("TR-210", "is set to always run as administrator", "Mod Organizer or a tool is marked \"Run this program as an administrator\" and this program is not.",
			"Right-click the program the message names > Properties > Compatibility and untick \"Run this program as an administrator\", or start Tool Runner as administrator too."),
		E("TR-211", "another Mod Organizer is open", "A second Mod Organizer install is open, and a tool could be started in the wrong one.",
			"Close the other Mod Organizer, then start again."),
		E("TR-212", "full plugins are switched on - the game loads at most|light plugins (.esl or ESL-flagged) are switched on - the game loads at most", "More plugins are switched on than the game can load.",
			"Untick plugins that are not needed, or make small ones light (ESL-flag them with xEdit where they allow it), until the count is under the limit."),
		E("TR-213", "this Mod Organizer manages another game", "The Mod Organizer this setup points at is set up for another game (Skyrim VR, Enderal, the 2011 Skyrim, Fallout).",
			"Tool Runner works with Skyrim Special Edition and its Anniversary Edition (Steam and GOG). Point the setup at the Mod Organizer instance of that game: Settings > Setup."),
		E("TR-214", "Mod Organizer names no game folder|the game folder Mod Organizer names is not there", "Mod Organizer's settings name no game folder, or one that is gone (the game moved, a drive not plugged in).",
			"Open Mod Organizer and let it find the game again (it asks at its start when the folder is gone), close it, then press Check (F5)."),
		E("TR-215", "has not answered a start|is no longer where its record says", "Windows has not yet answered a start of Mod Organizer the run asked it for, or the Mod Organizer the run worked in has moved - so the profile is not written now.",
			"Wait the few minutes the message names, then press \"Put the profile back\" again. If Mod Organizer moved, put it back where it was (or start it once from there), then press it again."),
		E("TR-216", "could not be kept anywhere", "The disk took no write - neither the run's record nor its backup folder - so the mods and plugins changed in Mod Organizer during the run could not be kept safe before the profile is put back. The profile is left as it is, with those changes in it.",
			"Free some room on the disk Tool Runner keeps its data on (and the one the backups go to), then press \"Put the profile back\"."),
		E("TR-217", "could not be put on record - it is not started", "The disk took no write to the run's record, so a start of Mod Organizer could not be noted there first. Tool Runner does not start Mod Organizer without that note: after a crash, the put-back would not know a Mod Organizer could still come up.",
			"Free some room on the disk Tool Runner keeps its data on, then start the run again (or press \"Put the profile back\" if it offers to)."),
		E("TR-220", "is on a drive that is not there", "A folder this setup writes to is on a drive Windows does not have right now (unplugged, or another letter).",
			"Plug that drive in, or pick another folder in Settings (Setup for the backups, Advanced for the scratch folder, Steps for a tool's output folder)."),
		E("TR-221", "close Mod Organizer first - it writes this list", "Mod Organizer is open. It writes its list of programs when it closes, over anything added meanwhile.",
			"Close Mod Organizer (one started as administrator counts too), then add the tools again."),
		E("TR-222", "cannot tell which of the two folders holds the data", "The program's data was being moved to another folder, the move did not finish, and the file that says where it came from is held by another program or may not be read.",
			"Wait a moment (a virus scan or a sync program lets go of it) or close what holds that file, then start the program again. Nothing is lost: the data is still in the folder it was moved from."),
		E("TR-218", "has Mod Organizer come up since", "A run asked Windows to start Mod Organizer and Windows never answered. Nothing on the PC can tell whether that start will still come, so the profile is put back only once it is confirmed to have settled.",
			"Look whether Mod Organizer came up. Then press \"Put the profile back\" and answer its question (on the command line: restore --late-start-settled); a Mod Organizer that is open is closed before anything is written."),
		E("TR-219", "the file that keeps what was changed in Mod Organizer during the run", "The changes made in Mod Organizer during a run were kept in a file in the run's backup folder, and that file does not read now (it is in use, locked by another program, or damaged). It may hold the newest changes, so the profile is left as it is, with those changes in it.",
			"Close any program that has the file open (an editor, a backup or sync tool), then press the same button again (\"Put the profile back\" or \"Undo this run\"). When the message says the file was set aside, pressing again goes ahead without it. A damaged \"changes made during the run.json\" in the run's backup folder is never set aside: put a whole copy back in its place, or move it out of that folder to go ahead without it. Without the file, changes made in Mod Organizer during the run may be undone."),
		E("TR-223", "and asks its first questions when it is|and asks about the categories when it is", "Mod Organizer asks a few questions the first time an instance is opened, and about the categories the first time 2.5 or newer opens an older one. It takes no tool before they are answered, and only the player can answer them.",
			"Open Mod Organizer once by hand on this instance, answer what it asks, close it, and start again."),

		// ---- the check before a run: a step's own settings and its tool
		E("TR-301", "no output mod is set|no output folder is set|the terrain LOD folder it reads is not set|no shader cache is set", "A step has no place to put what it makes.",
			"Open Settings > Steps, pick the step, and fill in its output mod (and its output folder where it has one). A new setup fills these in by itself."),
		E("TR-302", "is in (or holds)|is (or holds)",
			"A tool's output folder is one of Mod Organizer's folders, the game's folder, the tool's program folder, a whole drive, or a folder that already holds other files (the player's or Windows').",
			"Give the step a separate empty folder outside those (Settings > Steps > Tool output folder)."),
		E("TR-346", "and this step takes its output from", "TexGen or DynDOLOD is set to write into another folder than the one this step looks in: the tool was moved or updated into a new folder, or its output path was changed in its window. Hours of LOD would be built and not found.",
			"Set Settings > Steps > Tool output folder to the first folder the message names. Or open the tool from Tools (on the left of the window), set its output path to the second folder, save and close it. Then press Check (F5)."),
		E("TR-344", "the game's starter", "The program that starts the game (SKSE's loader) lies in the Root folder of a mod, and Mod Organizer can only start it once it is in the game folder itself. The plugin of Mod Organizer that handles Root folders puts it there when it builds by itself and copies or links that file. One it only maps (usvfs) is not there for Mod Organizer.",
			"Put the starter's files into the game folder by hand. Or, in the Mod Organizer plugin that handles Root folders (Tools menu), switch on that it builds by itself and let it copy or link those files. Then press Check (F5)."),
		E("TR-303", "no Mod Organizer executable is set for this step|Mod Organizer has no executable called|which does not exist", "The tool is not in Mod Organizer's Executables list under the name the setup uses, or its entry points at a file that is gone.",
			"Add or correct the tool in Mod Organizer (the gears button > Executables), or let the program add it: New setup > Find the tools. Then press Check (F5). A tool added later gets a step when the setup is made again under the same name (the settings kept from the tools stay)."),
		E("TR-304", "program is not found", "A tool this step starts directly is not where the setup says.",
			"Open Settings > Steps and set the path of the tool's program; download the tool from its Mod Page if it is not installed (the Mod Page button on its step in Settings > Steps opens it)."),
		E("TR-305", "this profile has no save to start the clean save from", "The clean save needs a save of this profile, and it has none.",
			"Tick \"New game\" beside START for a new character, or make a save in the game first."),
		E("TR-345", "is not in this profile's saves folder", "The clean save is set to start from a save of a certain name, and no save of that name is there any more (renamed, deleted, or in another profile).",
			"Open Settings > Steps > Clean save and name a save that is there, or leave it empty for the newest one."),
		E("TR-306", "the game route needs NGIO's PrecacheGrass.txt", "Making the grass cache with the game itself needs a file in the game folder, and this setup does not allow writing there.",
			"Use FasterNGIO for the grass step (Settings > Steps > Grass cache), or switch on Settings > Advanced > \"Allow writing into the game folder\"."),
		E("TR-308", "\"on_crash\" is|\"by\" is", "A step's setting holds a word it does not know.",
			"Open Settings > Steps and pick one of the words the message lists."),
		E("TR-309", "DynDOLOD is not in Expert mode", "DynDOLOD starts in its wizard, and the step needs its Expert window.",
			"Open DynDOLOD_SSE.ini in DynDOLOD's folder (Edit Scripts\\DynDOLOD), set Expert=1, save, and press Check (F5)."),
		E("TR-313", "DynDOLOD looks unpacked over an older version", "A new DynDOLOD was unpacked over the old one, which its author says not to do: TexGen then refuses to start.",
			"Unpack the new version into a new, empty folder (dyndolod.info/Updating), copy the preset and settings files over, point Mod Organizer's Executables entries at it, and press Check (F5)."),
		E("TR-314", "DynDOLOD's preset does not use Ultra tree LOD", "TreeLODGen makes models only DynDOLOD's Ultra tree LOD uses, and the preset has it off.",
			"Tick Ultra in DynDOLOD's window and save the preset again, or untick the TreeLODGen step."),
		E("TR-315", "DynDOLOD's preset file is not found|no DynDOLOD preset file is set", "The step is set to change DynDOLOD's saved preset, and that file is not set, or not where the setting says.",
			"Save a preset from DynDOLOD's window and name it in Settings > Steps > DynDOLOD, or switch the step's terrain underside option off."),
		E("TR-316", "AnvilLOD needs DynDOLOD's folder|TreeLODGen is to read DynDOLOD's folder", "AnvilLOD and TreeLODGen read DynDOLOD's files, and its folder is not set or not there.",
			"Set DynDOLOD's folder in Settings > Steps, on the step's page."),
		E("TR-317", "would read as a command|that is not closed - close it", "FasterNGIO runs through a command line, and its program path or its arguments hold a character that command line would read as a command, or a quote that is not closed.",
			"Take that character out of FasterNGIO's arguments (Settings > Advanced, under STEPS > GRASS CACHE), or move FasterNGIO to a folder whose path has none of & | < > ^ \" and set its program again (Settings > Steps > Grass cache)."),
		E("TR-318", "a quote mark (\") stands in", "ACMOS is started with its road set and its LOD folder between quote marks, and one of them holds a quote mark too.",
			"Open Settings > Steps > ACMOS Road Generator and take the quote mark out of the road set's name or the terrain LOD folder."),
		E("TR-310", "the PGPatcher settings set is missing|but the PGPatcher settings have PGLite Mode", "PGPatcher's saved settings do not match this profile.",
			"Set PGPatcher up again (Tools, on the left of the window > Set up again), or tick / untick PGLite in Mod Organizer to match."),
		E("TR-311", "its add-on file is gone|its add-on file:|changed since it was allowed|the mod that holds it|its program could not be opened|its add-on file changed while it was being read|its add-on file has problems", "An add-on step's file is missing, changed, or its mod is switched off.",
			"Tick the add-on's mod in Mod Organizer and look at the add-on again in Settings > Tools > ADD-ONS; allow it only when what it starts is trusted."),
		E("TR-320", "it is set to use its old output, and there is none to use", "A step is set to use the output its tool made before, and that output mod is missing or empty.",
			"Select the step in the list and press \"Build it again\" under the steps, so the tool builds its output in this run. From the next run on that output can be used."),
		E("TR-321", "its old output cannot be used:|its old output cannot be used in this run:",
			"A plugin of the old output is damaged, or it needs a plugin that is no longer in the load order, or one this run has switched off while its tools work: the game, or the tool that reads it, stops on a master that is missing.",
			"Select that step and press \"Build it again\" under the steps, so its output is built again for the current load order - or put the missing plugin's mod back in Mod Organizer. " +
			"When the message says \"in this run\", leaving the tools after that step out of the run works too."),
		E("TR-322", "no longer in the mod list",
			"An old output was to be switched on at its step's place, and its line was gone from the profile's mod list by then (taken out while the run went on).",
			"Press F5 in Mod Organizer so it lists that mod again (or put the mod back in its mods folder), then start the run again the same way as before - the step stays set to use its old output."),
		E("TR-323", "DynDOLOD and AnvilLOD are both switched on", "A profile uses one of the two LOD tools: each makes what the other makes, and keeps the other's output off.",
			"Untick the DynDOLOD step or the AnvilLOD step in the list, then start again."),
		E("TR-337", "EasyLod and DynDOLOD are both switched on|EasyLod and AnvilLOD are both switched on", "A profile uses one of these LOD tools: each makes what the other makes, and keeps the other's output off.",
			"Untick the EasyLod step, or the other LOD tool's step, in the list. Then start again."),
		E("TR-338", "EasyLod's program (lodlite_cli.exe) is not found", "EasyLod's program comes with its Mod Organizer plugin, a separate download beside its mod for the game. It is not where the step's setting says.",
			"Unpack the download named \"MO2 Plugin\" on EasyLod's page into Mod Organizer's plugins folder, so that plugins\\lodlite\\lodlite_cli.exe is there. Then set that file as the program in Settings > Steps > EasyLod."),
		E("TR-339", "EasyLod's plugin in Mod Organizer builds into the mod", "EasyLod's plugin looks after one mod, and builds into it before every start of the game. This step builds into another, so the same LOD would be built twice.",
			"Open Settings > Steps > EasyLod and set the output mod to the name the message gives. Or give its plugin that name: \"output_mod\", in the plugin list of Mod Organizer's settings."),
		E("TR-325", "Pandora and Nemesis are both switched on", "A profile uses one of the two behaviour engines: each makes the behaviour files the other makes, and keeps the other's output off.",
			"Untick the Pandora step or the Nemesis step in the list, then start again."),
		E("TR-326", "Nemesis has no patches ticked", "Nemesis builds only the patches ticked in its window, and none are ticked - it was never set up, or its choices were cleared.",
			"Press Tools on the left of the window and Set it up on Nemesis's row: tick the patches in use, press Update Engine, then Launch, and let it finish. Then start again."),
		E("TR-335", "Nemesis lets its |Nemesis did nothing when its |Nemesis ended without building its behaviour files|Nemesis closed before it was done", "The run works Nemesis through its window: it presses Update Engine, then Launch, and waits for each to end. One of the two could not be pressed, did nothing, or Nemesis closed or ended without a build and gave no reason.",
			"Start Nemesis once through Mod Organizer, press Update Engine and then Launch, and read what its window says. When it finishes there, run again from this step."),
		E("TR-327", "xLODGen's output is set to stay in its folder, and ACMOS", "ACMOS paints the roads into xLODGen's terrain LOD and then moves it into a mod, so it would undo the setting that keeps xLODGen's output in its folder.",
			"Switch the ACMOS step off, or open Settings > Steps > xLODGen and switch \"Move the output into its mod after\" on, then start again."),
		E("TR-328", "Nemesis may write over a file in it that could not be kept first", "Before Nemesis starts, every behaviour file the ticked mods hold is kept, so the mod can be put back as it was. A folder of the named mod could not be read, so a file in it could not be kept, and Nemesis did not start.",
			"Close what holds that mod's folder open (a file manager, an editor, another tool), or check that the folder can be opened in Windows, then start again."),
		E("TR-334", "Mod Organizer would open its instance|Mod Organizer opened another of its instances", "Mod Organizer keeps one \"current instance\" for every copy of it on this PC, and it is another than this setup's. The tools would have run on that one's mod list.",
			"Open the Mod Organizer of this setup, pick its instance with the instance button (the first one of its toolbar), and close it; then run again. A copy meant to be portable for good can have an empty file named portable.txt beside ModOrganizer.exe - one meant for global instances must not."),
		E("TR-336", "Synthesis asks once, at its first start inside Mod Organizer", "Since 0.36, Synthesis shows a page (\"Detected Mod Organizer 2\") at its first start inside Mod Organizer, and runs nothing until it is answered.",
			"Start Synthesis once through Mod Organizer, leave \"Enable MO2 mode\" ticked (it recommends it, and this program builds the patchers outside Mod Organizer first either way), press Confirm and close it. It does not ask again."),
		E("TR-332", "PGPatcher was never set up", "PGPatcher keeps its choices (which patchers, which mods win) in a settings file, and there is none that this profile can see. Started by itself without one, it closes at once and makes nothing.",
			"Press Tools on the left of the window and Set it up on PGPatcher's row, make the choices and save them there. When that was done before: the mod or the overwrite folder that holds its settings.json is switched off or gone."),
		E("TR-331", "letters its helper for that does not read|as options for itself, and gives up over", "Mod Organizer starts a program that is inside a mod through a helper program, and that helper cannot read letters like Cyrillic, Chinese or a long dash in a path. It also takes arguments such as -p, -i and --profile for options meant for itself, and gives up over one given twice or without a value. The tool would never start.",
			"Unpack the tool into a separate folder, outside Mod Organizer's mods and with a plain name, and point its entry in Mod Organizer's Executables list there (New setup > Find the tools adds it). An add-on works once the game's folder has a plain name."),
		E("TR-329", "holds behaviour files of an earlier Nemesis run", "Mod Organizer's overwrite folder wins over every mod, so behaviour files an earlier Nemesis run left there would be the ones the game reads, not the new build. Nemesis did not start.",
			"In Mod Organizer, open the overwrite folder (the last row of the mod list) and create a mod from it, or delete the behaviour files in it, then start again."),
		E("TR-340", "is another mod, downloaded from Nexus|is the mod its program is in", "The output mod of a step is a mod from Nexus with none of the tool's files in it, or the mod the tool is installed in. A run moves what its output mod holds into the backup, so that mod would be gone from the game.",
			"Give the step a separate output mod, one that is not there yet, in Settings > Steps > Output mod. When that mod really is the tool's old output under a downloaded mod's name, move its files into a new mod and name that one."),
		E("TR-341", "is no cell's name", "The clean save goes to a place by its cell's name, typed into the game's console, and the name set holds a character no cell's name has.",
			"Open Settings > Steps > Clean save and set its cell to QASmoke (the usual one), or to another cell's name: letters, digits and _ only."),
		E("TR-342", "the game builds no grass cache while", "The step has the game build the grass cache. No Grass In Objects does that only with its cache switched on, and would leave the game at its main menu.",
			"Open GrassControl.ini in the mod No Grass In Objects (SKSE\\Plugins) and set Use-grass-cache = true. It writes that file at its first start of the game. Or let FasterNGIO build the cache: Settings > Steps > Grass cache."),
		E("TR-343", "the game would delete the grass cache in", "Before No Grass In Objects builds a new grass cache in the game it deletes every cache file the game sees, in any ticked mod. A cache in a mod the run does not put away would be gone for good.",
			"Untick the mod the message names in Mod Organizer (its cache would hide the new one in any case), or move its Grass folder out of the game's Data folder, then start again."),
		E("TR-324", "have the same output mod", "Two steps are set to write into the same mod. A step moves what its output mod holds into the run's backup before it fills it, so the later one would put the earlier one's new output away.",
			"Open Settings > Steps and give each of the two a separate output mod (a new setup names them \"<the tool's output> - <profile>\"), then start again."),
		E("TR-312", "is not in this profile's mod list", "A mod this step names is not in this profile's mod list.",
			"Install the mod or correct its name: in Mod Organizer, or in Settings > Steps where the step names it."),

		// ---- a run that stopped part way
		E("TR-401", "could NOT be put back|the profile is back except|put back except|could not put the profile back", "The run ended, but a file was held by another program, so part of the profile is not back yet.",
			"Close what holds the file (Mod Organizer, a tool left open, an Explorer preview), then press \"Put the profile back\". Until then that mod stays switched off, and its old output is safe in the run's backup."),
		E("TR-402", "the final save was not made", "Every tool finished and the outputs are on; only the last save in the game was not made.",
			"Load the clean save by hand, walk back to the earlier spot, and save - or run only the Final save step (right-click it)."),
		E("TR-453", "there is no .NET for its add-ons", "Some of Mod Organizer's add-ons are written in .NET, and the Wine prefix it runs in has none.",
			"Put Wine Mono into that prefix: \"wine msiexec /i\" with the installer from dl.winehq.org/wine/wine-mono, or \"winetricks dotnet48\". Proton has it already. Then open Mod Organizer once by hand and run again."),
		E("TR-403", "Mod Organizer was not ready after|Mod Organizer did not close within|Mod Organizer's companion did not read the lists back|times before the tool started|times while it was starting", "Mod Organizer did not answer in time (a box of Mod Organizer's left open, a very large load order, a slow disk).",
			"Open Mod Organizer once by hand and answer whatever it asks, close it, then run again from this step."),
		E("TR-404", "the Mod Organizer opened meanwhile stayed open|Mod Organizer was in use for|Mod Organizer asked about downloads in progress|Mod Organizer asked to end programs that are still running",
			"Mod Organizer was in use, and the run never closes it while it is in use.", "Finish what goes on in Mod Organizer, close it, and press \"Run again from\" this step."),
		E("TR-405", "still runs from Mod Organizer's folders|is already running (process|was not started through this Mod Organizer", "A program from an earlier start is still open (a tool, the game, a crash reporter), and Mod Organizer cannot start cleanly beside it.",
			"Close the program the message names, then run again from this step."),
		E("TR-407", "Steam is not running and its program could not be found|Steam did not start within", "A Steam copy of the game needs Steam running first.",
			"Start Steam, wait until it is signed in, then run again from this step."),
		E("TR-452", "its management service did not answer|its management service gave nothing back", "Windows' management service, which starts Mod Organizer and the tools apart from this program, is not answering.",
			"Restart the PC, then start the run again. When it happens every time: Windows' \"services\" list has \"Windows Management Instrumentation\", which must be running and not switched off."),
		E("TR-451", "could not start Mod Organizer: ", "Mod Organizer itself did not start: its program is damaged, is blocked, or is no longer there.",
			"Start Mod Organizer by hand from the folder it is in. Nothing happens: look in the antivirus program's quarantine, then install Mod Organizer over its folder again (its mods, profiles and settings stay). Then run again from this step."),
		E("TR-406", "did not start within|was not started: for a program|Mod Organizer cannot start the program|started and ended at once|ended as soon as it started|could not start |did not start FasterNGIO", "The tool or the game did not come up.",
			"Start the tool (or the game, where the message names it) once by hand through Mod Organizer to see what it says (a missing requirement, a wrong path, an update box), fix that, then run again from this step."),
		E("TR-408", "minute limit|sat idle for|closed before it finished|closed before its run was over|wrote nothing for|did not finish building within", "The tool ran longer than its limit, sat without working, or closed without finishing.",
			"Open the run's detailed log for the tool's last lines. A tool that only needs more time: raise its limit (Settings > Steps > Give up after; Synthesis building its patchers: Patcher build limit). One that asked a question nobody answered: answer it once in the tool's window (Settings > Steps > Set up the tool), then run again from this step."),
		E("TR-450", "EasyLod ended |EasyLod found no world", "EasyLod stopped before its LOD was whole, or found nothing to build. All it printed is in the run's folder (EasyLod output.txt).",
			"Open the run's folder (History > Open folder) and look at the last lines of \"EasyLod output.txt\". A plugin or an archive named there is the usual cause: reinstall that mod, then run again from this step. When the same thing happens in Mod Organizer (Tools > lodlite: Update LOD), it is one for EasyLod's page."),
		E("TR-409", "this step needs a player in the game and nobody can answer here", "A guided step needs a player at the PC, and the run was started where nobody can press Done (the command line).",
			"Run that step from the window, or install DevBench so the in-game steps run by themselves."),
		E("TR-410", "the step's setting", "A setting the step needs is empty.",
			"Open Settings > Steps, fill it in, and save."),
		E("TR-411", "file(s) - too few|looks empty|came out with|came out empty", "The tool finished but made almost nothing, so its old output was put back.",
			"Open the tool once by hand and look at the tool's log: it usually found nothing to work on (no worldspace ticked, a missing master, a wrong output path). " +
			"A step that is right to make this little: lower \"Fewest files that counts as a result\" on its page in Settings > Steps."),
		E("TR-412", "opened on the player's screen", "A tool that runs hidden showed a window on the screen, so it was ended.",
			"Run again from this step. If it happens every time, switch \"Hidden\" off for that step in Settings > Steps, so the tool runs in the open."),
		E("TR-415", "the game shows a box this run does not know|the game's box did not close after its answer was pressed|the game shows a Windows box this step does not answer|the game shows a box this step does not answer|the game stopped at something this step does not know", "A mod, or the game, asked a question the run cannot answer, so the game was closed and the step stopped.",
			"Start the game by hand once and answer its box (many such questions come only once), or switch off the setting in that mod that asks; then run again from this step. " +
			"Someone at the PC can also answer it during the run: the window names the box and waits a minute before the step stops."),
		E("TR-416", "Faster Archives closed the game to ask|Its window is left open: choose|nobody chose for", "Faster Archives closes the game at its start when it finds archives it can repack, and asks in a separate window. That is no crash.",
			"Choose in Faster Archives' window (Repack now, or Don't offer these again) and run again from this step - or set Settings > Advanced > Faster Archives' repack offer to skip it during the run, and it asks the next time the game is started by hand."),
		E("TR-413", "its learned settings name a file outside their folder|its learned settings are no longer whole", "The settings kept from the tool's window are missing or damaged.",
			"Set the tool up again: Tools (on the left of the window) > Set up again, or Settings > Steps > Set up the tool. Its settings are kept when its window closes."),
		E("TR-436", "it keeps no settings file this program knows", "The tool keeps no settings file Tool Runner knows, so there was nothing to keep from its window.",
			"Nothing needs doing for a tool that keeps a settings file: every run starts it with the settings its window last had. FasterNGIO that was never set up runs with the step's command-line options only. To set it up, open it from Tools (on the left of the window) > Set up again, change its settings in its window and close it."),

		// ---- a step that failed: the game, the tool's window, the tool's own words
		E("TR-417", "ended with exit code|ended with the code|wrote no new report|its end code could not be read", "A tool that works without a window ended with an error.",
			"Everything it printed is kept with the run: History > Open folder (the tool's \"output.txt\"), or the run's detailed log. Its last lines say what it could not do; put that right, then run again from this step."),
		E("TR-418", "did not answer within|the game stopped answering|never accepted the load|did not finish loading|were still compiling after|kept changing for",
			"The game took longer than the step allows to start, to load a save or to finish writing one, or it stopped answering.",
			"Start the game by hand through Mod Organizer and load that save: a box, a crash or a very long load shows there. A game that is only slow gets more time on the step's page in Settings > Steps (the game start limit and the waits). Then run again from this step."),
		E("TR-419", "the first start crashed|the grass cache is still not whole|restart(s) this step allows|built no new grass file|stood down at start|gave no sign of running|the step stops here",
			"The game crashed or stood still more often than the step allows, or the mod that does the step's work never started.",
			"Start the game by hand through Mod Organizer with the same mods ticked. A crash leaves a crash log beside the SKSE logs (crash-*.log) that names its cause; a grass cache needs NGIO and its grass mods set up as their Mod Pages say, a shader cache needs the shader mod ticked and loading. Then run again from this step."),
		E("TR-449", "the game closed ",
			"The game went down while the run worked in it: a crash, or it closed by itself. The step was not finished; the player's saves are untouched.",
			"Open the crash report the message names: its first lines name the cause, most often one mod. With no report named, put a crash logger (Crash Logger SSE) into the profile and run again. A crash that comes back when the game is started by hand and loads the same save comes from the game or its mods, and has to be solved there first. Then run again from this step."),
		E("TR-420", "has no save of|no save to load|no new save was made|\" was not made", "There is no save for the step to load, or the game did not write the save it was asked for.",
			"With no save yet: tick \"New game\" beside START (the two save steps are then left out), or make a save in the game first. A save that was not written is usually blocked by a mod: switch on Settings > Advanced > \"Force the save\", then run again from this step."),
		E("TR-456", "load a save where that is not so", "The save was made in a state the step cannot take its character away from (in werewolf or vampire lord form, or on a mount), and that did not pass in the minutes the step waited.",
			"Load the save the step started from in the game, change back or get off the mount, and save. Then run again from this step."),
		E("TR-421", "no DynDOLOD-off save|DynDOLOD did not switch off|DynDOLOD switched itself back on", "DynDOLOD could not be switched off in the game for the clean save, or this run has no save made with it off.",
			"Make the clean save by hand once, as DynDOLOD's help describes (dyndolod.info/Help/Clean-Save), untick the clean save step, and run again from the step after it. A run that begins in the middle has no clean save made in that run: start it from the clean save step."),
		E("TR-422", "no terrain LOD to paint", "ACMOS paints roads into the terrain LOD xLODGen makes, and found none.",
			"Tick the xLODGen step before it (or run xLODGen once), make sure both name the same terrain LOD folder in Settings > Steps, then run again from the xLODGen step."),
		E("TR-423", "preset still makes a terrain underside", "The step is set never to make a terrain underside, and the DynDOLOD preset it names could not be changed to say so.",
			"Open DynDOLOD by hand, load that preset, switch the terrain underside off there and save the preset again - or switch \"Never make a terrain underside\" off on the step's page in Settings > Steps."),
		E("TR-424", "PGPatcher's settings do not read|PGPatcher's settings have no output section|Pandora's Settings.json does not read|settings file is empty|settings file does not read as settings|settings file no longer holds",
			"The tool's settings file is missing, is not valid, or lacks a part the step sets.",
			"Open the tool once through Mod Organizer, set it up and close it, so it writes its settings again; then run again from this step. A settings file the message names as broken can be moved away first."),
		E("TR-425", "which is switched off in this profile", "The tool's program is inside a mod that is switched off in this profile, and Mod Organizer cannot start a program from there.",
			"Tick that mod in Mod Organizer (the message names it), then run again from this step."),
		E("TR-426", "name one of that character's saves", "The save the step names belongs to another character than the one this setup loads.",
			"Name a save of that character on the step's page in Settings > Steps (or leave it empty for the newest one), or pick the other character in Settings > Game steps > Character to load."),
		E("TR-427", "close what holds it|close what holds the profile's files|make the folder readable|could not all go into", "A file or folder the step must read or change is held by another program, or may not be read.",
			"Close what holds it (an editor, a sync or backup tool, a virus scan still going) or give the folder its access back, then run again from this step."),
		E("TR-448", "PGPatcher found its settings or the game not valid", "PGPatcher checks its settings before it starts, and ends without a word when they do not pass: a rule in one of its lists is empty or there twice, two options do not go together, or the game was never started on this PC (it has no load order yet).",
			"Open PGPatcher by hand through Mod Organizer and press its start button: its window says what does not pass. Put that right, let it save, close it and run again from this step. With a game that was never started: start it once from Steam or GOG, to its main menu."),
		E("TR-447", "finds no .NET SDK it can build|NET SDK does not support targeting", "Synthesis builds its patchers with Microsoft's .NET SDK, and this PC has none, or one that is older than the .NET a patcher is made for (Synthesis 0.37 brings .NET 11).",
			"Install the newest .NET SDK for x64 from Microsoft (the SDK, not only the Runtime; Synthesis's window has a button that leads there), restart the PC when Synthesis still does not see it, then run again from this step."),
		E("TR-446", "found nothing to patch", "PGPatcher went through the whole load order and found nothing it could patch with its settings.",
			"Open PGPatcher from Tools and look at the patchers ticked there. When the mods hold no parallax, complex material or PBR textures, untick the PGPatcher step."),
		E("TR-445", "belongs to another user of this PC", "FasterNGIO is started through a small command file, and the folder it stands in was made by another user of this PC, who could change what runs.",
			"Remove the folder the message names (an administrator can), then run again from this step: it is made anew."),
		E("TR-428", "wrapper needs a folder path without spaces", "FasterNGIO is started through a small command file, and this PC's ProgramData folder has a blank in its path, which that route cannot take.",
			"Make the grass cache with the game itself instead: Settings > Steps > Grass cache > How: game, and Settings > Advanced > \"Allow writing into the game folder\"."),
		E("TR-429", "the game did not run", "DevBench, the mod the in-game steps work through, answered one of the step's calls with an error.",
			"Update DevBench and make sure it is ticked in this profile, then run again from this step. If it fails the same way, send a bug report with this run (History > Bug report)."),
		E("TR-430", "has no window to set it up in", "This step's tool has no window to set it up in.",
			"The tool's options are on the step's page in Settings > Steps, and its command-line options on Settings > Advanced, under COMMAND LINE."),
		E("TR-431", "would not list the running programs", "Windows did not hand over its list of running programs, so the step could not tell whether the game is open.",
			"Run again from this step in a moment. If it keeps happening, a security program is in the way: allow Tool Runner in it."),
		E("TR-432", "could not be held by this program", "Windows would not let this program hold a program the run started - as it does when that program runs as administrator and this one does not.",
			"Start both the same way (both normally, or both as administrator), then run again from this step."),
		E("TR-437", "offers none of the worldspaces this step is set to", "The step's Worldspaces setting names only worldspaces the tool does not have in its list.",
			"Open Settings > Steps, pick the step and correct its Worldspaces: one name a line as the tool lists it (like Tamriel), or all. Then run again from this step."),
		E("TR-439", "kept writing the mod list it held over the switch for", "With \"Keep MO2 open during a run\" on, the step switched its mods and Mod Organizer wrote the mod list it held over that switch twice (a mod ticked or unticked in Mod Organizer at that moment). The step did not start its tool.",
			"Leave Mod Organizer alone while the run goes, then run again from this step - or switch off \"Keep MO2 open during a run\" in Settings > Run."),
		E("TR-442", "would not take the change back", "With \"Keep MO2 open during a run\" on, Mod Organizer held a change made in it that it could not save. Reading its lists in again took that change out, and Mod Organizer would not take it back, or its ticks could not be read to check it: those the message names may not be as they were. The step stopped before its next write to the profile (what earlier steps built stays).",
			"Look at the ticks the message names in Mod Organizer, set by hand what is not right and let it save them (read its message about the failed save), then run again from this step."),
		E("TR-440", "Mod Organizer could not save a change made in it", "With \"Keep MO2 open during a run\" on, Mod Organizer held a change made in it that it could not save (it shows why in its window). Reading its lists in again took that change out; it was put back in Mod Organizer, and the step stopped before its next write to the profile could write over it (what earlier steps built stays).",
			"Read Mod Organizer's message and let it save the change (or close Mod Organizer), then run again from this step."),
		E("TR-441", "Mod Organizer's companion could not keep its ticks on disk|earlier version of Tool Runner's menu entry", "With \"Keep MO2 open during a run\" on, the companion keeps what Mod Organizer holds on disk before it reads its lists in again. That copy could not be made (Mod Organizer's ticks could not be read, the file could not be written, or Mod Organizer was open since before an update of Tool Runner), so nothing was read in and the step stopped; Mod Organizer is unchanged.",
			"Close Mod Organizer, check that its plugins folder (the data folder inside it) can be written, then run again from this step."),
		E("TR-444", "ticks could not be read after its lists were read in", "With \"Keep MO2 open during a run\" on, Mod Organizer read its lists in again, and its ticks could not be read after that. Nothing says whether a change made in it just before was saved, so the step stopped before its next write to the profile (what earlier steps built stays).",
			"The file the message names holds the ticks as they were before. Check them in Mod Organizer, set any that is missing, then run again from this step."),
		E("TR-454", "Tool Runner's extension is not in Vortex|Tool Runner's extension in Vortex is missing|Vortex still runs Tool Runner's extension|Vortex has not written its mod list|Vortex has not written its plugin list|what Vortex wrote for Tool Runner does not read|Vortex manages no Skyrim|Vortex is not open|Vortex deploys by moving|that is in no mod of Vortex|Vortex has the profile", "With Vortex as the mod manager, a run reads the mods and switches them through Tool Runner's extension inside Vortex: Vortex must be open, on Skyrim Special Edition and the setup's profile, with that extension added.",
			"Press Add to Vortex in New setup, restart Vortex, open it on Skyrim Special Edition and pick the profile the message names. Then press Check (F5)."),
		E("TR-455", "Vortex refused|Vortex gave no answer for|Vortex was closed while the run|Vortex did not switch", "Vortex did not carry out what the run asked of it (a mod or plugin switched, a deploy). It may show a question of its own that waits for an answer, or its deploy stopped on a file another program holds.",
			"Look at Vortex: answer its question or its notice, deploy once by hand, then run again from this step."),
		E("TR-438", "the disk is full", "A disk ran out of room while the program or a tool wrote to it.",
			"Make room on the disk the message names, then go on where it stopped: run again from this step, or press the same button once more."),
		E("TR-433", "no Generate button|worldspace list|worldspace ticks|no Start button|its last question has no|no usable|did not appear|closed before|closed when|window closed|window stopped answering|did not start working when|did not start its patchers",
			"The tool's window did not show what this step looks for and presses.",
			"The usual causes: a version of the tool newer or older than the step knows, a box the tool shows at its start, or (DynDOLOD) its Expert mode switched off. " +
			"Close such a box or set the tool up once by hand, then run again from this step; a tool that works by hand and still fails in a run is worth a bug report (History > Bug report)."),
		E("TR-434", "did not write|wrote no new|ended its run and wrote|without writing|wrote no log|wrote nothing|stopped before it wrote|did not save its plugins|instead of its output folder", "The tool closed or finished without the file it is there to make.",
			"Run the tool once by hand through Mod Organizer and watch it to its end: its window or its log says why it made nothing (a setting of the tool's, a requirement that is missing, an output folder it may not write into). Then run again from this step."),

		// ---- putting back and undoing
		E("TR-501", "that run is still going|a run or another put-back is going|a run or a put-back is going", "A run or a put-back is still at work.",
			"Wait until the run or the put-back that is going has ended, then press the button again."),
		E("TR-502", "nothing was undone|could not be undone whole|the undo stopped half way", "The undo could not finish (a file held by another program, Mod Organizer moved).",
			"Close what holds the file and undo the run again from History. What already moved is on record, and nothing is lost: its files are in the run's backup."),
		E("TR-503", "this run was undone already|this run built nothing to undo|only the last run can be undone", "Only the last run that changed a profile can be undone, and only once.",
			"Undo the later run first (History): with it taken back, this one is the last again and can be undone too, for as long as its backup is kept (\"Backups to keep\" in Settings > Backups). A run that was undone already has nothing left to take back."),
		E("TR-504", "this run's copy of the mod and plugin lists is gone|this run's backup is gone", "The files an undo needs were removed (old backups are tidied after each run, or the folder was cleared by hand).",
			"This run can no longer be undone. Raise \"Backups to keep\" in Settings > Backups to keep more of them in future."),

		// ---- what a tool itself said (last of all: any closer entry above goes first, and so does the tool's own documented
		// meaning - Explain.For)
		E(ToolsOwnWords, "reported an error|asks a question this step does not answer|refused to run|could not build its patchers|logged errors|showed a box this step does not know|still wants a build|" +
			"stopped while it was loading|ACMOS did not finish|ACMOS: |PGPatcher: |Pandora: |Nemesis: |Synthesis: |TexGen: |DynDOLOD: ", "The tool itself reported a problem, or asked something the step cannot answer.",
			"The message holds the tool's words. Run the tool once by hand through Mod Organizer to see it in full, and look it up on the tool's Mod Page (right-click the step). " +
			"A question it asks every time: answer it once in the tool's window (Tools, on the left of the window), then run again from this step."),
	];

	// what a tool (or the game) said follows these words: its own words may hold any entry's ("could not start", "ended with
	// exit code"), so only the runner's words up to the first of them choose the entry
	static readonly string[] ToolSaid = [
		" reported an error: ", " logged errors: ", " asks a question this step does not answer: ", " refused to run: ",
		" still wants a build inside Mod Organizer: ", " still wants a build: ", " shows a box this step does not answer: ", "Its window shows: ",
		" its box stays open after OK: ", " shows a Windows box this step does not answer: ", " shows a box this run does not know - ", " - the last box it showed: ",
	];

	// the entry a refusal or failure text falls under (any letter case), or null when it is none of the runner's own
	public static Entry? Find(string a_text)
	{
		var ours = a_text;
		foreach (var said in ToolSaid) {
			var cut = ours.IndexOf(said, StringComparison.OrdinalIgnoreCase);
			if (cut >= 0) {
				ours = ours[..(cut + said.Length)];
			}
		}
		Entry? Said(string a_words) => All.FirstOrDefault(e => e.Any.Any(a => a_words.Contains(a, StringComparison.OrdinalIgnoreCase)));
		// (a message in a Vortex player's words is found by the words it was written in)
		return Said(ours) ?? Said(Vortex.AsWritten(ours)) ?? Said(ours.Replace("Vortex", "Mod Organizer", StringComparison.Ordinal)) ?? Said(ours.Replace("Vortex", "MO2", StringComparison.Ordinal));
	}
}

// what a problem means and what to do about it, whoever's it is: the runner's own first, then the tools' documented errors
public static class Explain
{
	// (Written: what to do in the words the languages know it by, whatever the mod manager)
	public sealed record Answer(string? Code, string What, string Todo, string? Help)
	{
		public string Written { get; init; } = Todo;
	}

	public static Answer? For(string a_step, string a_text)
	{
		var own = RunnerErrors.Find(a_text);
		// what a tool itself said: its documented meaning (its author's own help) goes before the catalog's general words for it
		if ((own == null || own.Code == RunnerErrors.ToolsOwnWords) && ToolErrors.Explain(a_step, a_text) is { } tool) {
			return new Answer(null, Vortex.Own(tool.What), Vortex.Own(tool.Todo), tool.Help) { Written = tool.Todo };
		}
		return own == null ? null : new Answer(own.Code, Vortex.Own(own.What), Vortex.Own(own.Todo), null) { Written = own.Todo };
	}

	// one refusal as lines for a person: what was found, then what to do (and nothing more when nobody knows better). a_shown: what was
	// found as the window says it
	public static List<string> Lines(string a_step, string a_text, Func<FormattableString, string>? a_say = null, string? a_shown = null)
	{
		var Say = a_say ?? Reasons.English;
		var l = new List<string> { a_shown ?? a_text };
		if (For(a_step, a_text) is { } a) {
			l.Add("  " + ToDo(a, a_say) + (a.Code == null ? "" : $" [{a.Code}]"));
			if (a.Help != null) {
				l.Add("  " + Say($"Help: {a.Help}"));
			}
		}
		return l;
	}

	// a_say: the window's own words (RunSummary.Of)
	public static string ToDo(Answer a_answer, Func<FormattableString, string>? a_say = null)
	{
		var Say = a_say ?? Reasons.English;
		return Say($"What to do: {Advice(a_answer, a_say)}");
	}

	public static string Advice(Answer a_answer, Func<FormattableString, string>? a_say = null) => a_say == null ? a_answer.Todo : Reasons.Plain(a_say, a_answer.Written);
}
