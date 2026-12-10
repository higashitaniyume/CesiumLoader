using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using Core.Unit;
using FairyGUI;
using GameLogic;
using UnityEngine;
using UnityEngine.Events;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 CharacterAnim:&lt;HeroId&gt;[:&lt;SkinId&gt;]/&lt;ActionName&gt;：
    /// 1) 同时支持散帧序列（Frames）与雪碧图图集（AtlasFile + AtlasData JSON / 网格切片），图集只创建一张显存纹理并用 Sprite.Create 共享切片；
    /// 2) 彻底消除缺帧/帧数不匹配（如 29 帧对原版 30 帧）导致的闪回原皮：按帧序比例重采样、首帧即强制兜底自定义 Idle、
    ///    并同时在 OnLateUpdate 与 Application.onBeforeRender 两次抢占渲染前最终精灵状态。
    /// </summary>
    internal sealed class CharacterAnimApplier : IDisposable
    {
        private sealed class ActionClip
        {
            public string ActionName;
            public float Fps;
            public bool Loop;
            public List<Sprite> Sprites = new List<Sprite>();
        }

        private sealed class HeroAnimBundle
        {
            public int HeroId;
            public int SkinItemId; // 0 = 通配全部皮肤
            public Dictionary<string, ActionClip> Actions = new Dictionary<string, ActionClip>(StringComparer.OrdinalIgnoreCase);
            public ActionClip FallbackIdle;
        }

        private sealed class TrackedActor
        {
            public Component Component;
            public SpriteRenderer Renderer;
            public HeroAnimBundle Bundle;
            public Sprite Original;
            public Sprite Applied;
            public string CurrentAction = "";
            public double ElapsedSec;
            public float LastTime;
            public int LastOrigIndex = -1;
        }

        private readonly Dictionary<long, HeroAnimBundle> _bundles = new Dictionary<long, HeroAnimBundle>();
        private readonly List<TrackedActor> _actors = new List<TrackedActor>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly ModLogger _log;

        private bool _fixFlicker = true;
        private bool _beforeRenderHooked;
        private long _nextDiscoverTicks;

        public CharacterAnimApplier(ModLogger log)
        {
            _log = log;
        }

        public void Install(IList<PlannedPatch> plan, bool fixCharacterFlicker)
        {
            Dispose();
            _fixFlicker = fixCharacterFlicker;

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (!TryParseTarget(p.Target, out int heroId, out int skinId, out string actionName)) continue;

                var sprites = LoadActionSprites(p);
                if (sprites.Count == 0) continue;

                long key = MakeKey(heroId, skinId);
                if (!_bundles.TryGetValue(key, out var bundle))
                {
                    bundle = new HeroAnimBundle { HeroId = heroId, SkinItemId = skinId };
                    _bundles[key] = bundle;
                }

                var clip = new ActionClip
                {
                    ActionName = actionName,
                    Fps = p.Entry.Fps > 0f ? p.Entry.Fps : 30f,
                    Loop = p.Entry.Loop,
                    Sprites = sprites
                };
                bundle.Actions[actionName] = clip;
                if (string.Equals(actionName, "Idle", StringComparison.OrdinalIgnoreCase))
                    bundle.FallbackIdle = clip;
            }

            if (_bundles.Count == 0) return;

            foreach (var b in _bundles.Values)
            {
                if (b.FallbackIdle == null)
                {
                    foreach (var clip in b.Actions.Values)
                    {
                        b.FallbackIdle = clip;
                        break;
                    }
                }
            }

            if (_fixFlicker && !_beforeRenderHooked)
            {
                Application.onBeforeRender += OnBeforeRender;
                _beforeRenderHooked = true;
            }

            _log.Info($"CharacterAnimApplier 就绪: {_bundles.Count} 套角色动作包 (防闪烁={_fixFlicker})");
        }

        public void StepFrame()
        {
            if (_bundles.Count == 0) return;
            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks >= _nextDiscoverTicks)
            {
                _nextDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * 250;
                DiscoverActors();
            }
            ApplyAllActors(advanceClock: true);
        }

        private void OnBeforeRender()
        {
            if (_bundles.Count == 0 || !_fixFlicker) return;
            // 在 GPU 渲染前最后一微秒再强刷一次，防止游戏晚于 LateUpdate 的组件覆写回原皮
            ApplyAllActors(advanceClock: false);
        }

        private void ApplyAllActors(bool advanceClock)
        {
            float now = Time.time;
            for (int i = _actors.Count - 1; i >= 0; i--)
            {
                var a = _actors[i];
                if (a.Renderer == null || a.Component == null)
                {
                    _actors.RemoveAt(i);
                    continue;
                }
                if (!a.Renderer.gameObject.activeInHierarchy) continue;

                Sprite current = a.Renderer.sprite;
                if (current == null) continue;

                if (current != a.Applied)
                    a.Original = current;

                if (!advanceClock)
                {
                    if (_fixFlicker && a.Applied != null && a.Renderer.sprite != a.Applied)
                        a.Renderer.sprite = a.Applied;
                    continue;
                }

                string origName = a.Original != null ? a.Original.name : "";
                string action = ParseActionName(origName);
                int origIdx = ParseFrameIndex(origName);

                bool restarted = string.Equals(a.CurrentAction, action, StringComparison.OrdinalIgnoreCase)
                    && origIdx >= 0 && a.LastOrigIndex >= 0 && origIdx < a.LastOrigIndex;

                if (!string.Equals(a.CurrentAction, action, StringComparison.OrdinalIgnoreCase) || restarted)
                {
                    a.CurrentAction = action;
                    a.ElapsedSec = 0;
                    a.LastTime = now;
                }
                else
                {
                    float dt = Math.Max(0f, Math.Min(0.5f, now - a.LastTime));
                    a.ElapsedSec += dt * ReadActorRate(a);
                    a.LastTime = now;
                }
                a.LastOrigIndex = origIdx;

                ActionClip clip = ResolveClip(a.Bundle, action);
                if (clip == null || clip.Sprites.Count == 0)
                {
                    // 绝对防露原皮兜底：只要身上已经贴了自定义帧就保持住，绝不退回 a.Original
                    if (_fixFlicker && a.Applied != null && a.Renderer.sprite != a.Applied)
                        a.Renderer.sprite = a.Applied;
                    continue;
                }

                int frameIdx;
                if (origIdx >= 0 && !_fixFlicker)
                {
                    frameIdx = Math.Min(origIdx, clip.Sprites.Count - 1);
                }
                else
                {
                    double totalSec = clip.Sprites.Count / (double)Math.Max(1f, clip.Fps);
                    double t = clip.Loop ? (a.ElapsedSec % totalSec) : Math.Min(a.ElapsedSec, totalSec - 0.0001);
                    frameIdx = Math.Max(0, Math.Min(clip.Sprites.Count - 1, (int)(t * clip.Fps)));
                }

                Sprite chosen = clip.Sprites[frameIdx];
                if (chosen != null)
                {
                    a.Applied = chosen;
                    if (a.Renderer.sprite != chosen)
                        a.Renderer.sprite = chosen;
                }
            }
        }

        private static ActionClip ResolveClip(HeroAnimBundle bundle, string action)
        {
            if (bundle == null) return null;
            if (!string.IsNullOrEmpty(action))
            {
                if (bundle.Actions.TryGetValue(action, out var exact)) return exact;
                // 去掉变体后缀如 Idle-02 -> Idle
                int dash = action.LastIndexOf('-');
                if (dash > 0 && bundle.Actions.TryGetValue(action.Substring(0, dash), out var baseClip))
                    return baseClip;
            }
            return bundle.FallbackIdle;
        }

        private void DiscoverActors()
        {
            var existingMap = new Dictionary<int, TrackedActor>();
            for (int i = 0; i < _actors.Count; i++)
            {
                var a = _actors[i];
                if (a.Renderer != null) existingMap[a.Renderer.GetInstanceID()] = a;
            }

            var next = new List<TrackedActor>();
            var seen = new HashSet<int>();

            foreach (var comp in UnityEngine.Object.FindObjectsOfType<CharacterAnimator>())
            {
                var renderer = comp.GetComponent<SpriteRenderer>();
                if (renderer == null) continue;

                HeroAnimBundle bundle = null;
                var player = comp.owner?.player;
                if (player != null)
                {
                    if (player.Hero == null || player.standingPainting == null) continue;
                    bundle = FindBundle(player.Hero.HeroId, player.standingPainting.ItemID);
                }
                else
                {
                    int idUi = renderer.GetInstanceID();
                    if (existingMap.TryGetValue(idUi, out var prevActor) && prevActor.Applied != null && renderer.sprite == prevActor.Applied)
                        bundle = prevActor.Bundle;
                    else
                        bundle = FindBundleForUi(renderer);
                }
                if (bundle == null) continue;

                int id = renderer.GetInstanceID();
                seen.Add(id);
                if (existingMap.TryGetValue(id, out var actor))
                {
                    if (actor.Bundle != bundle)
                    {
                        RestoreActor(actor);
                        actor.Bundle = bundle;
                        actor.Applied = null;
                    }
                    next.Add(actor);
                }
                else
                {
                    next.Add(new TrackedActor { Component = comp, Renderer = renderer, Bundle = bundle, LastTime = Time.time });
                }
            }

            foreach (var battle in UnityEngine.Object.FindObjectsOfType<BattleActor>())
            {
                if (battle.actorRenderer == null) continue;
                var dataField = typeof(BattleActor).GetField("playerData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var data = dataField?.GetValue(battle) as BattlePlayerData;
                var player = data?.player;
                if (player?.Hero == null || player.standingPainting == null) continue;

                var bundle = FindBundle(player.Hero.HeroId, player.standingPainting.ItemID);
                if (bundle == null) continue;

                var renderer = battle.actorRenderer.GetComponent<SpriteRenderer>();
                if (renderer == null) continue;
                int id = renderer.GetInstanceID();
                if (!seen.Add(id)) continue;

                if (existingMap.TryGetValue(id, out var actor))
                {
                    actor.Bundle = bundle;
                    next.Add(actor);
                }
                else
                {
                    next.Add(new TrackedActor { Component = battle, Renderer = renderer, Bundle = bundle, LastTime = Time.time });
                }
            }

            foreach (var kv in existingMap)
            {
                if (!seen.Contains(kv.Key))
                    RestoreActor(kv.Value);
            }

            _actors.Clear();
            _actors.AddRange(next);
        }

        private HeroAnimBundle FindBundle(int heroId, int skinId)
        {
            if (_bundles.TryGetValue(MakeKey(heroId, skinId), out var exact)) return exact;
            if (_bundles.TryGetValue(MakeKey(heroId, 0), out var wildcard)) return wildcard;
            return null;
        }

        private HeroAnimBundle FindBundleForUi(SpriteRenderer renderer)
        {
            string atlas = renderer?.sprite?.texture?.name;
            if (string.IsNullOrEmpty(atlas)) return null;

            HeroAnimBundle matched = null;
            try
            {
                foreach (var bundle in _bundles.Values)
                {
                    if (!StaticConfigure.Character.InfoDict.TryGetValue(bundle.HeroId, out var hero)) continue;
                    if (!StaticConfigure.Skin.StandingPaintingDict.TryGetValue(hero.StandingPainting, out var group)) continue;
                    foreach (var skin in group.SkinStandingPaintingConfigureItems)
                    {
                        if (bundle.SkinItemId != 0 && skin.ItemID != bundle.SkinItemId) continue;
                        string label = skin.GetCharacterLabel();
                        if (!string.IsNullOrEmpty(label) && (atlas == label || atlas.StartsWith(label + "_", StringComparison.Ordinal)))
                        {
                            if (matched != null && matched != bundle) return null; // 多重命中时保持原样避免错贴
                            matched = bundle;
                        }
                    }
                }
            }
            catch { }
            return matched;
        }

        private List<Sprite> LoadActionSprites(PlannedPatch p)
        {
            var result = new List<Sprite>();
            var e = p.Entry;
            var source = p.Pack.Source;

            // 1) 图集模式（AtlasFile + AtlasData JSON 或 Cols/Rows 网格切片）：只创建 1 张纹理共享全部 Sprite
            string atlasRel = !string.IsNullOrEmpty(e.AtlasFile) ? e.AtlasFile : (!string.IsNullOrEmpty(p.FromFile) && (e.Cols > 0 || !string.IsNullOrEmpty(e.AtlasData)) ? p.FromFile : "");
            if (!string.IsNullOrEmpty(atlasRel))
            {
                try
                {
                    byte[] imgBytes = source.ReadBytes(ContentPackRules.NormalizeRelativePath(atlasRel));
                    NTexture nTex = AssetGateway.CreateNTexture(imgBytes, "atlas_" + p.Target, readable: false);
                    if (!(nTex?.nativeTexture is Texture2D tex)) return result;

                    nTex.destroyMethod = DestroyMethod.None;
                    _ownedTextures.Add(tex);

                    List<AtlasFrame> frames = null;
                    if (!string.IsNullOrEmpty(e.AtlasData))
                    {
                        string jsonText = source.ReadText(ContentPackRules.NormalizeRelativePath(e.AtlasData));
                        if (CesiumJson.TryDeserialize(jsonText, out object node) && node is IDictionary<string, object> dict)
                            frames = AtlasParser.ParseFromJsonObject(dict);
                    }
                    else if (e.Cols > 0 || e.Rows > 0 || e.CellWidth > 0)
                    {
                        frames = AtlasParser.BuildGridFrames(tex.width, tex.height, e.Cols, e.Rows, e.CellWidth, e.CellHeight, e.FrameCount, e.PivotX, e.PivotY);
                    }

                    if (frames != null)
                    {
                        for (int i = 0; i < frames.Count; i++)
                        {
                            var f = frames[i];
                            // 图集 JSON 原点在左上角，Unity Sprite rect 原点在左下角
                            int unityY = tex.height - f.Y - f.Height;
                            if (f.X < 0 || unityY < 0 || f.X + f.Width > tex.width || unityY + f.Height > tex.height) continue;
                            float px = f.HasPivot ? f.PivotX : e.PivotX;
                            float py = f.HasPivot ? f.PivotY : e.PivotY;
                            float ppu = (e.PixelsPerUnit > 0f ? e.PixelsPerUnit : 100f) / (e.Scale > 0f ? e.Scale : 1f);
                            var sp = Sprite.Create(tex, new Rect(f.X, unityY, f.Width, f.Height), new Vector2(px, py), ppu, 0, SpriteMeshType.FullRect);
                            SetObjectNameRaw(sp, "CP_" + p.Pack.Manifest.Id + "_" + f.Name);
                            _ownedSprites.Add(sp);
                            result.Add(sp);
                        }
                    }
                    return result;
                }
                catch (Exception ex)
                {
                    _log.Warn($"加载动画图集失败 ({atlasRel}): {ex.Message}");
                    return result;
                }
            }

            // 2) 散帧列表模式（Frames）
            if (e.Frames != null && e.Frames.Count > 0)
            {
                float ppu = (e.PixelsPerUnit > 0f ? e.PixelsPerUnit : 100f) / (e.Scale > 0f ? e.Scale : 1f);
                var pivot = new Vector2(e.PivotX, e.PivotY);
                for (int i = 0; i < e.Frames.Count; i++)
                {
                    try
                    {
                        string rel = ContentPackRules.NormalizeRelativePath(e.Frames[i]);
                        byte[] bytes = source.ReadBytes(rel);
                        NTexture nTex = AssetGateway.CreateNTexture(bytes, "frame_" + i, readable: false);
                        if (!(nTex?.nativeTexture is Texture2D tex)) continue;
                        _ownedTextures.Add(tex);
                        var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu, 0, SpriteMeshType.FullRect);
                        SetObjectNameRaw(sp, "CP_Frame_" + i);
                        _ownedSprites.Add(sp);
                        result.Add(sp);
                    }
                    catch (Exception ex)
                    {
                        _log.Warn($"加载散帧失败 ({e.Frames[i]}): {ex.Message}");
                    }
                }
            }
            return result;
        }

        private static float ReadActorRate(TrackedActor a)
        {
            try
            {
                if (a.Component is CharacterAnimator ca)
                {
                    var animField = typeof(CharacterAnimator).GetField("animator", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    object anim = animField?.GetValue(ca);
                    var speedProp = anim?.GetType().GetProperty("speed");
                    if (speedProp != null && speedProp.GetValue(anim, null) is float sp)
                        return sp < 0f ? 0f : sp;
                }
            }
            catch { }
            return 1f;
        }

        private static void RestoreActor(TrackedActor actor)
        {
            try
            {
                if (actor.Renderer != null && actor.Applied != null && actor.Renderer.sprite == actor.Applied && actor.Original != null)
                    actor.Renderer.sprite = actor.Original;
            }
            catch { }
        }

        private static bool TryParseTarget(string target, out int heroId, out int skinId, out string actionName)
        {
            heroId = 0;
            skinId = 0;
            actionName = "";
            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith("CharacterAnim:", StringComparison.OrdinalIgnoreCase))
                return false;

            string spec = target.Substring("CharacterAnim:".Length).Trim();
            int slash = spec.IndexOf('/');
            if (slash <= 0 || slash == spec.Length - 1) return false;

            string left = spec.Substring(0, slash).Trim();
            actionName = spec.Substring(slash + 1).Trim();
            int colon = left.IndexOf(':');
            if (colon > 0)
            {
                if (!int.TryParse(left.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId)) return false;
                int.TryParse(left.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out skinId);
            }
            else
            {
                if (!int.TryParse(left, NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId)) return false;
            }
            return heroId > 0 && actionName.Length > 0;
        }

        private static long MakeKey(int heroId, int skinId) => ((long)heroId << 32) | (uint)skinId;

        private static string ParseActionName(string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName)) return "";
            int split = spriteName.LastIndexOf('_');
            if (split <= 0 || split == spriteName.Length - 1) return spriteName;
            for (int i = split + 1; i < spriteName.Length; i++)
                if (spriteName[i] < '0' || spriteName[i] > '9') return spriteName;
            return spriteName.Substring(0, split);
        }

        private static int ParseFrameIndex(string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName)) return -1;
            int split = spriteName.LastIndexOf('_');
            if (split <= 0 || split == spriteName.Length - 1) return -1;
            int val = 0;
            for (int i = split + 1; i < spriteName.Length; i++)
            {
                char c = spriteName[i];
                if (c < '0' || c > '9') return -1;
                val = val * 10 + (c - '0');
            }
            return val;
        }

        public void Dispose()
        {
            if (_beforeRenderHooked)
            {
                try { Application.onBeforeRender -= OnBeforeRender; } catch { }
                _beforeRenderHooked = false;
            }
            for (int i = 0; i < _actors.Count; i++)
                RestoreActor(_actors[i]);
            _actors.Clear();
            _bundles.Clear();

            for (int i = 0; i < _ownedSprites.Count; i++)
            {
                try { if (_ownedSprites[i] != null) DestroyUnityObjectRaw(_ownedSprites[i]); } catch { }
            }
            _ownedSprites.Clear();

            for (int i = 0; i < _ownedTextures.Count; i++)
            {
                try { if (_ownedTextures[i] != null) DestroyUnityObjectRaw(_ownedTextures[i]); } catch { }
            }
            _ownedTextures.Clear();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void SetObjectNameRaw(UnityEngine.Object obj, string name) => obj.name = name;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);
    }
}
