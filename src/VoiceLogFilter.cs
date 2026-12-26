using System;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OrbitLateJoinCN
{
    /// <summary>
    /// 原版 StartOfRound.RefreshPlayerVoicePlaybackObjects 会反复刷这两类行：
    ///   "Unable to connect player to voice B #0. False, True"
    ///   "Skipping player #2 as they are not controlled or dead"
    /// 它们只是语音槽位状态快照，没有排查价值，还会把控制台和日志刷满。
    /// 这里在 Unity 日志入口按前缀拦掉，只影响这两串文本，别的日志照旧。
    /// </summary>
    internal static class VoiceLogFilter
    {
        private const string VoicePrefix = "Unable to connect player to voice ";
        private const string SkipPrefix = "Skipping player #";

        internal static bool ShouldMute(object message)
        {
            if (Plugin.MuteVoiceLogs == null || !Plugin.MuteVoiceLogs.Value) return false;

            var text = message as string;
            if (string.IsNullOrEmpty(text)) return false;

            return text.StartsWith(VoicePrefix, StringComparison.Ordinal)
                || text.StartsWith(SkipPrefix, StringComparison.Ordinal);
        }
    }

    [HarmonyPatch(typeof(Debug), nameof(Debug.Log), new[] { typeof(object) })]
    internal static class Patch_MuteVoiceLog
    {
        private static bool Prefix(object message)
        {
            return !VoiceLogFilter.ShouldMute(message);
        }
    }

    [HarmonyPatch(typeof(Debug), nameof(Debug.Log), new[] { typeof(object), typeof(Object) })]
    internal static class Patch_MuteVoiceLogWithContext
    {
        private static bool Prefix(object message)
        {
            return !VoiceLogFilter.ShouldMute(message);
        }
    }

    [HarmonyPatch(typeof(Debug), nameof(Debug.LogError), new[] { typeof(object) })]
    internal static class Patch_MuteVoiceLogError
    {
        private static bool Prefix(object message)
        {
            return !VoiceLogFilter.ShouldMute(message);
        }
    }

    [HarmonyPatch(typeof(Debug), nameof(Debug.LogError), new[] { typeof(object), typeof(Object) })]
    internal static class Patch_MuteVoiceLogErrorWithContext
    {
        private static bool Prefix(object message)
        {
            return !VoiceLogFilter.ShouldMute(message);
        }
    }
}