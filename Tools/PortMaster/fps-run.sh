# Appended to the PortMaster environment by package_fps.py.
external="$GAMEDIR/game/data/external"
mkdir -p "$external" || exit 1
touch "$external/portmaster.flag" || exit 1
$GPTOKEYB2 ua_host64 -c "$GAMEDIR/exit.gptk" &
mapper=$!
if type pm_platform_helper >/dev/null 2>&1; then pm_platform_helper "$GAMEDIR/ua_host64"; fi
./ua_host64 "$GAMEDIR/game"
status=$?
kill "$mapper" 2>/dev/null || true
wait "$mapper" 2>/dev/null || true
exit "$status"
