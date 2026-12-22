using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using ValheimHCMod.Core;

namespace ValheimHCMod
{
    [BepInPlugin(OriginConstants.PluginGuid, OriginConstants.PluginName, OriginConstants.PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log { get; private set; } = null!;
        internal static ModConfig ModConfig { get; private set; } = null!;

        private void Awake()
        {
            Log = Logger;
            ModConfig = new ModConfig(Config);

            var harmony = new Harmony(OriginConstants.PluginGuid);
            try
            {
                harmony.PatchAll(Assembly.GetExecutingAssembly());
            }
            catch (Exception ex)
            {
                // Half-applied patches would look installed without protecting anything.
                harmony.UnpatchSelf();
                Log.LogError($"{OriginConstants.PluginName} v{OriginConstants.PluginVersion} is NOT ACTIVE: it is incompatible with this version of Valheim. {ex}");
                return;
            }

            Log.LogInfo($"{OriginConstants.PluginName} v{OriginConstants.PluginVersion} loaded (Scope={ModConfig.Scope.Value}, Enabled={ModConfig.Enabled.Value}).");
        }

        private void OnDestroy()
        {
            // Keep the patches: without them a running server would silently let everyone in.
            Log.LogInfo($"{OriginConstants.PluginName} plugin object destroyed (normal when the game closes); checks stay active.");
        }
    }
}
