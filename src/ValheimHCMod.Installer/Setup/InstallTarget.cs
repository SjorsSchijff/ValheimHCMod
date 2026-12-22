using System;
using System.IO;

namespace ValheimHCMod.Installer.Setup
{
    public enum BepInExState
    {
        Ready,
        Missing,
        Incomplete,
        Outdated
    }

    /// <summary>A folder the mod can be installed into, as it was when it was inspected.</summary>
    public sealed class InstallTarget
    {
        public const string ModFolder = "ValheimHCMod";
        public const string ModFile = "ValheimHCMod.dll";

        public string Folder { get; }
        public string Label { get; }

        /// <summary>Mod-manager profiles have no valheim.exe; their manager owns BepInEx.</summary>
        public bool IsProfile { get; }

        public BepInExState BepInEx { get; }
        public bool IsModInstalled => File.Exists(ModPath);
        public string PluginFolder => Path.Combine(Folder, "BepInEx", "plugins", ModFolder);
        public string ModPath => Path.Combine(PluginFolder, ModFile);

        /// <summary>Only the game folder's BepInEx is ours to touch.</summary>
        public bool WillInstallBepInEx => !IsProfile && BepInEx != BepInExState.Ready;

        private InstallTarget(string folder, string label, bool isProfile, BepInExState bepInEx)
        {
            Folder = folder;
            Label = label;
            IsProfile = isProfile;
            BepInEx = bepInEx;
        }

        /// <summary>Returns null if the folder is neither a Valheim folder nor a profile with BepInEx.</summary>
        public static InstallTarget? Inspect(string? folder, string label)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return null;

            string full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            bool isGame = IsGameFolder(full);
            BepInExState state = GetBepInExState(full, isGame);

            if (!isGame && state == BepInExState.Missing)
                return null;

            return new InstallTarget(full, label, !isGame, state);
        }

        public static bool IsGameFolder(string folder)
        {
            return File.Exists(Path.Combine(folder, "valheim.exe"))
                || File.Exists(Path.Combine(folder, "valheim_server.exe"));
        }

        private static BepInExState GetBepInExState(string folder, bool isGame)
        {
            string core = Path.Combine(folder, "BepInEx", "core");
            string bepInExDll = Path.Combine(core, "BepInEx.dll");
            if (!File.Exists(bepInExDll))
                return BepInExState.Missing;

            // A mod manager starts BepInEx itself, so only the game folder needs the loader files.
            if (isGame && !(File.Exists(Path.Combine(folder, "winhttp.dll"))
                            && File.Exists(Path.Combine(folder, "doorstop_config.ini"))
                            && File.Exists(Path.Combine(core, "BepInEx.Preloader.dll"))))
                return BepInExState.Incomplete;

            Version? installed = BepInExPack.ReadVersion(bepInExDll);
            return installed != null && installed < BepInExPack.BepInExVersion
                ? BepInExState.Outdated
                : BepInExState.Ready;
        }
    }
}
