using BepInEx.Configuration;
using ValheimHCMod.Core;

namespace ValheimHCMod
{
    public sealed class ModConfig
    {
        public ConfigEntry<bool> Enabled { get; }
        public ConfigEntry<VerificationScope> Scope { get; }
        public ConfigEntry<bool> RequireClientMod { get; }
        public ConfigEntry<float> VerificationTimeoutSeconds { get; }
        public ConfigEntry<bool> AllowStartingItems { get; }
        public ConfigEntry<bool> AnnounceForeignWorldVisitors { get; }
        public ConfigEntry<bool> RejectForeignWorldHistory { get; }
        public ConfigEntry<bool> CheckInventoryChanges { get; }
        public ConfigEntry<bool> CheckSkillTampering { get; }
        public ConfigEntry<float> SkillLevelTolerance { get; }
        public ConfigEntry<float> MaxFirstJoinSkillLevel { get; }
        public ConfigEntry<bool> GrandfatherExistingItems { get; }
        public ConfigEntry<bool> BypassForAdmins { get; }
        public ConfigEntry<bool> EnforceOnHost { get; }
        public ConfigEntry<bool> ShowOriginTooltip { get; }

        public ModConfig(ConfigFile config)
        {
            Enabled = config.Bind(
                "General",
                "Enabled",
                true,
                "Enable server-side world-origin item verification and access denial.");

            Scope = config.Bind(
                "General",
                "VerificationScope",
                VerificationScope.CraftedOnly,
                "CraftedOnly: stamps and verifies items with a crafter (crafted gear, cooked food) plus any item stamped by another world. AllItems: stamps and verifies every item in inventory.");

            RequireClientMod = config.Bind(
                "General",
                "RequireClientMod",
                true,
                "Reject connecting clients that do not have ValheimHCMod installed with a matching protocol version.");

            VerificationTimeoutSeconds = config.Bind(
                "General",
                "VerificationTimeoutSeconds",
                15f,
                "Maximum seconds after the character spawns to receive an inventory verification report before disconnecting the client. Loading time does not count.");

            AllowStartingItems = config.Bind(
                "General",
                "AllowStartingItems",
                true,
                "In AllItems mode, allow default starting items (ArmorRagsChest, Torch) without a world stamp.");

            AnnounceForeignWorldVisitors = config.Bind(
                "General",
                "AnnounceForeignWorldVisitors",
                true,
                "Broadcast a server-wide chat alert and banner to everyone in the world whenever a joining character has visited another world, even if all items in their bag are from this server.");

            RejectForeignWorldHistory = config.Bind(
                "General",
                "RejectForeignWorldHistory",
                false,
                "Optional extra check: also deny access if the character's PlayerProfile.m_worldData shows visits to another world UID.");

            CheckInventoryChanges = config.Bind(
                "General",
                "CheckInventoryChanges",
                true,
                "Remember what each character carries (including resources), and deny access if they come back with more than when they left. New characters can only bring the starting tunic and torch. Not checked while GrandfatherExistingItems = true.");

            CheckSkillTampering = config.Bind(
                "Skills",
                "CheckSkillTampering",
                true,
                "Record each character's skill levels on the server during play and on logout, and deny access if any skill increased outside this server (e.g. local training dummy).");

            SkillLevelTolerance = config.Bind(
                "Skills",
                "SkillLevelTolerance",
                1.0f,
                "Allowed skill level buffer above the server's last recorded snapshot (default 1.0 prevents false positives after sudden crashes while catching offline skill grinding). Set to 0 for strict exact matching.");

            MaxFirstJoinSkillLevel = config.Bind(
                "Skills",
                "MaxFirstJoinSkillLevel",
                1.0f,
                "Maximum skill level allowed when a character joins this HC server for the very first time (fresh Valheim characters start at 0). Set to -1 to allow any existing skills on first join (also bypassed when GrandfatherExistingItems = true).");

            GrandfatherExistingItems = config.Bind(
                "General",
                "GrandfatherExistingItems",
                false,
                "Migration mode for existing worlds: automatically signs unstamped items and accepts whatever characters carry on join (still rejects items stamped by a different world). Disable after migrating.");

            BypassForAdmins = config.Bind(
                "General",
                "BypassForAdmins",
                false,
                "Allow players listed in adminlist.txt to bypass inventory verification.");

            EnforceOnHost = config.Bind(
                "General",
                "EnforceOnHost",
                false,
                "Apply join-time denial checks to a listen-server / single-player host as well (items the host obtains in this world are always stamped regardless).");

            ShowOriginTooltip = config.Bind(
                "UI",
                "ShowOriginTooltip",
                true,
                "Display a subtle world-origin status line in item tooltips.");
        }

        public VerificationPolicy BuildPolicy()
        {
            return new VerificationPolicy
            {
                Scope = Scope.Value,
                AllowStartingItems = AllowStartingItems.Value,
                RejectForeignWorldHistory = RejectForeignWorldHistory.Value,
                GrandfatherExistingItems = GrandfatherExistingItems.Value,
                CheckInventoryChanges = CheckInventoryChanges.Value,
                CheckSkillTampering = CheckSkillTampering.Value,
                SkillLevelTolerance = SkillLevelTolerance.Value,
                MaxFirstJoinSkillLevel = MaxFirstJoinSkillLevel.Value
            };
        }
    }
}
