using System.Collections.Generic;
using System.Linq;

namespace ValheimHCMod.Core
{
    /// <summary>Everything that was checked when a character joined, and what to tell people about it.</summary>
    public sealed class JoinCheckResult
    {
        public InventoryValidationResult Items { get; }
        public InventoryChangeResult Inventory { get; }
        public SkillValidationResult Skills { get; }

        public bool Allowed => Items.Allowed && Inventory.Allowed && Skills.Allowed;

        public JoinCheckResult(InventoryValidationResult items, InventoryChangeResult inventory, SkillValidationResult skills)
        {
            Items = items;
            Inventory = inventory;
            Skills = skills;
        }

        public string BuildUserFacingReason()
        {
            var reasons = new[]
            {
                Items.BuildUserFacingReason(),
                Inventory.BuildUserFacingReason(),
                Skills.BuildUserFacingReason()
            };
            return string.Join("\n\n", reasons.Where(reason => reason.Length > 0));
        }

        /// <summary>
        /// The alert for everyone on the server, or an empty string if there is nothing to report. A visit to another
        /// world is always mentioned, whatever else is wrong.
        /// </summary>
        public string BuildShout(string playerName)
        {
            string shout = !Skills.Allowed ? Skills.BuildSkillTamperShout(playerName) : Inventory.BuildShout(playerName);
            if (shout.Length > 0)
            {
                return Items.HasForeignWorldHistory
                    ? $"{shout} This character has also entered another world."
                    : shout;
            }

            return Items.HasForeignWorldHistory
                ? Items.BuildForeignWorldShout(playerName)
                : Items.BuildForeignItemsShout(playerName);
        }

        public IEnumerable<string> DescribeViolations()
        {
            return Items.Violations.Select(v => $"[{v.Reason}] {v.CanonicalItemId} ({v.DisplayName}): {v.Detail}")
                .Concat(Inventory.Extras.Select(extra => $"[ExtraItem] {extra.ItemId}, {extra}"))
                .Concat(Skills.Violations.Select(v => $"[SkillTamper] {v.SkillName}: {v.CurrentLevel:F1} vs recorded {v.RecordedLevel:F1}"));
        }
    }
}
