using ValheimHCMod.Core;
using Xunit;

namespace ValheimHCMod.Tests
{
    public sealed class VerificationDeadlineTests
    {
        private const float Timeout = 15f;

        [Theory]
        [InlineData(1000f, -1f, -1f, false)] // handshake not finished
        [InlineData(160f, 100f, -1f, false)] // still loading after 60s
        [InlineData(401f, 100f, -1f, true)]  // loading grace exceeded
        [InlineData(170f, 100f, 160f, false)] // spawned 10s ago after a slow load
        [InlineData(176f, 100f, 160f, true)] // spawned 16s ago without reporting
        public void IsExpired_CountsFromSpawnRatherThanHandshake(float now, float handshakeAt, float spawnedAt, bool expected)
        {
            Assert.Equal(expected, VerificationDeadline.IsExpired(now, handshakeAt, spawnedAt, Timeout));
        }
    }
}
