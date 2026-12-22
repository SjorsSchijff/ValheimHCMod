using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// Computes and verifies HMAC-SHA256 signatures binding an item to a specific world UID,
    /// canonical item prefab ID, and crafter ID.
    /// </summary>
    public sealed class ItemStampSigner
    {
        private readonly byte[] _secretKey;

        public ItemStampSigner(byte[] secretKey)
        {
            if (secretKey == null || secretKey.Length < 16)
                throw new ArgumentException("Secret key must be at least 16 bytes.", nameof(secretKey));

            _secretKey = (byte[])secretKey.Clone();
        }

        public string ComputeSignature(long worldUid, string canonicalItemId, long crafterId)
        {
            string normalizedItemId = NormalizeItemId(canonicalItemId);
            return Convert.ToBase64String(ComputeHash(StampPayloadFormatter.Format(worldUid, normalizedItemId, crafterId)));
        }

        /// <summary>
        /// Key that lets one character seal their inventory during one session. The "seal" prefix keeps these keys
        /// apart from item signatures, which any verified player can request.
        /// </summary>
        public byte[] DeriveSealKey(long worldUid, long playerId, long session)
        {
            return ComputeHash(string.Format(CultureInfo.InvariantCulture, "seal|{0}|{1}|{2}", worldUid, playerId, session));
        }

        private byte[] ComputeHash(string payload)
        {
            using (var hmac = new HMACSHA256(_secretKey))
            {
                return hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            }
        }

        public bool VerifySignature(long worldUid, string canonicalItemId, long crafterId, string? providedSignature)
        {
            if (string.IsNullOrWhiteSpace(providedSignature))
                return false;

            byte[] providedBytes;
            try
            {
                providedBytes = Convert.FromBase64String(providedSignature!.Trim());
            }
            catch (FormatException)
            {
                return false;
            }

            string expectedBase64 = ComputeSignature(worldUid, canonicalItemId, crafterId);
            byte[] expectedBytes = Convert.FromBase64String(expectedBase64);

            return FixedTimeEquals(expectedBytes, providedBytes);
        }

        public static string NormalizeItemId(string? canonicalItemId)
        {
            return string.IsNullOrWhiteSpace(canonicalItemId)
                ? "unknown"
                : canonicalItemId!.Trim();
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
    }

    internal static class StampPayloadFormatter
    {
        public static string Format(long worldUid, string normalizedItemId, long crafterId)
        {
            return string.Concat(
                "v1|",
                worldUid.ToString(CultureInfo.InvariantCulture),
                "|",
                normalizedItemId,
                "|",
                crafterId.ToString(CultureInfo.InvariantCulture));
        }
    }
}
