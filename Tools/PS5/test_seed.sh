#!/usr/bin/env bash
# First-start copy and profile, checked with the title's own parser. Run after build_title.sh.
# Mounts: /recipe, /w (same volume), /app = the assembled FAKE66006 folder.
set -euo pipefail
cd /w/lpw
gcc -g -fsanitize=address,undefined -Wall -Wextra -Iinclude -Isrc -Inative /recipe/seed_test.c native/pw_app_seed.c \
  src/pw_game_profile.c src/pw_app_profile.c src/pw_input_map.c src/pw_result.c src/pw_steam_view.c -lm -o /tmp/seed_test
rm -rf /tmp/app /tmp/data; mkdir -p /tmp/app/game; cp -r /app/seed /tmp/app/seed; touch "/tmp/app/game/Super Bomberman 6.exe"
/tmp/seed_test /tmp/app /tmp/data
cp /app/seed/prefix/user.reg /tmp/data/prefixes/sb6/user.reg; rm /tmp/data/prefixes/sb6/.seeded
diff -rq /app/seed/prefix /tmp/data/prefixes/sb6 && echo "prefix identical"
