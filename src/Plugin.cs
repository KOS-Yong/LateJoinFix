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
        public const string Name = "LateJoinFix";
        public const string Version = "0.0.2";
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

            Enabled = Config.Bind("01 General", "Enabled", true,
                "When off, the plugin does nothing at all (same as not installed).");
            AutoReopen = Config.Bind("02 Lobby", "Auto reopen in orbit", true,
                "As host, automatically make the lobby joinable again when the ship is back in orbit. Host only; installing it as a client changes nothing here.");
            OrbitOnly = Config.Bind("02 Lobby", "Orbit only", true,
                "On: joining is closed while the ship is landing or leaving and only open while it sits in orbit (recommended). Off: only the descent window is closed, the lobby stays open the rest of the time; use at your own risk.");
            PollInterval = Config.Bind("02 Lobby", "Poll interval (seconds)", 0.5f,
                "Fallback polling only; normal state changes are driven by game events. 0.3-1.0 works well.");

            TipOnOpen = Config.Bind("03 Screen notices", "Notify on open", true, "Show a notice on the host screen when the lobby is opened in orbit.");
            TipOnClose = Config.Bind("03 Screen notices", "Notify on close", false, "Show a notice when joining is closed. Off by default so every descent does not spam one.");
            TipOnJoin = Config.Bind("03 Screen notices", "Notify on join", true, "Show a notice on the host screen after a late joining player finishes connecting.");
            TipOpenHeader = Config.Bind("03 Screen notices", "Open notice title", "Late join");
            TipOpenBody = Config.Bind("03 Screen notices", "Open notice body", "The ship is back in orbit. Late joining is available now.");
            TipCloseHeader = Config.Bind("03 Screen notices", "Close notice title", "Late join closed");
            TipCloseBody = Config.Bind("03 Screen notices", "Close notice body", "The ship has left orbit. Late joining is paused.");
            TipJoinHeader = Config.Bind("03 Screen notices", "Join notice title", "Someone joined");
            TipJoinBody = Config.Bind("03 Screen notices", "Join notice body", "A new player joined this game. Players aboard: {0}. ({0} is replaced with the current count)");

            VisibilityFix = Config.Bind("04 Invisible join fix", "Enable late join repair", true,
                "Resets leftover uncontrolled / corpse-occupied state on late joining players back to a normal model, covering invisible late joiners and swapped radar names under MoreCompany.");
            RepairDelays = Config.Bind("04 Invisible join fix", "Repair retry times (seconds)", "0.5,1.5,3,6",
                "After a player joins or the ship returns to orbit, one repair pass runs at each of these times (comma separated).");
            VerboseLog = Config.Bind("05 Debug", "Verbose log", false,
                "Log every state change and repair action. Turn on while troubleshooting.");

            CutOnLever = Config.Bind("06 Lever cut", "Cut connections on lever pull", true,
                "The moment the host pulls the lever (and when the ship leaves): close the lobby, hard reject every new connection, and drop clients approved recently that have not finished joining yet.");
            CutGraceSeconds = Config.Bind("06 Lever cut", "Handshake window (seconds)", 12f,
                "Only clients approved within this window that never became a normal player are dropped. People who have been playing are unaffected.");
            CutReasonText = Config.Bind("06 Lever cut", "Rejection reason", "The ship is landing, this join attempt was cancelled.",
                "Reason shown on the client side when a new connection is rejected after the lever is pulled.");

            ChatOnClientJoining = Config.Bind("07 Chat notices", "Notify local player when joining", true,
                "Print a joining line in your own chat box when you click join.");
            ChatOnSomeoneJoining = Config.Bind("07 Chat notices", "Notify host when someone joins", true,
                "Print a line in the host's chat box when the host approves an incoming connection.");
            ChatOnRejected = Config.Bind("07 Chat notices", "Notify local player when rejected", true,
                "Explain in chat when your own join attempt is rejected by the host.");
            ChatClientJoiningText = Config.Bind("07 Chat notices", "Local joining text", "Joining the host, please wait...");
            ChatSomeoneJoiningText = Config.Bind("07 Chat notices", "Someone joining text", "A player is joining this game...");
            ChatRejectedText = Config.Bind("07 Chat notices", "Rejected text", "Join failed");

            CutOnCutscene = Config.Bind("08 Cutscene guard", "Force close during cutscenes and ending", false,
                "When on: the lobby is closed and new connections are rejected while an ending / dismissal cutscene, a descent or return camera transition, or a system takeover of the local player is detected; it reopens once the cutscene ends and the ship is back in orbit.");
            CutsceneRecoverDelay = Config.Bind("08 Cutscene guard", "Recover delay after cutscene (seconds)", 2f,
                "Wait this long after a cutscene ends before reopening, so it does not fire in the middle of a camera switch or scene load.");

            CleanStats = Config.Bind("09 End game stats", "Hide disconnected players in end game stats", true,
                "The vanilla end game screen keeps players who disconnected mid-game in the list with only a missing icon. When on, those rows are removed entirely (someone who dropped and rejoined as a normal player is not affected).");

            try
            {
                new Harmony(PluginInfo.GUID).PatchAll(typeof(Plugin).Assembly);
            }
            catch (Exception e)
            {
                Log.LogError("Harmony patching failed, plugin is inactive: " + e);
                return;
            }

            Log.LogInfo(PluginInfo.Name + " " + PluginInfo.Version + " loaded: orbit auto reopen + lever cut + chat notices + late join repair.");
        }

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
                if (VerboseLog.Value) Log.LogWarning("Polling error: " + e.Message);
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
                if (!Blocked || Joinable) HardCut("cutscene / ending");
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
                why = "ending / dismissal cutscene";
            }
            else
            {
                var net = GameNetworkManager.Instance;
                var lpc = net != null ? net.localPlayerController : null;

                if (lpc != null && !lpc.isPlayerControlled && !lpc.isPlayerDead)
                {
                    why = "local player control taken over";
                }
                else if (!round.inShipPhase && !round.shipHasLanded && !round.shipIsLeaving)
                {
                    why = "descent / return camera transition";
                }
            }

            if (why == null) return false;

            if (_cutsceneWhy != why)
            {
                _cutsceneWhy = why;
                if (VerboseLog.Value) Log.LogInfo("Cutscene guard: detected " + why + ", joining paused.");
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
                if (VerboseLog.Value) Log.LogInfo("Cutscene guard: cutscene ended, reopening in " + CutsceneRecoverDelay.Value + " s.");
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
                Log.LogWarning("Failed to set lobby joinable state: " + e.Message);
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
                Log.LogInfo((value ? "Opened" : "Closed") + " late joining (in orbit = " + inOrbit + ").");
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
                if (VerboseLog.Value) Log.LogWarning("Failed to show notice: " + e.Message);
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

                    Log.LogWarning("HUDManager.AddChatMessage not found, chat notices are unavailable for now.");
                }
                catch (Exception e)
                {
                    if (VerboseLog.Value) Log.LogWarning("Chat write failed, will retry: " + e.Message);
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
                    Log.LogInfo("Hard cut (" + trigger + "): dropped client " + id + " that was still joining.");
                }
                catch (Exception e)
                {
                    Log.LogWarning("Failed to disconnect client " + id + ": " + e.Message);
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
