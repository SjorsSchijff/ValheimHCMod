using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using UnityEngine;
using ValheimHCMod.Core;

namespace ValheimHCMod
{
    public sealed class PeerVerificationState
    {
        public ZNetPeer Peer { get; }
        public string Nonce { get; }
        public bool HasClientHello { get; set; }
        public int ClientProtocolVersion { get; set; }
        public string ClientModVersion { get; set; } = string.Empty;
        public float PeerInfoReceivedAt { get; set; } = -1f;
        public float SpawnedAt { get; set; } = -1f;
        public bool InventoryReceived { get; set; }
        public bool Verified { get; set; }
        public bool Denied { get; set; }
        public float DisconnectAt { get; set; } = -1f;
        public long VerifiedPlayerId { get; set; }
        public string VerifiedPlayerName { get; set; } = string.Empty;
        public long InventorySession { get; set; }

        public PeerVerificationState(ZNetPeer peer, string nonce)
        {
            Peer = peer;
            Nonce = nonce;
        }
    }

    public static class ServerVerificationManager
    {
        // Same value as ZRoutedRpc.Everybody. That was a static field in 0.221.4 and is a constant in 1.0, so
        // code compiled against the field crashes at runtime.
        private const long EverybodyTarget = 0L;

        private static readonly Dictionary<ZRpc, PeerVerificationState> PeersByRpc = new Dictionary<ZRpc, PeerVerificationState>();
        private static long _signerWorldUid;
        private static ItemStampSigner? _cachedSigner;
        private static long _skillStoreWorldUid;
        private static WorldSkillStore? _cachedSkillStore;
        private static long _inventoryStoreWorldUid;
        private static WorldInventoryStore? _cachedInventoryStore;

        public static void Reset()
        {
            PeersByRpc.Clear();
            _signerWorldUid = 0;
            _cachedSigner = null;
            _skillStoreWorldUid = 0;
            _cachedSkillStore = null;
            _inventoryStoreWorldUid = 0;
            _cachedInventoryStore = null;
        }

        private static WorldInventoryStore? GetOrInitInventoryStore()
        {
            long worldUid = ZNet.instance != null && ZNet.instance.IsServer() ? ZNet.instance.GetWorldUID() : 0;
            if (worldUid == 0)
                return null;

            if (_cachedInventoryStore != null && _inventoryStoreWorldUid == worldUid)
                return _cachedInventoryStore;

            try
            {
                _cachedInventoryStore = new WorldInventoryStore(Path.Combine(Paths.ConfigPath, OriginConstants.PluginName), worldUid);
                _inventoryStoreWorldUid = worldUid;
                return _cachedInventoryStore;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Cannot load the inventory ledger for world UID {worldUid}: {ex.Message}");
                return null;
            }
        }

        /// <summary>Checks a joining character, or returns null if the server's own records are unavailable.</summary>
        /// <param name="inventorySeal">The seal from the character save, or null if the client is too old to have one.</param>
        public static JoinCheckResult? CheckJoin(
            long playerId, List<ItemOriginRecord> items, List<long> visitedWorldUids, List<SkillEntry> skills, string? inventorySeal)
        {
            var signer = GetOrInitSigner(out long worldUid);
            var skillStore = GetOrInitSkillStore(out _);
            var inventoryStore = GetOrInitInventoryStore();
            if (signer == null || skillStore == null || inventoryStore == null)
                return null;

            var policy = Plugin.ModConfig.BuildPolicy();
            bool playedHereBefore = skillStore.TryGetSnapshot(playerId, out _);
            return new JoinCheckResult(
                new InventoryOriginValidator(worldUid, signer, policy).Validate(items, visitedWorldUids),
                inventorySeal == null
                    ? new InventoryChangeResult()
                    : new InventoryChangeValidator(inventoryStore, signer, worldUid, policy).Validate(playerId, items, inventorySeal, playedHereBefore),
                new SkillProgressionValidator(skillStore, policy).Validate(playerId, skills));
        }

        /// <summary>
        /// Records what an accepted character has now, as the starting point for their next join.
        /// Call only after <see cref="CheckJoin"/> returned a result.
        /// </summary>
        public static byte[] RecordAcceptedCharacter(
            long playerId, string playerName, List<ItemOriginRecord> items, List<SkillEntry> skills, JoinCheckResult check, out long session)
        {
            GetOrInitSkillStore(out _)!.SaveSnapshot(playerId, playerName, skills);
            session = GetOrInitInventoryStore()!.BeginSession(
                playerId, playerName, InventorySnapshot.FromItems(items), check.Inventory.SealedSession);
            return GetOrInitSigner(out long worldUid)!.DeriveSealKey(worldUid, playerId, session);
        }

        /// <summary>
        /// For clients that cannot report their inventory, which only get in when checks are waived or optional.
        /// Their old record would be outdated after this session, so their next checked join starts a new one.
        /// </summary>
        private static void RecordOutdatedClient(long playerId, string playerName, List<SkillEntry> skills)
        {
            GetOrInitSkillStore(out _)!.SaveSnapshot(playerId, playerName, skills);
            GetOrInitInventoryStore()!.Forget(playerId);
        }

        public static void RecordSavedInventory(long playerId, string playerName, long session, string sealText)
        {
            var signer = GetOrInitSigner(out long worldUid);
            var store = GetOrInitInventoryStore();
            if (signer == null || store == null)
                return;

            if (!InventorySeal.TryOpen(sealText, signer, worldUid, playerId, out var seal) || seal!.Session != session)
            {
                Plugin.Log.LogWarning($"Ignored an inventory report from {playerName} that does not belong to their current session.");
                return;
            }

            store.Record(playerId, playerName, seal);
        }

        public static WorldSkillStore? GetOrInitSkillStore(out long worldUid)
        {
            worldUid = 0;
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return null;

            worldUid = ZNet.instance.GetWorldUID();
            if (worldUid == 0)
                return null;

            if (_cachedSkillStore != null && _skillStoreWorldUid == worldUid)
                return _cachedSkillStore;

            string dir = Path.Combine(Paths.ConfigPath, OriginConstants.PluginName);
            try
            {
                _cachedSkillStore = new WorldSkillStore(dir, worldUid);
                _skillStoreWorldUid = worldUid;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Cannot load the skill ledger for world UID {worldUid}: {ex.Message}");
                return null;
            }

            Plugin.Log.LogInfo($"Loaded skill ledger for world UID {worldUid} ({_cachedSkillStore.LedgerFilePath}).");
            return _cachedSkillStore;
        }

        public static void SaveHostSkills(Player player)
        {
            if (player == null || ZNet.instance == null || !ZNet.instance.IsServer())
                return;

            var store = GetOrInitSkillStore(out _);
            if (store == null)
                return;

            long playerId = player.GetPlayerID();
            if (playerId == 0)
                return;

            store.SaveSnapshot(playerId, player.GetPlayerName() ?? "Host", ItemStampHelper.BuildSkillEntries(player));
        }

        public static ItemStampSigner? GetOrInitSigner(out long worldUid)
        {
            worldUid = 0;
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return null;

            worldUid = ZNet.instance.GetWorldUID();
            if (worldUid == 0)
                return null;

            if (_cachedSigner != null && _signerWorldUid == worldUid)
                return _cachedSigner;

            string keyDir = Path.Combine(Paths.ConfigPath, OriginConstants.PluginName);
            try
            {
                byte[] secret = new WorldSecretStore(keyDir).GetOrCreateSecret(worldUid);
                _cachedSigner = new ItemStampSigner(secret);
                _signerWorldUid = worldUid;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Cannot load the signing key for world UID {worldUid}: {ex.Message}");
                return null;
            }

            Plugin.Log.LogInfo($"Initialized world-origin signer for world UID {worldUid} (key stored in {keyDir}).");
            return _cachedSigner;
        }

        public static bool SignItemForHost(ItemDrop.ItemData item)
        {
            if (item == null)
                return false;

            var signer = GetOrInitSigner(out long worldUid);
            if (signer == null || worldUid == 0)
                return false;

            string canonicalId = ItemStampHelper.GetCanonicalItemId(item);
            string sig = signer.ComputeSignature(worldUid, canonicalId, item.m_crafterID);
            ItemStampHelper.WriteStamp(item, worldUid, sig);
            return true;
        }

        public static void OnNewPeer(ZNetPeer peer)
        {
            if (peer?.m_rpc == null || ZNet.instance == null || !ZNet.instance.IsServer())
                return;

            peer.m_rpc.Register<ZPackage>(OriginConstants.RpcClientHello, RPC_ClientHello);
            peer.m_rpc.Register<ZPackage>(OriginConstants.RpcVerifyInventory, RPC_VerifyInventory);
            peer.m_rpc.Register<ZPackage>(OriginConstants.RpcRequestStamp, RPC_RequestStamp);
            peer.m_rpc.Register<ZPackage>(OriginConstants.RpcSyncSkills, RPC_SyncSkills);
            peer.m_rpc.Register<ZPackage>(OriginConstants.RpcInventorySaved, RPC_InventorySaved);
        }

        /// <summary>
        /// Starts verification from scratch. Called for every handshake rather than for every new connection:
        /// a player who rejoins within about 90 seconds of a lost connection gets their old crossplay connection
        /// back, and its previous approval must not carry over to whatever they did in between.
        /// </summary>
        public static void BeginSession(ZRpc rpc)
        {
            ZNetPeer? peer = ZNet.instance != null && ZNet.instance.IsServer() ? ZNet.instance.GetPeer(rpc) : null;
            if (peer == null)
                return;

            // A reused connection still has the previous character, which would start the timeout before loading.
            peer.m_characterID = ZDOID.None;

            string nonce = GenerateNonce();
            var state = new PeerVerificationState(peer, nonce);
            PeersByRpc[peer.m_rpc] = state;

            GetOrInitSigner(out long worldUid);

            var hello = new ZPackage();
            hello.Write(OriginConstants.ProtocolVersion);
            hello.Write(worldUid);
            hello.Write((int)Plugin.ModConfig.Scope.Value);
            hello.Write(Plugin.ModConfig.GrandfatherExistingItems.Value);
            hello.Write(nonce);

            peer.m_rpc.Invoke(OriginConstants.RpcServerHello, hello);
        }

        public static void OnPeerDisconnected(ZNetPeer peer)
        {
            if (peer?.m_rpc == null)
                return;

            PeersByRpc.Remove(peer.m_rpc);
        }

        public static bool CheckPeerInfoAllowed(ZRpc rpc)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return true;

            if (!Plugin.ModConfig.Enabled.Value)
                return true;

            ZNetPeer? peer = ZNet.instance.GetPeer(rpc);
            if (peer == null)
                return true;

            if (!PeersByRpc.TryGetValue(rpc, out var state))
            {
                state = new PeerVerificationState(peer, GenerateNonce());
                PeersByRpc[rpc] = state;
            }

            // Already being disconnected; a repeated handshake must not get through or postpone it.
            if (state.Denied)
                return false;

            if (IsAdminBypass(peer))
            {
                state.Verified = true;
                Plugin.Log.LogInfo($"Admin bypass granted at handshake for {GetPeerLabel(peer)}.");
                return true;
            }

            if (Plugin.ModConfig.RequireClientMod.Value)
            {
                if (!state.HasClientHello)
                {
                    Plugin.Log.LogWarning($"Denying {GetPeerLabel(peer)}: client does not have {OriginConstants.PluginName} installed.");
                    state.Denied = true;
                    rpc.Invoke("Error", (int)ZNet.ConnectionStatus.ErrorVersion);
                    ScheduleDisconnect(state, 1.0f);
                    return false;
                }

                if (state.ClientProtocolVersion != OriginConstants.ProtocolVersion)
                {
                    Plugin.Log.LogWarning(
                        $"Denying {GetPeerLabel(peer)}: protocol mismatch (client={state.ClientProtocolVersion}, server={OriginConstants.ProtocolVersion}).");
                    state.Denied = true;
                    rpc.Invoke("Error", (int)ZNet.ConnectionStatus.ErrorVersion);
                    ScheduleDisconnect(state, 1.0f);
                    return false;
                }
            }

            state.PeerInfoReceivedAt = Time.realtimeSinceStartup;
            return true;
        }

        public static void Update()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return;

            if (PeersByRpc.Count == 0)
                return;

            float now = Time.realtimeSinceStartup;
            float timeoutSec = Mathf.Max(5f, Plugin.ModConfig.VerificationTimeoutSeconds.Value);
            List<PeerVerificationState>? toDisconnect = null;

            foreach (var state in PeersByRpc.Values)
            {
                if (state.DisconnectAt > 0f && now >= state.DisconnectAt)
                {
                    toDisconnect ??= new List<PeerVerificationState>();
                    toDisconnect.Add(state);
                    continue;
                }

                if (state.SpawnedAt < 0f && !state.Peer.m_characterID.IsNone())
                {
                    state.SpawnedAt = now;
                }

                if (Plugin.ModConfig.Enabled.Value &&
                    Plugin.ModConfig.RequireClientMod.Value &&
                    !state.Verified &&
                    !state.Denied &&
                    VerificationDeadline.IsExpired(now, state.PeerInfoReceivedAt, state.SpawnedAt, timeoutSec))
                {
                    Plugin.Log.LogWarning($"Denying {GetPeerLabel(state.Peer)}: inventory verification timed out.");
                    DenyPeer(state, "Access denied: inventory verification timed out.");
                }
            }

            if (toDisconnect != null)
            {
                foreach (var state in toDisconnect)
                {
                    PeersByRpc.Remove(state.Peer.m_rpc);
                    ZNet.instance.Disconnect(state.Peer);
                }
            }
        }

        private static void RPC_ClientHello(ZRpc rpc, ZPackage pkg)
        {
            if (!PeersByRpc.TryGetValue(rpc, out var state))
                return;

            try
            {
                int protocolVersion = pkg.ReadInt();
                string modVersion = pkg.ReadString();
                state.HasClientHello = true;
                state.ClientProtocolVersion = protocolVersion;
                state.ClientModVersion = modVersion;
                Plugin.Log.LogDebug(
                    $"Received client hello from {GetPeerLabel(state.Peer)} (v{modVersion}, proto {protocolVersion}).");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Malformed ClientHello from {GetPeerLabel(state.Peer)}: {ex.Message}");
            }
        }

        private static void RPC_VerifyInventory(ZRpc rpc, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return;

            if (!PeersByRpc.TryGetValue(rpc, out var state))
                return;

            // One report per connection: the nonce is single-use.
            if (state.Denied || state.InventoryReceived)
                return;

            state.InventoryReceived = true;

            try
            {
                string nonce = pkg.ReadString();
                long playerId = pkg.ReadLong();
                string playerName = pkg.ReadString();

                var items = ItemStampHelper.DeserializeRecords(pkg);

                int worldHistoryCount = pkg.ReadInt();
                var visitedWorldUids = new List<long>(worldHistoryCount > 0 && worldHistoryCount < 10000 ? worldHistoryCount : 0);
                for (int i = 0; i < worldHistoryCount; i++)
                {
                    visitedWorldUids.Add(pkg.ReadLong());
                }

                var skills = ItemStampHelper.DeserializeSkills(pkg);
                bool reportsInventory = state.ClientProtocolVersion >= OriginConstants.InventorySealProtocolVersion;
                string? inventorySeal = reportsInventory ? pkg.ReadString() : null;
                bool enabled = Plugin.ModConfig.Enabled.Value;

                if (enabled && !string.Equals(nonce, state.Nonce, StringComparison.Ordinal))
                {
                    Plugin.Log.LogWarning($"Denying {playerName} ({GetPeerLabel(state.Peer)}): verification nonce mismatch.");
                    DenyPeer(state, "Access denied: invalid verification session nonce.");
                    return;
                }

                JoinCheckResult? check = CheckJoin(playerId, items, visitedWorldUids, skills, inventorySeal);
                if (check == null)
                {
                    if (!enabled)
                    {
                        MarkVerified(state, playerId, playerName);
                        SendVerifyResult(rpc, allowed: true, reason: string.Empty, grants: null);
                        return;
                    }

                    Plugin.Log.LogError($"Denying {playerName} ({GetPeerLabel(state.Peer)}): the server's own records are unavailable (see earlier errors).");
                    DenyPeer(state, "Access denied: the server cannot verify inventories right now. Please contact the server admin.");
                    return;
                }

                // Even when nothing is enforced, keep the records current so that turning checks on later is safe.
                bool waived = !enabled || IsAdminBypass(state.Peer);

                // Tell everyone if this character entered another world (even when every item in their bag is from
                // this server), or brings items or skills from outside it.
                if (enabled && Plugin.ModConfig.AnnounceForeignWorldVisitors.Value)
                {
                    BroadcastAlert(waived
                        ? check.Items.BuildForeignWorldShout(playerName, admitted: true)
                        : check.BuildShout(playerName));
                }

                if (!waived && !check.Allowed)
                {
                    Plugin.Log.LogWarning($"Denying access to {playerName} ({GetPeerLabel(state.Peer)}):");
                    foreach (string violation in check.DescribeViolations())
                    {
                        Plugin.Log.LogWarning($"  - {violation}");
                    }

                    DenyPeer(state, check.BuildUserFacingReason());
                    return;
                }

                long session = 0;
                byte[]? sealKey = null;
                if (reportsInventory)
                {
                    sealKey = RecordAcceptedCharacter(playerId, playerName, items, skills, check, out session);
                }
                else
                {
                    RecordOutdatedClient(playerId, playerName, skills);
                }

                MarkVerified(state, playerId, playerName);
                state.InventorySession = session;

                var grants = waived ? null : check.Items.GrandfatherGrants;
                Plugin.Log.LogInfo(
                    $"Verified {playerName} ({GetPeerLabel(state.Peer)}): {items.Count} item(s) and {skills.Count} skill(s) " +
                    (waived ? "recorded without checks." : $"passed, {grants!.Count} item(s) grandfathered."));
                SendVerifyResult(rpc, allowed: true, reason: string.Empty, grants, session, sealKey);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Error verifying inventory for {GetPeerLabel(state.Peer)}: {ex}");
                DenyPeer(state, "Access denied: failed to validate inventory data.");
            }
        }

        private static void RPC_RequestStamp(ZRpc rpc, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return;

            if (!PeersByRpc.TryGetValue(rpc, out var state))
                return;

            if (!state.Verified || state.Denied)
            {
                Plugin.Log.LogWarning($"Rejected stamp request from unverified/denied peer {GetPeerLabel(state.Peer)}.");
                return;
            }

            try
            {
                int requestId = pkg.ReadInt();
                string canonicalItemId = ItemStampSigner.NormalizeItemId(pkg.ReadString());
                long crafterId = pkg.ReadLong();

                var signer = GetOrInitSigner(out long worldUid);
                if (signer == null || worldUid == 0)
                    return;

                string signature = signer.ComputeSignature(worldUid, canonicalItemId, crafterId);

                var resp = new ZPackage();
                resp.Write(requestId);
                resp.Write(worldUid);
                resp.Write(canonicalItemId);
                resp.Write(crafterId);
                resp.Write(signature);

                rpc.Invoke(OriginConstants.RpcStampResponse, resp);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Malformed stamp request from {GetPeerLabel(state.Peer)}: {ex.Message}");
            }
        }

        private static void RPC_SyncSkills(ZRpc rpc, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
                return;

            if (!PeersByRpc.TryGetValue(rpc, out var state))
                return;

            if (!state.Verified || state.Denied)
                return;

            try
            {
                long playerId = pkg.ReadLong();
                string playerName = pkg.ReadString();
                string trigger = pkg.ReadString();
                var skills = ItemStampHelper.DeserializeSkills(pkg);

                // VerifiedPlayerId is 0 until this peer's inventory report arrives (possible with an admin bypass).
                if (state.VerifiedPlayerId == 0 || playerId != state.VerifiedPlayerId)
                {
                    Plugin.Log.LogWarning(
                        $"Ignored skill sync with mismatched player ID ({playerId} != {state.VerifiedPlayerId}) from {GetPeerLabel(state.Peer)}.");
                    return;
                }

                var skillStore = GetOrInitSkillStore(out _);
                if (skillStore == null)
                    return;

                skillStore.SaveSnapshot(playerId, string.IsNullOrWhiteSpace(playerName) ? state.VerifiedPlayerName : playerName, skills);
                Plugin.Log.LogDebug(
                    $"Recorded {skills.Count} skill(s) for {playerName} ({playerId}) on {trigger}.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Malformed skill sync from {GetPeerLabel(state.Peer)}: {ex.Message}");
            }
        }

        private static void RPC_InventorySaved(ZRpc rpc, ZPackage pkg)
        {
            if (!PeersByRpc.TryGetValue(rpc, out var state) || !state.Verified || state.Denied || state.InventorySession == 0)
                return;

            try
            {
                RecordSavedInventory(state.VerifiedPlayerId, state.VerifiedPlayerName, state.InventorySession, pkg.ReadString());
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Could not record the inventory of {GetPeerLabel(state.Peer)}: {ex.Message}");
            }
        }

        public static void BroadcastAlert(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            Plugin.Log.LogWarning($"BROADCASTING ALERT: {message}");

            try
            {
                SendAlert(message);
            }
            catch (Exception ex)
            {
                // An alert that cannot be shown must not decide whether someone gets in.
                Plugin.Log.LogError($"Could not send the alert: {ex}");
            }
        }

        private static void SendAlert(string message)
        {
            // 1. Chat line so it persists in chat history. This uses our own RPC because the game drops
            //    "ChatMessage" shouts whose sender is not a real platform user, such as the server.
            foreach (var state in PeersByRpc.Values)
            {
                if (!state.HasClientHello)
                    continue;

                var pkg = new ZPackage();
                pkg.Write(message);
                state.Peer.m_rpc.Invoke(OriginConstants.RpcAlert, pkg);
            }

            ClientVerificationManager.ShowAlertInChat(message); // no-op on a dedicated server

            // 2. Center-screen banner to every player currently in the world. Last, because it relies on the game's
            //    own message: if an update breaks that, the chat line has already been sent.
            ZRoutedRpc.instance?.InvokeRoutedRPC(
                EverybodyTarget,
                "ShowMessage",
                (int)MessageHud.MessageType.Center,
                message);
        }

        private static void MarkVerified(PeerVerificationState state, long playerId, string playerName)
        {
            state.Verified = true;
            state.VerifiedPlayerId = playerId;
            state.VerifiedPlayerName = playerName;
        }

        private static void DenyPeer(PeerVerificationState state, string reason)
        {
            state.Denied = true;
            state.Verified = false;
            SendVerifyResult(state.Peer.m_rpc, allowed: false, reason: reason, grants: null);
            ScheduleDisconnect(state, 1.5f);
        }

        private static void ScheduleDisconnect(PeerVerificationState state, float delaySeconds)
        {
            state.DisconnectAt = Time.realtimeSinceStartup + delaySeconds;
        }

        private static void SendVerifyResult(ZRpc rpc, bool allowed, string reason, List<GrandfatherGrant>? grants,
            long inventorySession = 0, byte[]? sealKey = null)
        {
            var pkg = new ZPackage();
            pkg.Write(allowed);
            pkg.Write(reason ?? string.Empty);

            int count = grants?.Count ?? 0;
            pkg.Write(count);
            if (grants != null)
            {
                foreach (var g in grants)
                {
                    pkg.Write(g.InventoryIndex);
                    pkg.Write(g.CanonicalItemId ?? string.Empty);
                    pkg.Write(g.CrafterId);
                    pkg.Write(g.WorldUid);
                    pkg.Write(g.Signature ?? string.Empty);
                }
            }

            pkg.Write(inventorySession);
            pkg.Write(sealKey ?? Array.Empty<byte>());

            rpc.Invoke(OriginConstants.RpcVerifyResult, pkg);
        }

        private static bool IsAdminBypass(ZNetPeer peer)
        {
            if (!Plugin.ModConfig.BypassForAdmins.Value || ZNet.instance == null)
                return false;

            string? hostName = peer.m_socket?.GetHostName();
            if (string.IsNullOrEmpty(hostName))
                return false;

            return ZNet.instance.IsAdmin(hostName);
        }

        private static string GetPeerLabel(ZNetPeer peer)
        {
            string name = string.IsNullOrEmpty(peer.m_playerName) ? "unknown" : peer.m_playerName;
            string endpoint = peer.m_socket?.GetEndPointString() ?? "unknown";
            return $"{name}@{endpoint}";
        }

        private static string GenerateNonce()
        {
            byte[] bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return BitConverter.ToString(bytes).Replace("-", string.Empty);
        }
    }
}
