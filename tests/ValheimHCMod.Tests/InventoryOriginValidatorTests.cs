using System;
using System.Collections.Generic;
using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    public sealed class InventoryOriginValidatorTests
    {
        private const long ThisWorldUid = 555555L;
        private const long OtherWorldUid = 999999L;

        private static ItemStampSigner CreateSigner(byte keyByte = 0x5A)
        {
            var key = new byte[32];
            Array.Fill(key, keyByte);
            return new ItemStampSigner(key);
        }

        [Fact]
        public void CraftedOnly_ValidStampedItem_IsAllowed()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var item = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "SwordBronze",
                DisplayName = "Bronze sword",
                CrafterId = 42L,
                HasWorldStamp = true,
                StampedWorldUid = ThisWorldUid,
                Signature = signer.ComputeSignature(ThisWorldUid, "SwordBronze", 42L)
            };

            var result = validator.Validate(new[] { item });
            Assert.True(result.Allowed);
            Assert.Empty(result.Violations);
        }

        [Fact]
        public void CraftedOnly_ForeignWorldStampedItem_IsDenied()
        {
            var signerThis = CreateSigner(0x10);
            var signerOther = CreateSigner(0x20);
            var validator = new InventoryOriginValidator(ThisWorldUid, signerThis, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var item = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "SwordIron",
                DisplayName = "Iron sword",
                CrafterId = 42L,
                HasWorldStamp = true,
                StampedWorldUid = OtherWorldUid,
                Signature = signerOther.ComputeSignature(OtherWorldUid, "SwordIron", 42L)
            };

            var result = validator.Validate(new[] { item });
            Assert.False(result.Allowed);
            Assert.Single(result.Violations);
            Assert.Equal(ViolationReason.ForeignWorldStamp, result.Violations[0].Reason);
            Assert.Contains("Iron sword", result.BuildUserFacingReason());
        }

        [Fact]
        public void CraftedOnly_UnstampedCraftedItemFromVanillaWorld_IsDenied()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var item = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "ArmorIronChest",
                DisplayName = "Iron scale mail",
                CrafterId = 42L,
                HasWorldStamp = false
            };

            var result = validator.Validate(new[] { item });
            Assert.False(result.Allowed);
            Assert.Single(result.Violations);
            Assert.Equal(ViolationReason.MissingWorldStamp, result.Violations[0].Reason);
        }

        [Fact]
        public void CraftedOnly_ForgedWorldIdWithBadSignature_IsDenied()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var item = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "SwordMistwalker",
                DisplayName = "Mistwalker",
                CrafterId = 42L,
                HasWorldStamp = true,
                StampedWorldUid = ThisWorldUid,
                // Signature stolen from a Club
                Signature = signer.ComputeSignature(ThisWorldUid, "Club", 42L)
            };

            var result = validator.Validate(new[] { item });
            Assert.False(result.Allowed);
            Assert.Single(result.Violations);
            Assert.Equal(ViolationReason.InvalidSignature, result.Violations[0].Reason);
        }

        [Fact]
        public void CraftedOnly_UnstampedRawResource_IsAllowed()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var wood = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "Wood",
                DisplayName = "Wood",
                CrafterId = 0L,
                HasWorldStamp = false
            };

            var result = validator.Validate(new[] { wood });
            Assert.True(result.Allowed);
        }

        [Fact]
        public void CraftedOnly_ForeignStampedNonCraftedItem_IsStillDenied()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly,
                GrandfatherExistingItems = true
            });

            var arrows = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "ArrowWood",
                DisplayName = "Wood arrow",
                CrafterId = 0L,
                HasWorldStamp = true,
                StampedWorldUid = OtherWorldUid,
                Signature = "some-other-world-sig"
            };

            var result = validator.Validate(new[] { arrows });
            Assert.False(result.Allowed);
            Assert.Equal(ViolationReason.ForeignWorldStamp, result.Violations[0].Reason);
        }

        [Fact]
        public void AllItems_UnstampedRawResource_IsDenied_ButStartingItemsAreAllowed()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.AllItems,
                AllowStartingItems = true
            });

            var startingItems = new[]
            {
                new ItemOriginRecord { InventoryIndex = 0, CanonicalItemId = "ArmorRagsChest", DisplayName = "Rag tunic", CrafterId = 0 },
                new ItemOriginRecord { InventoryIndex = 1, CanonicalItemId = "Torch", DisplayName = "Torch", CrafterId = 0 }
            };
            Assert.True(validator.Validate(startingItems).Allowed);

            var smuggledOre = new[]
            {
                new ItemOriginRecord { InventoryIndex = 0, CanonicalItemId = "IronScrap", DisplayName = "Scrap iron", CrafterId = 0 }
            };
            var oreResult = validator.Validate(smuggledOre);
            Assert.False(oreResult.Allowed);
            Assert.Equal(ViolationReason.MissingWorldStamp, oreResult.Violations[0].Reason);
        }

        [Fact]
        public void GrandfatherMode_SignsUnstampedItemsAndAllowsJoin()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly,
                GrandfatherExistingItems = true
            });

            var legacySword = new ItemOriginRecord
            {
                InventoryIndex = 2,
                CanonicalItemId = "SwordBronze",
                DisplayName = "Bronze sword",
                CrafterId = 77L,
                HasWorldStamp = false
            };

            var result = validator.Validate(new[] { legacySword });
            Assert.True(result.Allowed);
            Assert.Single(result.GrandfatherGrants);

            var grant = result.GrandfatherGrants[0];
            Assert.Equal(2, grant.InventoryIndex);
            Assert.Equal(ThisWorldUid, grant.WorldUid);
            Assert.True(signer.VerifySignature(ThisWorldUid, "SwordBronze", 77L, grant.Signature));
        }

        [Fact]
        public void RejectForeignWorldHistory_DeniesCharacterFromAnotherWorld()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly,
                RejectForeignWorldHistory = true
            });

            var denied = validator.Validate(Array.Empty<ItemOriginRecord>(), new[] { ThisWorldUid, OtherWorldUid });
            Assert.False(denied.Allowed);
            Assert.Equal(ViolationReason.ForeignWorldHistory, denied.Violations[0].Reason);

            var allowed = validator.Validate(Array.Empty<ItemOriginRecord>(), new[] { ThisWorldUid });
            Assert.True(allowed.Allowed);
        }

        [Fact]
        public void ValidItemsOnly_ButVisitedAnotherWorld_AllowsJoinAndFlagsForeignWorldShout()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly,
                RejectForeignWorldHistory = false
            });

            var hcSword = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "SwordIron",
                DisplayName = "Iron sword",
                CrafterId = 42L,
                HasWorldStamp = true,
                StampedWorldUid = ThisWorldUid,
                Signature = signer.ComputeSignature(ThisWorldUid, "SwordIron", 42L)
            };

            var result = validator.Validate(new[] { hcSword }, new[] { ThisWorldUid, OtherWorldUid, 0L, OtherWorldUid });

            Assert.True(result.Allowed);
            Assert.True(result.HasForeignWorldHistory);
            Assert.Equal(new[] { OtherWorldUid }, result.ForeignWorldUids);

            string shout = result.BuildForeignWorldShout("Bjorn");
            Assert.Contains("[HC ALERT]", shout);
            Assert.Contains("Bjorn", shout);
            Assert.Contains("1 other world", shout);
            Assert.DoesNotContain("denied", shout);
        }

        [Fact]
        public void ForeignItemsAndVisitedMultipleOtherWorlds_DeniesAndFlagsPluralShout()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly,
                RejectForeignWorldHistory = false
            });

            var foreignAxe = new ItemOriginRecord
            {
                InventoryIndex = 0,
                CanonicalItemId = "AxeBronze",
                DisplayName = "Bronze axe",
                CrafterId = 42L,
                HasWorldStamp = false
            };

            var result = validator.Validate(new[] { foreignAxe }, new[] { ThisWorldUid, OtherWorldUid, 777777L });

            Assert.False(result.Allowed);
            Assert.True(result.HasForeignWorldHistory);
            Assert.Equal(2, result.ForeignWorldUids.Count);

            string shout = result.BuildForeignWorldShout("Loki");
            Assert.Contains("[HC ALERT]", shout);
            Assert.Contains("Loki", shout);
            Assert.Contains("2 other worlds", shout);
            Assert.Contains("denied access", shout);

            // Admins and non-enforced hosts are let in despite violations.
            Assert.DoesNotContain("denied", result.BuildForeignWorldShout("Loki", admitted: true));
        }

        [Fact]
        public void OnlyVisitedThisWorld_DoesNotFlagForeignWorldShout()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var result = validator.Validate(Array.Empty<ItemOriginRecord>(), new[] { ThisWorldUid, 0L });

            Assert.True(result.Allowed);
            Assert.False(result.HasForeignWorldHistory);
            Assert.Empty(result.ForeignWorldUids);
            Assert.Equal(string.Empty, result.BuildForeignWorldShout("Freya"));
        }

        [Fact]
        public void BuildUserFacingReason_TruncatesLongViolationLists()
        {
            var signer = CreateSigner();
            var validator = new InventoryOriginValidator(ThisWorldUid, signer, new VerificationPolicy
            {
                Scope = VerificationScope.CraftedOnly
            });

            var items = new List<ItemOriginRecord>();
            for (int i = 0; i < 10; i++)
            {
                items.Add(new ItemOriginRecord
                {
                    InventoryIndex = i,
                    CanonicalItemId = $"Item{i}",
                    DisplayName = $"Item {i}",
                    CrafterId = 1L,
                    HasWorldStamp = false
                });
            }

            var result = validator.Validate(items);
            string msg = result.BuildUserFacingReason(maxItemsToList: 3);

            Assert.Contains("Item 0", msg);
            Assert.Contains("Item 2", msg);
            Assert.DoesNotContain("Item 3", msg);
            Assert.Contains("7 more violation(s)", msg);
        }
    }
}
