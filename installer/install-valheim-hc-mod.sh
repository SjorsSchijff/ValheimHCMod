#!/usr/bin/env bash
# ==============================================================================
# ValheimHCMod - Transparent, Step-by-Step Installer (macOS & Linux)
# ==============================================================================
# Explains what ValheimHCMod does, detects Valheim / BepInEx / r2modman paths,
# displays the exact destination path and SHA-256 checksum BEFORE writing any
# file, asks for explicit confirmation, and verifies the copied DLL afterwards.
#
# Usage:
#   ./install-valheim-hc-mod.sh
#   ./install-valheim-hc-mod.sh --target "/path/to/Valheim"
#   ./install-valheim-hc-mod.sh --uninstall
# ==============================================================================

set -euo pipefail

MOD_NAME="ValheimHCMod"
MOD_VERSION="1.1.1"
DLL_NAME="ValheimHCMod.dll"
CONFIG_NAME="com.valheimhcmod.worldorigin.cfg"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TARGET_PATH=""
UNINSTALL=0
AUTO_YES=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --target)
      if [[ -z "${2:-}" ]]; then
        echo "--target requires a folder path" >&2
        exit 1
      fi
      TARGET_PATH="$2"
      shift 2
      ;;
    --uninstall)
      UNINSTALL=1
      shift
      ;;
    -y|--yes)
      AUTO_YES=1
      shift
      ;;
    -h|--help)
      echo "Usage: $0 [--target <valheim_or_profile_dir>] [--uninstall] [--yes]"
      exit 0
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 1
      ;;
  esac
done

sha256_file() {
  if command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$1" | awk '{print $1}'
  elif command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | awk '{print $1}'
  else
    echo "unavailable"
  fi
}

file_size_kb() {
  local bytes
  if stat -f%z "$1" >/dev/null 2>&1; then
    bytes="$(stat -f%z "$1")"
  else
    bytes="$(stat -c%s "$1")"
  fi
  awk "BEGIN { printf \"%.1f\", $bytes / 1024 }"
}

find_source_dll() {
  local candidates=(
    "$SCRIPT_DIR/$DLL_NAME"
    "$SCRIPT_DIR/../src/ValheimHCMod/bin/Release/$DLL_NAME"
    "$SCRIPT_DIR/../src/ValheimHCMod/bin/Debug/$DLL_NAME"
  )
  for p in "${candidates[@]}"; do
    if [[ -f "$p" ]]; then
      echo "$(cd "$(dirname "$p")" && pwd)/$(basename "$p")"
      return 0
    fi
  done
  return 1
}

DETECTED_LABELS=()
DETECTED_PATHS=()

add_candidate() {
  local label="$1"
  local dir="$2"
  [[ -d "$dir" ]] || return 0

  local abs
  abs="$(cd "$dir" && pwd)"
  for existing in "${DETECTED_PATHS[@]:-}"; do
    [[ "$existing" == "$abs" ]] && return 0
  done

  DETECTED_LABELS+=("$label")
  DETECTED_PATHS+=("$abs")
}

detect_targets() {
  local steam_roots=(
    "$HOME/Library/Application Support/Steam"
    "$HOME/.local/share/Steam"
    "$HOME/.steam/steam"
    "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam"
  )

  local all_libs=()
  for root in "${steam_roots[@]}"; do
    if [[ -d "$root" ]]; then
      all_libs+=("$root")
      local vdf="$root/steamapps/libraryfolders.vdf"
      if [[ -f "$vdf" ]]; then
        while IFS= read -r lib; do
          [[ -d "$lib" ]] && all_libs+=("$lib")
        done < <(grep -E '"path"' "$vdf" 2>/dev/null | sed -E 's/.*"path"[[:space:]]+"([^"]+)".*/\1/' || true)
      fi
    fi
  done

  for lib in "${all_libs[@]:-}"; do
    add_candidate "Steam - Valheim" "$lib/steamapps/common/Valheim"
    add_candidate "Steam - Valheim Dedicated Server" "$lib/steamapps/common/Valheim dedicated server"
  done

  local r2_dir="$HOME/.config/r2modmanPlus-local/Valheim/profiles"
  if [[ -d "$r2_dir" ]]; then
    for prof in "$r2_dir"/*; do
      add_candidate "r2modman Profile ($(basename "$prof"))" "$prof"
    done
  fi
}

has_bepinex() {
  local dir="$1"
  [[ -f "$dir/BepInEx/core/BepInEx.dll" || -d "$dir/BepInEx/plugins" ]]
}

# ==============================================================================
# STEP 1: Explain what the mod does
# ==============================================================================
echo "========================================================================"
echo "  $MOD_NAME v$MOD_VERSION - Transparent Installer (macOS / Linux)"
echo "========================================================================"
echo ""
echo "[1/4] What This Mod Does"
echo "------------------------------------------------------------------------"
echo "  $MOD_NAME is a Hardcore world-integrity mod for Valheim (BepInEx 5)."
echo ""
echo "  When you play on a server running $MOD_NAME:"
echo "   * Items crafted on the HC server are stamped with a server-signed tag."
echo "   * On join, your inventory is checked and access is denied if any item"
echo "     came from another world (without touching your character save file)."
echo "   * Records your skill levels on the server during play and on logout,"
echo "     and denies access if skills were trained offline (e.g. training dummy)."
echo "   * If your character has previously entered another world, the server"
echo "     yells out a public alert to everyone in the world — even if all"
echo "     items in your bag are from the HC server."
echo "   * Shows a subtle 'World Origin' line on item tooltips."
echo ""
echo "  What this mod does NOT do:"
echo "   * Does NOT contact any external server or send telemetry."
echo "   * Does NOT overwrite your character save if access is denied."
echo "   * Stays completely inactive on servers that do not run $MOD_NAME."
echo "   * Only writes ONE file ($DLL_NAME) into your BepInEx plugins folder."

# ==============================================================================
# STEP 2: Verify source DLL
# ==============================================================================
SOURCE_DLL=""
SOURCE_HASH=""
SOURCE_SIZE=""

if [[ $UNINSTALL -eq 0 ]]; then
  echo ""
  echo "[2/4] Verifying Mod File"
  echo "------------------------------------------------------------------------"
  if ! SOURCE_DLL="$(find_source_dll)"; then
    echo "  ERROR: Could not find $DLL_NAME next to this installer." >&2
    echo "  Place $DLL_NAME in the same folder as this script (or build the project first)." >&2
    exit 1
  fi
  SOURCE_SIZE="$(file_size_kb "$SOURCE_DLL")"
  SOURCE_HASH="$(sha256_file "$SOURCE_DLL")"
  echo "  Source File : $SOURCE_DLL"
  echo "  File Size   : ${SOURCE_SIZE} KB"
  echo "  SHA-256     : $SOURCE_HASH"
fi

# ==============================================================================
# STEP 3: Select installation folder
# ==============================================================================
echo ""
echo "[3/4] Select Valheim / Mod Manager Location"
echo "------------------------------------------------------------------------"

if [[ -z "$TARGET_PATH" ]]; then
  detect_targets
  if [[ ${#DETECTED_PATHS[@]} -gt 0 ]]; then
    echo "  Detected Valheim installations / profiles:"
    echo ""
    for i in "${!DETECTED_PATHS[@]}"; do
      p="${DETECTED_PATHS[$i]}"
      lbl="${DETECTED_LABELS[$i]}"
      bep_badge="[No BepInEx]"
      has_bepinex "$p" && bep_badge="[BepInEx OK]"
      mod_badge=""
      [[ -f "$p/BepInEx/plugins/$MOD_NAME/$DLL_NAME" ]] && mod_badge=" [Mod Already Installed]"
      echo "   $((i + 1))) $lbl $bep_badge$mod_badge"
      echo "      $p"
    done
    echo ""
    echo "   M) Enter a custom folder path manually"
    echo "   Q) Quit without making any changes"
    echo ""

    while true; do
      read -r -p "  Choose an option [1-${#DETECTED_PATHS[@]}, M, Q]: " choice
      case "$choice" in
        q|Q)
          echo "  Cancelled. No files were changed."
          exit 0
          ;;
        m|M)
          read -r -p "  Enter full path to Valheim folder (or profile folder): " TARGET_PATH
          break
          ;;
        *)
          if [[ "$choice" =~ ^[0-9]+$ ]] && (( choice >= 1 && choice <= ${#DETECTED_PATHS[@]} )); then
            TARGET_PATH="${DETECTED_PATHS[$((choice - 1))]}"
            break
          fi
          echo "  Invalid selection. Please try again."
          ;;
      esac
    done
  else
    echo "  No Valheim folder was auto-detected."
    read -r -p "  Enter full path to Valheim folder (or press Enter to cancel): " TARGET_PATH
    if [[ -z "$TARGET_PATH" ]]; then
      echo "  Cancelled. No files were changed."
      exit 0
    fi
  fi
fi

# Expand leading ~ if entered manually
TARGET_PATH="${TARGET_PATH/#\~/$HOME}"

if [[ ! -d "$TARGET_PATH" ]]; then
  echo "  ERROR: Folder does not exist: $TARGET_PATH" >&2
  exit 1
fi
TARGET_PATH="$(cd "$TARGET_PATH" && pwd)"

DEST_DIR="$TARGET_PATH/BepInEx/plugins/$MOD_NAME"
DEST_DLL="$DEST_DIR/$DLL_NAME"
CONFIG_PATH="$TARGET_PATH/BepInEx/config/$CONFIG_NAME"
ALREADY_INSTALLED=0
[[ -f "$DEST_DLL" ]] && ALREADY_INSTALLED=1

if [[ $UNINSTALL -eq 0 && $ALREADY_INSTALLED -eq 1 && $AUTO_YES -eq 0 ]]; then
  echo ""
  echo "  $MOD_NAME is already installed at: $DEST_DLL"
  read -r -p "  Type [U] to Update/Reinstall, [R] to Remove/Uninstall, or [Q] to Quit [U/R/Q]: " act
  case "$act" in
    q|Q)
      echo "  Cancelled. No files were changed."
      exit 0
      ;;
    r|R)
      UNINSTALL=1
      ;;
  esac
fi

# ==============================================================================
# STEP 4: Review exact plan and confirm
# ==============================================================================
echo ""
echo "[4/4] Review Exact Changes Before Proceeding"
echo "------------------------------------------------------------------------"

if [[ $UNINSTALL -eq 1 ]]; then
  if [[ $ALREADY_INSTALLED -eq 0 ]]; then
    echo "  $MOD_NAME is not installed at $DEST_DLL."
    exit 0
  fi
  echo "  Action      : UNINSTALL"
  echo "  Will delete : $DEST_DLL"
  echo "  Kept intact : $CONFIG_PATH (your config file is NOT deleted)"
  echo ""
  if [[ $AUTO_YES -eq 0 ]]; then
    read -r -p "  Proceed with uninstall? [y/N]: " confirm
    [[ "$confirm" =~ ^[Yy]$ ]] || { echo "  Cancelled. No files were changed."; exit 0; }
  fi
  rm -f "$DEST_DLL"
  rmdir "$DEST_DIR" 2>/dev/null || true
  echo ""
  echo "  SUCCESS: $MOD_NAME has been uninstalled cleanly."
  exit 0
fi

if ! has_bepinex "$TARGET_PATH"; then
  echo "  WARNING: BepInEx was not detected inside:"
  echo "    $TARGET_PATH"
  echo "  Valheim requires BepInExPack_Valheim to load plugins:"
  echo "    https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/"
  echo "  (You can still install now and install BepInEx afterwards.)"
  echo ""
fi

ACTION_LABEL="FRESH INSTALL"
[[ $ALREADY_INSTALLED -eq 1 ]] && ACTION_LABEL="UPDATE EXISTING INSTALL"

echo "  Action            : $ACTION_LABEL"
echo "  Source File       : $SOURCE_DLL (${SOURCE_SIZE} KB)"
echo "  Install Folder    : $DEST_DIR"
echo "  Installed File    : $DEST_DLL"
echo "  Config (on launch): $CONFIG_PATH"
echo "  Server Key (hosts): $TARGET_PATH/BepInEx/config/$MOD_NAME/world_<UID>.key"
echo "  Other Files Edited: NONE"
echo ""

if [[ $AUTO_YES -eq 0 ]]; then
  read -r -p "  Proceed with installation? [Y/n]: " confirm
  if [[ -n "$confirm" && ! "$confirm" =~ ^[Yy]$ ]]; then
    echo "  Cancelled. No files were changed."
    exit 0
  fi
fi

mkdir -p "$DEST_DIR"
cp "$SOURCE_DLL" "$DEST_DLL"

INSTALLED_HASH="$(sha256_file "$DEST_DLL")"
if [[ "$SOURCE_HASH" != "unavailable" && "$INSTALLED_HASH" != "$SOURCE_HASH" ]]; then
  echo "  ERROR: SHA-256 verification failed after copy!" >&2
  echo "    Expected: $SOURCE_HASH" >&2
  echo "    Actual  : $INSTALLED_HASH" >&2
  exit 1
fi

echo ""
echo "========================================================================"
echo "  INSTALLATION COMPLETE & VERIFIED!"
echo "========================================================================"
echo "  Installed : $DEST_DLL"
if [[ "$SOURCE_HASH" == "unavailable" ]]; then
  echo "  SHA-256   : not checked (no shasum or sha256sum on this system)"
else
  echo "  SHA-256   : $INSTALLED_HASH (MATCH)"
fi
echo ""
echo "  Next steps:"
echo "   1. Launch Valheim (through Steam or your mod manager)."
echo "   2. Join the Hardcore server with a fresh or HC-verified character."
echo "   3. To uninstall later, re-run this installer with --uninstall."
