using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    /// <summary>Everyone must hear about a visit to another world, whatever the outcome of the join.</summary>
    public sealed class JoinAlertTests
    {
        private const long ThisWorld = 1L;
        private const long OtherWorld = 2L;

        private static JoinCheckResult Check(
            bool visitedOtherWorld, bool foreignItem = false, bool extraItem = false, bool extraSkill = false, bool rejectVisitors = false)
        {
            var signer = new ItemStampSigner(new byte[32]);
            var items = foreignItem
                ? new[] { new ItemOriginRecord { CanonicalItemId = "SwordIron", DisplayName = "Iron sword", HasWorldStamp = true, StampedWorldUid = OtherWorld } }
                : System.Array.Empty<ItemOriginRecord>();
            var itemResult = new InventoryOriginValidator(ThisWorld, signer, new VerificationPolicy { RejectForeignWorldHistory = rejectVisitors })
                .Validate(items, visitedOtherWorld ? new[] { ThisWorld, OtherWorld } : new[] { ThisWorld });

            var inventory = new InventoryChangeResult();
            if (extraItem) inventory.Extras.Add(new InventoryExtra("Wood", 1, 50, 1));

            var skills = new SkillValidationResult();
            if (extraSkill) skills.Violations.Add(new SkillViolation { SkillName = "Swords", CurrentLevel = 30, RecordedLevel = 5 });

            return new JoinCheckResult(itemResult, inventory, skills);
        }

        [Fact]
        public void Visitor_IsAnnounced_EvenWhenEverythingElseIsFine()
        {
            var check = Check(visitedOtherWorld: true);
            Assert.True(check.Allowed);
            Assert.Equal("[HC ALERT] Bjorn has entered another world on this character (1 other world detected)!", check.BuildShout("Bjorn"));
        }

        [Theory]
        [InlineData(true, false, false, false)]
        [InlineData(false, true, false, false)]
        [InlineData(false, false, true, false)]
        [InlineData(true, true, true, false)]
        [InlineData(false, false, false, true)]
        public void DeniedVisitor_IsStillAnnouncedAsAVisitor(bool foreignItem, bool extraItem, bool extraSkill, bool rejectVisitors)
        {
            var check = Check(true, foreignItem, extraItem, extraSkill, rejectVisitors);
            Assert.False(check.Allowed);
            string shout = check.BuildShout("Bjorn");
            Assert.StartsWith("[HC ALERT] Bjorn", shout);
            Assert.Contains("another world", shout);
            Assert.Contains("denied access", shout);
        }

        [Fact]
        public void ForeignItemsWithoutARecordedVisit_AreAnnounced()
        {
            Assert.Equal(
                "[HC ALERT] Bjorn tried to join with items that were not made on this server (Iron sword) and was denied access!",
                Check(visitedOtherWorld: false, foreignItem: true).BuildShout("Bjorn"));
        }

        [Fact]
        public void PlayerWhoOnlyPlaysHere_IsNotAnnounced()
        {
            Assert.Empty(Check(visitedOtherWorld: false).BuildShout("Bjorn"));
        }
    }
}
