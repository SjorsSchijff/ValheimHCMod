using System;
using System.IO;
using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    public sealed class SkillProgressionValidatorTests : IDisposable
    {
        private readonly string _tempDir;
        private const long WorldUid = 444444L;
        private const long PlayerId = 100001L;

        public SkillProgressionValidatorTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ValheimHCSkills_" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void WorldSkillStore_PersistsAndReloadsSnapshotsAcrossRestarts()
        {
            var store1 = new WorldSkillStore(_tempDir, WorldUid);
            store1.SaveSnapshot(PlayerId, "Bjorn", new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 18.5f },
                new SkillEntry { SkillTypeId = 8, SkillName = "Bows", Level = 24.25f }
            });

            var store2 = new WorldSkillStore(_tempDir, WorldUid);
            Assert.True(store2.TryGetSnapshot(PlayerId, out var loaded));
            Assert.Equal(18.5f, loaded[1], precision: 2);
            Assert.Equal(24.25f, loaded[8], precision: 2);
        }

        [Fact]
        public void ZeroTolerance_UnchangedFractionalSkill_IsAllowedAfterServerRestart()
        {
            var skills = new[] { new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 19f * 0.95f * 0.95f } };
            new WorldSkillStore(_tempDir, WorldUid).SaveSnapshot(PlayerId, "Bjorn", skills);

            var validator = new SkillProgressionValidator(
                new WorldSkillStore(_tempDir, WorldUid),
                new VerificationPolicy { SkillLevelTolerance = 0f });

            Assert.True(validator.Validate(PlayerId, skills).Allowed);
        }

        [Fact]
        public void NaNSkillLevel_IsDenied()
        {
            var store = new WorldSkillStore(_tempDir, WorldUid);
            var validator = new SkillProgressionValidator(store, new VerificationPolicy());
            var skills = new[] { new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = float.NaN } };

            Assert.False(validator.Validate(PlayerId, skills).Allowed);
            store.SaveSnapshot(PlayerId, "Bjorn", skills);
            Assert.False(validator.Validate(PlayerId, skills).Allowed);
        }

        [Fact]
        public void ReturningPlayer_SameOrLowerSkillsAfterDeath_IsAllowed()
        {
            var store = new WorldSkillStore(_tempDir, WorldUid);
            store.SaveSnapshot(PlayerId, "Bjorn", new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 20.0f },
                new SkillEntry { SkillTypeId = 102, SkillName = "Run", Level = 35.0f }
            });

            var validator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = true,
                SkillLevelTolerance = 1.0f
            });

            var result = validator.Validate(PlayerId, new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 19.0f },
                new SkillEntry { SkillTypeId = 102, SkillName = "Run", Level = 35.5f }
            });

            Assert.True(result.Allowed);
            Assert.Empty(result.Violations);
        }

        [Fact]
        public void ReturningPlayer_TrainedSkillOnLocalDummy_IsDeniedAndShouts()
        {
            var store = new WorldSkillStore(_tempDir, WorldUid);
            store.SaveSnapshot(PlayerId, "Bjorn", new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 18.0f }
            });

            var validator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = true,
                SkillLevelTolerance = 1.0f
            });

            var result = validator.Validate(PlayerId, new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 65.0f }
            });

            Assert.False(result.Allowed);
            Assert.Single(result.Violations);
            Assert.False(result.Violations[0].IsFirstJoinViolation);
            Assert.Equal("Swords", result.Violations[0].SkillName);

            string reason = result.BuildUserFacingReason();
            Assert.Contains("Swords", reason);
            Assert.Contains("65.0", reason);
            Assert.Contains("18.0", reason);

            string shout = result.BuildSkillTamperShout("Bjorn");
            Assert.Contains("[HC ALERT]", shout);
            Assert.Contains("Bjorn", shout);
            Assert.Contains("Swords", shout);
            Assert.Contains("denied access", shout);
        }

        [Fact]
        public void ReturningPlayer_TrainedPreviouslyUnusedSkillOffline_IsDenied()
        {
            var store = new WorldSkillStore(_tempDir, WorldUid);
            store.SaveSnapshot(PlayerId, "Bjorn", new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 12.0f }
            });

            var validator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = true,
                SkillLevelTolerance = 1.0f
            });

            // Bows was not in the logout snapshot (0), now suddenly level 40.
            var result = validator.Validate(PlayerId, new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 12.0f },
                new SkillEntry { SkillTypeId = 8, SkillName = "Bows", Level = 40.0f }
            });

            Assert.False(result.Allowed);
            Assert.Single(result.Violations);
            Assert.Equal("Bows", result.Violations[0].SkillName);
            Assert.Equal(0f, result.Violations[0].RecordedLevel);
        }

        [Fact]
        public void NewCharacter_FreshZeroSkills_IsAllowed_PreTrainedCharacter_IsDenied()
        {
            var store = new WorldSkillStore(_tempDir, WorldUid);
            var validator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = true,
                MaxFirstJoinSkillLevel = 1.0f
            });

            var fresh = validator.Validate(PlayerId, new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 0f }
            });
            Assert.True(fresh.Allowed);

            var preTrained = validator.Validate(PlayerId, new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 50f }
            });
            Assert.False(preTrained.Allowed);
            Assert.Single(preTrained.Violations);
            Assert.True(preTrained.Violations[0].IsFirstJoinViolation);
        }

        [Fact]
        public void NewCharacter_AllowedOnFirstJoin_WhenGrandfatheringOrDisabled()
        {
            var store = new WorldSkillStore(_tempDir, WorldUid);
            var skills = new[]
            {
                new SkillEntry { SkillTypeId = 1, SkillName = "Swords", Level = 50f }
            };

            var grandfatherValidator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = true,
                GrandfatherExistingItems = true,
                MaxFirstJoinSkillLevel = 1.0f
            });
            Assert.True(grandfatherValidator.Validate(PlayerId, skills).Allowed);

            var unlimitedFirstJoinValidator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = true,
                MaxFirstJoinSkillLevel = -1f
            });
            Assert.True(unlimitedFirstJoinValidator.Validate(PlayerId, skills).Allowed);

            var disabledValidator = new SkillProgressionValidator(store, new VerificationPolicy
            {
                CheckSkillTampering = false
            });
            Assert.True(disabledValidator.Validate(PlayerId, skills).Allowed);
        }
    }
}
