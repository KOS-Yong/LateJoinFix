using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace OrbitLateJoinCN
{
    /// <summary>
    /// 开局时原版会主动离开 Steam 大厅（LeaveCurrentSteamLobby），
    /// 一跳过它房间就没了，后面无论如何都无法再让人加入。这里原地拦掉。
    /// </summary>
    [HarmonyPatch(typeof(GameNetworkManager), "LeaveLobbyAtGameStart")]
    internal static class Patch_KeepSteamLobbyAlive
    {
        private static bool Prefix()
        {
            if (!Plugin.Enabled.Value || !Plugin.AutoReopen.Value) return true;
            if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo("Blocked LeaveLobbyAtGameStart, the Steam lobby stays alive.");
            return false;
        }
    }

    /// <summary>
    /// 原版 ConnectionApproval 用 gameHasStarted 拦人，理由串是 "Game has already started!"。
    /// 轨道阶段只摘掉这一条；满员、版本不一致、被踢、服主关连接一律保持原判。
    /// 拉闸硬拦截期间，任何新请求都直接换成立即拒绝。
    /// </summary>
    [HarmonyPatch(typeof(GameNetworkManager), "ConnectionApproval")]
    internal static class Patch_AllowLateJoinApproval
    {
        private static void Postfix(NetworkManager.ConnectionApprovalRequest request,
                                    NetworkManager.ConnectionApprovalResponse response)
        {
            if (!Plugin.Enabled.Value || response == null) return;

            if (!response.Approved)
            {
                // 拉闸瞬间：不看过来的请求处于哪一步，一律立即拒绝
                if (Plugin.Blocked)
                {
                    response.Approved = false;
                    response.Reason = Plugin.CutReasonText.Value;
                    Plugin.Log.LogInfo("Rejected a connection during the hard cut, client id=" + request.ClientNetworkId + ".");
                    return;
                }

                if (!Plugin.Joinable) return;
                if (string.IsNullOrEmpty(response.Reason)) return;
                if (response.Reason.IndexOf("Game has already started", StringComparison.OrdinalIgnoreCase) < 0) return;

                response.Reason = string.Empty;
                response.Approved = true;
                Plugin.Log.LogInfo("Approved a late joining connection, client id=" + request.ClientNetworkId + ".");
            }

            if (!response.Approved) return;

            // 记下最近放行的人：拉闸时要靠它精确切断“还在接入路上”的客户端
            Plugin.RecentApprovals[request.ClientNetworkId] = Time.unscaledTime;

            var net = GameNetworkManager.Instance;
            bool midRun = net != null && net.gameHasStarted;
            if (midRun && Plugin.ChatOnSomeoneJoining.Value)
            {
                Plugin.Chat(Plugin.ChatSomeoneJoiningText.Value);
            }
        }
    }

    /// <summary>主机拉杆下地：立刻关大厅、硬拒新连接、切断还在接入的客机。</summary>
    [HarmonyPatch(typeof(StartOfRound), "StartGame")]
    internal static class Patch_CutOnStartGame
    {
        private static void Prefix()
        {
            if (!Plugin.Enabled.Value) return;

            if (Plugin.CutOnLever.Value && Plugin.OrbitOnly.Value)
            {
                Plugin.HardCut("lever pulled");
                return;
            }

            if (Plugin.OrbitOnly.Value) Plugin.SetJoinable(false, false);
        }
    }

    /// <summary>飞船离地：同样立即切断，回到轨道再放开。</summary>
    [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
    internal static class Patch_CutOnShipLeave
    {
        private static void Prefix()
        {
            if (!Plugin.Enabled.Value) return;

            if (Plugin.CutOnLever.Value && Plugin.OrbitOnly.Value)
            {
                Plugin.HardCut("ship leaving");
                return;
            }

            if (Plugin.OrbitOnly.Value) Plugin.SetJoinable(false, false);
        }
    }

    /// <summary>回到轨道（落回舰内、拉杆重新可用）：解除硬拦截并开放。</summary>
    [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
    internal static class Patch_ReopenInOrbit
    {
        private static void Postfix()
        {
            if (!Plugin.Enabled.Value) return;
            var round = StartOfRound.Instance;
            if (round == null) return;

            // CanOpenNow 已经包含自动开放开关、满员、轨道判定与过场保护
            if (Plugin.CanOpenNow(round))
            {
                Plugin.ClearHardCut();
                Plugin.SetJoinable(true, true);
            }

            if (Plugin.VisibilityFix.Value) VisibilityFix.ScheduleRepair("back in orbit");
        }
    }

    /// <summary>有人离开：腾出位置就重新开放；同时把被腾出的那具身体复位。</summary>
    [HarmonyPatch(typeof(StartOfRound), "OnPlayerDC")]
    internal static class Patch_PlayerDisconnected
    {
        private static void Postfix(int playerObjectNumber)
        {
            if (Plugin.Enabled.Value && Plugin.AutoReopen.Value)
            {
                var round = StartOfRound.Instance;
                if (Plugin.CanOpenNow(round))
                {
                    Plugin.ClearHardCut();
                    Plugin.SetJoinable(true, true);
                }
            }

            if (Plugin.Enabled.Value && Plugin.VisibilityFix.Value)
            {
                VisibilityFix.RepairOne(playerObjectNumber, "player left, body reset");
            }
        }
    }

    /// <summary>有人连上（主机侧广播）：弹提示、满员关门、安排隐身修复。</summary>
    [HarmonyPatch(typeof(StartOfRound), "OnPlayerConnectedClientRpc")]
    internal static class Patch_PlayerConnected
    {
        private static void Postfix()
        {
            if (!Plugin.Enabled.Value) return;
            var round = StartOfRound.Instance;
            if (round == null) return;

            if (Plugin.TipOnJoin.Value)
            {
                int count = round.connectedPlayersAmount + 1;
                string body;
                try
                {
                    body = string.Format(Plugin.TipJoinBody.Value, count);
                }
                catch (FormatException)
                {
                    body = Plugin.TipJoinBody.Value;
                }

                Plugin.ShowTip(Plugin.TipJoinHeader.Value, body);
            }

            if (Plugin.IsFull(round))
            {
                Plugin.SetJoinable(false, Plugin.IsInOrbit(round));
            }

            if (Plugin.VisibilityFix.Value) VisibilityFix.ScheduleRepair("player joined");
        }
    }
}
