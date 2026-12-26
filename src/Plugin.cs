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
        public const string Version = "0.0.3";
    }

    [BepInPlugin(PluginInfo.GUID, PluginInfo.Name, PluginInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<string> Language;
        internal static ConfigEntry<bool> AutoReopen;
        internal static ConfigEntry<bool> OrbitOnly;
        internal static ConfigEntry<bool> StayClosedAfterLever;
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
        internal static ConfigEntry<bool> MuteVoiceLogs;

        internal static ConfigEntry<bool> CutOnLever;
        internal static ConfigEntry<bool> CutInFlight;
        internal static ConfigEntry<float> CutGraceSeconds;
        internal static ConfigEntry<string> CutReasonText;

        internal static ConfigEntry<bool> CutOnCutscene;
        internal static ConfigEntry<float> CutsceneRecoverDelay;

        internal static ConfigEntry<bool> CleanStats;
        internal static ConfigEntry<bool> CleanPlayerList;
        internal static ConfigEntry<bool> CleanSpectate;

        internal static ConfigEntry<bool> ChatOnClientJoining;
        internal static ConfigEntry<bool> ChatOnSomeoneJoining;
        internal static ConfigEntry<bool> ChatOnRejected;
        internal static ConfigEntry<string> ChatClientJoiningText;
        internal static ConfigEntry<string> ChatSomeoneJoiningText;
        internal static ConfigEntry<string> ChatRejectedText;
        internal static ConfigEntry<string> ChatNoticeColor;

        // 我们认为当前大厅是否对好友/公开列表开放
        internal static bool Joinable;

        // 拉闸后的硬拦截状态：连审批都直接拒，正在接入的客户端直接断
        internal static bool Blocked;

        // 拉过闸的这一局：记住是哪个 StartOfRound，之后一律不再开大厅（换新局自动解除）
        internal static StartOfRound LockedRound;

        // 记录最近放行过的客户端，用于拉闸时精确切断“还在接入路上”的人
        internal static readonly Dictionary<ulong, float> RecentApprovals = new Dictionary<ulong, float>();

        private static bool _weSetDisallow;
        private static bool _warnedLobbyGone;
        private static bool _cutsceneSeen;
        private static float _cutsceneResumeAt;
        private static string _cutsceneWhy;
        private static string _pendingChat;
        private static float _pendingChatDeadline;
        private static System.Reflection.MethodInfo _addChat;

        private float _nextPoll;
        private static float _nextListSweep;
        private static float _nextBoxSweep;
        private static float _departureHoldUntil;
        private static System.Reflection.FieldInfo _spectateBoxField;
        private const string TipPrefsPrefix = "OrbitLateJoinCN_Tip_";

        /// <summary>当前是否使用中文玩家文本（配置项 Language = cn）。</summary>
        internal static bool Chinese
        {
            get
            {
                var v = Language != null ? Language.Value : null;
                return v != null && v.Trim().ToLowerInvariant() == "cn";
            }
        }

        /// <summary>按当前语言取内置文本。</summary>
        internal static string T(string en, string cn)
        {
            return Chinese ? cn : en;
        }

        /// <summary>配置里填了就用配置，留空就用当前语言的内置文本。</summary>
        internal static string TextOr(string configured, string en, string cn)
        {
            return string.IsNullOrEmpty(configured) ? T(en, cn) : configured;
        }

        /// <summary>本机点击加入时写进聊天框的那句。</summary>
        internal static string ChatLocalJoining
        {
            get { return TextOr(ChatClientJoiningText.Value, "Joining the host, please wait...", "正在加入主机，请稍候…"); }
        }

        /// <summary>有人正在接入时主机聊天框的那句。</summary>
        internal static string ChatSomeoneJoining
        {
            get { return TextOr(ChatSomeoneJoiningText.Value, "A player is joining this game...", "有玩家正在加入本局…"); }
        }

        /// <summary>本机被拒时聊天框的开头（后面会拼拒绝原因）。</summary>
        internal static string ChatRejected
        {
            get { return TextOr(ChatRejectedText.Value, "Join failed", "加入失败"); }
        }

        /// <summary>拉闸时给客户端看的拒绝原因。</summary>
        internal static string CutReason
        {
            get { return TextOr(CutReasonText.Value, "The ship is landing, this join attempt was cancelled.", "飞船正在降落，本次加入已被取消。"); }
        }

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            Enabled = Config.Bind("01 General", "Enabled", true,
                "When off, the plugin does nothing at all (same as not installed).");
            Language = Config.Bind("01 General", "Language", "en",
                new ConfigDescription(
                    "Language of the player-visible text (screen notices, chat notices, rejection reason). en = English, cn = Chinese. Log lines stay English. Text fields left empty use this language's built-in text.",
                    new AcceptableValueList<string>("en", "cn")));
            AutoReopen = Config.Bind("02 Lobby", "Auto reopen in orbit", true,
                "As host, automatically make the lobby joinable again when the ship is back in orbit. Host only; installing it as a client changes nothing here.");
            OrbitOnly = Config.Bind("02 Lobby", "Orbit only", true,
                "On: joining is closed while the ship is landing or leaving and only open while it sits in orbit (recommended). Off: only the descent window is closed, the lobby stays open the rest of the time; use at your own risk.");
            StayClosedAfterLever = Config.Bind("02 Lobby", "Stay closed after lever pull", false,
                "Off by default: after the lever pull the lobby stays closed for the descent and the moon, then opens again once the ship is back in orbit, so friends can still be invited in orbit. Turn on to keep the lobby closed for the whole run after one lever pull.");
            PollInterval = Config.Bind("02 Lobby", "Poll interval (seconds)", 0.5f,
                "Fallback polling only; normal state changes are driven by game events. 0.3-1.0 works well.");

            TipOnOpen = Config.Bind("03 Screen notices", "Notify on open", true, "Show a notice on the host screen when the lobby is opened in orbit.");
            TipOnClose = Config.Bind("03 Screen notices", "Notify on close", false, "Show a notice when joining is closed. Off by default so every descent does not spam one.");
            TipOnJoin = Config.Bind("03 Screen notices", "Notify on join", true, "Show a notice on the host screen after a late joining player finishes connecting.");
            TipOpenHeader = Config.Bind("03 Screen notices", "Open notice title", "",
                "Empty = built-in text of the selected language.");
            TipOpenBody = Config.Bind("03 Screen notices", "Open notice body", "",
                "Empty = built-in text of the selected language.");
            TipCloseHeader = Config.Bind("03 Screen notices", "Close notice title", "",
                "Empty = built-in text of the selected language.");
            TipCloseBody = Config.Bind("03 Screen notices", "Close notice body", "",
                "Empty = built-in text of the selected language.");
            TipJoinHeader = Config.Bind("03 Screen notices", "Join notice title", "",
                "Empty = built-in text of the selected language.");
            TipJoinBody = Config.Bind("03 Screen notices", "Join notice body", "",
                "Empty = built-in text of the selected language. Leave {0} in if you want the player count.");

            VisibilityFix = Config.Bind("04 Invisible join fix", "Enable late join repair", true,
                "Resets leftover uncontrolled / corpse-occupied state on late joining players back to a normal model, covering invisible late joiners and swapped radar names under MoreCompany.");
            RepairDelays = Config.Bind("04 Invisible join fix", "Repair retry times (seconds)", "0.5,1.5,3,6",
                "After a player joins or the ship returns to orbit, one repair pass runs at each of these times (comma separated).");
            VerboseLog = Config.Bind("05 Debug", "Verbose log", false,
                "Log every state change and repair action. Turn on while troubleshooting.");

            MuteVoiceLogs = Config.Bind("05 Debug", "Mute voice slot log spam", true,
                "Drop the repeated \"Unable to connect player to voice ...\" and \"Skipping player #... as they are not controlled or dead\" lines that the vanilla voice refresh prints. Only these two kinds of lines are filtered; every other log stays.");

            CutOnLever = Config.Bind("06 Lever cut", "Cut connections on lever pull", true,
                "The moment the host pulls the lever (and when the ship leaves): close the lobby, hard reject every new connection, and drop clients approved recently that have not finished joining yet.");
            CutGraceSeconds = Config.Bind("06 Lever cut", "Handshake window (seconds)", 12f,
                "Only clients approved within this window that never became a normal player are dropped. People who have been playing are unaffected.");
            CutReasonText = Config.Bind("06 Lever cut", "Rejection reason", "",
                "Reason shown on the client side when a new connection is rejected after the lever is pulled. Empty = built-in text of the selected language.");
            CutInFlight = Config.Bind("06 Lever cut", "Drop in-flight joins on lever pull", false,
                "Off by default. When on, clients approved in the last few seconds that have not spawned yet are disconnected at the lever pull. Leave it off if players keep getting kicked right after joining.");

            ChatOnClientJoining = Config.Bind("07 Chat notices", "Notify local player when joining", true,
                "Print a joining line in your own chat box when you click join.");
            ChatOnSomeoneJoining = Config.Bind("07 Chat notices", "Notify host when someone joins", true,
                "Print a line in the host's chat box when the host approves an incoming connection.");
            ChatOnRejected = Config.Bind("07 Chat notices", "Notify local player when rejected", true,
                "Explain in chat when your own join attempt is rejected by the host.");
            ChatClientJoiningText = Config.Bind("07 Chat notices", "Local joining text", "",
                "Empty = built-in text of the selected language.");
            ChatSomeoneJoiningText = Config.Bind("07 Chat notices", "Someone joining text", "",
                "Empty = built-in text of the selected language.");
            ChatRejectedText = Config.Bind("07 Chat notices", "Rejected text", "",
                "Empty = built-in text of the selected language.");
            ChatNoticeColor = Config.Bind("07 Chat notices", "Notice color", "#FFFF00",
                "Rich text color of the chat notices, e.g. #FFFF00 (yellow) or #FFA500. Leave empty to use the vanilla purple system color.");

            CutOnCutscene = Config.Bind("08 Cutscene guard", "Force close during cutscenes and ending", false,
                "When on: the lobby is closed and new connections are rejected while an ending / dismissal cutscene, a descent or return camera transition, or a system takeover of the local player is detected; it reopens once the cutscene ends and the ship is back in orbit.");
            CutsceneRecoverDelay = Config.Bind("08 Cutscene guard", "Recover delay after cutscene (seconds)", 2f,
                "Wait this long after a cutscene ends before reopening, so it does not fire in the middle of a camera switch or scene load.");

            CleanStats = Config.Bind("09 End game stats", "Hide disconnected players in end game stats", true,
                "The vanilla end game screen keeps players who disconnected mid-game in the list with only a missing icon. When on, those rows are removed entirely (someone who dropped and rejoined as a normal player is not affected).");
            CleanPlayerList = Config.Bind("10 Player list", "Hide disconnected players in the player list", true,
                "The in-game player list (bottom left) sometimes keeps the row of a player who left, especially one who quit before the round started. When on, rows with no client behind them are switched off, both on disconnect and during a periodic sweep on the host.");
            CleanSpectate = Config.Bind("10 Player list", "Hide departed players in the spectate list", true,
                "The avatar rows (bottom left) are the vanilla spectate list; they are only rebuilt when the local player is dead, so the row of someone who left can stay on screen and on the end game screen. When on, the list is rebuilt as soon as a player leaves and once a second while a departed row is still showing.");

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

            // 观战/头像列表兜底巡检：主机客机都要做，每秒一次
            if (Time.unscaledTime >= _nextBoxSweep)
            {
                _nextBoxSweep = Time.unscaledTime + 1f;
                RefreshSpectateBoxes("periodic sweep");
            }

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

            // 玩家列表兜底巡检，1 秒一次就够
            if (Time.unscaledTime >= _nextListSweep)
            {
                _nextListSweep = Time.unscaledTime + 1f;
                SweepPlayerList();
            }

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
            if (Time.unscaledTime < _departureHoldUntil) return false;
            if (StayClosedAfterLever.Value && LockedRound != null && LockedRound == round) return false;
            if (IsFull(round)) return false;
            if (OrbitOnly.Value && !IsInOrbit(round)) return false;
            if (CutOnCutscene.Value && IsCutsceneGuarded(round)) return false;
            return true;
        }

        /// <summary>
        /// 拉闸瞬间到真正开始下地之间有一段动画时间（原版 StartGame 要等约 1 秒才被调用），
        /// 这段时间里飞船状态还是“在轨道”，兜底巡检会立刻把大厅又开回去。
        /// 这里按下闸就挂一个短锁定，期间既不开门也不解除硬拦截。
        /// </summary>
        internal static void HoldDeparture()
        {
            _departureHoldUntil = Time.unscaledTime + 8f;
        }

        /// <summary>是否正处于“已拉闸、还没真正离开轨道”的短锁定窗口内。</summary>
        internal static bool DepartureHoldActive
        {
            get { return Time.unscaledTime < _departureHoldUntil; }
        }

        /// <summary>回到轨道后解除短锁定。</summary>
        internal static void ClearDepartureHold()
        {
            _departureHoldUntil = 0f;
        }

        /// <summary>拉闸后把这一局锁住：之后回到轨道也不再开放大厅。</summary>
        internal static void LockAfterLever(StartOfRound round)
        {
            if (!StayClosedAfterLever.Value) return;
            if (round == null) return;
            if (LockedRound == round) return;

            LockedRound = round;
            if (VerboseLog.Value) Log.LogInfo("Lobby locked for this run: no reopening after the lever pull.");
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
                else if (round.travellingToNewLevel || (!round.inShipPhase && !round.shipHasLanded && !round.shipIsLeaving))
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

        /// <summary>
        /// 轨道判定：只有在舰内相位、没落地、没在离地、也没在下降/上升途中才算轨道。
        /// travellingToNewLevel 由 ChangeLevelServerRpc 置真、ArriveAtLevel 置假，
        /// 覆盖“正在进入大气层”这整段；漏掉它就会把下降当成轨道，边下降边开房。
        /// </summary>
        internal static bool IsInOrbit(StartOfRound round)
        {
            if (round == null) return false;
            if (!round.inShipPhase) return false;
            if (round.shipHasLanded) return false;
            if (round.shipIsLeaving) return false;
            if (round.travellingToNewLevel) return false;
            if (round.beganLoadingNewLevel) return false;
            return true;
        }

        internal static bool IsFull(StartOfRound round)
        {
            if (round.allPlayerScripts == null) return false;
            return round.connectedPlayersAmount + 1 >= round.allPlayerScripts.Length;
        }

        /// <summary>
        /// Steam 大厅是否已经没了。GameNetworkManager.currentLobby 是 Steamworks 的 Nullable&lt;Lobby&gt;，
        /// 这里不引用 Steamworks 程序集，直接反射取值：无值时装箱为 null。
        /// </summary>
        private static bool IsSteamLobbyGone(GameNetworkManager net)
        {
            try
            {
                var prop = typeof(GameNetworkManager).GetProperty("currentLobby",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance);

                if (prop == null) return false;
                return prop.GetValue(net, null) == null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 关掉游戏内玩家列表里某个槽位。原版 RemoveUserFromPlayerList 只是把 slotContainer 隐藏 +
        /// isConnected=false，有些掉线时序（尤其开局前退出）不会走到，所以这里补一刀。
        /// </summary>
        internal static void HidePlayerListSlot(int playerObjectNumber)
        {
            if (!Enabled.Value || !CleanPlayerList.Value) return;
            if (playerObjectNumber < 0) return;

            try
            {
                var menu = UnityEngine.Object.FindObjectOfType<QuickMenuManager>();
                if (menu == null || menu.playerListSlots == null) return;
                if (playerObjectNumber >= menu.playerListSlots.Length) return;

                HideSlot(menu, playerObjectNumber, "player left");
            }
            catch (Exception e)
            {
                if (VerboseLog.Value) Log.LogWarning("Player list cleanup failed: " + e.Message);
            }
        }

        /// <summary>兜底巡检：玩家列表里还亮着、但没有任何客户端占用的槽位，直接关掉。</summary>
        internal static void SweepPlayerList()
        {
            if (!Enabled.Value || !CleanPlayerList.Value) return;

            var round = StartOfRound.Instance;
            if (round == null) return;

            var clients = round.ClientPlayerList;
            if (clients == null || clients.Count == 0) return;

            try
            {
                var menu = UnityEngine.Object.FindObjectOfType<QuickMenuManager>();
                if (menu == null || menu.playerListSlots == null) return;

                for (int i = 0; i < menu.playerListSlots.Length; i++)
                {
                    var slot = menu.playerListSlots[i];
                    if (slot == null || slot.slotContainer == null) continue;
                    if (!slot.slotContainer.activeSelf) continue;

                    bool taken = false;
                    foreach (int held in clients.Values)
                    {
                        if (held != i) continue;
                        taken = true;
                        break;
                    }

                    if (taken) continue;
                    HideSlot(menu, i, "no client holds this slot");
                }
            }
            catch (Exception e)
            {
                if (VerboseLog.Value) Log.LogWarning("Player list sweep failed: " + e.Message);
            }
        }

        /// <summary>
        /// 清掉左下角头像列表（原版观战框 spectatingPlayerBoxes）里已经离开的玩家。
        /// 原版只在「本地玩家已死」时重建这套框，所以有人退出后那一行会一直留着，
        /// 结算页上也一起挂着。这里直接调原版重建函数，让原版自己按当前状态删行。
        /// </summary>
        internal static void RefreshSpectateBoxes(string why)
        {
            if (!Enabled.Value || !CleanSpectate.Value) return;

            var hud = HUDManager.Instance;
            if (hud == null) return;

            try
            {
                var boxes = GetSpectateBoxes(hud);
                if (boxes == null || boxes.Count == 0) return;

                bool departed = false;
                foreach (var kv in boxes)
                {
                    if (!IsPlayerStillHere(kv.Value))
                    {
                        departed = true;
                        break;
                    }
                }

                if (!departed) return;

                int before = boxes.Count;
                hud.UpdateBoxesSpectateUI();

                var after = GetSpectateBoxes(hud);
                int left = after != null ? after.Count : 0;
                if (left < before) Log.LogInfo("Spectate list: removed " + (before - left) + " departed row(s) (" + why + ").");
            }
            catch (Exception e)
            {
                if (VerboseLog.Value) Log.LogWarning("Spectate list cleanup failed: " + e.Message);
            }
        }

        private static Dictionary<Animator, PlayerControllerB> GetSpectateBoxes(HUDManager hud)
        {
            if (_spectateBoxField == null)
            {
                _spectateBoxField = AccessTools.Field(typeof(HUDManager), "spectatingPlayerBoxes");
            }

            return _spectateBoxField != null ? _spectateBoxField.GetValue(hud) as Dictionary<Animator, PlayerControllerB> : null;
        }

        /// <summary>这个人是否还算在本局里：还活着受控，或者它的槽位仍有客户端占着。</summary>
        private static bool IsPlayerStillHere(PlayerControllerB player)
        {
            if (player == null) return false;
            if (player.isPlayerControlled) return true;

            if (PlayerSlotOf(player) < 0) return true;

            var round = StartOfRound.Instance;
            if (round == null) return true;

            var clients = round.ClientPlayerList;
            if (clients == null) return true;

            int slot = PlayerSlotOf(player);
            foreach (var kv in clients)
            {
                if (kv.Value == slot) return true;
            }

            return false;
        }

        /// <summary>玩家槽位号：allPlayerScripts 里的下标，找不到返回 -1。</summary>
        private static int PlayerSlotOf(PlayerControllerB player)
        {
            var round = StartOfRound.Instance;
            if (round == null || round.allPlayerScripts == null) return -1;

            for (int i = 0; i < round.allPlayerScripts.Length; i++)
            {
                if (ReferenceEquals(round.allPlayerScripts[i], player)) return i;
            }

            return -1;
        }

        private static void HideSlot(QuickMenuManager menu, int index, string why)
        {
            var slot = menu.playerListSlots[index];
            if (slot == null) return;

            bool wasVisible = slot.slotContainer != null && slot.slotContainer.activeSelf;
            if (slot.slotContainer != null) slot.slotContainer.SetActive(false);
            slot.isConnected = false;

            if (wasVisible) Log.LogInfo("Player list: hid slot " + index + " (" + why + ").");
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

            // 大厅对象没了（被原版 LeaveCurrentSteamLobby 关掉）时 Steam 好友菜单里既没有加入也没有邀请入口，只能警告
            if (value && !_warnedLobbyGone && IsSteamLobbyGone(net))
            {
                _warnedLobbyGone = true;
                Log.LogWarning("Steam lobby is gone, so Steam shows no join/invite entry. Host a new lobby to get it back.");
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
                ShowTip(TextOr(TipOpenHeader.Value, "Late join", "中途加入"),
                    TextOr(TipOpenBody.Value, "The ship is back in orbit. Late joining is available now.", "飞船已回到轨道，现在可以中途加入。"));
            }
            else if (!value && !inOrbit && TipOnClose.Value)
            {
                ShowTip(TextOr(TipCloseHeader.Value, "Late join closed", "中途加入已关闭"),
                    TextOr(TipCloseBody.Value, "The ship has left orbit. Late joining is paused.", "飞船已离开轨道，中途加入已暂停。"));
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
        /// 给聊天文本套上配置里指定的颜色（TMP 富文本）。
        /// 原版 AddChatMessage 会自动把我们这条包进紫色系统色，内层 color 标签会覆盖它。
        /// </summary>
        private static string WithChatColor(string message)
        {
            var hex = ChatNoticeColor != null ? ChatNoticeColor.Value : null;
            if (string.IsNullOrEmpty(hex)) return message;

            hex = hex.Trim();
            if (hex.Length == 0) return message;
            if (hex[0] != '#') hex = "#" + hex;
            return "<color=" + hex + ">" + message + "</color>";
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
                        _addChat.Invoke(hud, new object[] { WithChatColor(message), string.Empty, -1, false });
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
                _addChat.Invoke(hud, new object[] { WithChatColor(_pendingChat), string.Empty, -1, false });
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
            float now = Time.unscaledTime;
            float window = Mathf.Max(3f, CutGraceSeconds.Value);

            // 默认不断人：只关大厅 + 拒绝新连接，已经批准进来的人一律让原版流程走完
            if (!CutInFlight.Value)
            {
                if (ids.Count > 1 && VerboseLog.Value)
                {
                    Log.LogInfo("Lever cut (" + trigger + "): lobby closed, " + (ids.Count - 1) + " client(s) left untouched (in-flight drop off).");
                }

                return;
            }

            // 每次拉闸都把“谁来、谁留”写进日志，方便回看是不是插件断的人
            if (ids.Count > 1)
            {
                Log.LogInfo("Lever cut (" + trigger + "): reviewing " + (ids.Count - 1) + " connected client(s).");
            }

            foreach (ulong id in ids)
            {
                if (id == manager.LocalClientId) continue;

                NetworkClient client = null;
                if (manager.ConnectedClients != null) manager.ConnectedClients.TryGetValue(id, out client);
                bool spawned = client != null && client.PlayerObject != null && client.PlayerObject.IsSpawned;

                float approvedAt;
                if (!RecentApprovals.TryGetValue(id, out approvedAt))
                {
                    if (VerboseLog.Value) Log.LogInfo("Lever cut (" + trigger + "): client " + id + " kept (never tracked), spawned=" + spawned + ".");
                    continue;
                }

                float age = now - approvedAt;

                if (IsFullyJoinedPlayer(id))
                {
                    RecentApprovals.Remove(id);
                    Log.LogInfo("Lever cut (" + trigger + "): client " + id + " kept (already in game), spawned=" + spawned + ".");
                    continue;
                }

                // 已经过了握手窗口还在线的人，按“早就进场了”处理，绝不断线
                if (age > window)
                {
                    RecentApprovals.Remove(id);
                    Log.LogInfo("Lever cut (" + trigger + "): client " + id + " kept (age " + age.ToString("0.0") + "s > window), spawned=" + spawned + ".");
                    continue;
                }

                try
                {
                    manager.DisconnectClient(id, CutReason);
                    Log.LogInfo("Lever cut (" + trigger + "): dropped client " + id + " still joining, age " + age.ToString("0.0") + "s, spawned=" + spawned + ".");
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

        /// <summary>
        /// 该客户端是否已经是一个“能操作的玩家”，是就别断它。
        /// 主要看 Netcode 里这个客户端的 PlayerObject 是否已经生成完毕；
        /// 再看本地玩家数组里有没有对应 actualClientId 的受控/死亡玩家兜底。
        /// </summary>
        internal static bool IsFullyJoinedPlayer(ulong clientId)
        {
            var manager = NetworkManager.Singleton;
            if (manager != null && manager.ConnectedClients != null)
            {
                NetworkClient client;
                if (manager.ConnectedClients.TryGetValue(clientId, out client) && client != null)
                {
                    if (client.PlayerObject != null && client.PlayerObject.IsSpawned) return true;
                }
            }

            var round = StartOfRound.Instance;
            if (round == null || round.allPlayerScripts == null) return false;

            for (int i = 0; i < round.allPlayerScripts.Length; i++)
            {
                var player = round.allPlayerScripts[i];
                if (player == null) continue;
                if (player.actualClientId != clientId && player.playerClientId != clientId) continue;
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
                // 已经正常进场的人不再需要跟踪，直接摘掉，避免拉闸时误判
                if (IsFullyJoinedPlayer(pair.Key) || pair.Value < limit)
                {
                    if (stale == null) stale = new List<ulong>();
                    stale.Add(pair.Key);
                }
            }

            if (stale == null) return;
            foreach (ulong id in stale) RecentApprovals.Remove(id);
        }
    }
}
