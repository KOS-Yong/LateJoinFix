using HarmonyLib;

namespace OrbitLateJoinCN
{
    /// <summary>本机点“加入”时，先在自己的聊天框打一条“正在加入”。</summary>
    [HarmonyPatch(typeof(GameNetworkManager), "StartClient")]
    internal static class Patch_ClientJoinStart
    {
        private static void Postfix()
        {
            if (!Plugin.Enabled.Value) return;
            if (!Plugin.ChatOnClientJoining.Value) return;

            Plugin.Chat(Plugin.ChatClientJoiningText.Value);
        }
    }

    /// <summary>本机被主机拒绝时，在聊天框说明原因（拉闸时的拒绝理由也会带出来）。</summary>
    [HarmonyPatch(typeof(GameNetworkManager), "OnLocalClientConnectionDisapproved")]
    internal static class Patch_ClientJoinRejected
    {
        private static void Postfix()
        {
            if (!Plugin.Enabled.Value) return;
            if (!Plugin.ChatOnRejected.Value) return;

            string reason = string.Empty;
            var net = GameNetworkManager.Instance;
            if (net != null) reason = net.disconnectionReasonMessage;

            string text = string.IsNullOrEmpty(reason)
                ? Plugin.ChatRejectedText.Value
                : Plugin.ChatRejectedText.Value + ": " + reason;

            Plugin.Chat(text);
            if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo("Local join rejected: " + reason);
        }
    }
}
