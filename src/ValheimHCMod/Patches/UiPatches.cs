using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace ValheimHCMod.Patches
{
    [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.ShowConnectError))]
    public static class FejdStartupConnectErrorPatch
    {
        private static void Postfix(FejdStartup __instance)
        {
            if (__instance == null)
                return;

            string? customReason = ClientVerificationManager.PendingDisconnectMessage;
            if (string.IsNullOrWhiteSpace(customReason))
                return;

            if (__instance.m_connectionFailedPanel != null)
            {
                __instance.m_connectionFailedPanel.SetActive(true);
            }

            // Use Harmony Traverse to set TMP_Text.text without taking a hard compile-time dependency on Unity.TextMeshPro.
            var errorTextTraverse = Traverse.Create(__instance).Field("m_connectionFailedError");
            if (errorTextTraverse.GetValue() != null)
            {
                errorTextTraverse.Property("text").SetValue(customReason);
            }

            ClientVerificationManager.PendingDisconnectMessage = null;
        }
    }

    [HarmonyPatch]
    public static class ItemTooltipOriginPatch
    {
        // Looked up by shape because Valheim 1.0 added a parameter. The tooltip is cosmetic, so Prepare
        // skips this patch instead of failing the whole mod if a game update changes it again.
        private static bool Prepare() => TargetMethod() != null;

        private static MethodBase? TargetMethod()
        {
            return AccessTools.GetDeclaredMethods(typeof(ItemDrop.ItemData)).FirstOrDefault(method =>
            {
                ParameterInfo[] parameters = method.GetParameters();
                return method.Name == nameof(ItemDrop.ItemData.GetTooltip) &&
                       parameters.Any(p => p.Name == "item" && p.ParameterType == typeof(ItemDrop.ItemData)) &&
                       parameters.Any(p => p.Name == "crafting" && p.ParameterType == typeof(bool));
            });
        }

        private static void Postfix(ItemDrop.ItemData item, bool crafting, ref string __result)
        {
            if (!Plugin.ModConfig.ShowOriginTooltip.Value || crafting || item == null || ZNet.instance == null)
                return;

            long activeWorldUid = ClientVerificationManager.ActiveWorldUid != 0
                ? ClientVerificationManager.ActiveWorldUid
                : ZNet.instance.GetWorldUID();

            if (activeWorldUid == 0)
                return;

            if (ItemStampHelper.TryReadStamp(item, out long stampedWorldUid, out string sig))
            {
                if (stampedWorldUid == activeWorldUid && !string.IsNullOrEmpty(sig))
                {
                    __result += "\n<color=#7CFC00>World Origin: Verified (This World)</color>";
                }
                else
                {
                    __result += "\n<color=#FF5555>World Origin: Foreign World</color>";
                }
            }
            else if (item.m_crafterID != 0)
            {
                __result += "\n<color=#FFAA00>World Origin: Unverified</color>";
            }
        }
    }
}
