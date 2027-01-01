#!/bin/bash
# Downloads the SNES toolchain + emulator into ./tools and packs the SDK into ./artifacts/packages.
# Nothing is installed outside this folder. Re-running is safe: finished steps are skipped.
#   ./setup.sh           install what is missing
#   ./setup.sh --force   re-download everything
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
TOOLS="$ROOT/tools"
CACHE="$TOOLS/.cache"

PVSNESLIB_VERSION=4.8.0
PVSNESLIB_URL="https://github.com/alekmaul/pvsneslib/releases/download/4.8.0/pvsneslib_480_64b_darwin_release.zip"
PVSNESLIB_SHA=9677aa5b31a9ac5c166ca91faab1acad553bca0f4a779b322082f8eb7564b87c

MESEN_VERSION=2.1.1
MESEN_URL="https://github.com/SourMesen/Mesen2/releases/download/2.1.1/Mesen_2.1.1_macOS_ARM64_AppleSilicon.zip"
MESEN_SHA=c16068b3d934f7b993b782a0652b8f0e7fc0cde7464862fea91d5e76b68a813f

SDL_VERSION=2.32.10
SDL_URL="https://github.com/libsdl-org/SDL/releases/download/release-2.32.10/SDL2-2.32.10.dmg"
SDL_SHA=4a7ac31640d70214e848f994be8a12849c0f97918a7e6c2e27a40036166d1a7f

say() { printf '\033[1;36m==>\033[0m %s\n' "$*"; }
die() { printf '\033[1;31merror:\033[0m %s\n' "$*" >&2; exit 1; }

[[ "$(uname -s)" == Darwin && "$(uname -m)" == arm64 ]] || die "these pinned binaries are for Apple Silicon macOS"
command -v dotnet >/dev/null || die "the .NET SDK (10 or newer) is required: https://dotnet.microsoft.com/download"

[[ "${1:-}" == --force ]] && rm -rf "$TOOLS/pvsneslib" "$TOOLS/mesen" "$CACHE"
mkdir -p "$CACHE"

fetch() { # url sha file
  if [[ ! -f "$3" ]] || ! echo "$2  $3" | shasum -a 256 -c - >/dev/null 2>&1; then
    curl -fL --retry 3 --progress-bar -o "$3.part" "$1"
    echo "$2  $3.part" | shasum -a 256 -c - >/dev/null || die "checksum mismatch for $1"
    mv "$3.part" "$3"
  fi
}

if [[ "$(cat "$TOOLS/pvsneslib/.version" 2>/dev/null)" != "$PVSNESLIB_VERSION" ]]; then
  say "PVSnesLib $PVSNESLIB_VERSION (C compiler, 65816 assembler, linker, converters, SNES library)"
  fetch "$PVSNESLIB_URL" "$PVSNESLIB_SHA" "$CACHE/pvsneslib.zip"
  rm -rf "$TOOLS/pvsneslib" "$CACHE/pvs"; mkdir -p "$CACHE/pvs"
  unzip -q "$CACHE/pvsneslib.zip" -d "$CACHE/pvs"
  mv "$CACHE/pvs/pvsneslib" "$TOOLS/pvsneslib"; rm -rf "$CACHE/pvs"
  chmod +x "$TOOLS"/pvsneslib/devkitsnes/{bin,tools}/*
  echo "$PVSNESLIB_VERSION" > "$TOOLS/pvsneslib/.version"
fi

if [[ "$(cat "$TOOLS/mesen/.version" 2>/dev/null)" != "$MESEN_VERSION+$SDL_VERSION" ]]; then
  say "Mesen $MESEN_VERSION (emulator) + SDL2 $SDL_VERSION"
  fetch "$MESEN_URL" "$MESEN_SHA" "$CACHE/mesen.zip"
  fetch "$SDL_URL" "$SDL_SHA" "$CACHE/sdl2.dmg"
  rm -rf "$TOOLS/mesen"; mkdir -p "$TOOLS/mesen/lib"
  unzip -q "$CACHE/mesen.zip" -d "$TOOLS/mesen"
  (cd "$TOOLS/mesen" && unzip -q Mesen.app.zip && rm Mesen.app.zip)
  MNT="$CACHE/sdlmnt"; mkdir -p "$MNT"
  hdiutil attach -quiet -nobrowse -readonly -mountpoint "$MNT" "$CACHE/sdl2.dmg"
  cp "$MNT/SDL2.framework/Versions/A/SDL2" "$TOOLS/mesen/lib/libSDL2-2.0.0.dylib" || true
  hdiutil detach -quiet "$MNT"; rmdir "$MNT"
  [[ -f "$TOOLS/mesen/lib/libSDL2-2.0.0.dylib" ]] || die "SDL2 not found in its disk image"
  # Mesen expects Homebrew's SDL2. Its hardened runtime ignores DYLD_* variables, so this local copy is
  # re-signed (ad hoc) with one extra entitlement; `dotnet run` then points it at tools/mesen/lib.
  ENT="$CACHE/mesen.entitlements"
  codesign -d --entitlements - --xml "$TOOLS/mesen/Mesen.app" > "$ENT" 2>/dev/null
  /usr/libexec/PlistBuddy -c "Add :com.apple.security.cs.allow-dyld-environment-variables bool true" "$ENT"
  codesign --force --sign - --options runtime --entitlements "$ENT" "$TOOLS/mesen/Mesen.app" 2>/dev/null
  # settings.json next to the executable = portable mode (no files in ~/Library)
  cp "$ROOT/Snes.Build/mesen-settings.json" "$TOOLS/mesen/Mesen.app/Contents/MacOS/settings.json"
  echo "$MESEN_VERSION+$SDL_VERSION" > "$TOOLS/mesen/.version"
fi

say "Building the packages Snes.Sdk and Snes.Templates into artifacts/packages"
mkdir -p "$ROOT/artifacts/packages"
dotnet build "$ROOT/Snes.slnx" -c Release -v quiet --nologo
say "Done. Open this folder in VS Code / VSCodium and press Cmd+Shift+B, or:  dotnet run --project Examples/10-Platformer"
