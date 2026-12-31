#!/usr/bin/env bash
# Builds the FAKE66006 title (eboot.bin, bdj.elf, lapy.elf, libc.prx) inside the container of ./Dockerfile.
# Mounts: /recipe = this folder, /art = folder with icon.png, /out = result, /w = work volume.
set -euo pipefail
title=FAKE66006
fetch() { # folder repository revision
  rm -rf "/w/$1"; git clone -q "https://github.com/$2" "/w/$1"; git -C "/w/$1" checkout -q "$3"
}
cd /w
fetch lpw leolobato/prospero-win 2692c7db5ccd39f1698cdf112faa1285abafbda8 & a=$!
fetch lapy leolobato/PS5-Lapy-JB-Daemon 66ab4f10f9a6c6a5a42d05f1d165230c13ae2ab7 & b=$!
( fetch found leolobato/prospero-foundation 9c0b994a048521af6fb84c73ded364504fe250e9
  cd found; make deps libc > /w/found.log 2>&1 || { tail -40 /w/found.log; exit 1; } ) & c=$!
( curl -fsSL -o sdk.zip https://github.com/leolobato/ps5-opengl/releases/download/build-inputs/ps5-payload-sdk-master-dfcd88c5.zip
  echo "523c315edfd47edbd8d96c50f144cb056406182a14b0efd588a301384a958f77  sdk.zip" | sha256sum -c
  rm -rf sdk; mkdir sdk; unzip -q sdk.zip -d sdk ) & d=$!
wait $a; wait $b; wait $c; wait $d
git -C lpw apply /recipe/prospero-win-sb6.patch
sdk=$(dirname "$(dirname "$(find /w/sdk -path '*bin/prospero-clang' | head -1)")")
cd /w/lapy
python3 tools/build_owned_daemon.py --sdk "$sdk" --logging-client /w/lpw/native/ps5log --elf-helper --title $title
helper=/w/lapy/build/owned_root_helper-$title
cd /w/lpw
PS5_NATIVE_FOUNDATION=/w/found PW_FOUNDATION_READY=1 PW_TITLE_ID=$title PW_TITLE_NAME="Super Bomberman 6" \
  PW_TITLE_ICON=/art/icon.png PW_DATA_ROOT=/data/super-bomberman-6 PW_FIXED_PROFILE=sb6 \
  PW_FIXED_EXECUTABLE="Super Bomberman 6.exe" \
  PW_LAPY_HELPER_ELF=$helper/lapy.elf PW_LAPY_HELPER_MANIFEST=$helper/lapy-manifest.json tools/build_native.sh
rm -rf /out/title; cp -r dist/$title /out/title
cd /out/title; sha256sum eboot.bin bdj.elf lapy.elf sce_module/libc.prx
