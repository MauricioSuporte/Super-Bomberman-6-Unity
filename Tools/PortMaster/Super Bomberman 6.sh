#!/bin/bash
# PORTMASTER: superbomberman6.zip, Super Bomberman 6.sh

XDG_DATA_HOME=${XDG_DATA_HOME:-$HOME/.local/share}

if [ -d "/opt/system/Tools/PortMaster/" ]; then
  controlfolder="/opt/system/Tools/PortMaster"
elif [ -d "/opt/tools/PortMaster/" ]; then
  controlfolder="/opt/tools/PortMaster"
elif [ -d "$XDG_DATA_HOME/PortMaster/" ]; then
  controlfolder="$XDG_DATA_HOME/PortMaster"
elif [ -f "/roms2/tools/PortMaster/control.txt" ]; then
  controlfolder="/roms2/tools/PortMaster"
elif [ -f "/roms/tools/PortMaster/control.txt" ]; then
  controlfolder="/roms/tools/PortMaster"
else
  controlfolder="/roms/ports/PortMaster"
fi

source "$controlfolder/control.txt"
get_controls

GAMEDIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/superbomberman6"
cd "$GAMEDIR" || exit 1
exec >"$GAMEDIR/log.txt" 2>&1
export SDL_GAMECONTROLLERCONFIG="${SDL_GAMECONTROLLERCONFIG:-$sdl_controllerconfig}"
export UA_KEYMAP=l3:ctrl,r3:shift,select:f
export UA_FRAME_RATE=60 UA_PAD_LAYOUT=nintendo UA_SDK_INT=26 ANDROID_SLES_OUTPUT=pipe
chmod +x ./ua_host64
trap 'pm_finish' EXIT
while true; do
  external="$GAMEDIR/game/data/external"
  # Starting Python costs ~0.5 s on RK3326: run the recovery only when update.py has work to do.
  if [ ! -d "$GAMEDIR/game" ] || [ -e "$external/sb6-pending" ] || [ -e "$external/sb6-first-boot" ]; then
    python3 -I ./update.py recover || exit 1
  fi
  mkdir -p "$external" || exit 1
  touch "$external/portmaster.flag" "$external/sb6-updater-v1" || exit 1
  $GPTOKEYB2 ua_host64 -c "$GAMEDIR/exit.gptk" &
  mapper=$!
  if type pm_platform_helper >/dev/null 2>&1; then pm_platform_helper "$GAMEDIR/ua_host64"; fi
  ./ua_host64 "$GAMEDIR/game"
  status=$?
  kill "$mapper" 2>/dev/null || true
  wait "$mapper" 2>/dev/null || true
  [ -f "$external/sb6-update.ready" ] || exit "$status"
  python3 -I ./update.py install || exit 1
done
