using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// The list of carried items that is stored inside the character save, signed with a key the server only hands
    /// out for the current session. Because it is saved together with the inventory, the two always match, even if
    /// the game crashes or the connection drops. Playing elsewhere changes the inventory but cannot renew the seal.
    /// </summary>
    public sealed class InventorySeal
    {
        private const string Version = "1";

        public long Session { get; }
        public long Sequence { get; }
        public InventorySnapshot Items { get; }

        private InventorySeal(long session, long sequence, InventorySnapshot items)
        {
            Session = session;
            Sequence = sequence;
            Items = items;
        }

        public static string Create(byte[] sessionKey, long worldUid, long playerId, long session, long sequence, InventorySnapshot items)
        {
            string payload = string.Join("|",
                Version, Text(worldUid), Text(playerId), Text(session), Text(sequence), items.ToText());
            return payload + "|" + Sign(sessionKey, payload);
        }

        /// <summary>Returns the seal if it is intact and was made for this character in this world.</summary>
        public static bool TryOpen(string? text, ItemStampSigner signer, long worldUid, long playerId, out InventorySeal? seal)
        {
            seal = null;
            string[] parts = (text ?? string.Empty).Split('|');
            if (parts.Length != 7 ||
                parts[0] != Version ||
                parts[1] != Text(worldUid) ||
                parts[2] != Text(playerId) ||
                !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long session) ||
                !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long sequence))
            {
                return false;
            }

            string payload = text!.Substring(0, text.LastIndexOf('|'));
            string expected = Sign(signer.DeriveSealKey(worldUid, playerId, session), payload);
            if (!string.Equals(expected, parts[6], StringComparison.Ordinal) ||
                !InventorySnapshot.TryParse(parts[5], out var items))
            {
                return false;
            }

            seal = new InventorySeal(session, sequence, items);
            return true;
        }

        private static string Sign(byte[] key, string payload)
        {
            using (var hmac = new HMACSHA256(key))
            {
                return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
            }
        }

        private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Permission from the server to seal inventories until the player leaves.</summary>
    public sealed class InventorySealSession
    {
        private readonly byte[] _key;
        private readonly long _worldUid;
        private readonly long _playerId;
        private readonly long _session;
        private long _sequence;

        public InventorySealSession(byte[] key, long worldUid, long playerId, long session)
        {
            _key = key;
            _worldUid = worldUid;
            _playerId = playerId;
            _session = session;
        }

        public string LastSeal { get; private set; } = string.Empty;

        public string Seal(InventorySnapshot items)
        {
            LastSeal = InventorySeal.Create(_key, _worldUid, _playerId, _session, ++_sequence, items);
            return LastSeal;
        }
    }
}
