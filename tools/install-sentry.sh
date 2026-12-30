#!/usr/bin/env bash
set -euo pipefail

# Keep this version in sync with the SENTRY_GODOT_VERSION in build-apk.yml.
VERSION="${SENTRY_GODOT_VERSION:-2.4.0}"
DEST="addons/sentry"
PROPS="$DEST/dotnet/Sentry.Godot.props"

if [[ -f "$PROPS" ]]; then
  echo "Sentry Godot SDK $VERSION is already installed."
  exit 0
fi

command -v curl >/dev/null || { echo "curl is required." >&2; exit 1; }
command -v unzip >/dev/null || { echo "unzip is required." >&2; exit 1; }

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
ARCHIVE="sentry-godot-${VERSION}+24732d3.zip"
URL="https://github.com/getsentry/sentry-godot/releases/download/${VERSION}/${ARCHIVE//+/%2B}"

echo "Downloading official Sentry Godot SDK $VERSION..."
curl -fL --retry 3 "$URL" -o "$TMP/sentry-godot.zip"
mkdir -p "$TMP/unpacked"
unzip -q "$TMP/sentry-godot.zip" -d "$TMP/unpacked"

PROPS_PATH="$(find "$TMP/unpacked" -type f -path '*/addons/sentry/dotnet/Sentry.Godot.props' -print -quit)"
if [[ -z "$PROPS_PATH" ]]; then
  echo "Could not find addons/sentry/dotnet/Sentry.Godot.props in the SDK archive." >&2
  exit 1
fi

SOURCE_DIR="${PROPS_PATH%/dotnet/Sentry.Godot.props}"
mkdir -p addons
rm -rf "$DEST"
cp -a "$SOURCE_DIR" "$DEST"
test -f "$PROPS"
echo "Installed Sentry Godot SDK $VERSION into $DEST."
