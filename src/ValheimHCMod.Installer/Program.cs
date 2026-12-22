using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;
using ValheimHCMod.Installer.Setup;

namespace ValheimHCMod.Installer
{
    internal static class Program
    {
        /// <summary>Followed by a folder: used when the installer restarts itself as administrator.</summary>
        public const string TargetArgument = "--target";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string? target = args.Length == 2 && args[0] == TargetArgument ? args[1] : null;
            Application.Run(CreateForm(target));
        }

        internal static SetupForm CreateForm(string? preselectedFolder)
        {
            var installer = new ModInstaller(ReadResource("ValheimHCMod.dll"), new BepInExPack(ReadResource("BepInExPack.zip")));
            return new SetupForm(installer, FindTargets(), preselectedFolder);
        }

        internal static string ReadTextResource(string name)
        {
            using var reader = new StreamReader(new MemoryStream(ReadResource(name)));
            return reader.ReadToEnd();
        }

        private static List<InstallTarget> FindTargets()
        {
            var steamFolders = new List<string?>
            {
                (ReadRegistry(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath") ?? string.Empty).Replace('/', '\\'),
                ReadRegistry(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
            };

            return ValheimLocator.FindAll(steamFolders, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        }

        private static string? ReadRegistry(string key, string value)
        {
            try
            {
                return Registry.GetValue(key, value, null) as string;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                return null;
            }
        }

        private static byte[] ReadResource(string name)
        {
            using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Resource {name} is missing from the installer.");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }
}
