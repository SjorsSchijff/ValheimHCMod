using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ValheimHCMod.Installer.Setup
{
    /// <summary>Finds Valheim in Steam libraries, and Valheim profiles of common mod managers.</summary>
    public static class ValheimLocator
    {
        private static readonly Regex LibraryPath = new Regex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);

        public static List<InstallTarget> FindAll(IEnumerable<string?> steamFolders, string? appData)
        {
            var targets = new List<InstallTarget>();

            foreach (string library in FindSteamLibraries(steamFolders))
                Add(targets, Path.Combine(library, "steamapps", "common", "Valheim"), "Valheim (Steam)");

            if (!string.IsNullOrEmpty(appData))
            {
                AddProfiles(targets, "r2modman", Path.Combine(appData, "r2modmanPlus-local", "Valheim", "profiles"));
                AddProfiles(targets, "Thunderstore Mod Manager", Path.Combine(appData, "Thunderstore Mod Manager", "DataFolder", "Valheim", "profiles"));
                AddProfiles(targets, "Gale", Path.Combine(appData, "com.kesomannen.gale", "valheim", "profiles"));
            }

            return targets;
        }

        /// <summary>Accepts the Valheim folder, a profile folder, or the folder directly above Valheim.</summary>
        public static InstallTarget? FromChosenFolder(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return null;

            return InstallTarget.Inspect(folder, "Folder you chose")
                ?? InstallTarget.Inspect(Path.Combine(folder, "Valheim"), "Folder you chose")
                ?? InstallTarget.Inspect(Path.Combine(folder, "steamapps", "common", "Valheim"), "Folder you chose");
        }

        private static IEnumerable<string> FindSteamLibraries(IEnumerable<string?> steamFolders)
        {
            foreach (string? steam in steamFolders)
            {
                if (string.IsNullOrWhiteSpace(steam) || !Directory.Exists(steam))
                    continue;

                yield return steam!;

                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                foreach (Match match in LibraryPath.Matches(ReadTextOrEmpty(vdf)))
                    yield return match.Groups[1].Value.Replace(@"\\", @"\");
            }
        }

        private static void AddProfiles(List<InstallTarget> targets, string manager, string profilesFolder)
        {
            try
            {
                if (!Directory.Exists(profilesFolder))
                    return;

                foreach (string profile in Directory.GetDirectories(profilesFolder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                    Add(targets, profile, $"{manager} profile: {Path.GetFileName(profile)}");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // An unreadable profile folder must not hide the other results.
            }
        }

        private static void Add(List<InstallTarget> targets, string folder, string label)
        {
            InstallTarget? target;
            try
            {
                target = InstallTarget.Inspect(folder, label);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                return;
            }

            if (target != null && !targets.Any(t => string.Equals(t.Folder, target.Folder, StringComparison.OrdinalIgnoreCase)))
                targets.Add(target);
        }

        private static string ReadTextOrEmpty(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }
    }
}
