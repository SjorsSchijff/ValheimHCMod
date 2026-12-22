using System;
using System.IO;
using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    public sealed class WorldSecretStoreTests : IDisposable
    {
        private readonly string _tempDir;

        public WorldSecretStoreTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ValheimHCModTests_" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void GetOrCreateSecret_PersistsAndReloadsIdenticalKey()
        {
            var store = new WorldSecretStore(_tempDir);
            byte[] first = store.GetOrCreateSecret(12345L);
            byte[] second = store.GetOrCreateSecret(12345L);

            Assert.Equal(32, first.Length);
            Assert.Equal(first, second);
            Assert.True(File.Exists(store.GetKeyFilePath(12345L)));
        }

        [Fact]
        public void GetOrCreateSecret_GeneratesDistinctKeysPerWorld()
        {
            var store = new WorldSecretStore(_tempDir);
            byte[] worldA = store.GetOrCreateSecret(100L);
            byte[] worldB = store.GetOrCreateSecret(200L);

            Assert.NotEqual(worldA, worldB);
        }

        [Theory]
        [InlineData("")]
        [InlineData("not base64!")]
        [InlineData("AAAA")]
        public void GetOrCreateSecret_CorruptKey_ThrowsAndLeavesFileUntouched(string contents)
        {
            var store = new WorldSecretStore(_tempDir);
            store.GetOrCreateSecret(12345L);
            File.WriteAllText(store.GetKeyFilePath(12345L), contents);

            Assert.Throws<InvalidDataException>(() => store.GetOrCreateSecret(12345L));
            Assert.Equal(contents, File.ReadAllText(store.GetKeyFilePath(12345L)));
        }
    }
}
