namespace ValheimHCMod.Core
{
    /// <summary>
    /// Decides when a connected client has taken too long to submit its inventory.
    /// </summary>
    public static class VerificationDeadline
    {
        /// <summary>
        /// Upper bound on loading into the world. The game itself waits 8+ seconds before spawning a
        /// player and slow machines need far longer, so this must not share the verification timeout.
        /// </summary>
        public const float LoadingGraceSeconds = 300f;

        /// <param name="now">Current time in seconds.</param>
        /// <param name="handshakeAt">When the handshake completed, or negative if it has not.</param>
        /// <param name="spawnedAt">When the character spawned, or negative if it has not.</param>
        /// <param name="timeoutSeconds">Time allowed between spawning and submitting the inventory.</param>
        public static bool IsExpired(float now, float handshakeAt, float spawnedAt, float timeoutSeconds)
        {
            if (handshakeAt < 0f)
                return false;

            return spawnedAt >= 0f
                ? now - spawnedAt > timeoutSeconds
                : now - handshakeAt > LoadingGraceSeconds;
        }
    }
}
