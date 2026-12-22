using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ValheimHCMod.Installer;
using ValheimHCMod.Installer.Setup;
using Xunit;

namespace ValheimHCMod.Tests
{
    public sealed class InstallerTests : IDisposable
    {
        private static readonly string Assets = typeof(InstallerTests).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "InstallerAssets").Value!;

        private static readonly byte[] ModDll = { 1, 2, 3 };

        private readonly string _root = Path.Combine(Path.GetTempPath(), "hcmod-installer-" + Guid.NewGuid().ToString("N"));
        private readonly BepInExPack _pack = new BepInExPack(File.ReadAllBytes(Path.Combine(Assets, $"BepInExPack_Valheim-{BepInExPack.PackVersion}.zip")));
        private readonly ModInstaller _installer;

        public InstallerTests()
        {
            Directory.CreateDirectory(_root);
            _installer = new ModInstaller(ModDll, _pack);
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);

        [Fact]
        public void FreshInstall_WritesExactlyTheListedFiles_AndIsReadyAfterwards()
        {
            string game = CreateGame(_root);
            InstallTarget target = Inspect(game);
            Assert.Equal(BepInExState.Missing, target.BepInEx);

            var listed = _installer.GetFilesToWrite(target).Append(Path.Combine(game, "valheim.exe")).OrderBy(p => p).ToList();
            _installer.Install(target);

            Assert.Equal(listed, Directory.GetFiles(game, "*", SearchOption.AllDirectories).OrderBy(p => p));
            Assert.Equal(ModDll, File.ReadAllBytes(target.ModPath));

            // Ready also proves BepInExVersion matches the bundled pack.
            InstallTarget after = Inspect(game);
            Assert.Equal(BepInExState.Ready, after.BepInEx);
            Assert.Equal(BepInExPack.BepInExVersion, BepInExPack.ReadVersion(Path.Combine(game, "BepInEx", "core", "BepInEx.dll")));
            Assert.Equal(new[] { target.ModPath }, _installer.GetFilesToWrite(after));
        }

        [Fact]
        public void MissingLoader_IsRepaired_WithoutTouchingSettingsOrOtherMods()
        {
            string game = CreateGame(_root);
            _installer.Install(Inspect(game));
            string config = Path.Combine(game, "BepInEx", "config", "BepInEx.cfg");
            string otherMod = Path.Combine(game, "BepInEx", "plugins", "Other.dll");
            File.WriteAllText(config, "mine");
            File.WriteAllText(otherMod, "other");
            File.Delete(Path.Combine(game, "winhttp.dll"));

            InstallTarget target = Inspect(game);
            Assert.Equal(BepInExState.Incomplete, target.BepInEx);
            _installer.Install(target);

            Assert.Equal(BepInExState.Ready, Inspect(game).BepInEx);
            Assert.Equal("mine", File.ReadAllText(config));
            Assert.Equal("other", File.ReadAllText(otherMod));
        }

        [Fact]
        public void OlderBepInEx_IsUpdatedInTheGameFolder_ButLeftToTheManagerInAProfile()
        {
            string game = CreateGame(_root);
            _installer.Install(Inspect(game));
            string profile = Path.Combine(_root, "profile");
            string profileCore = Path.Combine(profile, "BepInEx", "core");
            Directory.CreateDirectory(profileCore);

            // Any managed DLL with a lower file version stands in for an old BepInEx.
            string old = typeof(FactAttribute).Assembly.Location;
            Assert.True(BepInExPack.ReadVersion(old) < BepInExPack.BepInExVersion);
            File.Copy(old, Path.Combine(game, "BepInEx", "core", "BepInEx.dll"), overwrite: true);
            File.Copy(old, Path.Combine(profileCore, "BepInEx.dll"));

            InstallTarget gameTarget = Inspect(game);
            Assert.Equal(BepInExState.Outdated, gameTarget.BepInEx);
            _installer.Install(gameTarget);
            Assert.Equal(BepInExState.Ready, Inspect(game).BepInEx);

            InstallTarget profileTarget = Inspect(profile);
            Assert.Equal(BepInExState.Outdated, profileTarget.BepInEx);
            Assert.Equal(new[] { profileTarget.ModPath }, _installer.GetFilesToWrite(profileTarget));
        }

        [Fact]
        public void Uninstall_RemovesOnlyTheMod()
        {
            string game = CreateGame(_root);
            InstallTarget target = Inspect(game);
            _installer.Install(target);
            _installer.Uninstall(target);

            Assert.False(Directory.Exists(target.PluginFolder));
            Assert.Equal(BepInExState.Ready, Inspect(game).BepInEx);

            _installer.Install(target);
            string extra = Path.Combine(target.PluginFolder, "notes.txt");
            File.WriteAllText(extra, "keep");
            _installer.Uninstall(target);
            Assert.True(File.Exists(extra));
            Assert.False(target.IsModInstalled);
        }

        [Fact]
        public void Locator_FindsSteamLibrariesAndProfiles_AndSkipsEverythingElse()
        {
            string steam = Path.Combine(_root, "Steam");
            string library = Path.Combine(_root, "Library");
            CreateGame(Path.Combine(steam, "steamapps", "common"));
            CreateGame(Path.Combine(library, "steamapps", "common"));
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                $"\"0\" {{ \"path\"\t\t\"{steam}\" }}\n\"1\" {{ \"path\"\t\t\"{library}\" }}");

            string profiles = Path.Combine(_root, "AppData", "r2modmanPlus-local", "Valheim", "profiles");
            Directory.CreateDirectory(Path.Combine(profiles, "Modded", "BepInEx", "core"));
            File.WriteAllText(Path.Combine(profiles, "Modded", "BepInEx", "core", "BepInEx.dll"), "");
            Directory.CreateDirectory(Path.Combine(profiles, "Empty"));
            File.WriteAllText(Path.Combine(profiles, "stray.txt"), "");

            var found = ValheimLocator.FindAll(new[] { steam, steam, null, Path.Combine(_root, "nope") }, Path.Combine(_root, "AppData"));

            Assert.Equal(new[] { "Valheim (Steam)", "Valheim (Steam)", "r2modman profile: Modded" }, found.Select(t => t.Label));
        }

        [Fact]
        public void ChosenFolder_AcceptsTheGameOrAFolderAboveIt_AndNothingElse()
        {
            string common = Path.Combine(_root, "steamapps", "common");
            string game = CreateGame(common);

            foreach (string chosen in new[] { game, game + Path.DirectorySeparatorChar, common, _root })
                Assert.Equal(game, ValheimLocator.FromChosenFolder(chosen)?.Folder);

            Assert.Null(ValheimLocator.FromChosenFolder(Path.Combine(_root, "steamapps")));
            Assert.Null(ValheimLocator.FromChosenFolder(Path.Combine(_root, "missing")));
            Assert.Null(ValheimLocator.FromChosenFolder(""));
        }

        [Fact]
        public void RulesFile_HasATitleAndExplanationForEveryRule()
        {
            var rules = RuleText.Parse(File.ReadAllText(Path.Combine(Assets, "RULES.txt")));

            Assert.NotEmpty(rules);
            Assert.All(rules, r => Assert.False(string.IsNullOrWhiteSpace(r.Key) || string.IsNullOrWhiteSpace(r.Value)));
        }

        private static InstallTarget Inspect(string folder) => InstallTarget.Inspect(folder, "test")!;

        private static string CreateGame(string parent)
        {
            string game = Path.Combine(parent, "Valheim");
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(game, "valheim.exe"), "");
            return game;
        }
    }
}
