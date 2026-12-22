using System;
using System.Collections.Generic;

namespace ValheimHCMod.Core
{
    public static class OriginConstants
    {
        public const string PluginGuid = "com.valheimhcmod.worldorigin";
        public const string PluginName = "ValheimHCMod";
        public const string PluginVersion = "1.1.1";

        public const int ProtocolVersion = 3;

        /// <summary>First protocol version in which the inventory seal and its session are exchanged on join.</summary>
        public const int InventorySealProtocolVersion = 3;

        public const string CustomDataWorldIdKey = "ValheimHCMod.WorldId";
        public const string CustomDataSignatureKey = "ValheimHCMod.Sig";

        /// <summary>Followed by the world UID: a character can play on more than one server with this mod.</summary>
        public const string CustomDataInventorySealPrefix = "ValheimHCMod.Inventory.";

        public const string RpcServerHello = "ValheimHCMod_ServerHello";
        public const string RpcClientHello = "ValheimHCMod_ClientHello";
        public const string RpcVerifyInventory = "ValheimHCMod_VerifyInventory";
        public const string RpcVerifyResult = "ValheimHCMod_VerifyResult";
        public const string RpcRequestStamp = "ValheimHCMod_RequestStamp";
        public const string RpcStampResponse = "ValheimHCMod_StampResponse";
        public const string RpcSyncSkills = "ValheimHCMod_SyncSkills";
        public const string RpcInventorySaved = "ValheimHCMod_InventorySaved";
        public const string RpcAlert = "ValheimHCMod_Alert";

        public static readonly HashSet<string> DefaultStartingPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ArmorRagsChest",
            "Torch"
        };
    }
}
