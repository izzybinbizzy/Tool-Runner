#!/usr/bin/env bash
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
for t in bash sh sed awk grep find head cut tr wc readlink dirname cat mkdir rm id paste getent env sleep touch; do
	printf '#!/bin/sh\nexec "%s" "$@"\n' "$(type -P $t)" >"$tools/$t"
	chmod +x "$tools/$t"
done
start() { env -i PATH="$tools${W:+:$W}" HOME="$H" LANG=C.UTF-8 ${E:+"${E[@]}"} bash "$P/tool-runner.sh" "$@" 2>"$work/err"; [ -z "${SHOW:-}" ] || cat "$work/err" >&2; }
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
	"$S/compatibilitytools.d/GE-Proton9-20/proton|run $P/Tool Runner.exe run --setup My setup|data=$S/steamapps/compatdata/489830|prefix=|xalia=0|app=489830|client=$S" "$(start run --setup "My setup")"

# ---- a Mod Organizer added to Steam as a game of its own, on another drive
mkdir -p "$work/drive two/steamapps/compatdata"
printf '"libraryfolders"\n{\n\t"0"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n\t"1"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n}\n' "$S" "$work/drive two" >"$S/steamapps/libraryfolders.vdf"
compat "$work/drive two/steamapps/compatdata/3123456789" "$S/compatibilitytools.d/GE-Proton9-20" yes
rm -rf "$H/.config"
out=$(start --version </dev/null); check "two and nobody to ask: nothing is started" "" "$out"
check "and it says what to do" 1 "$(grep -c -- --choose "$work/err")"
# (asked in a terminal)
out=$(TERM=dumb script -qec "env -i PATH='$tools' HOME='$H' LANG=C.UTF-8 bash '$P/tool-runner.sh' status" /dev/null <<<"2" | tr -d '\r' | grep 'proton|' || true)
check "asked, the second one picked" "$work/drive two/steamapps/compatdata/3123456789" "$(sed 's/.*|data=\([^|]*\)|.*/\1/' <<<"$out")"
check "and remembered" "$work/drive two/steamapps/compatdata/3123456789" "$(start status | sed 's/.*|data=\([^|]*\)|.*/\1/')"
rm -rf "$work/drive two/steamapps/compatdata/3123456789"
check "until it is gone" "$S/steamapps/compatdata/489830" "$(start status | sed 's/.*|data=\([^|]*\)|.*/\1/')"

# ---- Steam's own runtime, where the Proton asks for it and it is there
printf '"manifest"\n{\n  "version" "2"\n  "require_tool_appid" "1628350"\n}\n' >"$S/compatibilitytools.d/GE-Proton9-20/toolmanifest.vdf"
printf '"AppState"\n{\n\t"appid"\t\t"1628350"\n\t"installdir"\t\t"SteamLinuxRuntime_sniper"\n}\n' >"$S/steamapps/appmanifest_1628350.acf"
stand_in "$S/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point"
check "inside Steam's runtime" "$S/steamapps/common/SteamLinuxRuntime_sniper/_v2-entry-point|--verb=run -- $S/compatibilitytools.d/GE-Proton9-20/proton run $P/Tool Runner.exe check" "$(start check | cut -d'|' -f1,2)"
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
check "Bottles" "$B/runners/soda-9.0-1/bin/wine $B/bottles/Modding" "$(start | sed 's/|.*|prefix=\([^|]*\)|.*/ \1/')"
new_home heroic; mkdir -p "$H/.config/heroic/GamesConfig"; stand_in "$H/.config/heroic/tools/proton/GE-Proton9-20/proton"
compat "$H/Games/Heroic/Prefixes/Skyrim" "$H/.config/heroic/tools/proton/GE-Proton9-20" yes
printf '{\n  "1711230643": {\n    "winePrefix": "%s",\n    "wineVersion": {\n      "bin": "%s",\n      "name": "GE-Proton9-20",\n      "type": "proton"\n    }\n  },\n  "version": "v0"\n}\n' \
	"$H/Games/Heroic/Prefixes/Skyrim" "$H/.config/heroic/tools/proton/GE-Proton9-20/proton" >"$H/.config/heroic/GamesConfig/1711230643.json"
check "Heroic" "$H/.config/heroic/tools/proton/GE-Proton9-20/proton $H/Games/Heroic/Prefixes/Skyrim" "$(start | sed 's/|.*|data=\([^|]*\)|.*/ \1/')"

# ---- the one that is open now, whatever else there is; and one the player names
prefix "$work/open prefix" yes; mkdir -p "$work/runner/bin"; stand_in "$work/runner/bin/wine"; cp "$(command -v sleep)" "$work/runner/bin/wine64-preloader"
env -i WINEPREFIX="$work/open prefix" bash -c 'exec -a "Z:\\home\\x\\MO2\\ModOrganizer.exe" "$0" 60' "$work/runner/bin/wine64-preloader" &
open=$!; sleep 0.5
check "the open one before all" "$work/runner/bin/wine $work/open prefix" "$(start | sed 's/|.*|prefix=\([^|]*\)|.*/ \1/')"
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
E=("TOOL_RUNNER_PREFIX=$work/open prefix" "TOOL_RUNNER_WINE=$work/runner/bin/wine" TOOL_RUNNER_AWAKE_LOOK=0.5); W="$work/inhibit"; start run; sleep 1.5
check "held while the run said so, let go after it" "--what=idle:sleep ended" "$(paste -sd ' ' "$work/held" 2>/dev/null)"
check "and its file is gone with it" no "$([ -e "$(cat "$work/awake file")" ] && echo yes || echo no)"
W=""; start run; check "nothing there to hold it with: the program is not told of any" "" "$(cat "$work/awake file")"; E=()

# ---- the menu
start --menu; entry="$H/.local/share/applications/tool-runner.desktop"
check "its line in the menu" "Exec=\"$P/tool-runner.sh\"" "$(grep ^Exec "$entry")"
start --menu-off; check "and out of it" no "$([ -e "$entry" ] && echo yes || echo no)"
rm "$P/Tool Runner.exe"; check "without the program: nothing" "" "$(start)"

echo; [ $fails = 0 ] && echo "=== ALL $passes CHECKS PASS ===" || { echo "=== $fails FAILED, $passes passed ==="; exit 1; }
