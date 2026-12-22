using System;
using System.Collections.Generic;

namespace ValheimHCMod.Core
{
    public static class OriginConstants
    {
        public const string PluginGuid = "com.valheimhcmod.worldorigin";
        public const string PluginName = "ValheimHCMod";
        public const string PluginVersion = "1.0.1";

        public const int ProtocolVersion = 2;

        public const string CustomDataWorldIdKey = "ValheimHCMod.WorldId";
        public const string CustomDataSignatureKey = "ValheimHCMod.Sig";

        public const string RpcServerHello = "ValheimHCMod_ServerHello";
        public const string RpcClientHello = "ValheimHCMod_ClientHello";
        public const string RpcVerifyInventory = "ValheimHCMod_VerifyInventory";
        public const string RpcVerifyResult = "ValheimHCMod_VerifyResult";
        public const string RpcRequestStamp = "ValheimHCMod_RequestStamp";
        public const string RpcStampResponse = "ValheimHCMod_StampResponse";
        public const string RpcSyncSkills = "ValheimHCMod_SyncSkills";
        public const string RpcAlert = "ValheimHCMod_Alert";

        public static readonly HashSet<string> DefaultStartingPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ArmorRagsChest",
            "Torch"
        };
    }
}
