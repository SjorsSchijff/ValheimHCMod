using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ValheimHCMod.Core
{
    public sealed class SkillEntry
    {
        public int SkillTypeId { get; set; }
        public string SkillName { get; set; } = string.Empty;
        public float Level { get; set; }
    }

    public sealed class SkillViolation
    {
        public int SkillTypeId { get; set; }
        public string SkillName { get; set; } = string.Empty;
        public float CurrentLevel { get; set; }
        public float RecordedLevel { get; set; }
        public bool IsFirstJoinViolation { get; set; }
    }

    public sealed class SkillValidationResult
    {
        public bool Allowed => Violations.Count == 0;
        public List<SkillViolation> Violations { get; } = new List<SkillViolation>();

        public string BuildUserFacingReason(int maxSkillsToList = 6)
        {
            if (Allowed)
                return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine("Access denied: skill levels trained outside this world detected.");

            int listed = 0;
            foreach (var v in Violations)
            {
                if (listed >= maxSkillsToList)
                {
                    int remaining = Violations.Count - listed;
                    sb.AppendLine($"...and {remaining} more skill(s).");
                    break;
                }

                string name = string.IsNullOrWhiteSpace(v.SkillName)
                    ? $"Skill #{v.SkillTypeId}"
                    : v.SkillName;

                if (v.IsFirstJoinViolation)
                {
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "- {0}: level {1:F1} (max allowed for new HC characters: {2:F1})",
                        name,
                        v.CurrentLevel,
                        v.RecordedLevel));
                }
                else
                {
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "- {0}: level {1:F1} (last recorded on server: {2:F1})",
                        name,
                        v.CurrentLevel,
                        v.RecordedLevel));
                }

                listed++;
            }

            return sb.ToString().TrimEnd();
        }

        public string BuildSkillTamperShout(string playerName)
        {
            if (Allowed)
                return string.Empty;

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "A player" : playerName.Trim();
            var first = Violations[0];
            string skillLabel = string.IsNullOrWhiteSpace(first.SkillName)
                ? $"Skill #{first.SkillTypeId}"
                : first.SkillName;

            string extra = Violations.Count > 1
                ? $" (+{Violations.Count - 1} more)"
                : string.Empty;

            return string.Format(
                CultureInfo.InvariantCulture,
                "[HC ALERT] {0} tried to join with skills trained outside this server ({1}: {2:F0} vs recorded {3:F0}{4}) and was denied access!",
                safeName,
                skillLabel,
                first.CurrentLevel,
                first.RecordedLevel,
                extra);
        }
    }
}
