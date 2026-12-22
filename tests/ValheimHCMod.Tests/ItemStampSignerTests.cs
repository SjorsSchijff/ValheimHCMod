using System;
using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    public sealed class ItemStampSignerTests
    {
        private static byte[] MakeKey(byte fill)
        {
            var key = new byte[32];
            Array.Fill(key, fill);
            return key;
        }

        [Fact]
        public void ComputeAndVerify_ValidInputs_ReturnsTrue()
        {
            var signer = new ItemStampSigner(MakeKey(0x42));
            string sig = signer.ComputeSignature(123456789L, "SwordIron", 99887766L);

            Assert.False(string.IsNullOrWhiteSpace(sig));
            Assert.True(signer.VerifySignature(123456789L, "SwordIron", 99887766L, sig));
        }

        [Fact]
        public void Verify_DifferentWorldUid_ReturnsFalse()
        {
            var signer = new ItemStampSigner(MakeKey(0x42));
            string sig = signer.ComputeSignature(111L, "SwordIron", 99887766L);

            Assert.False(signer.VerifySignature(222L, "SwordIron", 99887766L, sig));
        }

        [Fact]
        public void Verify_DifferentItemPrefab_ReturnsFalse()
        {
            var signer = new ItemStampSigner(MakeKey(0x42));
            string clubSig = signer.ComputeSignature(111L, "Club", 99887766L);

            // Copying a legitimate Club signature onto SwordMistwalker must fail.
            Assert.False(signer.VerifySignature(111L, "SwordMistwalker", 99887766L, clubSig));
        }

        [Fact]
        public void Verify_DifferentCrafterId_ReturnsFalse()
        {
            var signer = new ItemStampSigner(MakeKey(0x42));
            string sig = signer.ComputeSignature(111L, "SwordIron", 1001L);

            Assert.False(signer.VerifySignature(111L, "SwordIron", 1002L, sig));
        }

        [Fact]
        public void Verify_DifferentServerSecret_ReturnsFalse()
        {
            var signerA = new ItemStampSigner(MakeKey(0x11));
            var signerB = new ItemStampSigner(MakeKey(0x22));

            string sig = signerA.ComputeSignature(111L, "SwordIron", 1001L);
            Assert.False(signerB.VerifySignature(111L, "SwordIron", 1001L, sig));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("not-valid-base64!!!")]
        [InlineData("AAAA")]
        public void Verify_MalformedOrEmptySignature_ReturnsFalse(string? badSig)
        {
            var signer = new ItemStampSigner(MakeKey(0x42));
            Assert.False(signer.VerifySignature(111L, "SwordIron", 1001L, badSig));
        }

        [Fact]
        public void Constructor_RejectsShortKey()
        {
            Assert.Throws<ArgumentException>(() => new ItemStampSigner(new byte[8]));
        }
    }
}
