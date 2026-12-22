using System;
using System.IO;
using System.Security.Cryptography;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// Persists a cryptographically random 32-byte HMAC secret per world UID on the server.
    /// Clients never receive this secret.
    /// </summary>
    public sealed class WorldSecretStore
    {
        private const int KeyLengthBytes = 32;
        private readonly string _directoryPath;

        public WorldSecretStore(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("Secret store directory cannot be empty.", nameof(directoryPath));

            _directoryPath = directoryPath;
        }

        public string GetKeyFilePath(long worldUid)
        {
            return Path.Combine(_directoryPath, $"world_{worldUid}.key");
        }

        public byte[] GetOrCreateSecret(long worldUid)
        {
            Directory.CreateDirectory(_directoryPath);
            string filePath = GetKeyFilePath(worldUid);

            if (File.Exists(filePath))
            {
                return ReadExistingKey(filePath);
            }

            byte[] key = new byte[KeyLengthBytes];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(key);
            }

            // Write-then-rename so a crash can never leave a half-written key behind.
            string tempPath = filePath + ".tmp";
            File.WriteAllText(tempPath, Convert.ToBase64String(key));
            File.Move(tempPath, filePath);
            return key;
        }

        /// <summary>
        /// An unreadable key is never replaced automatically: a new key would silently invalidate
        /// every item already stamped in this world.
        /// </summary>
        private static byte[] ReadExistingKey(string filePath)
        {
            byte[] decoded;
            try
            {
                decoded = Convert.FromBase64String(File.ReadAllText(filePath).Trim());
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException(BuildCorruptKeyMessage(filePath), ex);
            }

            if (decoded.Length != KeyLengthBytes)
                throw new InvalidDataException(BuildCorruptKeyMessage(filePath));

            return decoded;
        }

        private static string BuildCorruptKeyMessage(string filePath)
        {
            return $"World key file is corrupt: {filePath}. Restore it from a backup, or delete it to generate a new key (this invalidates all existing item stamps).";
        }
    }
}
