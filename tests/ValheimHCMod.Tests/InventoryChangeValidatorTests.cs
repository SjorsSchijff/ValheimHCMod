using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    /// <summary>Plays out joins, saves and visits to other worlds with the same calls the mod makes.</summary>
    public sealed class InventoryChangeValidatorTests : IDisposable
    {
        private const long WorldUid = 555555L;
        private const long PlayerId = 200002L;

        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ValheimHCInventory_" + Guid.NewGuid().ToString("N"));
        private readonly ItemStampSigner _signer = new ItemStampSigner(Enumerable.Repeat((byte)7, 32).ToArray());
        private readonly VerificationPolicy _policy = new VerificationPolicy();
        private WorldInventoryStore _server;

        public InventoryChangeValidatorTests()
        {
            _server = new WorldInventoryStore(_tempDir, WorldUid);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        private sealed record SaveFile(ItemOriginRecord[] Items, string Seal);

        private static ItemOriginRecord Item(string id, int stack = 1, int quality = 1) =>
            new ItemOriginRecord { CanonicalItemId = id, DisplayName = id, Stack = stack, Quality = quality };

        private static readonly ItemOriginRecord[] NewCharacter = { Item("ArmorRagsChest"), Item("Torch") };

        private void RestartServer() => _server = new WorldInventoryStore(_tempDir, WorldUid);

        private InventoryChangeResult Check(SaveFile save, bool playedHereBefore = true, long playerId = PlayerId) =>
            new InventoryChangeValidator(_server, _signer, WorldUid, _policy).Validate(playerId, save.Items, save.Seal, playedHereBefore);

        private InventorySealSession Join(SaveFile save, bool playedHereBefore = true)
        {
            var result = Check(save, playedHereBefore);
            Assert.True(result.Allowed, result.BuildUserFacingReason());
            long session = _server.BeginSession(PlayerId, "Bjorn", InventorySnapshot.FromItems(save.Items), result.SealedSession);
            return new InventorySealSession(_signer.DeriveSealKey(WorldUid, PlayerId, session), WorldUid, PlayerId, session);
        }

        private SaveFile Save(InventorySealSession session, ItemOriginRecord[] items, bool reachesServer = true)
        {
            string text = session.Seal(InventorySnapshot.FromItems(items));
            if (reachesServer)
            {
                Assert.True(InventorySeal.TryOpen(text, _signer, WorldUid, PlayerId, out var seal));
                _server.Record(PlayerId, "Bjorn", seal!);
            }
            return new SaveFile(items, text);
        }

        private SaveFile PlayAndLeave(params ItemOriginRecord[] items) =>
            Save(Join(new SaveFile(NewCharacter, ""), playedHereBefore: false), items);

        [Fact]
        public void SameInventory_IsAllowed_AlsoAfterServerRestart()
        {
            var save = PlayAndLeave(Item("Wood", 50), Item("SwordIron", quality: 2));
            Join(save);
            RestartServer();
            Join(save);
        }

        [Fact]
        public void MoreOfAResource_IsDenied_EvenOnAnExistingStack()
        {
            var save = PlayAndLeave(Item("Wood", 1));
            var extra = Assert.Single(Check(save with { Items = new[] { Item("Wood", 50) } }).Extras);
            Assert.Equal(("Wood", 50L, 1L), (extra.ItemId, extra.Count, extra.KnownCount));
        }

        [Fact]
        public void NewItemAndUpgradedItem_AreDenied()
        {
            var save = PlayAndLeave(Item("SwordIron", quality: 1));
            Assert.False(Check(save with { Items = new[] { Item("SwordIron", quality: 1), Item("IronOre", 3) } }).Allowed);
            Assert.False(Check(save with { Items = new[] { Item("SwordIron", quality: 2) } }).Allowed);
        }

        [Fact]
        public void FewerItemsAndRearrangedStacks_AreAllowed()
        {
            var save = PlayAndLeave(Item("Wood", 50), Item("Wood", 20), Item("Stone", 5));
            Assert.True(Check(save with { Items = new[] { Item("Wood", 30), Item("Wood", 40) } }).Allowed);
        }

        [Fact]
        public void NewCharacter_CanOnlyBringOneOfEachStartingItem()
        {
            Assert.True(Check(new SaveFile(NewCharacter, ""), playedHereBefore: false).Allowed);

            var withWood = Check(new SaveFile(NewCharacter.Append(Item("Wood", 10)).ToArray(), ""), playedHereBefore: false);
            Assert.False(withWood.Allowed);
            Assert.True(withWood.IsNewCharacter);
            Assert.False(Check(new SaveFile(new[] { Item("Torch", 2) }, ""), playedHereBefore: false).Allowed);
        }

        [Fact]
        public void CharacterFromBeforeThisCheck_KeepsTheirItemsOnce()
        {
            var old = new SaveFile(new[] { Item("Wood", 40) }, "");
            Join(old);
            Assert.False(Check(old with { Items = new[] { Item("Wood", 41) } }).Allowed);
        }

        [Fact]
        public void ConnectionLostBeforeTheReportArrived_KeepsTheNewItems()
        {
            var first = PlayAndLeave(Item("Wood", 10));
            var latest = Save(Join(first), new[] { Item("Wood", 80) }, reachesServer: false);
            Assert.True(Check(latest).Allowed);
        }

        [Fact]
        public void CrashBeforeTheFirstSave_ReturnsToThePreviousSave()
        {
            var save = PlayAndLeave(Item("Wood", 10));
            Join(save); // crashes: nothing new on disk
            Join(save);
        }

        [Fact]
        public void OldSavePutBack_IsDeniedOnlyIfItBringsBackItems()
        {
            var rich = PlayAndLeave(Item("Wood", 50), Item("Stone", 5));
            var stored = Save(Join(rich), new[] { Item("Stone", 5) }); // the wood is now in a chest
            Assert.False(Check(rich).Allowed);
            Assert.True(Check(stored).Allowed);
            Assert.True(Check(rich with { Items = new[] { Item("Stone", 5) } }).Allowed);
        }

        [Fact]
        public void ItemsLeftInAnotherWorld_CannotBeFetchedLater()
        {
            var save = PlayAndLeave(Item("Wood", 50));
            var emptied = save with { Items = Array.Empty<ItemOriginRecord>() };
            Join(emptied); // crashes before saving, so the save still has the old seal for 50 wood
            Assert.False(Check(save).Allowed);
        }

        [Fact]
        public void RemovedOrEditedSeal_DoesNotHelp()
        {
            var save = PlayAndLeave(Item("Wood", 1));
            var cheated = new[] { Item("Wood", 99) };
            Assert.False(Check(new SaveFile(cheated, "")).Allowed);
            Assert.False(Check(new SaveFile(cheated, save.Seal.Replace("Wood:1:1", "Wood:1:99"))).Allowed);
        }

        [Fact]
        public void SealIsBoundToCharacterAndWorld()
        {
            var save = PlayAndLeave(Item("Wood", 50));
            Assert.True(InventorySeal.TryOpen(save.Seal, _signer, WorldUid, PlayerId, out _));
            Assert.False(InventorySeal.TryOpen(save.Seal, _signer, WorldUid, PlayerId + 1, out _));
            Assert.False(InventorySeal.TryOpen(save.Seal, _signer, WorldUid + 1, PlayerId, out _));
        }

        [Fact]
        public void LostLedger_FallsBackToTheSeal_AndKeepsSessionsMovingForward()
        {
            var save = Save(Join(PlayAndLeave(Item("Wood", 5))), new[] { Item("Wood", 9) });
            File.Delete(_server.LedgerFilePath);
            RestartServer();

            Assert.False(Check(save with { Items = new[] { Item("Wood", 10) } }, playedHereBefore: false).Allowed);
            var next = Save(Join(save, playedHereBefore: false), new[] { Item("Wood", 2) });
            Assert.True(Check(next).Allowed);
            Assert.False(Check(save).Allowed);
        }

        [Fact]
        public void LateReportFromAnEarlierSave_DoesNotOverwriteANewerRecord()
        {
            var session = Join(new SaveFile(NewCharacter, ""), playedHereBefore: false);
            var older = Save(session, new[] { Item("Wood", 50) }, reachesServer: false);
            Save(session, new[] { Item("Wood", 1) });
            Assert.True(InventorySeal.TryOpen(older.Seal, _signer, WorldUid, PlayerId, out var late));
            _server.Record(PlayerId, "Bjorn", late!);
            Assert.False(Check(older).Allowed);
        }

        [Fact]
        public void MigrationModeAndDisabledCheck_AcceptEverything()
        {
            var save = PlayAndLeave(Item("Wood", 1)) with { Items = new[] { Item("Wood", 99) } };
            _policy.GrandfatherExistingItems = true;
            Assert.True(Check(save).Allowed);
            _policy.GrandfatherExistingItems = false;
            Assert.False(Check(save).Allowed);
            _policy.CheckInventoryChanges = false;
            Assert.True(Check(save).Allowed);
        }

        [Fact]
        public void UnusualItemAndPlayerNames_SurviveTheLedgerAndSeal()
        {
            var items = new[] { Item("Odd|name:1,2 ø", 3), Item("$item_modded", 2, 4) };
            long session = _server.BeginSession(PlayerId, "Bj|orn\n#", InventorySnapshot.FromItems(items));
            RestartServer();
            Assert.True(_server.TryGet(PlayerId, out var entry));
            Assert.Equal(session, entry.Session);
            Assert.Empty(InventorySnapshot.FromItems(items).FindExtras(entry.Items));
            Join(Save(Join(new SaveFile(items, "")), items));
        }

        [Fact]
        public void FailedWrite_LeavesMemoryAsItWasOnDisk()
        {
            var save = PlayAndLeave(Item("Wood", 5));
            Assert.True(_server.TryGet(PlayerId, out var before));

            Directory.CreateDirectory(_server.LedgerFilePath + ".tmp"); // makes the write fail
            Assert.ThrowsAny<Exception>(() => _server.BeginSession(PlayerId, "Bjorn", InventorySnapshot.FromItems(save.Items)));
            Assert.ThrowsAny<Exception>(() => _server.BeginSession(PlayerId + 1, "Astrid", InventorySnapshot.StartingItems()));

            Assert.True(_server.TryGet(PlayerId, out var after));
            Assert.Same(before, after);
            Assert.False(_server.TryGet(PlayerId + 1, out _));
        }

        [Fact]
        public void ForgottenCharacter_StartsANewRecordAtTheNextJoin_AlsoAfterRestart()
        {
            var save = PlayAndLeave(Item("Wood", 5)) with { Items = new[] { Item("Wood", 60) } };
            Assert.False(Check(save).Allowed);
            _server.Forget(PlayerId);
            RestartServer();
            Join(save);
            Assert.False(Check(save with { Items = new[] { Item("Wood", 61) } }).Allowed);
        }

        [Fact]
        public void Messages_NameTheItemAndTheAllowedAmount()
        {
            var save = PlayAndLeave(Item("Wood", 1));
            var inventory = Check(save with { Items = new[] { Item("Wood", 50), Item("Stone", 5) } });
            var check = new JoinCheckResult(new InventoryValidationResult(), inventory, new SkillValidationResult());

            Assert.False(check.Allowed);
            Assert.Contains("- Wood: 50 (allowed: 1)", check.BuildUserFacingReason());
            Assert.Equal(
                "[HC ALERT] Bjorn tried to join with items from outside this server (Stone: 5 (allowed: 0), +1 more) and was denied access!",
                check.BuildShout("Bjorn"));
            Assert.Equal(2, check.DescribeViolations().Count());
        }
    }
}
