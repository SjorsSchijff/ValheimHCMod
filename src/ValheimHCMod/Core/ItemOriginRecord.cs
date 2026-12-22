namespace ValheimHCMod.Core
{
    public sealed class ItemOriginRecord
    {
        public int InventoryIndex { get; set; }
        public string CanonicalItemId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public long CrafterId { get; set; }
        public string CrafterName { get; set; } = string.Empty;
        public int Stack { get; set; } = 1;
        public int Quality { get; set; } = 1;
        public bool HasWorldStamp { get; set; }
        public long StampedWorldUid { get; set; }
        public string Signature { get; set; } = string.Empty;

        public bool IsCrafted => CrafterId != 0;
    }

    public enum ViolationReason
    {
        ForeignWorldStamp,
        InvalidSignature,
        MissingWorldStamp,
        ForeignWorldHistory
    }

    public sealed class OriginViolation
    {
        public int InventoryIndex { get; set; }
        public string CanonicalItemId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public ViolationReason Reason { get; set; }
        public string Detail { get; set; } = string.Empty;
    }

    public sealed class GrandfatherGrant
    {
        public int InventoryIndex { get; set; }
        public string CanonicalItemId { get; set; } = string.Empty;
        public long CrafterId { get; set; }
        public long WorldUid { get; set; }
        public string Signature { get; set; } = string.Empty;
    }
}
