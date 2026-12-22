using System;
using HarmonyLib;
using UnityEngine;
using ValheimHCMod.Core;

namespace ValheimHCMod.Patches
{
    internal static class CraftingContext
    {
        public static bool IsCrafting;
    }

    [HarmonyPatch(typeof(Game), nameof(Game.SpawnPlayer))]
    public static class GameSpawnPlayerPatch
    {
        private static void Postfix(Player __result)
        {
            if (__result == null)
                return;

            ClientVerificationManager.OnLocalPlayerSpawned(__result);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.DoCrafting))]
    public static class InventoryGuiDoCraftingPatch
    {
        private static void Prefix()
        {
            CraftingContext.IsCrafting = true;
        }

        private static Exception? Finalizer(Exception? __exception)
        {
            CraftingContext.IsCrafting = false;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Inventory))]
    public static class InventoryStampingAndGuardPatches
    {
        private static bool IsLocalPlayerInventory(Inventory? inventory)
        {
            return inventory != null &&
                   Player.m_localPlayer != null &&
                   ReferenceEquals(inventory, Player.m_localPlayer.GetInventory());
        }

        private static bool ShouldStampAllItems()
        {
            return ClientVerificationManager.CanStampItems &&
                   ClientVerificationManager.ActiveScope == VerificationScope.AllItems;
        }

        [HarmonyPatch(
            nameof(Inventory.AddItem),
            new[] { typeof(string), typeof(int), typeof(int), typeof(int), typeof(long), typeof(string), typeof(bool) })]
        [HarmonyPostfix]
        private static void AddItem_Crafted7_Postfix(Inventory __instance, ItemDrop.ItemData? __result)
        {
            if (__result == null || !IsLocalPlayerInventory(__instance))
                return;

            if (CraftingContext.IsCrafting || ShouldStampAllItems())
            {
                ClientVerificationManager.RequestStampForItem(__result);
            }
        }

        [HarmonyPatch(
            nameof(Inventory.AddItem),
            new[] { typeof(string), typeof(int), typeof(int), typeof(int), typeof(long), typeof(string), typeof(Vector2i), typeof(bool) })]
        [HarmonyPostfix]
        private static void AddItem_Crafted8_Postfix(Inventory __instance, ItemDrop.ItemData? __result)
        {
            if (__result == null || !IsLocalPlayerInventory(__instance))
                return;

            if (CraftingContext.IsCrafting || ShouldStampAllItems())
            {
                ClientVerificationManager.RequestStampForItem(__result);
            }
        }

        [HarmonyPatch(nameof(Inventory.AddItem), new[] { typeof(ItemDrop.ItemData) })]
        [HarmonyPostfix]
        private static void AddItem_ItemData_Postfix(Inventory __instance, ItemDrop.ItemData item, bool __result)
        {
            if (!__result || item == null || !IsLocalPlayerInventory(__instance))
                return;

            if (ShouldStampAllItems())
            {
                ClientVerificationManager.RequestStampForItem(item);
            }
        }

        [HarmonyPatch(nameof(Inventory.AddItem), new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int) })]
        [HarmonyPostfix]
        private static void AddItem_ItemDataPos_Postfix(Inventory __instance, ItemDrop.ItemData item, int x, int y, bool __result)
        {
            if (!__result || !IsLocalPlayerInventory(__instance))
                return;

            if (ShouldStampAllItems())
            {
                ItemDrop.ItemData? placed = __instance.GetItemAt(x, y) ?? item;
                ClientVerificationManager.RequestStampForItem(placed);
            }
        }

        [HarmonyPatch(nameof(Inventory.AddItem), new[] { typeof(GameObject), typeof(int) })]
        [HarmonyPostfix]
        private static void AddItem_Prefab_Postfix(Inventory __instance, GameObject prefab, bool __result)
        {
            if (!__result || prefab == null || !IsLocalPlayerInventory(__instance))
                return;

            if (!ShouldStampAllItems())
                return;

            // Find the newly added unstamped item matching this prefab in the local player's inventory.
            string targetId = ItemStampSigner.NormalizeItemId(prefab.name);
            foreach (var candidate in __instance.GetAllItems())
            {
                if (ItemStampHelper.TryReadStamp(candidate, out _, out _))
                    continue;

                if (string.Equals(ItemStampHelper.GetCanonicalItemId(candidate), targetId, StringComparison.Ordinal))
                {
                    ClientVerificationManager.RequestStampForItem(candidate);
                }
            }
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

    [HarmonyPatch(typeof(Game))]
    public static class GameLogoutAndSaveSkillSyncPatches
    {
        [HarmonyPatch(nameof(Game.SavePlayerProfile))]
        [HarmonyPrefix]
        private static void SavePlayerProfile_Prefix()
        {
            if (Player.m_localPlayer != null)
            {
                ClientVerificationManager.SyncCurrentSkillsToServer(Player.m_localPlayer, "save");
            }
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
