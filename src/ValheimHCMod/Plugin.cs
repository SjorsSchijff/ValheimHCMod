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

        private Harmony? _harmony;

        private void Awake()
        {
            Log = Logger;
            ModConfig = new ModConfig(Config);

            _harmony = new Harmony(OriginConstants.PluginGuid);
            try
            {
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
            }
            catch (Exception ex)
            {
                // Half-applied patches would look installed without protecting anything.
                _harmony.UnpatchSelf();
                Log.LogError($"{OriginConstants.PluginName} v{OriginConstants.PluginVersion} is NOT ACTIVE: it is incompatible with this version of Valheim. {ex}");
                return;
            }

            Log.LogInfo($"{OriginConstants.PluginName} v{OriginConstants.PluginVersion} loaded (Scope={ModConfig.Scope.Value}, Enabled={ModConfig.Enabled.Value}).");
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
