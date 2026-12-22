using System;
using System.Collections.Generic;
using ValheimHCMod.Core;

namespace ValheimHCMod
{
    public static class ClientVerificationManager
    {
        private sealed class PendingStampRequest
        {
            public WeakReference<ItemDrop.ItemData> ItemRef { get; }
            public string CanonicalItemId { get; }
            public long CrafterId { get; }

            public PendingStampRequest(ItemDrop.ItemData item, string canonicalItemId, long crafterId)
            {
                ItemRef = new WeakReference<ItemDrop.ItemData>(item);
                CanonicalItemId = canonicalItemId;
                CrafterId = crafterId;
            }
        }

        private static readonly Dictionary<int, PendingStampRequest> PendingStamps = new Dictionary<int, PendingStampRequest>();
        private static readonly List<ItemDrop.ItemData> SubmittedItems = new List<ItemDrop.ItemData>();
        private static int _nextStampRequestId = 1;
        private static InventorySealSession? _sealSession;
        private static long _hostSession;
        private static long _submittedPlayerId;
        private static int _serverProtocolVersion;

        public static bool ServerHasMod { get; private set; }
        public static long ActiveWorldUid { get; private set; }
        public static VerificationScope ActiveScope { get; private set; } = VerificationScope.CraftedOnly;
        public static bool IsVerified { get; private set; }
        public static bool IsAwaitingVerification { get; private set; }
        public static bool VerificationSubmitted { get; private set; }
        public static bool ClientHelloSent { get; private set; }
        public static string ServerNonce { get; private set; } = string.Empty;

        /// <summary>
        /// Survives scene transition back to FejdStartup so the connection-failed dialog can display it.
        /// </summary>
        public static string? PendingDisconnectMessage { get; set; }

        public static bool CanStampItems
        {
            get
            {
                if (ZNet.instance == null)
                    return false;

                // The host needs IsVerified too: its inventory is loaded through the same patched methods,
                // and stamping it then would sign foreign items before they are checked.
                return IsVerified && (ServerHasMod || ZNet.instance.IsServer());
            }
        }

        public static void ResetSession()
        {
            ServerHasMod = false;
            ActiveWorldUid = 0;
            ActiveScope = Plugin.ModConfig.Scope.Value;
            IsVerified = false;
            IsAwaitingVerification = false;
            VerificationSubmitted = false;
            ClientHelloSent = false;
            ServerNonce = string.Empty;
            _sealSession = null;
            _submittedPlayerId = 0;
            _serverProtocolVersion = 0;
            PendingStamps.Clear();
            SubmittedItems.Clear();
        }

        public static void OnNewClientConnection(ZNetPeer serverPeer)
        {
            if (serverPeer?.m_rpc == null)
                return;

            ResetSession();

            serverPeer.m_rpc.Register<ZPackage>(OriginConstants.RpcServerHello, RPC_ServerHello);
            serverPeer.m_rpc.Register<ZPackage>(OriginConstants.RpcVerifyResult, RPC_VerifyResult);
            serverPeer.m_rpc.Register<ZPackage>(OriginConstants.RpcStampResponse, RPC_StampResponse);
            serverPeer.m_rpc.Register<ZPackage>(OriginConstants.RpcAlert, RPC_Alert);

            EnsureClientHelloSent(serverPeer.m_rpc);
        }

        public static void EnsureClientHelloSent(ZRpc? rpc)
        {
            if (rpc == null || ClientHelloSent)
                return;

            var pkg = new ZPackage();
            pkg.Write(OriginConstants.ProtocolVersion);
            pkg.Write(OriginConstants.PluginVersion);
            rpc.Invoke(OriginConstants.RpcClientHello, pkg);
            ClientHelloSent = true;
        }

        public static void OnLocalPlayerSpawned(Player player)
        {
            if (player == null || ZNet.instance == null || Game.instance == null)
                return;

            if (ZNet.instance.IsServer())
            {
                HandleHostSpawn(player);
                return;
            }

            if (!ServerHasMod)
            {
                Plugin.Log.LogWarning($"This server does not run {OriginConstants.PluginName} (or did not announce it); nothing is checked or stamped.");
                IsVerified = true;
                IsAwaitingVerification = false;
                return;
            }

            if (IsVerified || VerificationSubmitted)
                return;

            SubmitInventoryToServer(player);
        }

        /// <summary>
        /// Requests stamps for unstamped items of the given type in the local player's inventory. Works on
        /// the inventory rather than the added item, because adding can merge, split or clone stacks.
        /// </summary>
        public static void StampInventoryItems(Inventory inventory, string canonicalItemId)
        {
            if (!CanStampItems)
                return;

            foreach (var item in inventory.GetAllItems())
            {
                if (string.Equals(ItemStampHelper.GetCanonicalItemId(item), canonicalItemId, StringComparison.Ordinal))
                {
                    RequestStampForItem(item);
                }
            }
        }

        public static void RequestStampForItem(ItemDrop.ItemData? item)
        {
            if (item == null || ZNet.instance == null)
                return;

            if (!CanStampItems || !VerificationPolicy.IsStampable(ActiveScope, item.m_crafterID) || HasPendingStamp(item))
                return;

            // Never overwrite an existing stamp from a different world.
            if (ItemStampHelper.TryReadStamp(item, out long existingWorldUid, out string existingSig))
            {
                if (existingWorldUid != 0 && ActiveWorldUid != 0 && existingWorldUid != ActiveWorldUid)
                {
                    Plugin.Log.LogWarning(
                        $"Refusing to overwrite foreign world stamp ({existingWorldUid}) on {ItemStampHelper.GetCanonicalItemId(item)}.");
                    return;
                }

                if (existingWorldUid == ActiveWorldUid && !string.IsNullOrEmpty(existingSig))
                    return;
            }

            if (ZNet.instance.IsServer())
            {
                ActiveWorldUid = ZNet.instance.GetWorldUID();
                ServerVerificationManager.SignItemForHost(item);
                return;
            }

            ZRpc? serverRpc = ZNet.instance.GetServerRPC();
            if (serverRpc == null)
                return;

            int requestId = _nextStampRequestId++;
            string canonicalId = ItemStampHelper.GetCanonicalItemId(item);
            PendingStamps[requestId] = new PendingStampRequest(item, canonicalId, item.m_crafterID);

            var pkg = new ZPackage();
            pkg.Write(requestId);
            pkg.Write(canonicalId);
            pkg.Write(item.m_crafterID);
            serverRpc.Invoke(OriginConstants.RpcRequestStamp, pkg);
        }

        private static bool HasPendingStamp(ItemDrop.ItemData item)
        {
            foreach (var pending in PendingStamps.Values)
            {
                if (pending.ItemRef.TryGetTarget(out var target) && ReferenceEquals(target, item))
                    return true;
            }
            return false;
        }

        private static void HandleHostSpawn(Player player)
        {
            long worldUid = ZNet.instance.GetWorldUID();
            ActiveWorldUid = worldUid;
            ActiveScope = Plugin.ModConfig.Scope.Value;

            if (IsVerified)
                return;

            long playerId = ResolvePlayerId(player);
            string hostName = player.GetPlayerName() ?? "Host";
            var records = BuildInventoryRecords(player);
            var skills = ItemStampHelper.BuildSkillEntries(player);
            bool enabled = Plugin.ModConfig.Enabled.Value;
            JoinCheckResult? check = ServerVerificationManager.CheckJoin(
                playerId, records, ReadVisitedWorldUids(), skills, ReadInventorySeal(player));

            if (enabled && Plugin.ModConfig.EnforceOnHost.Value)
            {
                if (check == null)
                {
                    Plugin.Log.LogError("Host denied access by EnforceOnHost: this world's records are unavailable (see earlier errors).");
                    DenyLocalClient("Access denied: this world's own records cannot be read. See the BepInEx log for details.");
                    return;
                }

                // Without EnforceOnHost there is nothing to announce: the host is alone when they spawn.
                if (Plugin.ModConfig.AnnounceForeignWorldVisitors.Value)
                {
                    ServerVerificationManager.BroadcastAlert(check.BuildShout(hostName));
                }

                if (!check.Allowed)
                {
                    string reason = check.BuildUserFacingReason();
                    Plugin.Log.LogWarning($"Host denied access by EnforceOnHost: {reason}");
                    DenyLocalClient(reason);
                    return;
                }
            }

            if (check != null)
            {
                if (enabled)
                {
                    ApplyGrandfatherGrants(player.GetInventory(), check.Items.GrandfatherGrants);
                }

                // Also while disabled, so that turning the checks on later does not deny honest players.
                byte[] sealKey = ServerVerificationManager.RecordAcceptedCharacter(
                    playerId, hostName, records, skills, check, out _hostSession);
                _sealSession = new InventorySealSession(sealKey, worldUid, playerId, _hostSession);
            }

            IsVerified = true;
            IsAwaitingVerification = false;
            PendingDisconnectMessage = null;
        }

        public static void SyncCurrentSkillsToServer(Player? player, string trigger)
        {
            if (player == null || ZNet.instance == null)
                return;

            if (!IsVerified)
                return;

            if (ZNet.instance.IsServer())
            {
                ServerVerificationManager.SaveHostSkills(player);
                return;
            }

            if (!ServerHasMod)
                return;

            ZRpc? serverRpc = ZNet.instance.GetServerRPC();
            if (serverRpc == null)
                return;

            long playerId = ResolvePlayerId(player);
            if (playerId == 0)
                return;

            var skills = ItemStampHelper.BuildSkillEntries(player);
            var pkg = new ZPackage();
            pkg.Write(playerId);
            pkg.Write(player.GetPlayerName() ?? string.Empty);
            pkg.Write(trigger ?? "sync");
            ItemStampHelper.SerializeSkills(pkg, skills);

            serverRpc.Invoke(OriginConstants.RpcSyncSkills, pkg);
        }

        private static long ResolvePlayerId(Player player)
        {
            long id = player.GetPlayerID();
            if (id == 0 && Game.instance?.GetPlayerProfile() != null)
            {
                id = Game.instance.GetPlayerProfile().GetPlayerID();
            }
            return id;
        }

        private static void SubmitInventoryToServer(Player player)
        {
            ZRpc? serverRpc = ZNet.instance?.GetServerRPC();
            if (serverRpc == null)
                return;

            VerificationSubmitted = true;
            IsAwaitingVerification = true;

            long playerId = ResolvePlayerId(player);
            var records = BuildInventoryRecords(player);
            var visitedWorlds = ReadVisitedWorldUids();
            var skills = ItemStampHelper.BuildSkillEntries(player);

            var pkg = new ZPackage();
            pkg.Write(ServerNonce);
            pkg.Write(playerId);
            pkg.Write(player.GetPlayerName() ?? string.Empty);
            ItemStampHelper.SerializeRecords(pkg, records);

            pkg.Write(visitedWorlds.Count);
            foreach (long uid in visitedWorlds)
            {
                pkg.Write(uid);
            }

            ItemStampHelper.SerializeSkills(pkg, skills);
            pkg.Write(ReadInventorySeal(player));

            Plugin.Log.LogInfo(
                $"Submitting {records.Count} inventory item(s) and {skills.Count} skill(s) to server for HC verification.");
            serverRpc.Invoke(OriginConstants.RpcVerifyInventory, pkg);

            _submittedPlayerId = playerId;
            SubmittedItems.Clear();
            SubmittedItems.AddRange(player.GetInventory().GetAllItems());
        }

        /// <summary>
        /// Stamps items crafted or picked up while the server was still checking the inventory. Items that
        /// were part of the report are left alone: the server has already ruled on those.
        /// </summary>
        private static void StampItemsAcquiredDuringVerification()
        {
            Inventory? inventory = Player.m_localPlayer?.GetInventory();
            if (inventory != null)
            {
                foreach (var item in inventory.GetAllItems())
                {
                    if (!SubmittedItems.Exists(submitted => ReferenceEquals(submitted, item)))
                    {
                        RequestStampForItem(item);
                    }
                }
            }
            SubmittedItems.Clear();
        }

        private static List<ItemOriginRecord> BuildInventoryRecords(Player player)
        {
            var records = new List<ItemOriginRecord>();
            Inventory? inv = player.GetInventory();
            if (inv == null)
                return records;

            List<ItemDrop.ItemData> allItems = inv.GetAllItems();
            for (int i = 0; i < allItems.Count; i++)
            {
                records.Add(ItemStampHelper.ToOriginRecord(allItems[i], i));
            }
            return records;
        }

        private static string InventorySealKey => OriginConstants.CustomDataInventorySealPrefix + ActiveWorldUid;

        private static string ReadInventorySeal(Player player)
        {
            return player.m_customData.TryGetValue(InventorySealKey, out string seal) ? seal : string.Empty;
        }

        /// <summary>
        /// Runs right before a character is written to its save data, so the list of carried items always matches the
        /// inventory next to it. In other worlds there is no session and the last list from this server stays as it is.
        /// </summary>
        public static void SealInventoryBeforeSave(Player player)
        {
            if (_sealSession != null && IsVerified && ReferenceEquals(player, Player.m_localPlayer))
            {
                player.m_customData[InventorySealKey] = _sealSession.Seal(InventorySnapshot.FromItems(BuildInventoryRecords(player)));
            }
        }

        /// <summary>
        /// Tells the server which inventory is now on disk. Not earlier: after a crash the player comes back with the
        /// previous save, which must still match the server's record.
        /// </summary>
        public static void ReportSavedInventory(PlayerProfile profile)
        {
            if (_sealSession == null || !IsVerified || _sealSession.LastSeal.Length == 0 || ZNet.instance == null)
                return;

            if (ZNet.instance.IsServer())
            {
                ServerVerificationManager.RecordSavedInventory(
                    profile.GetPlayerID(), profile.GetName(), _hostSession, _sealSession.LastSeal);
                return;
            }

            var pkg = new ZPackage();
            pkg.Write(_sealSession.LastSeal);
            ZNet.instance.GetServerRPC()?.Invoke(OriginConstants.RpcInventorySaved, pkg);
        }

        private static List<long> ReadVisitedWorldUids()
        {
            var result = new List<long>();
            PlayerProfile? profile = Game.instance?.GetPlayerProfile();
            if (profile?.m_worldData == null)
                return result;

            foreach (long uid in profile.m_worldData.Keys)
            {
                result.Add(uid);
            }
            return result;
        }

        private static void RPC_ServerHello(ZRpc rpc, ZPackage pkg)
        {
            try
            {
                int protocolVersion = pkg.ReadInt();
                long worldUid = pkg.ReadLong();
                var scope = (VerificationScope)pkg.ReadInt();
                _ = pkg.ReadBool(); // grandfather flag (informational)
                string nonce = pkg.ReadString();

                ServerHasMod = true;
                _serverProtocolVersion = protocolVersion;
                ActiveWorldUid = worldUid;
                ActiveScope = scope;
                ServerNonce = nonce;

                if (protocolVersion != OriginConstants.ProtocolVersion)
                {
                    // Shown by the connection error dialog if the server turns us away because of it.
                    PendingDisconnectMessage =
                        $"This server uses a different version of {OriginConstants.PluginName} than you (v{OriginConstants.PluginVersion}). " +
                        "Install the newest version, or ask the server admin to update the server.";
                }

                Plugin.Log.LogInfo(
                    $"Server has {OriginConstants.PluginName} (proto {protocolVersion}, world {worldUid}, scope {scope}).");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to parse ServerHello: {ex.Message}");
            }
        }

        private static void RPC_VerifyResult(ZRpc rpc, ZPackage pkg)
        {
            bool allowed;
            string reason;
            var grants = new List<GrandfatherGrant>();
            long inventorySession = 0;
            byte[] sealKey = Array.Empty<byte>();
            try
            {
                allowed = pkg.ReadBool();
                reason = pkg.ReadString();
                int grantCount = pkg.ReadInt();
                for (int i = 0; i < grantCount; i++)
                {
                    grants.Add(new GrandfatherGrant
                    {
                        InventoryIndex = pkg.ReadInt(),
                        CanonicalItemId = pkg.ReadString(),
                        CrafterId = pkg.ReadLong(),
                        WorldUid = pkg.ReadLong(),
                        Signature = pkg.ReadString()
                    });
                }

                if (_serverProtocolVersion >= OriginConstants.InventorySealProtocolVersion)
                {
                    inventorySession = pkg.ReadLong();
                    sealKey = pkg.ReadByteArray();
                }
            }
            catch (Exception ex)
            {
                // Leave instead of waiting forever: until an answer arrives the player cannot interact or save.
                Plugin.Log.LogError($"Failed to parse VerifyResult: {ex.Message}");
                DenyLocalClient($"The server's answer could not be read. Make sure you and the server have the same version of {OriginConstants.PluginName}.");
                return;
            }

            try
            {
                if (allowed)
                {
                    // The player object can be missing right now, for example when they died while waiting.
                    if (inventorySession != 0)
                    {
                        _sealSession = new InventorySealSession(sealKey, ActiveWorldUid, _submittedPlayerId, inventorySession);
                    }

                    if (grants.Count > 0 && Player.m_localPlayer != null)
                    {
                        ApplyGrandfatherGrants(Player.m_localPlayer.GetInventory(), grants);
                    }

                    IsVerified = true;
                    IsAwaitingVerification = false;
                    PendingDisconnectMessage = null;
                    StampItemsAcquiredDuringVerification();
                    Plugin.Log.LogInfo("Server verified inventory world-origin successfully.");
                }
                else
                {
                    string displayReason = string.IsNullOrWhiteSpace(reason)
                        ? "Access denied: inventory contains items from another world."
                        : reason;
                    Plugin.Log.LogWarning($"Server denied access:\n{displayReason}");
                    DenyLocalClient(displayReason);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to apply the server's verification result: {ex}");
            }
        }

        private static void RPC_StampResponse(ZRpc rpc, ZPackage pkg)
        {
            try
            {
                int requestId = pkg.ReadInt();
                long worldUid = pkg.ReadLong();
                string canonicalItemId = pkg.ReadString();
                long crafterId = pkg.ReadLong();
                string signature = pkg.ReadString();

                bool stamped = false;

                if (PendingStamps.TryGetValue(requestId, out var pending))
                {
                    PendingStamps.Remove(requestId);
                    if (pending.ItemRef.TryGetTarget(out var targetItem))
                    {
                        ItemStampHelper.WriteStamp(targetItem, worldUid, signature);
                        // The object can outlive its place in the inventory if the stack was split or cloned.
                        stamped = Player.m_localPlayer?.GetInventory()?.ContainsItem(targetItem) == true;
                    }
                }

                // Fallback: if the item was cloned/stacked during RTT, find an unstamped matching item in local inventory.
                if (!stamped && Player.m_localPlayer != null)
                {
                    var items = Player.m_localPlayer.GetInventory().GetAllItems();
                    foreach (var candidate in items)
                    {
                        if (ItemStampHelper.TryReadStamp(candidate, out _, out _))
                            continue;

                        if (candidate.m_crafterID == crafterId &&
                            string.Equals(ItemStampHelper.GetCanonicalItemId(candidate), canonicalItemId, StringComparison.Ordinal))
                        {
                            ItemStampHelper.WriteStamp(candidate, worldUid, signature);
                            stamped = true;
                            break;
                        }
                    }
                }

                if (stamped)
                {
                    Plugin.Log.LogDebug($"Applied server-signed world stamp to {canonicalItemId} (world {worldUid}).");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to parse StampResponse: {ex.Message}");
            }
        }

        private static void RPC_Alert(ZRpc rpc, ZPackage pkg)
        {
            try
            {
                ShowAlertInChat(pkg.ReadString());
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Failed to parse alert: {ex.Message}");
            }
        }

        public static void ShowAlertInChat(string message)
        {
            Chat? chat = Chat.instance;
            if (chat == null)
                return;

            chat.AddString($"<color=yellow>{message}</color>");
            chat.m_hideTimer = 0f;
        }

        private static void ApplyGrandfatherGrants(Inventory? inventory, List<GrandfatherGrant> grants)
        {
            if (inventory == null || grants == null || grants.Count == 0)
                return;

            var items = inventory.GetAllItems();
            int applied = 0;

            foreach (var grant in grants)
            {
                ItemDrop.ItemData? target = null;
                if (grant.InventoryIndex >= 0 && grant.InventoryIndex < items.Count)
                {
                    var candidate = items[grant.InventoryIndex];
                    if (candidate.m_crafterID == grant.CrafterId &&
                        string.Equals(ItemStampHelper.GetCanonicalItemId(candidate), grant.CanonicalItemId, StringComparison.Ordinal))
                    {
                        target = candidate;
                    }
                }

                // Items can shift position in the list while the server is deciding (e.g. eating the last of a stack).
                target ??= items.Find(candidate =>
                    candidate.m_crafterID == grant.CrafterId &&
                    !ItemStampHelper.TryReadStamp(candidate, out _, out _) &&
                    string.Equals(ItemStampHelper.GetCanonicalItemId(candidate), grant.CanonicalItemId, StringComparison.Ordinal));

                if (target != null)
                {
                    ItemStampHelper.WriteStamp(target, grant.WorldUid, grant.Signature);
                    applied++;
                }
            }

            if (applied > 0)
            {
                Plugin.Log.LogInfo($"Applied {applied} grandfathered world stamp(s) to existing inventory items.");
            }
        }

        private static void DenyLocalClient(string reason)
        {
            IsVerified = false;
            IsAwaitingVerification = true;
            PendingDisconnectMessage = reason;

            ZNet.m_connectionStatus = ZNet.ConnectionStatus.ErrorKicked;

            if (Game.instance != null)
            {
                // save: false alone is not enough: since Valheim 1.0, Game.Logout ignores it. The save is actually
                // blocked by the SavePlayerProfile patch while IsAwaitingVerification is true.
                Game.instance.Logout(save: false, changeToStartScene: true);
            }
        }
    }
}
