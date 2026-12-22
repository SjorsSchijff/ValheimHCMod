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
                string existing = File.ReadAllText(filePath).Trim();
                byte[] decoded = Convert.FromBase64String(existing);
                if (decoded.Length == KeyLengthBytes)
                {
                    return decoded;
                }
            }

            byte[] key = new byte[KeyLengthBytes];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(key);
            }

            File.WriteAllText(filePath, Convert.ToBase64String(key));
            return key;
        }
    }
}
