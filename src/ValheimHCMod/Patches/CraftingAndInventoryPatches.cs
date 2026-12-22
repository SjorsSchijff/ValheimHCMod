using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace ValheimHCMod.Patches
{
    [HarmonyPatch(typeof(Game), nameof(Game.SpawnPlayer))]
    public static class GameSpawnPlayerPatch
    {
        private static void Postfix(Player __result)
        {
            if (__result == null)
                return;

            try
            {
                ClientVerificationManager.OnLocalPlayerSpawned(__result);
            }
            catch (Exception ex)
            {
                // The game repeats the spawn every tick until SpawnPlayer returns normally. Without a completed
                // check the player stays unverified, so a server still disconnects them.
                Plugin.Log.LogError($"World-origin check failed at spawn: {ex}");
            }
        }
    }

    /// <summary>
    /// Stamps items as they enter the local player's inventory. Every way of gaining an item (crafting,
    /// pickup, trading, containers) ends in one of the AddItem overloads that take an ItemData.
    /// The overloads are looked up by shape because Valheim 1.0 added parameters to them.
    /// </summary>
    [HarmonyPatch]
    public static class InventoryAddItemStampPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return AccessTools.GetDeclaredMethods(typeof(Inventory)).Where(method =>
            {
                ParameterInfo[] parameters = method.GetParameters();
                return method.Name == nameof(Inventory.AddItem) &&
                       parameters.Length > 0 &&
                       parameters[0].ParameterType == typeof(ItemDrop.ItemData);
            });
        }

        private static void Postfix(Inventory __instance, ItemDrop.ItemData item, bool __result)
        {
            if (__result && item != null && InventoryGuardPatches.IsLocalPlayerInventory(__instance))
            {
                ClientVerificationManager.StampInventoryItems(__instance, ItemStampHelper.GetCanonicalItemId(item));
            }
        }
    }

    [HarmonyPatch(typeof(Inventory))]
    public static class InventoryGuardPatches
    {
        internal static bool IsLocalPlayerInventory(Inventory? inventory)
        {
            return inventory != null &&
                   Player.m_localPlayer != null &&
                   ReferenceEquals(inventory, Player.m_localPlayer.GetInventory());
        }

        // Prevent moving items out of the local player's inventory while join verification is still pending.
        [HarmonyPatch(nameof(Inventory.MoveItemToThis), new[] { typeof(Inventory), typeof(ItemDrop.ItemData) })]
        [HarmonyPrefix]
        private static bool MoveItemToThis2_Prefix(Inventory fromInventory)
        {
            if (ClientVerificationManager.IsAwaitingVerification && IsLocalPlayerInventory(fromInventory))
                return false;
            return true;
        }

        [HarmonyPatch(nameof(Inventory.MoveItemToThis), new[] { typeof(Inventory), typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int) })]
        [HarmonyPrefix]
        private static bool MoveItemToThis5_Prefix(Inventory fromInventory)
        {
            if (ClientVerificationManager.IsAwaitingVerification && IsLocalPlayerInventory(fromInventory))
                return false;
            return true;
        }

        [HarmonyPatch(nameof(Inventory.MoveAll), new[] { typeof(Inventory) })]
        [HarmonyPrefix]
        private static bool MoveAll_Prefix(Inventory fromInventory)
        {
            if (ClientVerificationManager.IsAwaitingVerification && IsLocalPlayerInventory(fromInventory))
                return false;
            return true;
        }

        [HarmonyPatch(nameof(Inventory.StackAll), new[] { typeof(Inventory), typeof(bool) })]
        [HarmonyPrefix]
        private static bool StackAll_Prefix(Inventory fromInventory)
        {
            if (ClientVerificationManager.IsAwaitingVerification && IsLocalPlayerInventory(fromInventory))
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.DropItem))]
    public static class HumanoidDropItemGuardPatch
    {
        private static bool Prefix(Humanoid __instance)
        {
            if (ClientVerificationManager.IsAwaitingVerification && ReferenceEquals(__instance, Player.m_localPlayer))
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.Interact))]
    public static class PlayerInteractGuardPatch
    {
        private static bool Prefix(Player __instance)
        {
            if (ClientVerificationManager.IsAwaitingVerification && ReferenceEquals(__instance, Player.m_localPlayer))
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.OnSkillLevelup))]
    public static class PlayerSkillLevelupSyncPatch
    {
        private static void Postfix(Player __instance)
        {
            if (ReferenceEquals(__instance, Player.m_localPlayer))
            {
                ClientVerificationManager.SyncCurrentSkillsToServer(__instance, "levelup");
            }
        }
    }

    [HarmonyPatch(typeof(Skills), nameof(Skills.OnDeath))]
    public static class SkillsOnDeathSyncPatch
    {
        private static void Postfix(Skills __instance)
        {
            if (__instance?.m_player != null && ReferenceEquals(__instance.m_player, Player.m_localPlayer))
            {
                ClientVerificationManager.SyncCurrentSkillsToServer(__instance.m_player, "death");
            }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.Save))]
    public static class PlayerSaveSealPatch
    {
        private static void Prefix(Player __instance)
        {
            try
            {
                ClientVerificationManager.SealInventoryBeforeSave(__instance);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not add the item list to the character save: {ex}"); // never block a save
            }
        }
    }

    // Not PlayerProfile.Save: that only forwards to this method and is small enough to be inlined past a patch.
    [HarmonyPatch(typeof(PlayerProfile), nameof(PlayerProfile.SavePlayerToDisk))]
    public static class PlayerProfileSavedPatch
    {
        private static void Postfix(PlayerProfile __instance, bool __result)
        {
            if (!__result || Game.instance == null || !ReferenceEquals(__instance, Game.instance.GetPlayerProfile()))
                return;

            try
            {
                ClientVerificationManager.ReportSavedInventory(__instance);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not report the saved items to the server: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(Game))]
    public static class GameLogoutAndSaveSkillSyncPatches
    {
        [HarmonyPatch(nameof(Game.SavePlayerProfile))]
        [HarmonyPrefix]
        private static bool SavePlayerProfile_Prefix()
        {
            // Never write the .fch before the server has accepted the character, or after it was denied.
            if (ClientVerificationManager.IsAwaitingVerification)
                return false;

            if (Player.m_localPlayer != null)
            {
                ClientVerificationManager.SyncCurrentSkillsToServer(Player.m_localPlayer, "save");
            }
            return true;
        }

        [HarmonyPatch(nameof(Game.Logout))]
        [HarmonyPrefix]
        private static void Logout_Prefix()
        {
            if (Player.m_localPlayer != null)
            {
                ClientVerificationManager.SyncCurrentSkillsToServer(Player.m_localPlayer, "logout");
            }
        }

        [HarmonyPatch(nameof(Game.OnApplicationQuit))]
        [HarmonyPrefix]
        private static void OnApplicationQuit_Prefix()
        {
            if (Player.m_localPlayer != null)
            {
                ClientVerificationManager.SyncCurrentSkillsToServer(Player.m_localPlayer, "quit");
            }
        }
    }
}
