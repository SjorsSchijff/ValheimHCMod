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
   - **Foreign-world visitor shout (`AnnounceForeignWorldVisitors`):** Whenever a joining character's `PlayerProfile.m_worldData` shows they have ever entered another world, the server **yells out to everyone currently in the world** (both a center-screen banner and a line in chat; players without the mod only see the banner) — **even if every single item in their bag is legitimately from this HC server**. This happens on every join, also when the character is denied for its items or skills. Visits are stored per character by the game itself, so a different character on the same account is not affected.
4. **Server-Side Skill Ledger (Anti-Training-Dummy Protection):**
   - The server records each character's skill levels in `BepInEx/config/ValheimHCMod/skills_<WorldUID>.dat` on join, skill level-up, death, periodic save, and logout/quit.
   - If a player logs out, trains skills in a local savegame (e.g. on a training dummy), and rejoins — or joins for the first time with pre-trained skills — the server denies access, displays the offending skill levels, and broadcasts an `[HC ALERT]` to everyone in the world (if `AnnounceForeignWorldVisitors` is on).

5. **Inventory Record (Anti-Resource-Import Protection):**
   - Stamps cannot protect stacks: Valheim ignores them when it merges items, so 49 local wood added to 1 stamped wood would look like 50 stamped wood. The server therefore also remembers **how many of each item (per quality level)** every character carries.
   - Every time the game saves the character, the client stores a list of the carried items inside that same save (`Player.m_customData`), signed with a key the server only issues for the current session. The list and the inventory are written together, so crashes and lost connections cannot make them disagree. Once the save is on disk, the client also sends the list to the server, which keeps it in `BepInEx/config/ValheimHCMod/inventories_<WorldUID>.dat`.
   - On join, the server compares the inventory with the newest list it can trust (the save's or its own). **Anything extra means no access**: more of a resource, a new item, or an upgraded one. Having less is fine.
   - **New characters** can only bring the starting tunic and torch. **Characters that already played here before v1.1.0** keep what they carry at their first join after the update; that inventory becomes their first record.
   - Not covered: durability (gear can be repaired elsewhere), and duplicating items by deliberately putting back the save from just before a crash or lost connection.

## Installation

### Windows players: the installer (Recommended)
Send players `ValheimHCMod-Setup-v<version>.exe` (built by `./installer/package-release.sh` into `dist/`). It is a single file that needs nothing else, and it:

1. Shows what gets installed and what the mod does.
2. Shows the server rules, which players confirm they have read.
3. Finds Valheim in Steam and in r2modman, Thunderstore Mod Manager and Gale profiles, and lists every file it will write before anything changes.
4. Installs the mod, plus BepInExPack_Valheim if it is missing, incomplete or out of date in the game folder. Existing BepInEx settings and other mods are kept. In a mod-manager profile, only the mod is installed.

Run it again to reinstall or remove the mod. The `.exe` is not code-signed, so Windows SmartScreen may warn about it: choose **More info > Run anyway**.

**The rules** are in `src/ValheimHCMod.Installer/Assets/RULES.txt` and describe the default settings. If you change the server's config or have extra house rules, edit that file and rebuild.

### macOS / Linux
Install BepInExPack_Valheim, then run `./installer/install-valheim-hc-mod.sh`. It shows the destination and SHA-256 checksum and asks for confirmation first.

### Servers and manual install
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
| `CheckInventoryChanges` | `true` | Remember what each character carries, and deny access if they come back with more than when they left. Paused while `GrandfatherExistingItems = true`. |
| `CheckSkillTampering` | `true` | Record skill levels on the server during play & on logout, and deny access if skills increased offline (e.g. local training dummy). |
| `SkillLevelTolerance` | `1.0` | Allowed skill buffer above the server's last recorded snapshot (prevents false positives on sudden crashes; set to `0` for strict exact matching). |
| `MaxFirstJoinSkillLevel` | `1.0` | Max skill level allowed on a character's first-ever join to the HC server (set to `-1` or enable `GrandfatherExistingItems` when migrating an existing server). |
| `GrandfatherExistingItems` | `false` | Migration mode for existing worlds: automatically signs unstamped items and accepts whatever characters carry on join (still rejects items stamped by a different world). Turn off after migrating. |
| `BypassForAdmins` | `false` | Allow players listed in `adminlist.txt` to bypass verification. |
| `EnforceOnHost` | `false` | Enforce join checks on a listen-server / single-player host (items the host obtains in this world are always stamped regardless). |
| `ShowOriginTooltip` | `true` | Show a subtle world-origin status line on item tooltips. |

## Building & Testing

```bash
# Build Release plugin DLL -> src/ValheimHCMod/bin/Release/ValheimHCMod.dll
dotnet build src/ValheimHCMod/ValheimHCMod.csproj -c Release

# Build the Windows installer (works on macOS/Linux too) and the release files in dist/
./installer/package-release.sh

# Run unit tests
dotnet test tests/ValheimHCMod.Tests/ValheimHCMod.Tests.csproj
```

The newest `ValheimGameLibs` package is 0.221.4, so the mod compiles against that and looks up the methods that changed in Valheim 1.0 at runtime. The `GameCompatibilityTests` check the built DLL against your installed copy of Valheim; **run them after every game update**. They are skipped if Valheim is not found; set `VALHEIM_MANAGED` to the game's `Managed` folder if it is in a non-default location.

## Letting Someone Back In

If a player is blocked by mistake (for example because the game could not write their last save), stop the server and delete their line from `inventories_<WorldUID>.dat` (items) or `skills_<WorldUID>.dat` (skills) in `BepInEx/config/ValheimHCMod/`:

- **Items:** they may join with whatever they carry, as long as their line in the skills file is still there. Unstamped crafted items also need `GrandfatherExistingItems = true` for that join.
- **Skills:** without a line they count as a first join, so also set `MaxFirstJoinSkillLevel = -1` for that join.

All players and the server need the same protocol version, so update everyone when moving to v1.1.0.

## Notes & Security Caveat

- **Back up your server's `BepInEx/config/ValheimHCMod/world_<WorldUID>.key`** alongside your `.db` / `.fwl` world backups. If the key file is lost or replaced, previously stamped items from that world will no longer verify, and `GrandfatherExistingItems` does not help because it only signs *unstamped* items. If the key file is damaged, the server refuses joins and logs an error instead of replacing it.
- Back up `inventories_<WorldUID>.dat` and `skills_<WorldUID>.dat` too. Without them, the server falls back to the signed list in each character save, and characters with trained skills are treated as new.
- Because Valheim saves characters locally on the client, HMAC-signed stamping prevents accidental world-hopping and `.fch` save editing; against someone actively tampering with the client mod binary, pair with server-side character storage (e.g., `ServerCharacters` + `AzuAntiCheat`).
