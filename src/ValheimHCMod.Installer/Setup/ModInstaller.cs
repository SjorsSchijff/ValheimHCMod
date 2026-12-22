using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ValheimHCMod.Installer.Setup
{
    /// <summary>Installs and removes the mod. Everything it writes is listed by <see cref="GetFilesToWrite"/>.</summary>
    public sealed class ModInstaller
    {
        private readonly byte[] _modDll;
        private readonly BepInExPack _pack;

        public ModInstaller(byte[] modDll, BepInExPack pack)
        {
            _modDll = modDll;
            _pack = pack;
        }

        public IReadOnlyList<string> GetFilesToWrite(InstallTarget target)
        {
            return PlanFiles(target).Select(f => f.Key).ToList();
        }

        public void Install(InstallTarget target)
        {
            // The mod goes last: if anything before it fails, no half-working install is left behind.
            foreach (KeyValuePair<string, byte[]> file in PlanFiles(target))
                WriteFile(file.Key, file.Value);
        }

        /// <summary>Removes the mod only. BepInEx and all settings stay, because other mods may use them.</summary>
        public void Uninstall(InstallTarget target)
        {
            if (File.Exists(target.ModPath))
            {
                File.SetAttributes(target.ModPath, FileAttributes.Normal);
                File.Delete(target.ModPath);
            }

            if (Directory.Exists(target.PluginFolder) && !Directory.EnumerateFileSystemEntries(target.PluginFolder).Any())
                Directory.Delete(target.PluginFolder);
        }

        private List<KeyValuePair<string, byte[]>> PlanFiles(InstallTarget target)
        {
            var files = new List<KeyValuePair<string, byte[]>>();
            if (target.WillInstallBepInEx)
            {
                foreach (KeyValuePair<string, byte[]> file in _pack.ReadFiles())
                {
                    string path = Path.Combine(target.Folder, file.Key.Replace('/', Path.DirectorySeparatorChar));
                    if (!BepInExPack.KeepIfPresent(file.Key) || !File.Exists(path))
                        files.Add(new KeyValuePair<string, byte[]>(path, file.Value));
                }
            }

            files.Add(new KeyValuePair<string, byte[]>(target.ModPath, _modDll));
            return files;
        }

        private static void WriteFile(string path, byte[] contents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            string temp = path + ".installing";
            try
            {
                File.WriteAllBytes(temp, contents);
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                }

                File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }

            if (!File.ReadAllBytes(path).SequenceEqual(contents))
                throw new IOException($"{path} does not match the original after copying.");
        }
    }
}
