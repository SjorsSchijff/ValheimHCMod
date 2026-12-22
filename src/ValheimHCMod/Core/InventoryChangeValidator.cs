using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ValheimHCMod.Core
{
    public sealed class InventoryChangeResult
    {
        public bool Allowed => Extras.Count == 0;
        public List<InventoryExtra> Extras { get; } = new List<InventoryExtra>();
        public bool IsNewCharacter { get; internal set; }
        public long SealedSession { get; internal set; }

        public string BuildUserFacingReason(int maxItemsToList = 6)
        {
            if (Allowed)
                return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine(IsNewCharacter
                ? "Access denied: new characters can only bring the starting tunic and torch."
                : "Access denied: you are carrying more than when you were last on this server.");
            foreach (var extra in Extras.Take(maxItemsToList))
            {
                sb.AppendLine($"- {extra}");
            }
            if (Extras.Count > maxItemsToList)
            {
                sb.AppendLine($"...and {Extras.Count - maxItemsToList} more item(s).");
            }
            return sb.ToString().TrimEnd();
        }

        public string BuildShout(string playerName)
        {
            if (Allowed)
                return string.Empty;

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "A player" : playerName.Trim();
            string more = Extras.Count > 1 ? $", +{Extras.Count - 1} more" : string.Empty;
            return $"[HC ALERT] {safeName} tried to join with items from outside this server ({Extras[0]}{more}) and was denied access!";
        }
    }

    /// <summary>
    /// Checks that a joining character carries nothing beyond what they had when they were last on this server.
    /// </summary>
    public sealed class InventoryChangeValidator
    {
        private readonly WorldInventoryStore _store;
        private readonly ItemStampSigner _signer;
        private readonly long _worldUid;
        private readonly VerificationPolicy _policy;

        public InventoryChangeValidator(WorldInventoryStore store, ItemStampSigner signer, long worldUid, VerificationPolicy policy)
        {
            _store = store;
            _signer = signer;
            _worldUid = worldUid;
            _policy = policy;
        }

        /// <param name="playerId">The character's ID.</param>
        /// <param name="items">What the character carries now.</param>
        /// <param name="sealText">The seal from the character save, if any.</param>
        /// <param name="playedHereBefore">
        /// Whether the server knows this character. Without an inventory record that means they last played before
        /// this check existed, so what they carry now becomes their first record.
        /// </param>
        public InventoryChangeResult Validate(
            long playerId, IReadOnlyCollection<ItemOriginRecord> items, string? sealText, bool playedHereBefore)
        {
            var result = new InventoryChangeResult();
            if (InventorySeal.TryOpen(sealText, _signer, _worldUid, playerId, out var seal))
            {
                result.SealedSession = seal!.Session;
            }

            if (!_policy.CheckInventoryChanges || _policy.GrandfatherExistingItems)
                return result;

            InventorySnapshot baseline;
            if (_store.TryGet(playerId, out var recorded))
            {
                // The save is ahead of the server when the last report got lost, e.g. on quitting or losing connection.
                baseline = seal == null || recorded.IsNewerThan(seal) ? recorded.Items : seal.Items;
            }
            else if (playedHereBefore)
            {
                return result;
            }
            else if (seal != null)
            {
                baseline = seal.Items;
            }
            else
            {
                baseline = InventorySnapshot.StartingItems();
                result.IsNewCharacter = true;
            }

            foreach (var extra in InventorySnapshot.FromItems(items).FindExtras(baseline))
            {
                string? name = items.FirstOrDefault(item =>
                    string.Equals(ItemStampSigner.NormalizeItemId(item.CanonicalItemId), extra.ItemId, StringComparison.Ordinal))?.DisplayName;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    extra.DisplayName = name!;
                }
                result.Extras.Add(extra);
            }
            return result;
        }
    }
}
