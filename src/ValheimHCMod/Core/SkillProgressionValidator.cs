using System;
using System.Collections.Generic;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// Compares a joining character's skills against the server's last recorded logout/session snapshot
    /// (and optional max skill level for brand-new HC characters).
    /// </summary>
    public sealed class SkillProgressionValidator
    {
        private readonly WorldSkillStore _store;
        private readonly VerificationPolicy _policy;

        public SkillProgressionValidator(WorldSkillStore store, VerificationPolicy policy)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        }

        public SkillValidationResult Validate(long playerId, IEnumerable<SkillEntry>? currentSkills)
        {
            var result = new SkillValidationResult();

            if (!_policy.CheckSkillTampering || currentSkills == null || playerId == 0)
                return result;

            if (_store.TryGetSnapshot(playerId, out var recordedSkills))
            {
                float tolerance = _policy.SkillLevelTolerance < 0f ? 0f : _policy.SkillLevelTolerance;
                foreach (var skill in currentSkills)
                {
                    if (skill == null || skill.SkillTypeId == 0)
                        continue;

                    float lastRecorded = recordedSkills.TryGetValue(skill.SkillTypeId, out float saved)
                        ? saved
                        : 0f;

                    if (!(skill.Level <= lastRecorded + tolerance)) // negated so NaN is a violation
                    {
                        result.Violations.Add(new SkillViolation
                        {
                            SkillTypeId = skill.SkillTypeId,
                            SkillName = skill.SkillName,
                            CurrentLevel = skill.Level,
                            RecordedLevel = lastRecorded,
                            IsFirstJoinViolation = false
                        });
                    }
                }
            }
            else if (!_policy.GrandfatherExistingItems && _policy.MaxFirstJoinSkillLevel >= 0f)
            {
                foreach (var skill in currentSkills)
                {
                    if (skill == null || skill.SkillTypeId == 0)
                        continue;

                    if (!(skill.Level <= _policy.MaxFirstJoinSkillLevel))
                    {
                        result.Violations.Add(new SkillViolation
                        {
                            SkillTypeId = skill.SkillTypeId,
                            SkillName = skill.SkillName,
                            CurrentLevel = skill.Level,
                            RecordedLevel = _policy.MaxFirstJoinSkillLevel,
                            IsFirstJoinViolation = true
                        });
                    }
                }
            }

            return result;
        }
    }
}
