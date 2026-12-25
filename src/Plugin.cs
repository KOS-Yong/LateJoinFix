using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace OrbitLateJoinCN
{
    public static class PluginInfo
    {
        // GUID 保持不变：配置文件 BepInEx\config\cn.wesley.orbitlatejoin.cfg 继续复用，不会丢你调过的值
        public const string GUID = "cn.wesley.orbitlatejoin";
        public const string Name = "延迟加入修复";
        public const string Version = "0.0.1";
    }

    [BepInPlugin(PluginInfo.GUID, PluginInfo.Name, PluginInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> AutoReopen;
        internal static ConfigEntry<bool> OrbitOnly;
        internal static ConfigEntry<float> PollInterval;

        internal static ConfigEntry<bool> TipOnOpen;
        internal static ConfigEntry<bool> TipOnClose;
        internal static ConfigEntry<bool> TipOnJoin;
        internal static ConfigEntry<string> TipOpenHeader;
        internal static ConfigEntry<string> TipOpenBody;
        internal static ConfigEntry<string> TipCloseHeader;
        internal static ConfigEntry<string> TipCloseBody;
        internal static ConfigEntry<string> TipJoinHeader;
        internal static ConfigEntry<string> TipJoinBody;

        internal static ConfigEntry<bool> VisibilityFix;
        internal static ConfigEntry<string> RepairDelays;
        internal static ConfigEntry<bool> VerboseLog;

        internal static ConfigEntry<bool> CutOnLever;
        internal static ConfigEntry<float> CutGraceSeconds;
        internal static ConfigEntry<string> CutReasonText;

        internal static ConfigEntry<bool> CutOnCutscene;
        internal static ConfigEntry<float> CutsceneRecoverDelay;

        internal static ConfigEntry<bool> CleanStats;

        internal static ConfigEntry<bool> ChatOnClientJoining;
        internal static ConfigEntry<bool> ChatOnSomeoneJoining;
        internal static ConfigEntry<bool> ChatOnRejected;
        internal static ConfigEntry<string> ChatClientJoiningText;
        internal static ConfigEntry<string> ChatSomeoneJoiningText;
        internal static ConfigEntry<string> ChatRejectedText;

        // 我们认为当前大厅是否对好友/公开列表开放
        internal static bool Joinable;

        // 拉闸后的硬拦截状态：连审批都直接拒，正在接入的客户端直接断
        internal static bool Blocked;

        // 记录最近放行过的客户端，用于拉闸时精确切断“还在接入路上”的人
        internal static readonly Dictionary<ulong, float> RecentApprovals = new Dictionary<ulong, float>();

        private static bool _weSetDisallow;
        private static bool _cutsceneSeen;
        private static float _cutsceneResumeAt;
        private static string _cutsceneWhy;
        private static string _pendingChat;
        private static float _pendingChatDeadline;
        private static System.Reflection.MethodInfo _addChat;

        private float _nextPoll;
        private const string TipPrefsPrefix = "OrbitLateJoinCN_Tip_";

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            Enabled = Config.Bind("01 总开关", "启用插件", true,
                "关掉后插件不做任何事（等于没装）。");
            AutoReopen = Config.Bind("02 大厅", "回到轨道自动开放大厅", true,
                "主机回到轨道时自动把房间重新设为可加入。只对主机生效，客机装了也不影响。");
            OrbitOnly = Config.Bind("02 大厅", "只允许在轨道阶段加入", true,
                "开启：飞船降落、离地途中一律关闭加入，只在轨道停留时开放（推荐）。关闭：只有降落过程会短暂关闭，其余时间保持开放，风险自负。");
            PollInterval = Config.Bind("02 大厅", "状态检查间隔（秒）", 0.5f,
                "兜底轮询，正常状态切换由游戏事件即时触发。建议 0.3~1.0。");

            TipOnOpen = Config.Bind("03 中文提示", "开放时提示", true, "回到轨道并开放大厅时，主机屏幕左上角弹一条提示。");
            TipOnClose = Config.Bind("03 中文提示", "关闭时提示", false, "关闭加入时弹提示。默认关闭，避免每次下地都刷一条。");
            TipOnJoin = Config.Bind("03 中文提示", "有人加入时提示", true, "有客机中途加入并连上后，主机屏幕弹一条提示。");
            TipOpenHeader = Config.Bind("03 中文提示", "开放提示-标题", "中途加入");
            TipOpenBody = Config.Bind("03 中文提示", "开放提示-正文", "飞船已回到轨道，本局现在可以中途加入。");
            TipCloseHeader = Config.Bind("03 中文提示", "关闭提示-标题", "中途加入已关闭");
            TipCloseBody = Config.Bind("03 中文提示", "关闭提示-正文", "飞船已离开轨道，暂时不接受中途加入。");
            TipJoinHeader = Config.Bind("03 中文提示", "加入提示-标题", "有人中途加入");
            TipJoinBody = Config.Bind("03 中文提示", "加入提示-正文", "有新成员接入本局，当前人数：{0}。（{0} 会被替换成实际人数）");

            VisibilityFix = Config.Bind("04 隐身修复", "启用晚加入隐身修复", true,
                "把晚加入玩家身上残留的“未受控/尸体占用”状态重置回正常模型，处理 MoreCompany 下中途加入看不见人、雷达名字串号一类问题。");
            RepairDelays = Config.Bind("04 隐身修复", "修复重试时间点（秒）", "0.5,1.5,3,6",
                "有玩家加入/回轨道后，在这些时间点各修一次（逗号分隔）。");
            VerboseLog = Config.Bind("05 调试", "详细日志", false,
                "输出每次状态切换与修复动作，排查时打开。");

            CutOnLever = Config.Bind("06 拉闸切断", "拉闸时立刻切断联机请求", true,
                "主机拉杆下地（以及飞船离地）的瞬间：关闭大厅、硬拒一切新连接、并断开最近刚放行但还没接入完成的客机。");
            CutGraceSeconds = Config.Bind("06 拉闸切断", "认定为“仍在接入”的时限（秒）", 12f,
                "只切断在这个时限内被放行、且还没变成正常玩家的客户端，已经玩了一阵的人不受影响。");
            CutReasonText = Config.Bind("06 拉闸切断", "拒绝理由文案", "飞船正在降落，本次加入已取消。",
                "拉闸后新连接被拒时使用的理由，会显示在客机侧。");

            CutOnCutscene = Config.Bind("08 过场保护", "过场与结局期间强制关闭大厅", false,
                "开启后：检测到结局/被解雇过场、下地与返航的镜头过渡、或本机玩家控制被系统接管时，立刻关闭大厅并拒绝新连接；过场结束、飞船回到轨道后自动恢复开放。");
            CutsceneRecoverDelay = Config.Bind("08 过场保护", "过场结束后延迟恢复（秒）", 2f,
                "过场结束后再等这么久才重新开放大厅，避免刚好卡在镜头切换或场景加载中间。");

            CleanStats = Config.Bind("09 结算页清理", "结算页隐藏已掉线/退出的玩家", true,
                "原版结算页会把中途掉线的玩家名字留在名单里，只挂一个「缺失」图标。开启后这些人整行清掉（掉线后又连回来并正常受控的不受影响）。");

            ChatOnClientJoining = Config.Bind("07 聊天框提示", "本机加入时提示", true,
                "自己点加入时，在自己的聊天框打一条“正在加入”。");
            ChatOnSomeoneJoining = Config.Bind("07 聊天框提示", "主机侧“有人正在加入”提示", true,
                "主机放行一条连接时，在主机聊天框打一条提示。");
            ChatOnRejected = Config.Bind("07 聊天框提示", "本机被拒时提示", true,
                "自己加入被主机拒绝时，在聊天框说明原因。");
            ChatClientJoiningText = Config.Bind("07 聊天框提示", "本机加入文案", "正在加入主机，请稍候……");
            ChatSomeoneJoiningText = Config.Bind("07 聊天框提示", "有人加入文案", "有玩家正在加入本局……");
            ChatRejectedText = Config.Bind("07 聊天框提示", "被拒文案", "加入失败");

            try
            {
                new Harmony(PluginInfo.GUID).PatchAll(typeof(Plugin).Assembly);
            }
            catch (Exception e)
            {
                Log.LogError("补丁安装失败，插件不再生效：" + e);
                return;
            }

            Log.LogInfo(PluginInfo.Name + " " + PluginInfo.Version + " 已加载：轨道自动开房 + 拉闸切断 + 聊天框提示 + 晚加入隐身修复。");        }

        private void Update()
        {
            if (!Enabled.Value) return;

            FlushPendingChat();

            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + Mathf.Max(0.1f, PollInterval.Value);

            try
            {
                Tick();
            }
            catch (Exception e)
            {
                if (VerboseLog.Value) Log.LogWarning("轮询异常：" + e.Message);
            }
        }

        /// <summary>兜底状态机：把“该不该开放大厅”和真实游戏状态对齐。</summary>
        internal static void Tick()
        {
            var round = StartOfRound.Instance;
            if (round == null) return;
            var net = NetworkManager.Singleton;
            if (net == null || !net.IsHost) return;

            TrimApprovals();

            bool inOrbit = IsInOrbit(round);

            // 过场保护：过场里既不开新门，也要把已经开着的门硬关上
            if (CutOnCutscene.Value && IsCutscene(round))
            {
                if (!Blocked || Joinable) HardCut("过场/结局");
                return;
            }

            bool want = CanOpenNow(round);

            // 一旦允许开放，就把拉闸时的硬拦截解除
            if (want && (Blocked || _weSetDisallow)) ClearHardCut();

            if (want != Joinable) SetJoinable(want, inOrbit);
        }

        /// <summary>当前是否允许开放大厅：自动开放、没满员、轨道判定、过场保护全部通过。</summary>
        internal static bool CanOpenNow(StartOfRound round)
        {
            if (round == null) return false;
            if (!AutoReopen.Value) return false;
            if (IsFull(round)) return false;
            if (OrbitOnly.Value && !IsInOrbit(round)) return false;
            if (CutOnCutscene.Value && IsCutsceneGuarded(round)) return false;
            return true;
        }

        /// <summary>
        /// 是否处于过场/结局类场景。三个可靠信号任取其一：
        /// 结局被解雇过场、本机玩家控制权被系统接管（星球介绍镜头/过场）、下地与返航之间的镜头过渡。
        /// </summary>
        internal static bool IsCutscene(StartOfRound round)
        {
            if (round == null) return false;

            string why = null;

            if (round.firingPlayersCutsceneRunning)
            {
                why = "结局/被解雇过场";
            }
            else
            {
                var net = GameNetworkManager.Instance;
                var lpc = net != null ? net.localPlayerController : null;

                if (lpc != null && !lpc.isPlayerControlled && !lpc.isPlayerDead)
                {
                    why = "本机玩家控制被接管";
                }
                else if (!round.inShipPhase && !round.shipHasLanded && !round.shipIsLeaving)
                {
                    why = "下地/返航镜头过渡";
                }
            }

            if (why == null) return false;

            if (_cutsceneWhy != why)
            {
                _cutsceneWhy = why;
                if (VerboseLog.Value) Log.LogInfo("过场保护：检测到 " + why + "，暂停接受加入。");
            }

            return true;
        }

        /// <summary>过场保护判定，带“过场结束后延迟恢复”的宽限。</summary>
        internal static bool IsCutsceneGuarded(StartOfRound round)
        {
            if (IsCutscene(round))
            {
                _cutsceneSeen = true;
                return true;
            }

            if (_cutsceneSeen)
            {
                _cutsceneSeen = false;
                _cutsceneWhy = null;
                _cutsceneResumeAt = Time.unscaledTime + Mathf.Max(0f, CutsceneRecoverDelay.Value);
                if (VerboseLog.Value) Log.LogInfo("过场保护：过场结束，" + CutsceneRecoverDelay.Value + " 秒后恢复开放判定。");
            }

            if (_cutsceneResumeAt > 0f)
            {
                if (Time.unscaledTime < _cutsceneResumeAt) return true;
                _cutsceneResumeAt = 0f;
            }

            return false;
        }

        /// <summary>轨道判定：在舰内相位、没落地、也没在离地途中。</summary>
        internal static bool IsInOrbit(StartOfRound round)
        {
            return round.inShipPhase && !round.shipHasLanded && !round.shipIsLeaving;
        }

        internal static bool IsFull(StartOfRound round)
        {
            if (round.allPlayerScripts == null) return false;
            return round.connectedPlayersAmount + 1 >= round.allPlayerScripts.Length;
        }

        /// <summary>真正切换大厅可加入状态，并同步“邀请好友”按钮亮度。</summary>
        internal static void SetJoinable(bool value, bool inOrbit)
        {
            var net = GameNetworkManager.Instance;
            if (net == null) return;

            bool changed = Joinable != value;
            Joinable = value;

            try
            {
                // 走原版入口，v81 里它顺带维护 chall 大厅数据，别自己调 Steamworks。
                net.SetLobbyJoinable(value);
            }
            catch (Exception e)
            {
                Log.LogWarning("设置大厅可加入状态失败：" + e.Message);
            }

            try
            {
                var menu = UnityEngine.Object.FindObjectOfType<QuickMenuManager>();
                if (menu != null && menu.inviteFriendsTextAlpha != null)
                {
                    menu.inviteFriendsTextAlpha.alpha = value ? 1f : 0.2f;
                }
            }
            catch
            {
                // 菜单没加载出来时忽略
            }

            if (changed && VerboseLog.Value)
            {
                Log.LogInfo((value ? "开放" : "关闭") + "中途加入（轨道内=" + inOrbit + "）。");
            }

            if (!changed) return;

            if (value && TipOnOpen.Value)
            {
                ShowTip(TipOpenHeader.Value, TipOpenBody.Value);
            }
            else if (!value && !inOrbit && TipOnClose.Value)
            {
                ShowTip(TipCloseHeader.Value, TipCloseBody.Value);
            }
        }

        internal static void ShowTip(string header, string body, bool warning = false)
        {
            try
            {
                if (HUDManager.Instance == null) return;
                HUDManager.Instance.DisplayTip(header, body, warning, false, TipPrefsPrefix + header);
            }
            catch (Exception e)
            {
                if (VerboseLog.Value) Log.LogWarning("提示显示失败：" + e.Message);
            }
        }

        /// <summary>
        /// 往游戏聊天框写一条系统消息。
        /// v81 里 HUDManager.AddChatMessage 是私有的，用反射调用：传空玩家名 + -1 发送者，
        /// 原版会给它自动套上紫色系统样式，也不会被“自己发的消息”过滤掉。
        /// HUD 还没起来时先缓存，等 HUD 可用再补写。
        /// </summary>
        internal static void Chat(string message)
        {
            if (string.IsNullOrEmpty(message)) return;

            var hud = HUDManager.Instance;
            if (hud != null)
            {
                try
                {
                    if (_addChat == null)
                    {
                        _addChat = AccessTools.Method(typeof(HUDManager), "AddChatMessage",
                            new[] { typeof(string), typeof(string), typeof(int), typeof(bool) });
                    }

                    if (_addChat != null)
                    {
                        _addChat.Invoke(hud, new object[] { message, string.Empty, -1, false });
                        return;
                    }

                    Log.LogWarning("没找到 HUDManager.AddChatMessage，聊天框提示暂时不可用。");
                }
                catch (Exception e)
                {
                    if (VerboseLog.Value) Log.LogWarning("聊天框写入失败，稍后重试：" + e.Message);
                }
            }

            _pendingChat = message;
            _pendingChatDeadline = Time.unscaledTime + 30f;
        }

        private static void FlushPendingChat()
        {
            if (_pendingChat == null) return;
            if (Time.unscaledTime > _pendingChatDeadline)
            {
                _pendingChat = null;
                return;
            }

            var hud = HUDManager.Instance;
            if (hud == null) return;
            if (_addChat == null) return;

            try
            {
                _addChat.Invoke(hud, new object[] { _pendingChat, string.Empty, -1, false });
                _pendingChat = null;
            }
            catch
            {
                // 聊天框还没初始化，下一帧再试
            }
        }

        /// <summary>主机拉闸：关大厅、硬拒新连接、切断还在接入路上的客户端。</summary>
        internal static void HardCut(string trigger)
        {
            Blocked = true;

            var net = GameNetworkManager.Instance;
            if (net == null) return;

            SetJoinable(false, false);

            if (!net.disallowConnection)
            {
                net.disallowConnection = true;
                _weSetDisallow = true;
            }

            var manager = NetworkManager.Singleton;
            if (manager == null) return;

            var ids = new List<ulong>(manager.ConnectedClientsIds);
            foreach (ulong id in ids)
            {
                if (id == manager.LocalClientId) continue;
                if (!RecentApprovals.ContainsKey(id)) continue;

                if (IsFullyJoinedPlayer(id))
                {
                    RecentApprovals.Remove(id);
                    continue;
                }

                try
                {
                    manager.DisconnectClient(id, CutReasonText.Value);
                    Log.LogInfo("拉闸切断：" + trigger + "，已断开仍在接入的客户端 " + id + "。");
                }
                catch (Exception e)
                {
                    Log.LogWarning("断开客户端 " + id + " 失败：" + e.Message);
                }

                RecentApprovals.Remove(id);
            }
        }

        internal static void ClearHardCut()
        {
            Blocked = false;
            RecentApprovals.Clear();

            if (_weSetDisallow)
            {
                var net = GameNetworkManager.Instance;
                if (net != null) net.disallowConnection = false;
                _weSetDisallow = false;
            }
        }

        /// <summary>该客户端是否已经是一个“能操作的玩家”，是就别断它。</summary>
        internal static bool IsFullyJoinedPlayer(ulong clientId)
        {
            var round = StartOfRound.Instance;
            if (round == null || round.allPlayerScripts == null) return false;

            for (int i = 0; i < round.allPlayerScripts.Length; i++)
            {
                var player = round.allPlayerScripts[i];
                if (player == null) continue;
                if (player.playerClientId != clientId) continue;
                if (player.isPlayerControlled || player.isPlayerDead) return true;
            }

            return false;
        }

        private static void TrimApprovals()
        {
            if (RecentApprovals.Count == 0) return;

            float limit = Time.unscaledTime - Mathf.Max(5f, CutGraceSeconds.Value * 2f);
            List<ulong> stale = null;
            foreach (var pair in RecentApprovals)
            {
                if (pair.Value >= limit) continue;
                if (stale == null) stale = new List<ulong>();
                stale.Add(pair.Key);
            }

            if (stale == null) return;
            foreach (ulong id in stale) RecentApprovals.Remove(id);
        }
    }
}
