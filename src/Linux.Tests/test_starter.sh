#!/usr/bin/env bash
# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
# The Linux starter (Runner.App/Linux/tool-runner.sh) against made-up homes: each way Mod Organizer is set up on Linux, with
# stand-ins for Proton and Wine that say how they were called. No Wine, no Steam and no Proton is needed
set -u
starter=$(cd "$(dirname "$0")/../Runner.App/Linux" && pwd)/tool-runner.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fails=0 passes=0

check() { # what, wanted, got
	if [ "$2" = "$3" ]; then passes=$((passes + 1)); else fails=$((fails + 1)); printf 'FAIL  %s\n      expected <%s>\n      got      <%s>\n' "$1" "$2" "$3"; fi
}

# a stand-in that says its name, what it was told and the surroundings the starter gives it
stand_in() { mkdir -p "$(dirname "$1")"; cat >"$1" <<'S'
#!/bin/sh
printf '%s|%s|data=%s|prefix=%s|xalia=%s|app=%s|client=%s\n' "$0" "$*" "${STEAM_COMPAT_DATA_PATH:-}" "${WINEPREFIX:-}" "${PROTON_USE_XALIA:-}" "${SteamAppId:-}" "${STEAM_COMPAT_CLIENT_INSTALL_PATH:-}"
S
	chmod +x "$1"; }
prefix() { mkdir -p "$1/drive_c"; printf 'WINE REGISTRY Version 2\n' >"$1/system.reg"; printf 'WINE REGISTRY Version 2\n%s\n' "${2:+[Software\\\\Mod Organizer Team\\\\Mod Organizer] 1}" >"$1/user.reg"; }
compat() { prefix "$1/pfx" "${3:-}"; printf '9.0-200\n%s/files/share/fonts/\n%s/files/lib/\n' "$2" "$2" >"$1/config_info"; }

new_home() { # a home of its own, with the program put into a folder with a blank and a letter from elsewhere
	H="$work/$1/Jörg K"; P="$work/$1/Tool Runner ü"
	mkdir -p "$H" "$P"; cp "$starter" "$P/"; : >"$P/Tool Runner.exe"
}
# (nothing of this PC's own: an empty path for wine, zenity and kdialog, only what the script itself uses)
tools="$work/bin"; mkdir -p "$tools"
for t in bash sh sed awk grep find head cut tr wc readlink dirname cat mkdir rm id paste getent env sleep touch locale; do
	printf '#!/bin/sh\nexec "%s" "$@"\n' "$(type -P $t)" >"$tools/$t"
	chmod +x "$tools/$t"
done
# (nor a Mod Organizer that is open here while this runs: each test names the programs it has open)
mkdir -p "$work/no proc"
start() { env -i PATH="$tools${W:+:$W}" HOME="$H" LANG=C.UTF-8 "TOOL_RUNNER_PROC=$work/no proc" ${E:+"${E[@]}"} bash "$P/tool-runner.sh" "$@" 2>"$work/err"; [ -z "${SHOW:-}" ] || cat "$work/err" >&2; }
W="" E=()

# (an rm that is a guard in front of the real one looks for that along the path)
printf '#!/bin/sh\nPATH="%s" exec "%s" "$@"\n' "$PATH" "$(type -P rm)" >"$tools/rm"

# ---- Steam's own Skyrim prefix
new_home steam
S="$H/.local/share/Steam"; mkdir -p "$S/steamapps/compatdata" "$H/.steam"; ln -s "$S" "$H/.steam/root"; ln -s "$S" "$H/.steam/steam"
stand_in "$S/compatibilitytools.d/GE-Proton9-20/proton"
compat "$S/steamapps/compatdata/489830" "$S/compatibilitytools.d/GE-Proton9-20"
compat "$S/steamapps/compatdata/22380" "$S/compatibilitytools.d/GE-Proton9-20"
check "the game's prefix, by the Proton it was last used with, and every argument whole" \
	"$S/compatibilitytools.d/GE-Proton9-20/proton|runinprefix $P/Tool Runner.exe run --setup My setup|data=$S/steamapps/compatdata/489830|prefix=|xalia=0|app=489830|client=$S" "$(start run --setup "My setup")"
check "the window with Proton's Steam beside it" "run $P/Tool Runner.exe" "$(start | cut -d'|' -f2)"
check "and the window for one profile" "run $P/Tool Runner.exe --for-profile Main" "$(start --for-profile Main | cut -d'|' -f2)"
check "a command after a new choice of the prefix" "runinprefix $P/Tool Runner.exe catalog --json" "$(start --choose catalog --json | cut -d'|' -f2)"

# ---- a Mod Organizer added to Steam as a game of its own, on another drive
mkdir -p "$work/drive two/steamapps/compatdata"
printf '"libraryfolders"\n{\n\t"0"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n\t"1"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n}\n' "$S" "$work/drive two" >"$S/steamapps/libraryfolders.vdf"
compat "$work/drive two/steamapps/compatdata/3123456789" "$S/compatibilitytools.d/GE-Proton9-20" yes
rm -rf "$H/.config"
out=$(start --version </dev/null); check "two and nobody to ask: nothing is started" "" "$out"
check "and it says what to do" 1 "$(grep -c -- --choose "$work/err")"
# (asked in a terminal)
out=$(TERM=dumb script -qec "env -i PATH='$tools' HOME='$H' LANG=C.UTF-8 TOOL_RUNNER_PROC='$work/no proc' bash '$P/tool-runner.sh' status" /dev/null <<<"2" | tr -d '\r' | grep 'proton|' || true)
check "asked, the second one picked" "$work/drive two/steamapps/compatdata/3123456789" "$(sed 's/.*|data=\([^|]*\)|.*/\1/' <<<"$out")"
check "and remembered" "$work/drive two/steamapps/compatdata/3123456789" "$(start status | sed 's/.*|data=\([^|]*\)|.*/\1/')"
rm -rf "$work/drive two/steamapps/compatdata/3123456789"
check "until it is gone" "$S/steamapps/compatdata/489830" "$(start status | sed 's/.*|data=\([^|]*\)|.*/\1/')"

# ---- Steam's own runtime, where the Proton asks for it and it is there
printf '"manifest"\n{\n  "version" "2"\n  "require_tool_appid" "1628350"\n}\n' >"$S/compatibilitytools.d/GE-Proton9-20/toolmanifest.vdf"
printf '"AppState"\n{\n\t"appid"\t\t"1628350"\n\t"installdir"\t\t"SteamLinuxRuntime_sniper"\n}\n' >"$S/steamapps/appmanifest_1628350.acf"
stand_in "$S/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point"
check "inside Steam's runtime" "$S/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point|--verb=run -- $S/compatibilitytools.d/GE-Proton9-20/proton runinprefix $P/Tool Runner.exe check" "$(start check | cut -d'|' -f1,2)"
E=(TOOL_RUNNER_NO_RUNTIME=1); check "or not, when told so" "$S/compatibilitytools.d/GE-Proton9-20/proton" "$(start check | cut -d'|' -f1)"; E=()

# ---- plain Wine, Lutris, Bottles, Heroic
new_home wine; W="$work/wine bin"; stand_in "$W/wine"; prefix "$H/.wine" yes
check "plain Wine" "$W/wine|$P/Tool Runner.exe|data=|prefix=$H/.wine|xalia=|app=|client=" "$(start)"
new_home bare; prefix "$H/.wine"
out=$(start); check "a Wine that never saw Mod Organizer is not taken" "" "$out"
check "and it says what to do" 1 "$(grep -c 'leave it open' "$work/err")"
mkdir -p "$H/.wine/drive_c/Modding/MO2"; : >"$H/.wine/drive_c/Modding/MO2/ModOrganizer.exe"
check "unless its program lies there" "$H/.wine" "$(start | sed 's/.*|prefix=\([^|]*\)|.*/\1/')"; W=""
new_home lutris; prefix "$H/Games/skyrim" yes; mkdir -p "$H/.local/share/lutris/games"
printf 'game:\n  exe: /x/ModOrganizer.exe\n  prefix: %s\nwine:\n  version: wine-ge-8-26-x86_64\n' "$H/Games/skyrim" >"$H/.local/share/lutris/games/skyrim-1.yml"
stand_in "$H/.local/share/lutris/runners/wine/wine-ge-8-26-x86_64/bin/wine"
check "Lutris" "$H/.local/share/lutris/runners/wine/wine-ge-8-26-x86_64/bin/wine $H/Games/skyrim" "$(start | sed 's/|.*|prefix=\([^|]*\)|.*/ \1/')"
new_home bottles; B="$H/.var/app/com.usebottles.bottles/data/bottles"; prefix "$B/bottles/Modding" yes; printf 'Name: Modding\nRunner: soda-9.0-1\n' >"$B/bottles/Modding/bottle.yml"
stand_in "$B/runners/soda-9.0-1/bin/wine"
mkdir -p "$work/flat"; cat >"$work/flat/flatpak" <<'S'
#!/bin/sh
for a; do printf '[%s]' "$a"; done; echo
S
chmod +x "$work/flat/flatpak"
check "Bottles is a Flatpak app, and none can start it: said" "" "$(start)"
W="$work/flat"
check "by way of the app, with its own runner" "[run][--filesystem=$P][--filesystem=$B/bottles/Modding][--env=WINEPREFIX=$B/bottles/Modding][--command=$B/runners/soda-9.0-1/bin/wine][com.usebottles.bottles][$P/Tool Runner.exe][run][--setup][My setup]" "$(start run --setup "My setup")"; W=""

# ---- Steam as a Flatpak app: its own home, and a drive only it knows
new_home flat; W="$work/flat"; F="$H/.var/app/com.valvesoftware.Steam/.local/share/Steam"; mkdir -p "$F/steamapps/compatdata" "$work/drive three/steamapps/compatdata"
stand_in "$F/compatibilitytools.d/GE-Proton9-20/proton"; stand_in "$work/drive three/steamapps/common/Proton 9/proton"
printf '\t\t"path"\t\t"%s"\n\t\t"path"\t\t"%s"\n' "$F" "$work/drive three" >"$F/steamapps/libraryfolders.vdf"
compat "$F/steamapps/compatdata/489830" "$F/compatibilitytools.d/GE-Proton9-20"
G="[run][--filesystem=$P][--filesystem=%s][--env=STEAM_COMPAT_DATA_PATH=%s][--env=STEAM_COMPAT_CLIENT_INSTALL_PATH=$F][--env=SteamAppId=489830][--env=SteamGameId=489830][--env=PROTON_USE_XALIA=0][--command=%s/proton][com.valvesoftware.Steam][runinprefix][$P/Tool Runner.exe][status]"
D="$F/steamapps/compatdata/489830"; check "its own prefix, by way of the app" "$(printf "$G" "$D" "$D" "$F/compatibilitytools.d/GE-Proton9-20")" "$(start status)"
rm -rf "$D" "$H/.config"; D="$work/drive three/steamapps/compatdata/489830"; compat "$D" "$work/drive three/steamapps/common/Proton 9"
check "one on a drive only that Steam knows" "$(printf "$G" "$D" "$D" "$work/drive three/steamapps/common/Proton 9")" "$(start status)"
mkdir -p "$H/.local/share/Steam/steamapps"; printf '\t\t"path"\t\t"%s"\n' "$work/drive three" >"$H/.local/share/Steam/steamapps/libraryfolders.vdf"
check "a drive the Steam outside knows too: from outside" "$work/drive three/steamapps/common/Proton 9/proton" "$(start status | cut -d '|' -f 1)"
rm -rf "$H/.local/share/Steam" "$H/.config"
# (its Mod Organizer open in there: never a second Wine server beside it)
mkdir -p "$work/proc/77/root"; printf 'Z:\\MO2\\ModOrganizer.exe\0' >"$work/proc/77/cmdline"; printf 'STEAM_COMPAT_DATA_PATH=%s\0WINEPREFIX=%s/pfx/\0' "$D" "$D" >"$work/proc/77/environ"
printf '[Application]\nname=com.valvesoftware.Steam\n[Instance]\nname=no\n' >"$work/proc/77/root/.flatpak-info"; ln -s "$work/drive three/steamapps/common/Proton 9/files/bin/wine64-preloader" "$work/proc/77/exe"
E=("TOOL_RUNNER_PROC=$work/proc"); check "open inside the app: nothing is started" "" "$(start status)"; check "and it says what to do" 1 "$(grep -c "close it" "$work/err")"; E=(); W=""
new_home heroic; mkdir -p "$H/.config/heroic/GamesConfig"; stand_in "$H/.config/heroic/tools/proton/GE-Proton9-20/proton"
compat "$H/Games/Heroic/Prefixes/Skyrim" "$H/.config/heroic/tools/proton/GE-Proton9-20" yes
printf '{\n  "1711230643": {\n    "winePrefix": "%s",\n    "wineVersion": {\n      "bin": "%s",\n      "name": "GE-Proton9-20",\n      "type": "proton"\n    }\n  },\n  "version": "v0"\n}\n' \
	"$H/Games/Heroic/Prefixes/Skyrim" "$H/.config/heroic/tools/proton/GE-Proton9-20/proton" >"$H/.config/heroic/GamesConfig/1711230643.json"
check "Heroic" "$H/.config/heroic/tools/proton/GE-Proton9-20/proton $H/Games/Heroic/Prefixes/Skyrim" "$(start | sed 's/|.*|data=\([^|]*\)|.*/ \1/')"

# ---- the one that is open now, whatever else there is; and one the player names
prefix "$work/open prefix" yes; mkdir -p "$work/runner/bin"; stand_in "$work/runner/bin/wine"; cp "$(command -v sleep)" "$work/runner/bin/wine64-preloader"
env -i WINEPREFIX="$work/open prefix" bash -c 'exec -a "Z:\\home\\x\\MO2\\ModOrganizer.exe" "$0" 60' "$work/runner/bin/wine64-preloader" &
open=$!; sleep 0.5; mkdir -p "$work/proc1"; ln -s "/proc/$open" "$work/proc1/$open"; E=("TOOL_RUNNER_PROC=$work/proc1")
check "the open one before all" "$work/runner/bin/wine $work/open prefix" "$(start | sed 's/|.*|prefix=\([^|]*\)|.*/ \1/')"; E=()
kill $open; wait $open 2>/dev/null
E=("TOOL_RUNNER_PREFIX=$work/open prefix" "TOOL_RUNNER_WINE=$work/runner/bin/wine"); check "one named" "$work/open prefix" "$(start | sed 's/.*|prefix=\([^|]*\)|.*/\1/')"
E=("TOOL_RUNNER_PREFIX=$H/Games/Heroic/Prefixes/Skyrim/pfx"); check "a Proton one named by its pfx" "$H/Games/Heroic/Prefixes/Skyrim" "$(start | sed 's/.*|data=\([^|]*\)|.*/\1/')"
E=("TOOL_RUNNER_PREFIX=$work/none"); check "one that is none" "" "$(start)"
# (Wine writes a new prefix's registry files late: until then its Windows folder says what it is)
mkdir -p "$work/new prefix/drive_c/windows"
E=("TOOL_RUNNER_PREFIX=$work/new prefix" "TOOL_RUNNER_WINE=$work/runner/bin/wine"); check "one made a moment ago" "$work/new prefix" "$(start | sed 's/.*|prefix=\([^|]*\)|.*/\1/')"; E=()

# ---- a run holds off Linux's sleep, for as long as it says it goes on and never longer
mkdir -p "$work/inhibit"; cat >"$work/inhibit/systemd-inhibit" <<S
#!/bin/sh
echo "\$1" >>"$work/held"
while [ "\${1#--}" != "\$1" ]; do shift; done
"\$@"
echo ended >>"$work/held"
S
chmod +x "$work/inhibit/systemd-inhibit"
cat >"$work/runner/bin/wine" <<S
#!/bin/sh
echo "\${TOOL_RUNNER_AWAKE:-}" >"$work/awake file"
[ -n "\${TOOL_RUNNER_AWAKE:-}" ] || exit 0
sleep 1.5; [ -e "$work/held" ] && echo early >>"$work/held"
touch "\$TOOL_RUNNER_AWAKE"; sleep 2.5
touch -d 2000-01-01 "\$TOOL_RUNNER_AWAKE"; sleep 2.5
S
E=("TOOL_RUNNER_PREFIX=$work/open prefix" "TOOL_RUNNER_WINE=$work/runner/bin/wine" TOOL_RUNNER_AWAKE_LOOK=0.5); W="$work/inhibit"; mkdir -p "$H/.cache/tool-runner"; : >"$H/.cache/tool-runner/awake 999999999"; start run; sleep 1.5
check "one left behind is cleared away" no "$([ -e "$H/.cache/tool-runner/awake 999999999" ] && echo yes || echo no)"
check "held while the run said so, let go after it" "--what=idle:sleep ended" "$(paste -sd ' ' "$work/held" 2>/dev/null)"
check "and its file is gone with it" no "$([ -e "$(cat "$work/awake file")" ] && echo yes || echo no)"
W=""; start run; check "nothing there to hold it with: the program is not told of any" "" "$(cat "$work/awake file")"; E=()

# ---- the same program open in another prefix: a run there would look cut off from here
prefix "$work/second prefix" yes; mkdir -p "$work/proc2/78"; ln -s "$work/runner/bin/wine" "$work/proc2/78/exe"
printf 'Z:%s\\Tool Runner.exe\0run\0' "${P//\//\\}" >"$work/proc2/78/cmdline"; printf 'WINEPREFIX=%s\0' "$work/open prefix" >"$work/proc2/78/environ"
E=("TOOL_RUNNER_PROC=$work/proc2" "TOOL_RUNNER_WINE=$work/runner/bin/wine"); stand_in "$work/runner/bin/wine"
E+=("TOOL_RUNNER_PREFIX=$work/second prefix"); check "in another prefix: not started" "" "$(start)"; check "and said" 1 "$(grep -c "open prefix" "$work/err")"
# (a program that ends while it is looked at says nothing of itself)
mkdir -p "$work/proc2/79"; printf 'Z:%s\\Tool Runner.exe\0' "${P//\//\\}" >"$work/proc2/79/cmdline"; rm "$work/proc2/78/environ"; prefix "$H/.wine" yes
E=("TOOL_RUNNER_PROC=$work/proc2" "TOOL_RUNNER_WINE=$work/runner/bin/wine" "TOOL_RUNNER_PREFIX=$H/.wine"); start >/dev/null; check "nothing is said of one that has gone" "" "$(grep -v root "$work/err")"
printf 'WINEPREFIX=%s\0' "$work/open prefix" >"$work/proc2/78/environ"; rm -r "$work/proc2/79"; E=("TOOL_RUNNER_PROC=$work/proc2" "TOOL_RUNNER_WINE=$work/runner/bin/wine")
E+=("TOOL_RUNNER_PREFIX=$work/open prefix"); check "in the same one: that one's own affair" "$work/open prefix" "$(start | sed 's/.*|prefix=\([^|]*\)|.*/\1/')"; E=()

# ---- the letters Wine reads file names in: with a plain or a missing locale, a folder with an accent was not there for it
printf '#!/bin/sh\nprintf "%%s|%%s|%%s|" "${LC_ALL:-}" "${LC_CTYPE:-}" "${LANG:-}"; locale charmap 2>/dev/null\n' >"$work/runner/bin/wine"
at=("TOOL_RUNNER_PREFIX=$work/open prefix" "TOOL_RUNNER_WINE=$work/runner/bin/wine")
E=("${at[@]}" LANG=C.UTF-8); check "letters that are there stay" "||C.UTF-8|UTF-8" "$(start)"
for no in LANG= LANG=C LANG=xx_XX.UTF-8 "LC_ALL=C LANG=" LC_ALL=xx_XX.UTF-8; do
	read -ra more <<<"$no"; E=("${at[@]}" "${more[@]}"); got=$(start)
	check "no letters ($no): given" UTF-8 "${got##*|}"
done
check "and the language stays what it was" xx_XX.UTF-8 "$(cut -d'|' -f3 <<<"$got")"; E=()
stand_in "$work/runner/bin/wine"

# ---- the menu
start --menu; entry="$H/.local/share/applications/tool-runner.desktop"
check "its line in the menu" "Exec=\"$P/tool-runner.sh\"" "$(grep ^Exec "$entry")"
start --menu-off; check "and out of it" no "$([ -e "$entry" ] && echo yes || echo no)"
rm "$P/Tool Runner.exe"; check "without the program: nothing" "" "$(start)"

echo; [ $fails = 0 ] && echo "=== ALL $passes CHECKS PASS ===" || { echo "=== $fails FAILED, $passes passed ==="; exit 1; }
