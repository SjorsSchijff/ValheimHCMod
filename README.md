# ValheimHCMod — World-Bound Item Verification

A **BepInEx 5** mod for Valheim 1.0 (server + client) that stamps items with a **server-signed world origin** and **denies access** when a connecting player carries items crafted or obtained in another world.

## How It Works

1. **Server-Side Per-World Secret:** On startup, the server generates a random 32-byte HMAC-SHA256 secret stored only on the server at `BepInEx/config/ValheimHCMod/world_<WorldUID>.key`. Clients never receive this key.
2. **Item Origin Stamping:** When an item with a crafter (crafted gear, cooked food) enters a verified player's inventory (or any item at all in `AllItems` mode), the server signs `(WorldUID, ItemPrefab, CrafterID)` with its secret key and returns the signature to be saved in `ItemDrop.ItemData.m_customData` (`ValheimHCMod.WorldId` and `ValheimHCMod.Sig`).
   - Because durability, quality, and stack size are excluded, repairing, upgrading, dropping, placing in chests, and trading items between players **in the same world** all keep the stamp valid.
   - Items are stamped when they are picked up as well as when they are crafted, so unstamped gear from chests in an existing world becomes valid once a verified player takes it.
   - Because `WorldUID`, `ItemPrefab`, and `CrafterID` are bound into the HMAC, editing `.fch` files or copying a stamp from one item onto another is rejected.
3. **Handshake & Join Verification:**
   - **Handshake gate:** Vanilla clients without `ValheimHCMod` (or with a mismatched protocol version) are rejected at `ZNet.RPC_PeerInfo` when `RequireClientMod = true`.
   - **Inventory verification:** Upon loading the character inventory, the client submits its inventory stamps (and optional visited-world history) with a single-use server nonce. While verification is in flight, item drops and container transfers are blocked.
   - **Access denial:** If any item carries a foreign world stamp, an invalid/forged signature, or is missing a valid stamp for this world, the server logs the offending items, disconnects the client without overwriting their `.fch` save (character saves are blocked until the server has accepted the character), and displays the exact offending items in Valheim's connection error popup.
   - **Foreign-world visitor shout (`AnnounceForeignWorldVisitors`):** Whenever a joining character's `PlayerProfile.m_worldData` shows they have ever entered another world, the server **yells out to everyone currently in the world** (both a center-screen banner and a line in chat; players without the mod only see the banner) — **even if every single item in their bag is legitimately from this HC server**.
4. **Server-Side Skill Ledger (Anti-Training-Dummy Protection):**
   - The server records each character's skill levels in `BepInEx/config/ValheimHCMod/skills_<WorldUID>.dat` on join, skill level-up, death, periodic save, and logout/quit.
   - If a player logs out, trains skills in a local savegame (e.g. on a training dummy), and rejoins — or joins for the first time with pre-trained skills — the server denies access, displays the offending skill levels, and broadcasts an `[HC ALERT]` to everyone in the world (if `AnnounceForeignWorldVisitors` is on).

## Installation

### Option 1: Transparent Guided Installer (Recommended)
Run `./installer/package-release.sh` to create a shareable `dist/ValheimHCMod-v<version>.zip` bundle, or run the plain-text installer directly:

- **Windows:** Double-click `installer/Install-ValheimHCMod.bat` (runs `Install-ValheimHCMod.ps1`)
- **macOS / Linux:** Run `./installer/install-valheim-hc-mod.sh`

The installer walks the user through 4 transparent steps:
1. Explains in plain English what the mod does (and what it does **not** do).
2. Prints the source `ValheimHCMod.dll` size and SHA-256 checksum.
3. Auto-detects Steam Valheim, Dedicated Server, r2modman, and Thunderstore profiles (plus manual path entry) and checks for BepInEx.
4. Displays the exact destination path before writing anything, asks for explicit confirmation, verifies the SHA-256 hash after copying, and supports clean uninstallation.

### Option 2: Manual Install
1. Install **BepInExPack_Valheim** on **both** the server and all connecting clients.
2. Copy the built `ValheimHCMod.dll` into `BepInEx/plugins/ValheimHCMod/ValheimHCMod.dll` on the server and each client.
3. Start the server once to generate `BepInEx/config/com.valheimhcmod.worldorigin.cfg`.

## Configuration (`com.valheimhcmod.worldorigin.cfg`)

| Key | Default | Description |
| --- | --- | --- |
| `Enabled` | `true` | Enable/disable server-side verification and access denial. |
| `VerificationScope` | `CraftedOnly` | `CraftedOnly`: checks all items with a crafter (`crafterID != 0`, which includes cooked food) plus any item stamped by another world. `AllItems`: stamps and verifies every item in inventory. |
| `RequireClientMod` | `true` | Reject clients that do not have `ValheimHCMod` installed. |
| `VerificationTimeoutSeconds` | `15` | Seconds after the character spawns before an unverified client is disconnected. Loading time does not count (it has its own 5-minute limit). |
| `AllowStartingItems` | `true` | In `AllItems` mode, allow default starting `ArmorRagsChest` and `Torch` without a stamp. |
| `AnnounceForeignWorldVisitors` | `true` | Broadcast a center-screen banner and chat alert to everyone in the world if a joining character has visited another world, even if all items in their bag are from this server. |
| `RejectForeignWorldHistory` | `false` | Optional extra check: also deny access if the character's `PlayerProfile.m_worldData` contains visits to another world UID. |
| `CheckSkillTampering` | `true` | Record skill levels on the server during play & on logout, and deny access if skills increased offline (e.g. local training dummy). |
| `SkillLevelTolerance` | `1.0` | Allowed skill buffer above the server's last recorded snapshot (prevents false positives on sudden crashes; set to `0` for strict exact matching). |
| `MaxFirstJoinSkillLevel` | `1.0` | Max skill level allowed on a character's first-ever join to the HC server (set to `-1` or enable `GrandfatherExistingItems` when migrating an existing server). |
| `GrandfatherExistingItems` | `false` | Migration mode for existing worlds: automatically signs unstamped items on join (still rejects items stamped by a different world). Turn off after migrating. |
| `BypassForAdmins` | `false` | Allow players listed in `adminlist.txt` to bypass verification. |
| `EnforceOnHost` | `false` | Enforce join checks on a listen-server / single-player host (items the host obtains in this world are always stamped regardless). |
| `ShowOriginTooltip` | `true` | Show a subtle world-origin status line on item tooltips. |

## Building & Testing

```bash
# Build Release plugin DLL -> src/ValheimHCMod/bin/Release/ValheimHCMod.dll
dotnet build src/ValheimHCMod/ValheimHCMod.csproj -c Release

# Run unit tests
dotnet test tests/ValheimHCMod.Tests/ValheimHCMod.Tests.csproj
```

The newest `ValheimGameLibs` package is 0.221.4, so the mod compiles against that and looks up the methods that changed in Valheim 1.0 at runtime. The `GameCompatibilityTests` check the built DLL against your installed copy of Valheim; **run them after every game update**. They are skipped if Valheim is not found; set `VALHEIM_MANAGED` to the game's `Managed` folder if it is in a non-default location.

## Notes & Security Caveat

- **Back up your server's `BepInEx/config/ValheimHCMod/world_<WorldUID>.key`** alongside your `.db` / `.fwl` world backups. If the key file is lost or replaced, previously stamped items from that world will no longer verify, and `GrandfatherExistingItems` does not help because it only signs *unstamped* items. If the key file is damaged, the server refuses joins and logs an error instead of replacing it.
- Because Valheim saves characters locally on the client, HMAC-signed stamping prevents accidental world-hopping and `.fch` save editing; against someone actively tampering with the client mod binary, pair with server-side character storage (e.g., `ServerCharacters` + `AzuAntiCheat`).
