using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ValheimHCMod.Installer.Setup
{
    /// <summary>The bundled BepInExPack_Valheim archive, reduced to the files Windows needs.</summary>
    public sealed class BepInExPack
    {
        public const string PackVersion = "5.4.2360";
        public static readonly Version BepInExVersion = new Version(5, 4, 23, 6);

        private const string Root = "BepInExPack_Valheim/";
        private const string ConfigPath = "BepInEx/config/BepInEx.cfg";

        private readonly byte[] _zip;

        public BepInExPack(byte[] zip)
        {
            _zip = zip;
        }

        /// <summary>Relative path (forward slashes) and contents of every file to install.</summary>
        public IReadOnlyList<KeyValuePair<string, byte[]>> ReadFiles()
        {
            var files = new List<KeyValuePair<string, byte[]>>();
            using var archive = new ZipArchive(new MemoryStream(_zip), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith(Root, StringComparison.Ordinal) || entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    continue;

                string relative = entry.FullName.Substring(Root.Length);
                if (!IsNeededOnWindows(relative))
                    continue;

                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                files.Add(new KeyValuePair<string, byte[]>(relative, buffer.ToArray()));
            }

            return files;
        }

        /// <summary>The player's own BepInEx settings are never overwritten.</summary>
        public static bool KeepIfPresent(string relativePath) => relativePath == ConfigPath;

        public static Version? ReadVersion(string dllPath)
        {
            string? text = FileVersionInfo.GetVersionInfo(dllPath).FileVersion;
            return Version.TryParse(text, out Version? version) ? version : null;
        }

        private static bool IsNeededOnWindows(string relative)
        {
            if (relative.Split('/').Contains(".."))
                return false;

            return relative == "winhttp.dll"
                || relative == "doorstop_config.ini"
                || relative == ".doorstop_version"
                || relative == ConfigPath
                || (relative.StartsWith("BepInEx/core/", StringComparison.Ordinal)
                    && relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        }
    }
}
