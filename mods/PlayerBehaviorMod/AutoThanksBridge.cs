using System;
using System.Reflection;
using CesiumLoader.SDK.Mods;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 与 <c>AutoThanksMod</c> 的运行时松耦合反射桥接：无需编译期引用或强依赖，
    /// 当 <c>AutoThanksMod</c> 未加载、被停用或为旧版本时全部调用平滑降级为不可用（<c>-1</c>）。
    /// </summary>
    internal sealed class AutoThanksBridge
    {
        internal const int SkipReasonUnavailable = -1;
        internal const int SkipReasonNone = 0;
        internal const int SkipReasonMatchSkipped = 1;
        internal const int SkipReasonMuted = 2;
        internal const int SkipReasonConfigExcluded = 3;
        internal const int SkipReasonOffline = 4;

        private object _cachedMod;
        private MethodInfo _isActiveMethod;
        private MethodInfo _getReasonMethod;
        private MethodInfo _toggleSkipMethod;

        internal bool IsEscAutoLikeActive()
        {
            object mod = ResolveActiveMod();
            if (mod == null || _isActiveMethod == null) return false;
            try
            {
                return (bool)_isActiveMethod.Invoke(mod, null);
            }
            catch
            {
                return false;
            }
        }

        internal int GetPlayerLikeSkipReasonCode(long playerId, bool isMutedInBattle, bool isOffline)
        {
            if (playerId <= 0) return SkipReasonUnavailable;
            object mod = ResolveActiveMod();
            if (mod == null || _getReasonMethod == null) return SkipReasonUnavailable;
            try
            {
                return (int)_getReasonMethod.Invoke(mod, new object[] { playerId, isMutedInBattle, isOffline });
            }
            catch
            {
                return SkipReasonUnavailable;
            }
        }

        internal int TogglePlayerMatchSkip(long playerId, string nick)
        {
            if (playerId <= 0) return SkipReasonUnavailable;
            object mod = ResolveActiveMod();
            if (mod == null || _toggleSkipMethod == null) return SkipReasonUnavailable;
            try
            {
                return (int)_toggleSkipMethod.Invoke(mod, new object[] { playerId, nick ?? string.Empty });
            }
            catch
            {
                return SkipReasonUnavailable;
            }
        }

        private object ResolveActiveMod()
        {
            try
            {
                ModContext ctx = ModRegistry.Get("AutoThanksMod");
                if (ctx == null || ctx.IsCleaned || ctx.Mod == null)
                {
                    ClearCache();
                    return null;
                }

                if (!ReferenceEquals(_cachedMod, ctx.Mod))
                {
                    _cachedMod = ctx.Mod;
                    Type t = _cachedMod.GetType();
                    _isActiveMethod = t.GetMethod("IsEscAutoLikeActive", BindingFlags.Instance | BindingFlags.Public);
                    _getReasonMethod = t.GetMethod(
                        "GetPlayerLikeSkipReasonCode",
                        BindingFlags.Instance | BindingFlags.Public,
                        null,
                        new[] { typeof(long), typeof(bool), typeof(bool) },
                        null);
                    _toggleSkipMethod = t.GetMethod(
                        "TogglePlayerMatchSkip",
                        BindingFlags.Instance | BindingFlags.Public,
                        null,
                        new[] { typeof(long), typeof(string) },
                        null);
                }

                return _cachedMod;
            }
            catch
            {
                ClearCache();
                return null;
            }
        }

        private void ClearCache()
        {
            _cachedMod = null;
            _isActiveMethod = null;
            _getReasonMethod = null;
            _toggleSkipMethod = null;
        }
    }
}
