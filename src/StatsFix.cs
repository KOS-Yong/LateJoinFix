using System;
using HarmonyLib;

namespace OrbitLateJoinCN
{
    /// <summary>
    /// 原版 FillEndGameStats 的判定是「disconnectedMidGame || isPlayerDead || isPlayerControlled 就显示这一行」，
    /// 所以中途掉线/退出到主菜单的人，结算页里名字还留着，只挂一个「缺失」图标。
    /// 这里在原版填完数据之后，把这些已经真正离开（掉线且没有重新受控）的人整行清掉。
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
            int count = Math.Min(ui.playerNamesText.Length, players.Length);
            int hidden = 0;

            for (int i = 0; i < count; i++)
            {
                var player = players[i];
                if (player == null) continue;
                if (!player.disconnectedMidGame) continue;
                if (player.isPlayerControlled) continue; // 掉线后又连回来并正常受控的，保持原样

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

            if (hidden > 0 && Plugin.VerboseLog.Value)
            {
                Plugin.Log.LogInfo("End game stats cleanup: hid " + hidden + " player(s) who left mid-game.");
            }
        }
    }
}
