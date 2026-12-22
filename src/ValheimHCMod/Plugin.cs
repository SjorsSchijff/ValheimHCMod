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
            _harmony.PatchAll(Assembly.GetExecutingAssembly());

            Log.LogInfo($"{OriginConstants.PluginName} v{OriginConstants.PluginVersion} loaded (Scope={ModConfig.Scope.Value}, Enabled={ModConfig.Enabled.Value}).");
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
