using System;
using HarmonyLib;
using Unity.Netcode;

namespace OrbitLateJoinCN
{
    /// <summary>
    /// 原版 FillEndGameStats 的判定是「disconnectedMidGame || isPlayerDead || isPlayerControlled 就显示这一行」，
    /// 所以中途掉线/退出的人，结算页里名字和打勾都还留着。这里在原版填完之后，把已经离开的人整行清掉。
    ///
    /// 判定用两路，任一命中即视为离开：
    ///   1) disconnectedMidGame 掉线标记；
    ///   2) 该槽位已经没有任何客户端占用（ClientPlayerList 是「clientId → 玩家槽位号」，断线时会 Remove），
    ///      主机侧再叠加一次 Netcode 连接表交叉核对。
    /// 不能用 actualClientId 判断：OnPlayerDC 会 RemoveOwnership，掉线者的 actualClientId 可能被清成 0，
    /// 那样会被误认成主机，行就清不掉了。
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), "FillEndGameStats")]
    internal static class Patch_HideDepartedOnStats
    {
        private static void Postfix()
        {
            if (!Plugin.Enabled.Value || !Plugin.CleanStats.Value) return;

            var hud = HUDManager.Instance;
            var round = StartOfRound.Instance;
            if (hud == null || round == null) return;

            var ui = hud.statsUIElements;
            if (ui == null || ui.playerNamesText == null || round.allPlayerScripts == null) return;

            var players = round.allPlayerScripts;
            var clients = round.ClientPlayerList;
            bool haveClientList = clients != null && clients.Count > 0;

            var manager = NetworkManager.Singleton;
            bool isHost = manager != null && manager.IsHost;

            int count = Math.Min(ui.playerNamesText.Length, players.Length);
            int hidden = 0;

            for (int i = 0; i < count; i++)
            {
                var player = players[i];
                if (player == null) continue;
                if (string.IsNullOrEmpty(player.playerUsername)) continue;

                // 槽位是否仍被某个客户端占着
                bool slotTaken = false;
                if (haveClientList)
                {
                    foreach (int slot in clients.Values)
                    {
                        if (slot != i) continue;
                        slotTaken = true;
                        break;
                    }
                }

                // 主机侧再按 Netcode 连接表核一次（客机端连接表只有自己，不能这么判）
                bool goneByNetcode = false;
                if (isHost)
                {
                    bool found = false;
                    foreach (ulong id in manager.ConnectedClientsIds)
                    {
                        if (id != player.playerClientId) continue;
                        found = true;
                        break;
                    }

                    goneByNetcode = !found && player.playerClientId != 0;
                }

                bool departed;
                if (haveClientList)
                {
                    // 有人重新加入会重新占住槽位；只要槽位还有人，就一律保留（哪怕身上还留着掉线标记）
                    if (slotTaken) continue;

                    // 槽位空了才算离开：可能是掉线标记，也可能是下一次掉线前就退出的
                    departed = true;
                }
                else
                {
                    // 拿不到连接表时退回最保守的判法：只清带掉线标记、且主机侧确认连接已不在的人
                    departed = player.disconnectedMidGame && !goneByNetcode;
                }

                // 什么都没判成「离开」，或者这一行就是本机自己，保留原样
                if (!departed) continue;
                var local = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                if (local != null && ReferenceEquals(local, player)) continue;

                if (ui.playerNamesText[i] != null)
                {
                    ui.playerNamesText[i].text = string.Empty;
                }

                if (ui.playerNotesText != null && i < ui.playerNotesText.Length && ui.playerNotesText[i] != null)
                {
                    ui.playerNotesText[i].text = string.Empty;
                }

                if (ui.playerStates != null && i < ui.playerStates.Length && ui.playerStates[i] != null)
                {
                    ui.playerStates[i].enabled = false;
                }

                hidden++;
            }

            if (hidden > 0)
            {
                Plugin.Log.LogInfo("End game stats cleanup: hid " + hidden + " row(s) of players who left.");
            }

            // 结算页左右两套东西：名字行已清，左下角那排头像行（观战框）也要一起清
            Plugin.RefreshSpectateBoxes("end game stats");
        }
    }
}
