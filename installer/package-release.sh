#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT_DIR/src/ValheimHCMod/ValheimHCMod.csproj")"
OUT_DIR="$ROOT_DIR/dist/ValheimHCMod-v${VERSION}"
ZIP_PATH="$ROOT_DIR/dist/ValheimHCMod-v${VERSION}.zip"

# The version is repeated in files that cannot read it from the project; refuse to ship a mismatch.
for f in src/ValheimHCMod/Core/OriginConstants.cs installer/Install-ValheimHCMod.ps1 installer/install-valheim-hc-mod.sh; do
  if ! grep -qF "\"$VERSION\"" "$ROOT_DIR/$f"; then
    echo "ERROR: $f does not contain version $VERSION (from ValheimHCMod.csproj)." >&2
    exit 1
  fi
done

echo "Building ValheimHCMod (Release)..."
dotnet build "$ROOT_DIR/src/ValheimHCMod/ValheimHCMod.csproj" -c Release

rm -rf "$OUT_DIR" "$ZIP_PATH"
mkdir -p "$OUT_DIR"

cp "$ROOT_DIR/src/ValheimHCMod/bin/Release/ValheimHCMod.dll" "$OUT_DIR/"
cp "$ROOT_DIR/installer/Install-ValheimHCMod.bat" "$OUT_DIR/"
cp "$ROOT_DIR/installer/Install-ValheimHCMod.ps1" "$OUT_DIR/"
cp "$ROOT_DIR/installer/install-valheim-hc-mod.sh" "$OUT_DIR/"
chmod +x "$OUT_DIR/install-valheim-hc-mod.sh"

cat > "$OUT_DIR/HOW-TO-INSTALL.txt" <<EOF
========================================================================
  ValheimHCMod v${VERSION} - Quick Install Guide
========================================================================

WHAT THIS MOD DOES:
  1. Stamps items crafted on the Hardcore server with a server-signed
     world origin tag.
  2. Checks your inventory on join and denies access if any item came
     from another world (your character save is NOT overwritten).
  3. Records your skill levels on the server during play and on logout,
     and denies access if skills were trained offline (e.g. on a local
     training dummy).
  4. Yells out a public alert to everyone in the world whenever a
     joining character has entered another world — even if all items
     in their bag are from the HC server.
  5. Adds a subtle "World Origin" indicator to item tooltips.

PREREQUISITE:
  Install BepInExPack_Valheim first (via r2modman, Thunderstore Mod
  Manager, or manually into your Valheim folder):
  https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/

EASY INSTALL (TRANSPARENT GUIDED INSTALLER):
  - Windows:      Double-click Install-ValheimHCMod.bat
  - macOS/Linux:  Run ./install-valheim-hc-mod.sh in Terminal

  The installer is plain text so you can read every line before running
  it. It shows the exact destination path and SHA-256 hash and asks for
  your confirmation before copying ValheimHCMod.dll.

MANUAL INSTALL:
  Copy ValheimHCMod.dll into:
    <Valheim or Profile Folder>/BepInEx/plugins/ValheimHCMod/ValheimHCMod.dll

UNINSTALL:
  Re-run the installer and choose [R] / --uninstall, or simply delete
  BepInEx/plugins/ValheimHCMod/ValheimHCMod.dll.
EOF

if command -v zip >/dev/null 2>&1; then
  (cd "$ROOT_DIR/dist" && zip -r "$(basename "$ZIP_PATH")" "$(basename "$OUT_DIR")" >/dev/null)
  echo "Packaged installer bundle:"
  echo "  Folder: $OUT_DIR"
  echo "  Zip   : $ZIP_PATH"
else
  echo "Packaged installer folder: $OUT_DIR (zip utility not found)"
fi
