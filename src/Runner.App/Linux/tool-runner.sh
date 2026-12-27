#!/usr/bin/env bash
# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
# Tool Runner on Linux.
#
# Mod Organizer and its tools run there under Wine or Proton, each set up in a folder of its own (a "prefix"). Tool Runner can
# only work with them from inside that same prefix, run by the same Wine or Proton. This finds it, remembers it and starts the
# program there:
#
#   ./tool-runner.sh                    open the window
#   ./tool-runner.sh run --setup Main   any command of the program's
#   ./tool-runner.sh --where            what it would start it with, and what else it found
#   ./tool-runner.sh --choose           ask again which prefix to use
#   ./tool-runner.sh --menu             put it into the desktop's menu (--menu-off takes it out again)
#
# With several it asks once. To name them by hand: TOOL_RUNNER_PREFIX (the prefix, or Steam's compatdata folder that holds
# it) and TOOL_RUNNER_WINE (a Proton folder, or a wine program). TOOL_RUNNER_NO_RUNTIME=1 leaves Steam's own runtime out.
set -u

here=$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")" && pwd)
program="$here/Tool Runner.exe"
home=${HOME:-$(getent passwd "$(id -u)" | cut -d: -f6)}
remembered="${XDG_CONFIG_HOME:-$home/.config}/tool-runner/prefix"
menu="${XDG_DATA_HOME:-$home/.local/share}/applications/tool-runner.desktop"
skyrim=489830
proc=${TOOL_RUNNER_PROC:-/proc} # (another place than Linux's own: the tests)

say() { printf '%s\n' "$*" >&2; }

# a message the player sees without a terminal too
tell() {
	say "$*"
	[ -t 2 ] && return
	if command -v zenity >/dev/null 2>&1; then
		zenity --error --title="Tool Runner" --no-markup --text="$*" 2>/dev/null
	elif command -v kdialog >/dev/null 2>&1; then
		kdialog --title "Tool Runner" --error "$*" 2>/dev/null
	elif command -v notify-send >/dev/null 2>&1; then
		notify-send "Tool Runner" "$*"
	fi
}

real() { readlink -f -- "$1" 2>/dev/null || printf '%s\n' "$1"; }

# ---- what there is. Each find is one line: kind <tab> folder <tab> what runs it <tab> what to call it
# kind "proton": the folder is Steam's compatdata one, its prefix is pfx in it, run by a Proton folder
# kind "wine": the folder is the prefix itself, run by a wine program
# either with "@<app>" after it where a Flatpak app has it: then only that app can run it (into_app)

steam_roots() {
	local at
	for at in "$home/.steam/root" "$home/.steam/steam" "$home/.local/share/Steam" "$home/.var/app/com.valvesoftware.Steam/.local/share/Steam" \
		"$home/.var/app/com.valvesoftware.Steam/data/Steam" "$home/snap/steam/common/.local/share/Steam"; do
		[ -d "$at/steamapps" ] && real "$at"
	done | awk '!seen[$0]++'
}

# every folder Steam keeps games in, its other drives too
steam_libraries() {
	local root
	steam_roots | while IFS= read -r root; do
		printf '%s\n' "$root"
		sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$root/steamapps/libraryfolders.vdf" 2>/dev/null | sed 's/\\\\/\\/g'
	done | while IFS= read -r root; do [ -d "$root/steamapps" ] && real "$root"; done | awk '!seen[$0]++'
}

# the Proton a compatdata folder was last used with: Proton itself notes its folders there
proton_of() {
	local line
	[ -f "$1/config_info" ] || return 1
	while IFS= read -r line; do
		case $line in
			/*/files/*) line=${line%/files/*} ;;
			/*/dist/*) line=${line%/dist/*} ;;
			*) continue ;;
		esac
		[ -x "$line/proton" ] && { printf '%s\n' "$line"; return 0; }
	done <"$1/config_info"
	return 1
}

# a folder Wine made its own? (it writes the registry files of a new one late, some time after its Windows folder)
wine_made() { [ -f "$1/system.reg" ] || [ -d "$1/drive_c/windows" ]; }

# was Mod Organizer ever run in this prefix? (its own entry among the user's settings, or its program somewhere near the top)
knows_mo2() {
	grep -qsi 'Mod Organizer Team' "$1/user.reg" && return 0
	[ -n "$(find "$1/drive_c" -maxdepth 4 -iname ModOrganizer.exe -print -quit 2>/dev/null)" ]
}

from_steam() {
	local library data proton name
	steam_libraries | while IFS= read -r library; do
		for data in "$library"/steamapps/compatdata/*/; do
			data=${data%/}
			[ -f "$data/pfx/user.reg" ] || continue
			name=${data##*/}
			[ "$name" = "$skyrim" ] || knows_mo2 "$data/pfx" || continue
			proton=$(proton_of "$data") || continue
			[ "$name" = "$skyrim" ] && name="Skyrim Special Edition"
			printf 'proton\t%s\t%s\tSteam: %s (%s)\n' "$data" "$proton" "$name" "${proton##*/}"
		done
	done
}

# one value of a file with one "name": "value" (or name: value) a line
value() { sed -n "s/^[[:space:]]*\"\{0,1\}$2\"\{0,1\}[[:space:]]*:[[:space:]]*\"\{0,1\}\([^\",]*\)\"\{0,1\},\{0,1\}[[:space:]]*\$/\1/p" "$1" 2>/dev/null | head -n 1; }

runs() { # folder, runner, name -> a find, by what the runner is
	if [ "${2##*/}" = proton ] && [ -x "$2" ] && [ -d "$1/pfx" ]; then
		knows_mo2 "$1/pfx" && printf 'proton\t%s\t%s\t%s\n' "$1" "${2%/proton}" "$3"
	elif [ -x "$2" ] && [ -f "$1/user.reg" ]; then
		knows_mo2 "$1" && printf 'wine\t%s\t%s\t%s\n' "$1" "$2" "$3"
	fi
}

from_heroic() {
	local file at
	for at in "$home/.config/heroic" "$home/.var/app/com.heroicgameslauncher.hgl/config/heroic"; do
		for file in "$at"/GamesConfig/*.json; do
			[ -f "$file" ] && runs "$(value "$file" winePrefix)" "$(value "$file" bin)" "Heroic: $(value "$file" winePrefix | sed 's:.*/::')"
		done
	done
}

from_lutris() {
	local file prefix version at
	for file in "$home"/.local/share/lutris/games/*.yml "$home"/.config/lutris/games/*.yml "$home"/.var/app/net.lutris.Lutris/data/lutris/games/*.yml; do
		[ -f "$file" ] || continue
		prefix=$(value "$file" prefix)
		version=$(value "$file" version)
		for at in "$home/.local/share/lutris" "$home/.var/app/net.lutris.Lutris/data/lutris"; do
			runs "$prefix" "$at/runners/wine/$version/bin/wine" "Lutris: ${prefix##*/}"
			runs "$prefix" "$at/runners/proton/$version/proton" "Lutris: ${prefix##*/}"
		done
	done
}

from_bottles() {
	local bottle at
	for at in "$home/.local/share/bottles" "$home/.var/app/com.usebottles.bottles/data/bottles"; do
		for bottle in "$at"/bottles/*/; do
			bottle=${bottle%/}
			[ -f "$bottle/bottle.yml" ] && runs "$bottle" "$at/runners/$(value "$bottle/bottle.yml" Runner)/bin/wine" "Bottles: ${bottle##*/}"
		done
	done
}

from_plain_wine() {
	local wine at
	wine=$(command -v wine) || return
	for at in "${WINEPREFIX:-}" "$home/.wine"; do
		[ -n "$at" ] && runs "$at" "$wine" "Wine: $at"
	done
}

# the Mod Organizer that is open right now says it best: its own surroundings name its prefix and what runs it
one_of() { tr '\0' '\n' 2>/dev/null <"$proc/$1/environ" | sed -n "s/^$2=//p" | head -n 1; }

# the Flatpak app a running program is in (nothing: in none)
app_of() { sed -n '/^\[Application\]/,/^\[/s/^name=//p' "$proc/$1/root/.flatpak-info" 2>/dev/null | head -n 1; }

from_running() {
	local at pid exe data prefix app
	for at in "$proc"/[0-9]*; do
		pid=${at##*/}
		[ -O "$at" ] || continue
		case $(tr '\0' '\n' 2>/dev/null <"$at/cmdline" | head -n 1) in *[\\/]ModOrganizer.exe | ModOrganizer.exe) ;; *) continue ;; esac
		exe=$(readlink "$at/exe" 2>/dev/null) || continue
		app=$(app_of "$pid")
		data=$(one_of "$pid" STEAM_COMPAT_DATA_PATH)
		prefix=$(one_of "$pid" WINEPREFIX)
		if [ -n "$data" ] && [ -d "$data/pfx" ]; then
			case $exe in */files/bin/* | */dist/bin/*) exe=${exe%/*/bin/*} ;; *) exe=$(proton_of "$data") ;; esac
			[ -x "$exe/proton" ] || exe=$(proton_of "$data") || continue
			printf 'proton%s\t%s\t%s\tthe Mod Organizer that is open now\n' "${app:+@$app}" "$data" "$exe"
		elif [ -d "${prefix:=$home/.wine}" ]; then
			exe=${exe%/*}/wine
			# (an app's own Wine is a file only that app has)
			[ -x "$exe" ] || [ -n "$app" ] || exe=$(command -v wine) || continue
			printf 'wine%s\t%s\t%s\tthe Mod Organizer that is open now\n' "${app:+@$app}" "$prefix" "$exe"
		fi
	done
}

# named by the player
from_named() {
	local at=${TOOL_RUNNER_PREFIX:-} by=${TOOL_RUNNER_WINE:-}
	[ -n "$at" ] || return 0
	at=$(real "$at")
	[ -d "$at/pfx" ] || case $at in */pfx) at=${at%/pfx} ;; esac
	if [ -d "$at/pfx" ]; then
		by=${by:-$(proton_of "$at")}
		by=${by%/proton}
		[ -x "$by/proton" ] || { tell "TOOL_RUNNER_PREFIX is a Proton prefix, but its Proton was not found. Name its folder in TOOL_RUNNER_WINE."; exit 1; }
		printf 'proton\t%s\t%s\tTOOL_RUNNER_PREFIX\n' "$at" "$by"
	else
		by=${by:-$(command -v wine)}
		wine_made "$at" && [ -x "$by" ] || { tell "TOOL_RUNNER_PREFIX names no Wine prefix that can be used: $at"; exit 1; }
		printf 'wine\t%s\t%s\tTOOL_RUNNER_PREFIX\n' "$at" "$by"
	fi
}

all_finds() { { from_running; from_steam; from_heroic; from_lutris; from_bottles; from_plain_wine; } | awk -F '\t' '!seen[$2]++'; }

# A Flatpak app has a /tmp of its own, and there Wine keeps the socket all programs of one prefix meet at (every start of the
# same app shares it, since Flatpak 1.12). Started from out here, Tool Runner would sit in the same prefix with a second Wine server:
# the two would not see each other, and write over each other's registry. So it is started by way of the app itself.
# The app a find belongs to: by where its runner or its prefix is, or by the only Steam that knows the drive it is on
in_app() { # folder, runner
	local apps at root app="" out=""
	apps=$(real "$home/.var/app")
	for at in "$2" "$1"; do
		at=$(real "$at")
		case $at in "$apps"/*) at=${at#"$apps"/}; printf '%s\n' "${at%%/*}"; return ;; esac
	done
	while IFS= read -r root; do
		while IFS= read -r at; do
			case $(real "$1")/ in "$(real "$at")"/*) ;; *) continue ;; esac
			case $root in "$apps"/*) app=${root#"$apps"/} ;; *) out=yes ;; esac
		done < <(printf '%s\n' "$root"; sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$root/steamapps/libraryfolders.vdf" 2>/dev/null)
	done < <(steam_roots)
	[ -n "$out" ] || printf '%s\n' "${app%%/*}"
}

# is that prefix in use inside such an app right now, by a Mod Organizer or by Wine's server?
busy_in_app() { # folder
	local at pid
	for at in "$proc"/[0-9]*; do
		pid=${at##*/}
		[ -O "$at" ] && [ -n "$(app_of "$pid")$(one_of "$pid" SNAP_NAME)" ] || continue
		case $(tr '\0' '\n' 2>/dev/null <"$at/cmdline" | head -n 1) in *wineserver* | *[\\/]ModOrganizer.exe) ;; *) continue ;; esac
		case $(real "$(one_of "$pid" WINEPREFIX)") in "$(real "$1")" | "$(real "$1/pfx")") return 0 ;; esac
		[ "$(one_of "$pid" STEAM_COMPAT_DATA_PATH)" = "$1" ] && return 0
	done
	return 1
}

# Is this very program at work in another prefix? What keeps two runs apart is Wine's, and good inside one prefix alone: from a second
# one a run that is going looks like one that was cut off, and its profile would be put back under it
elsewhere() { # folder -> the other one
	local at pid its
	for at in "$proc"/[0-9]*; do
		pid=${at##*/}
		[ -O "$at" ] && [ "$pid" != $$ ] || continue
		tr '\0\\' '\n/' 2>/dev/null <"$at/cmdline" | sed 's/^[A-Za-z]:\//\//' | head -n 3 | grep -qxF -- "$program" || continue
		its=$(one_of "$pid" STEAM_COMPAT_DATA_PATH)
		its=${its:-$(one_of "$pid" WINEPREFIX)}
		its=$(real "${its:-$home/.wine}")
		[ "${its%/pfx}" = "$(real "$1")" ] || { printf '%s\n' "$its"; return; }
	done
}

# still there, and still run by something that is there?
holds() {
	local kind at by _
	IFS=$'\t' read -r kind at by _ <<<"$1"
	case $kind in
		wine@*) wine_made "$at" && return ;;
	esac
	case ${kind%%@*} in
		proton) [ -d "$at/pfx" ] && [ -x "$by/proton" ] ;;
		wine) wine_made "$at" && [ -x "$by" ] ;;
		*) return 1 ;;
	esac
}

ask() { # the finds -> the one picked
	local lines=() line n picked
	while IFS= read -r line; do lines+=("$line"); done <<<"$1"
	if [ -t 0 ] && [ -t 2 ]; then
		say "Tool Runner has to run where Mod Organizer runs. Which one is it?"
		for n in "${!lines[@]}"; do say "  $((n + 1))  ${lines[n]##*$'\t'}  -  $(cut -f 2 <<<"${lines[n]}")"; done
		while read -r -p "Number: " picked >&2; do
			[[ $picked =~ ^[0-9]+$ ]] && [ "$picked" -ge 1 ] && [ "$picked" -le "${#lines[@]}" ] && { printf '%s\n' "${lines[picked - 1]}"; return 0; }
		done
		return 1
	fi
	local rows=()
	for n in "${!lines[@]}"; do rows+=("$((n + 1))" "${lines[n]##*$'\t'}  -  $(cut -f 2 <<<"${lines[n]}")"); done
	if command -v zenity >/dev/null 2>&1; then
		picked=$(zenity --list --title="Tool Runner" --width=800 --height=320 --text="Tool Runner has to run where Mod Organizer runs. Which one is it?" \
			--column="" --column="Found" --hide-column=1 --print-column=1 "${rows[@]}" 2>/dev/null) || return 1
	elif command -v kdialog >/dev/null 2>&1; then
		picked=$(kdialog --title "Tool Runner" --menu "Tool Runner has to run where Mod Organizer runs. Which one is it?" "${rows[@]}" 2>/dev/null) || return 1
	else
		tell "Several Mod Organizer setups were found. Open a terminal and run: \"$here/tool-runner.sh\" --choose"
		return 1
	fi
	[ -n "$picked" ] && printf '%s\n' "${lines[picked - 1]}"
}

pick() { # -> the find to use
	local found kept
	found=$(from_named) || exit 1
	[ -n "$found" ] && { printf '%s\n' "$found"; return 0; }
	if [ "${1:-}" != again ]; then
		# (an open Mod Organizer counts before what is remembered: with another one open the two could not see each other)
		found=$(from_running)
		[ -n "$found" ] && { head -n 1 <<<"$found"; return 0; }
		kept=$(head -n 1 "$remembered" 2>/dev/null)
		[ -n "$kept" ] && holds "$kept" && { printf '%s\n' "$kept"; return 0; }
	fi
	found=$(all_finds)
	if [ -z "$found" ]; then
		tell "No Wine or Proton prefix with Mod Organizer in it was found. Open Mod Organizer the usual way, leave it open, and start Tool Runner again - or name the prefix in TOOL_RUNNER_PREFIX."
		return 1
	fi
	if [ "$(wc -l <<<"$found")" -gt 1 ]; then
		found=$(ask "$found") || return 1
		[ -n "$found" ] || return 1
	fi
	mkdir -p "${remembered%/*}" && printf '%s\n' "$found" >"$remembered"
	printf '%s\n' "$found"
}

# Steam runs a Proton inside a runtime of its own, the one the Proton asks for. The same here where it is installed: a Proton
# taken out of it can miss libraries this Linux does not have
runtime_for() {
	local id library name
	[ -z "${TOOL_RUNNER_NO_RUNTIME:-}" ] || return 1
	id=$(sed -n 's/^[[:space:]]*"require_tool_appid"[[:space:]]*"\([0-9]*\)".*/\1/p' "$1/toolmanifest.vdf" 2>/dev/null | head -n 1)
	[ -n "$id" ] || return 1
	while IFS= read -r library; do
		name=$(sed -n 's/^[[:space:]]*"installdir"[[:space:]]*"\(.*\)".*/\1/p' "$library/steamapps/appmanifest_$id.acf" 2>/dev/null | head -n 1)
		[ -n "$name" ] && [ -x "$library/steamapps/common/$name/_v2-entry-point" ] && { printf '%s\n' "$library/steamapps/common/$name/_v2-entry-point"; return 0; }
	done < <(steam_libraries)
	return 1
}

# Wine reads and writes file names in the letters of this Linux's own settings. With none, or with ones that are not installed (a
# start by a script, a service or a remote shell), only plain English letters are left: a folder with an accent in its name is
# not there for it, and none can be made. The letters alone are set then; the language stays what it was
letters_on() {
	command -v locale >/dev/null 2>&1 || return 0
	case $(locale charmap 2>/dev/null) in ANSI_X3.4-1968 | "") ;; *) return 0 ;; esac
	local have
	have=$(locale -a 2>/dev/null | grep -iE '\.utf-?8$' | grep -m 1 -iE '^(C|en_US)\.' || locale -a 2>/dev/null | grep -m 1 -iE '\.utf-?8$') || return 0
	if [ -n "${LC_ALL:-}" ]; then
		export LANG=$LC_ALL
		unset LC_ALL
	fi
	export LC_CTYPE=$have
	app_letters=("--env=LC_CTYPE=$have")
}
app_letters=()

# Wine lets a PC go to sleep whatever a program in it asks for, and a run takes hours. So Linux itself is asked, from out here:
# inside Steam's runtime nothing that could ask it is in reach. The program finds the file named in TOOL_RUNNER_AWAKE and
# freshens it for as long as a run goes on; sleep is held off while it is fresh, so a run that dies lets go of it too
awake_on() {
	local by file look_at look=${TOOL_RUNNER_AWAKE_LOOK:-10}
	by=$(command -v systemd-inhibit || command -v elogind-inhibit) || return 0
	file="${XDG_CACHE_HOME:-$home/.cache}/tool-runner/awake $$"
	# (one whose keeper was killed is left behind)
	for look_at in "${file%/*}"/awake\ *; do [ ! -e "$look_at" ] || kill -0 "${look_at##* }" 2>/dev/null || rm -f -- "$look_at"; done
	mkdir -p "${file%/*}" 2>/dev/null && : >"$file" 2>/dev/null && touch -d 2000-01-01 "$file" || return 0
	(
		trap '' HUP
		trap 'rm -f -- "$file"' EXIT
		fresh='[ -n "$(find "$0" -mmin -3 2>/dev/null)" ]'
		# (the program takes this script's own number over; a run it left going outlives it)
		while kill -0 $$ 2>/dev/null || sh -c "$fresh" "$file"; do
			sh -c "$fresh" "$file" && "$by" --what=idle:sleep --who="Tool Runner" --why="A run is going" --mode=block \
				sh -c "while $fresh; do sleep $look; done" "$file"
			sleep "$look"
		done
	) </dev/null >/dev/null 2>&1 &
	export TOOL_RUNNER_AWAKE=$file
}

menu_on() {
	mkdir -p "${menu%/*}"
	# (in a desktop file a % stands for something, and inside its quotes these four have to be marked)
	local quoted
	quoted=$(printf '%s' "$here/tool-runner.sh" | sed 's/[\\"`$]/\\&/g; s/\\/\\\\/g; s/%/%%/g')
	cat >"$menu" <<-DESKTOP
		[Desktop Entry]
		Type=Application
		Name=Tool Runner
		Comment=Runs Mod Organizer's generators in the right order, unattended
		Exec="$quoted"
		Icon=$here/tool-runner.png
		Categories=Game;Utility;
		StartupWMClass=tool runner.exe
	DESKTOP
	command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "${menu%/*}" 2>/dev/null
	say "Tool Runner is in the menu now."
}

case ${1:-} in
	--help | -h) sed -n '2,/^set -u/{/^set -u/d;s/^# \{0,1\}//;p;}' "${BASH_SOURCE[0]}"; exit 0 ;;
	--menu) menu_on; exit 0 ;;
	--menu-off) rm -f "$menu"; say "Tool Runner is out of the menu."; exit 0 ;;
	--where)
		say "found:"
		all_finds | while IFS=$'\t' read -r kind at by name; do say "  $name: $at, run by $by"; done
		IFS=$'\t' read -r kind at by name <<<"$(pick)"
		[ -n "${at:-}" ] || exit 1
		printf '%s\n%s\n' "$at" "$by"
		exit 0
		;;
	--choose) shift; use=$(pick again) || exit 1 ;;
	*) use=$(pick) || exit 1 ;;
esac

[ -f "$program" ] || { tell "Tool Runner.exe is not beside this script ($here)."; exit 1; }
[ "$(id -u)" -ne 0 ] || say "(started as root: Mod Organizer and its tools would write files only root can change)"
IFS=$'\t' read -r kind at by _ <<<"$use"
app=${kind#"${kind%%@*}"} kind=${kind%%@*}
app=${app#@}
app=${app:-$(in_app "$at" "$by")}
if busy_in_app "$at"; then
	tell "Mod Organizer, or a program it started, is open inside ${app:-the Steam snap}. Tool Runner cannot meet it there: close it, wait a few seconds, and start Tool Runner again. It opens and closes Mod Organizer itself."
	exit 1
fi
other=$(elsewhere "$at")
[ -z "$other" ] || { tell "Tool Runner is open already, in another prefix: $other. Close it there first (a run goes on after its window is closed)."; exit 1; }
awake_on
letters_on
# How a Proton starts it. "run" sets a Steam of Proton's own beside it, which the game asks for, and hands on nothing it prints: for the window
# and for what starts the game. Every other command answers here, so it starts without one.
# ("run", never Steam's own "waitforexitandrun": that one waits until everything in the prefix has closed, an open Mod Organizer too)
case ${1:-} in
	"" | --for-profile) verb=run ;;
	run | retry) verb=run; [ "$kind" = wine ] || say "(what a run says under Proton is in its log, in the folder Tool Runner Data/Runs)" ;;
	*) verb=runinprefix ;;
esac

if [ -n "$app" ]; then
	command -v flatpak >/dev/null 2>&1 || { tell "This prefix belongs to the Flatpak app $app, but there is no flatpak command to start it with."; exit 1; }
	# (what it needs of this home and does not see by itself: this folder, the one its keeper watches, and the prefix)
	run=(flatpak run "--filesystem=$here" "--filesystem=$at" ${app_letters[@]+"${app_letters[@]}"})
	[ -n "${TOOL_RUNNER_AWAKE:-}" ] && run+=("--filesystem=${TOOL_RUNNER_AWAKE%/*}" "--env=TOOL_RUNNER_AWAKE=$TOOL_RUNNER_AWAKE")
	if [ "$kind" = wine ]; then
		exec "${run[@]}" "--env=WINEPREFIX=$at" "--command=$by" "$app" "$program" "$@"
	fi
	# (no runtime of Steam's around it: the app is one already)
	exec "${run[@]}" "--env=STEAM_COMPAT_DATA_PATH=$at" "--env=STEAM_COMPAT_CLIENT_INSTALL_PATH=$(steam_roots | grep -F "/.var/app/$app/" | head -n 1)" \
		"--env=SteamAppId=$skyrim" "--env=SteamGameId=$skyrim" "--env=PROTON_USE_XALIA=0" "--command=$by/proton" "$app" "$verb" "$program" "$@"
fi

if [ "$kind" = wine ]; then
	export WINEPREFIX=$at
	exec "$by" "$program" "$@"
fi

export STEAM_COMPAT_DATA_PATH=$at
export STEAM_COMPAT_CLIENT_INSTALL_PATH=${STEAM_COMPAT_CLIENT_INSTALL_PATH:-$(steam_roots | head -n 1)}
export SteamAppId=${SteamAppId:-$skyrim} SteamGameId=${SteamGameId:-$skyrim}
# (Proton's Xalia works windows for a gamepad. It gets in the way of Mod Organizer's own, and every guide has it off)
export PROTON_USE_XALIA=${PROTON_USE_XALIA:-0}
if runtime=$(runtime_for "$by"); then
	# (what lies outside the home folder is only seen in there when it is named)
	export STEAM_COMPAT_INSTALL_PATH=$here
	mounts=$by:$(steam_libraries | paste -sd :)
	export STEAM_COMPAT_MOUNTS="$mounts${STEAM_COMPAT_MOUNTS:+:$STEAM_COMPAT_MOUNTS}"
	export PRESSURE_VESSEL_FILESYSTEMS_RW="$here${PRESSURE_VESSEL_FILESYSTEMS_RW:+:$PRESSURE_VESSEL_FILESYSTEMS_RW}"
	exec "$runtime" --verb=run -- "$by/proton" "$verb" "$program" "$@"
fi
exec "$by/proton" "$verb" "$program" "$@"
