using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Logging;
using Core.Scene;
using Core.Unit;
using GameLogic;
using Tools;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 BornLand:&lt;HeroId&gt;[:&lt;SkinId&gt;] 与 BornLand:&lt;LandTexName&gt; 的 3D 棋盘角色出生格贴图替换。
    /// 通过 MaterialPropertyBlock 无损覆盖 PlatformFrame.StampRenderer 的 _BaseMap 与 _EmissionMap，
    /// 不修改游戏共享/实例材质，卸载或切场时自动清空 PropertyBlock 并释放自建纹理。
    /// </summary>
    internal sealed class BornLandApplier : IDisposable
    {
        private sealed class LandRule
        {
            public PlannedPatch Patch;
            public string CacheKey;
            public Texture2D CachedTexture;
            public bool LoadFailed;
        }

        private sealed class AppliedLand
        {
            public int RendererId;
            public Renderer Renderer;
            public Texture2D AppliedTexture;
        }

        private readonly Dictionary<long, LandRule> _byHeroSkin = new Dictionary<long, LandRule>();
        private readonly Dictionary<string, LandRule> _byTextureName = new Dictionary<string, LandRule>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Texture2D> _sharedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly Dictionary<int, AppliedLand> _applied = new Dictionary<int, AppliedLand>();
        private readonly Dictionary<int, UnitLand> _bornLandBySlotScratch = new Dictionary<int, UnitLand>();
        private readonly ModLogger _log;

        private MaterialPropertyBlock _mpb;
        private int _baseMapId;
        private int _emissionMapId;
        private bool _shaderIdsResolved;

        private bool _hasEnteredBattle;
        private bool _awaitingInitialLands;
        private long _awaitingDeadlineTicks;
        private long _nextSyncTicks;

        private const long SteadySyncIntervalTicks = TimeSpan.TicksPerMillisecond * 1000;
        private const long InitialBurstDurationTicks = TimeSpan.TicksPerSecond * 15;

        public BornLandApplier(ModLogger log)
        {
            _log = log;
        }

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrEmpty(p.FromFile)) continue;

                var kind = BornLandLogic.TryParseTarget(p.Target, out int heroId, out int skinId, out string texName);
                if (kind == BornLandTargetKind.None) continue;

                string normRel;
                try { normRel = ContentPackRules.NormalizeRelativePath(p.FromFile); }
                catch { continue; }

                string packId = p.Pack?.Manifest?.Id ?? "";
                var rule = new LandRule
                {
                    Patch = p,
                    CacheKey = packId + "\n" + normRel
                };

                if (kind == BornLandTargetKind.Hero)
                    _byHeroSkin[BornLandLogic.MakeHeroSkinKey(heroId, skinId)] = rule;
                else
                    _byTextureName[texName] = rule;
            }

            if (!HasRules) return;

            if (IsInBattleScene())
            {
                _hasEnteredBattle = true;
                BeginInitialBurst();
            }

            _log.Info($"BornLandApplier 就绪: {_byHeroSkin.Count} 项角色出生格, {_byTextureName.Count} 项按贴图名匹配");
        }

        private bool HasRules => _byHeroSkin.Count > 0 || _byTextureName.Count > 0;

        public void OnSceneChanged(bool unloaded)
        {
            if (!HasRules) return;

            PruneDeadApplied();
            _nextSyncTicks = 0;

            bool inBattle = IsInBattleScene();
            if (inBattle)
            {
                _hasEnteredBattle = true;
                BeginInitialBurst();
            }
            else if (_hasEnteredBattle && unloaded)
            {
                ReleaseGraphicsAndRestore();
                _hasEnteredBattle = false;
                _awaitingInitialLands = false;
            }
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            long nowTicks = DateTime.UtcNow.Ticks;
            if (!_awaitingInitialLands && nowTicks < _nextSyncTicks)
                return;

            bool inBattle = IsInBattleScene();
            if (inBattle && !_hasEnteredBattle)
            {
                _hasEnteredBattle = true;
                BeginInitialBurst();
            }

            if (!inBattle)
            {
                _awaitingInitialLands = false;
                _nextSyncTicks = nowTicks + SteadySyncIntervalTicks;
                return;
            }

            bool allApplied = SyncBornLands();
            if (_awaitingInitialLands)
            {
                if (allApplied || nowTicks >= _awaitingDeadlineTicks)
                {
                    _awaitingInitialLands = false;
                    _nextSyncTicks = nowTicks + SteadySyncIntervalTicks;
                }
            }
            else
            {
                _nextSyncTicks = nowTicks + SteadySyncIntervalTicks;
            }
        }

        private void BeginInitialBurst()
        {
            _awaitingInitialLands = true;
            _awaitingDeadlineTicks = DateTime.UtcNow.Ticks + InitialBurstDurationTicks;
            _nextSyncTicks = 0;
        }

        private bool SyncBornLands()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                var players = battle?.PlayerDatas;
                if (players == null || players.Count == 0) return false;

                if (!SimpleSingletonProvider<LandManager>.hasInstance) return false;
                var nodeDict = SimpleSingletonProvider<LandManager>.inst?.NodeDict;
                if (nodeDict == null || nodeDict.Count == 0) return false;

                _bornLandBySlotScratch.Clear();
                foreach (var kv in nodeDict)
                {
                    var land = kv.Value;
                    if (!IsUnityObjectAlive(land)) continue;
                    if (land.LandType == LandType.Born)
                        _bornLandBySlotScratch[land.PlayerSerialNumber] = land;
                }
                if (_bornLandBySlotScratch.Count == 0) return false;

                EnsureShaderIds();
                if (_mpb == null) return false;

                bool allMatchedApplied = true;
                for (int i = 0; i < players.Count; i++)
                {
                    var player = players[i]?.player;
                    if (player?.Hero == null) continue;

                    int heroId = player.Hero.HeroId;
                    int skinId = player.standingPainting != null ? player.standingPainting.ItemID : 0;
                    string landTexName = player.characterConfig != null ? player.characterConfig.LandTex : null;

                    var rule = BornLandLogic.ResolveRule(_byHeroSkin, _byTextureName, heroId, skinId, landTexName);
                    if (rule == null || rule.LoadFailed) continue;

                    if (!_bornLandBySlotScratch.TryGetValue(player.Slot, out var bornLand) || !IsUnityObjectAlive(bornLand))
                    {
                        allMatchedApplied = false;
                        continue;
                    }

                    var frame = GetPlatformFrameSafe(bornLand);
                    if (!IsUnityObjectAlive(frame) || !IsUnityObjectAlive(frame.Stamp))
                    {
                        allMatchedApplied = false;
                        continue;
                    }

                    var renderer = GetRendererSafe(frame.Stamp);
                    if (!IsUnityObjectAlive(renderer))
                    {
                        allMatchedApplied = false;
                        continue;
                    }

                    var tex = GetOrLoadTexture(rule);
                    if (!IsUnityObjectAlive(tex)) continue;

                    int rendererId = GetInstanceIdSafe(renderer);
                    if (_applied.TryGetValue(rendererId, out var existing)
                        && ReferenceEquals(existing.Renderer, renderer)
                        && ReferenceEquals(existing.AppliedTexture, tex))
                    {
                        continue;
                    }

                    if (ApplyTextureBlockSafe(renderer, tex))
                    {
                        _applied[rendererId] = new AppliedLand
                        {
                            RendererId = rendererId,
                            Renderer = renderer,
                            AppliedTexture = tex
                        };
                    }
                    else
                    {
                        allMatchedApplied = false;
                    }
                }

                return allMatchedApplied;
            }
            catch
            {
                return false;
            }
        }

        private Texture2D GetOrLoadTexture(LandRule rule)
        {
            if (IsUnityObjectAlive(rule.CachedTexture))
                return rule.CachedTexture;
            if (rule.LoadFailed) return null;

            if (_sharedTextures.TryGetValue(rule.CacheKey, out var shared) && IsUnityObjectAlive(shared))
            {
                rule.CachedTexture = shared;
                return shared;
            }

            try
            {
                var p = rule.Patch;
                byte[] bytes = p.Pack.Source.ReadBytes(p.FromFile);
                var nTex = AssetGateway.CreateNTexture(bytes, "bornland_" + p.Target, readable: false);
                if (!(nTex?.nativeTexture is Texture2D tex) || !IsUnityObjectAlive(tex))
                {
                    rule.LoadFailed = true;
                    return null;
                }

                nTex.destroyMethod = FairyGUI.DestroyMethod.None;
                nTex.Dispose();

                _sharedTextures[rule.CacheKey] = tex;
                _ownedTextures.Add(tex);
                rule.CachedTexture = tex;
                return tex;
            }
            catch (Exception ex)
            {
                rule.LoadFailed = true;
                _log.Warn($"读取出生格贴图失败 ({rule.Patch.Pack.Manifest.Id} -> {rule.Patch.FromFile}): {ex.Message}");
                return null;
            }
        }

        private void EnsureShaderIds()
        {
            if (!_shaderIdsResolved)
            {
                _shaderIdsResolved = true;
                try
                {
                    _baseMapId = PropertyToIdRaw("_BaseMap");
                    _emissionMapId = PropertyToIdRaw("_EmissionMap");
                }
                catch { }
            }
            if (_mpb == null)
            {
                try { _mpb = CreatePropertyBlockRaw(); }
                catch { }
            }
        }

        private bool ApplyTextureBlockSafe(Renderer renderer, Texture2D tex)
        {
            try
            {
                GetPropertyBlockRaw(renderer, _mpb);
                if (_baseMapId != 0) SetPropertyBlockTextureRaw(_mpb, _baseMapId, tex);
                if (_emissionMapId != 0) SetPropertyBlockTextureRaw(_mpb, _emissionMapId, tex);
                SetPropertyBlockRaw(renderer, _mpb);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void PruneDeadApplied()
        {
            if (_applied.Count == 0) return;
            var dead = new List<int>();
            foreach (var kv in _applied)
            {
                if (!IsUnityObjectAlive(kv.Value.Renderer))
                    dead.Add(kv.Key);
            }
            for (int i = 0; i < dead.Count; i++)
                _applied.Remove(dead[i]);
        }

        private void ReleaseGraphicsAndRestore()
        {
            foreach (var kv in _applied)
            {
                var r = kv.Value.Renderer;
                if (IsUnityObjectAlive(r))
                {
                    try { SetPropertyBlockRaw(r, null); } catch { }
                }
            }
            _applied.Clear();

            foreach (var r in _byHeroSkin.Values)
            {
                r.CachedTexture = null;
                r.LoadFailed = false;
            }
            foreach (var r in _byTextureName.Values)
            {
                r.CachedTexture = null;
                r.LoadFailed = false;
            }

            for (int i = 0; i < _ownedTextures.Count; i++)
            {
                var t = _ownedTextures[i];
                if (IsUnityObjectAlive(t))
                {
                    try { DestroyUnityObjectRaw(t); } catch { }
                }
            }
            _ownedTextures.Clear();
            _sharedTextures.Clear();
        }

        public void Dispose()
        {
            ReleaseGraphicsAndRestore();
            _byHeroSkin.Clear();
            _byTextureName.Clear();
            _bornLandBySlotScratch.Clear();
            _hasEnteredBattle = false;
            _awaitingInitialLands = false;
            _nextSyncTicks = 0;
        }

        private static bool IsInBattleScene()
        {
            try
            {
                if (IsUnityObjectAlive(BattleSceneController.inst)) return true;
                if (SimpleSingletonProvider<SceneManager>.hasInstance)
                    return SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;
            }
            catch { }
            return false;
        }

        // =====================================================================
        // Unity ECall 隔离辅助（遵循 CESIUM004，NoInlining 不含 try/catch）
        // =====================================================================

        private static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        private static int GetInstanceIdSafe(UnityEngine.Object obj)
        {
            try { return GetInstanceIdRaw(obj); }
            catch { return 0; }
        }

        private static PlatformFrame GetPlatformFrameSafe(UnitLand land)
        {
            try { return GetPlatformFrameRaw(land); }
            catch { return null; }
        }

        private static Renderer GetRendererSafe(GameObject go)
        {
            try { return GetRendererRaw(go); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int PropertyToIdRaw(string name) => Shader.PropertyToID(name);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MaterialPropertyBlock CreatePropertyBlockRaw() => new MaterialPropertyBlock();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetPropertyBlockRaw(Renderer r, MaterialPropertyBlock mpb) => r.GetPropertyBlock(mpb);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetPropertyBlockTextureRaw(MaterialPropertyBlock mpb, int id, Texture tex) => mpb.SetTexture(id, tex);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetPropertyBlockRaw(Renderer r, MaterialPropertyBlock mpb) => r.SetPropertyBlock(mpb);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetInstanceIdRaw(UnityEngine.Object obj) => obj.GetInstanceID();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PlatformFrame GetPlatformFrameRaw(UnitLand land) => land.transform.GetComponentInChildren<PlatformFrame>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Renderer GetRendererRaw(GameObject go) => go.GetComponent<Renderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);
    }
}
