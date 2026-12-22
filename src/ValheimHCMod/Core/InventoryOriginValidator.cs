using System;
using System.Collections.Generic;
using System.Text;

namespace ValheimHCMod.Core
{
    public sealed class InventoryValidationResult
    {
        public bool Allowed => Violations.Count == 0;
        public List<OriginViolation> Violations { get; } = new List<OriginViolation>();
        public List<GrandfatherGrant> GrandfatherGrants { get; } = new List<GrandfatherGrant>();
        public List<long> ForeignWorldUids { get; } = new List<long>();
        public bool HasForeignWorldHistory => ForeignWorldUids.Count > 0;

        /// <param name="playerName">Name shown in the alert.</param>
        /// <param name="admitted">
        /// Whether the player was let in. Defaults to <see cref="Allowed"/>; pass true when violations
        /// were waived (admin bypass, or a host without EnforceOnHost).
        /// </param>
        public string BuildForeignWorldShout(string playerName, bool? admitted = null)
        {
            if (!HasForeignWorldHistory)
                return string.Empty;

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "A player" : playerName.Trim();
            string worldCountLabel = ForeignWorldUids.Count == 1
                ? "1 other world"
                : $"{ForeignWorldUids.Count} other worlds";

            if (admitted ?? Allowed)
            {
                return $"[HC ALERT] {safeName} has entered another world on this character ({worldCountLabel} detected)!";
            }

            return $"[HC ALERT] {safeName} tried to join after entering another world ({worldCountLabel} detected) and was denied access!";
        }

        /// <summary>For characters that carry items from elsewhere while their save shows no visit to another world.</summary>
        public string BuildForeignItemsShout(string playerName)
        {
            if (Allowed)
                return string.Empty;

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "A player" : playerName.Trim();
            string item = string.IsNullOrWhiteSpace(Violations[0].DisplayName) ? Violations[0].CanonicalItemId : Violations[0].DisplayName;
            string more = Violations.Count > 1 ? $", +{Violations.Count - 1} more" : string.Empty;
            return $"[HC ALERT] {safeName} tried to join with items that were not made on this server ({item}{more}) and was denied access!";
        }

        public string BuildUserFacingReason(int maxItemsToList = 6)
        {
            if (Allowed)
                return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine("Access denied: items from another world detected.");

            int listed = 0;
            foreach (var v in Violations)
            {
                if (listed >= maxItemsToList)
                {
                    int remaining = Violations.Count - listed;
                    sb.AppendLine($"...and {remaining} more violation(s).");
                    break;
                }

                if (v.Reason == ViolationReason.ForeignWorldHistory)
                {
                    sb.AppendLine($"- {v.Detail}");
                }
                else
                {
                    string label = string.IsNullOrWhiteSpace(v.DisplayName) ? v.CanonicalItemId : v.DisplayName;
                    sb.AppendLine($"- {label}: {v.Detail}");
                }
                listed++;
            }

            return sb.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// Validates a player's inventory (and optional world visit history) against a server's
    /// expected world UID, HMAC signer, and verification policy.
    /// </summary>
    public sealed class InventoryOriginValidator
    {
        private readonly long _expectedWorldUid;
        private readonly ItemStampSigner _signer;
        private readonly VerificationPolicy _policy;

        public InventoryOriginValidator(long expectedWorldUid, ItemStampSigner signer, VerificationPolicy policy)
        {
            _expectedWorldUid = expectedWorldUid;
            _signer = signer ?? throw new ArgumentNullException(nameof(signer));
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        }

        public InventoryValidationResult Validate(
            IEnumerable<ItemOriginRecord> items,
            IEnumerable<long>? visitedWorldUids = null)
        {
            var result = new InventoryValidationResult();

            if (visitedWorldUids != null)
            {
                var seenForeign = new HashSet<long>();
                foreach (long uid in visitedWorldUids)
                {
                    if (uid != 0 && uid != _expectedWorldUid && seenForeign.Add(uid))
                    {
                        result.ForeignWorldUids.Add(uid);
                    }
                }

                if (_policy.RejectForeignWorldHistory && result.ForeignWorldUids.Count > 0)
                {
                    result.Violations.Add(new OriginViolation
                    {
                        InventoryIndex = -1,
                        CanonicalItemId = string.Empty,
                        DisplayName = string.Empty,
                        Reason = ViolationReason.ForeignWorldHistory,
                        Detail = $"Character previously visited another world (ID {result.ForeignWorldUids[0]})."
                    });
                }
            }

            if (items == null)
                return result;

            foreach (var item in items)
            {
                if (item == null)
                    continue;

                string canonicalId = ItemStampSigner.NormalizeItemId(item.CanonicalItemId);

                // Case 1: Item carries a world stamp from a DIFFERENT world -> always reject
                if (item.HasWorldStamp && item.StampedWorldUid != _expectedWorldUid)
                {
                    result.Violations.Add(new OriginViolation
                    {
                        InventoryIndex = item.InventoryIndex,
                        CanonicalItemId = canonicalId,
                        DisplayName = item.DisplayName,
                        Reason = ViolationReason.ForeignWorldStamp,
                        Detail = "crafted or obtained in a different world"
                    });
                    continue;
                }

                // Case 2: Item claims to belong to THIS world -> must have a valid server HMAC signature
                if (item.HasWorldStamp && item.StampedWorldUid == _expectedWorldUid)
                {
                    bool validSig = _signer.VerifySignature(_expectedWorldUid, canonicalId, item.CrafterId, item.Signature);
                    if (!validSig)
                    {
                        result.Violations.Add(new OriginViolation
                        {
                            InventoryIndex = item.InventoryIndex,
                            CanonicalItemId = canonicalId,
                            DisplayName = item.DisplayName,
                            Reason = ViolationReason.InvalidSignature,
                            Detail = "invalid or tampered world signature"
                        });
                    }
                    continue;
                }

                // Case 3: Item has NO world stamp yet -> check if subject to policy
                if (!RequiresWorldStamp(item, canonicalId))
                    continue;

                if (_policy.GrandfatherExistingItems)
                {
                    string sig = _signer.ComputeSignature(_expectedWorldUid, canonicalId, item.CrafterId);
                    result.GrandfatherGrants.Add(new GrandfatherGrant
                    {
                        InventoryIndex = item.InventoryIndex,
                        CanonicalItemId = canonicalId,
                        CrafterId = item.CrafterId,
                        WorldUid = _expectedWorldUid,
                        Signature = sig
                    });
                }
                else
                {
                    result.Violations.Add(new OriginViolation
                    {
                        InventoryIndex = item.InventoryIndex,
                        CanonicalItemId = canonicalId,
                        DisplayName = item.DisplayName,
                        Reason = ViolationReason.MissingWorldStamp,
                        Detail = "crafted outside this world (no valid world stamp)"
                    });
                }
            }

            return result;
        }

        private bool RequiresWorldStamp(ItemOriginRecord item, string canonicalId)
        {
            if (!VerificationPolicy.IsStampable(_policy.Scope, item.CrafterId))
                return false;

            if (_policy.Scope == VerificationScope.AllItems &&
                _policy.AllowStartingItems &&
                OriginConstants.DefaultStartingPrefabs.Contains(canonicalId))
            {
                return false;
            }

            return true;
        }
    }
}
