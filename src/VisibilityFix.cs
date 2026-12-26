using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using GameNetcodeStuff;
using UnityEngine;

namespace OrbitLateJoinCN
{
    /// <summary>
    /// 晚加入隐身/身体错乱的修复。
    /// 成因有两条常见路径：
    ///   1) 中途加入者的 PlayerControllerB 还没被标成 isPlayerControlled=true，模型被当成“空的”关掉；
    ///   2) 这具身体原来属于一个断线的死者（MoreCompany 下很常见），残留 isPlayerDead / 动画 / 父节点状态。
    /// 处理方式是把身体显式复位：受控标志、父节点、控制器、动画参数、模型重新启用。
    /// </summary>
    internal static class VisibilityFix
    {
        internal static void ScheduleRepair(string reason)
        {
            if (Plugin.Instance == null) return;
            Plugin.Instance.StartCoroutine(RepairRoutine(reason));
        }

        private static IEnumerator RepairRoutine(string reason)
        {
            foreach (float delay in ParseDelays())
            {
                yield return new WaitForSeconds(delay);
                RepairAll(reason);
            }
        }

        private static IEnumerable<float> ParseDelays()
        {
            var raw = Plugin.RepairDelays.Value;
            if (string.IsNullOrEmpty(raw)) raw = "0.5,1.5,3,6";

            foreach (string part in raw.Split(','))
            {
                string text = part.Trim();
                if (text.Length == 0) continue;
                float value;
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0f)
                {
                    yield return value;
                }
            }
        }

        private static void RepairAll(string reason)
        {
            var round = StartOfRound.Instance;
            if (round == null || round.allPlayerScripts == null) return;

            var local = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

            for (int i = 0; i < round.allPlayerScripts.Length; i++)
            {
                var player = round.allPlayerScripts[i];
                if (player == null || player == local || player.isPlayerDead) continue;
                Repair(player, reason + " / index " + i);
            }
        }

        internal static void RepairOne(int index, string reason)
        {
            var round = StartOfRound.Instance;
            if (round == null || round.allPlayerScripts == null) return;
            if (index < 0 || index >= round.allPlayerScripts.Length) return;

            var player = round.allPlayerScripts[index];
            if (player == null || player.isPlayerDead) return;

            Repair(player, reason + " / index " + index);
        }

        private static void Repair(PlayerControllerB player, string reason)
        {
            var round = StartOfRound.Instance;
            if (round == null) return;

            bool touched = false;

            try
            {
                if (!player.isPlayerControlled)
                {
                    player.isPlayerControlled = true;
                    touched = true;
                }

                if (round.playersContainer != null && player.transform.parent != round.playersContainer)
                {
                    player.transform.SetParent(round.playersContainer, true);
                    touched = true;
                }

                if (player.thisController != null && !player.thisController.enabled)
                {
                    player.thisController.enabled = true;
                    touched = true;
                }

                if (player.playerBodyAnimator != null)
                {
                    player.playerBodyAnimator.SetBool("Limp", false);
                }

                if (player.mapRadarDotAnimator != null)
                {
                    player.mapRadarDotAnimator.SetBool("dead", false);
                }

                player.ResetZAndXRotation();

                // 重新启用整套人物模型（MoreCompany 的饰品也在这一步跟着刷新）
                player.DisablePlayerModel(player.gameObject, true, true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Invisible join repair failed (" + reason + "): " + e.Message);
                return;
            }

            if (touched && Plugin.VerboseLog.Value)
            {
                Plugin.Log.LogInfo("Invisible join repair applied: " + reason + ".");
            }
        }
    }
}
