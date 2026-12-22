using HarmonyLib;

namespace ValheimHCMod.Patches
{
    [HarmonyPatch(typeof(ZNet))]
    public static class ZNetPatches
    {
        [HarmonyPatch(nameof(ZNet.OnDestroy))]
        [HarmonyPostfix]
        private static void OnDestroy_Postfix()
        {
            ServerVerificationManager.Reset();
            ClientVerificationManager.ResetSession();
        }

        [HarmonyPatch(nameof(ZNet.OnNewConnection))]
        [HarmonyPostfix]
        private static void OnNewConnection_Postfix(ZNet __instance, ZNetPeer peer)
        {
            if (__instance == null || peer == null)
                return;

            if (__instance.IsServer())
            {
                ServerVerificationManager.OnNewPeer(peer);
            }
            else
            {
                ClientVerificationManager.OnNewClientConnection(peer);
            }
        }

        [HarmonyPatch(nameof(ZNet.SendPeerInfo))]
        [HarmonyPrefix]
        private static void SendPeerInfo_Prefix(ZNet __instance, ZRpc rpc)
        {
            if (__instance == null || __instance.IsServer())
                return;

            ClientVerificationManager.EnsureClientHelloSent(rpc);
        }

        [HarmonyPatch(nameof(ZNet.RPC_PeerInfo))]
        [HarmonyPrefix]
        private static bool RPC_PeerInfo_Prefix(ZNet __instance, ZRpc rpc)
        {
            if (__instance == null || !__instance.IsServer())
                return true;

            return ServerVerificationManager.CheckPeerInfoAllowed(rpc);
        }

        [HarmonyPatch(nameof(ZNet.Disconnect))]
        [HarmonyPrefix]
        private static void Disconnect_Prefix(ZNet __instance, ZNetPeer peer)
        {
            if (__instance == null || !__instance.IsServer() || peer == null)
                return;

            ServerVerificationManager.OnPeerDisconnected(peer);
        }

        [HarmonyPatch(nameof(ZNet.Update))]
        [HarmonyPostfix]
        private static void Update_Postfix(ZNet __instance)
        {
            if (__instance == null || !__instance.IsServer())
                return;

            ServerVerificationManager.Update();
        }
    }
}
