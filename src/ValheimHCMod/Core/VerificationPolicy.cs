namespace ValheimHCMod.Core
{
    public enum VerificationScope
    {
        /// <summary>
        /// Checks all crafted items (crafterID != 0) plus any item carrying a foreign world stamp.
        /// </summary>
        CraftedOnly = 0,

        /// <summary>
        /// Checks every item in the player's inventory (except optional default starting items).
        /// </summary>
        AllItems = 1
    }

    public sealed class VerificationPolicy
    {
        public VerificationScope Scope { get; set; } = VerificationScope.CraftedOnly;
        public bool AllowStartingItems { get; set; } = true;
        public bool RejectForeignWorldHistory { get; set; } = false;
        public bool GrandfatherExistingItems { get; set; } = false;
        public bool CheckInventoryChanges { get; set; } = true;
        public bool CheckSkillTampering { get; set; } = true;
        public float SkillLevelTolerance { get; set; } = 1.0f;
        public float MaxFirstJoinSkillLevel { get; set; } = 1.0f;

        /// <summary>
        /// Whether an item is subject to world stamping. Shared by the client (what to stamp) and the
        /// server (what to check) so an item can never be required to have a stamp it was never given.
        /// </summary>
        public static bool IsStampable(VerificationScope scope, long crafterId)
        {
            return scope == VerificationScope.AllItems || crafterId != 0;
        }
    }
}
