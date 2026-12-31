using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 通用图集 / 散帧 / 单图加载辅助（供 VfxAnimApplier、BattleStageApplier 与 AnimatedTextureApplier 共用）：
    /// 严格遵守 HybridCLR 与 CESIUM004 规范，统一追踪与释放自建 Texture2D / Sprite。
    /// </summary>
    internal static class SpriteSequenceLoader
    {
        public static bool HasValidSource(PlannedPatch p)
        {
            var e = p?.Entry;
            if (e == null) return false;
            if (!string.IsNullOrEmpty(e.AtlasFile)) return true;
            if (e.Frames != null && e.Frames.Count > 0) return true;
            return !string.IsNullOrEmpty(p.FromFile);
        }

        public static List<Sprite> LoadSprites(
            PlannedPatch p,
            string debugPrefix,
            ModLogger log,
            Dictionary<string, Texture2D> sharedTextures,
            List<Texture2D> ownedTextures,
            List<Sprite> ownedSprites,
            float defaultPivotX = 0.5f,
            float defaultPivotY = 0.5f)
        {
            var result = new List<Sprite>();
            var e = p?.Entry;
            var source = p?.Pack?.Source;
            if (e == null || source == null) return result;

            string packId = p.Pack.Manifest?.Id ?? "";
            float ppu = (e.PixelsPerUnit > 0f ? e.PixelsPerUnit : 100f) / (e.Scale > 0f ? e.Scale : 1f);
            float fallbackPivotX = !string.IsNullOrEmpty(e.AtlasData) || e.Cols > 0 || e.Rows > 0 ? e.PivotX : defaultPivotX;
            float fallbackPivotY = !string.IsNullOrEmpty(e.AtlasData) || e.Cols > 0 || e.Rows > 0 ? e.PivotY : defaultPivotY;

            // 1) 图集模式（AtlasFile + AtlasData 或 Cols/Rows/CellWidth）
            string atlasRel = !string.IsNullOrEmpty(e.AtlasFile)
                ? e.AtlasFile
                : (!string.IsNullOrEmpty(p.FromFile) && (e.Cols > 0 || e.Rows > 0 || e.CellWidth > 0 || !string.IsNullOrEmpty(e.AtlasData)) ? p.FromFile : "");

            if (!string.IsNullOrEmpty(atlasRel))
            {
                try
                {
                    string primaryNorm = ContentPackRules.NormalizeRelativePath(atlasRel);
                    Texture2D primaryTex = GetOrLoadTexture(source, packId, primaryNorm, debugPrefix + "_" + p.Target, sharedTextures, ownedTextures);
                    if (!IsUnityObjectAlive(primaryTex)) return result;

                    List<AtlasFrame> frames = null;
                    List<string> pageImages = null;
                    if (!string.IsNullOrEmpty(e.AtlasData))
                    {
                        string jsonText = source.ReadText(ContentPackRules.NormalizeRelativePath(e.AtlasData));
                        if (CesiumJson.TryDeserialize(jsonText, out object node) && node is IDictionary<string, object> dict)
                            frames = AtlasParser.ParseFromJsonObject(dict, out pageImages);
                    }
                    else if (e.Cols > 0 || e.Rows > 0 || e.CellWidth > 0)
                    {
                        frames = AtlasParser.BuildGridFrames(
                            GetTextureWidthSafe(primaryTex),
                            GetTextureHeightSafe(primaryTex),
                            e.Cols,
                            e.Rows,
                            e.CellWidth,
                            e.CellHeight,
                            e.FrameCount,
                            fallbackPivotX,
                            fallbackPivotY);
                    }

                    if (frames != null)
                    {
                        for (int i = 0; i < frames.Count; i++)
                        {
                            var f = frames[i];
                            string pageNorm = (f.Page > 0 || !string.IsNullOrEmpty(f.Image))
                                ? CharacterAnimLogic.ResolveAtlasPagePath(primaryNorm, pageImages, f.Page, f.Image)
                                : primaryNorm;
                            Texture2D tex = string.Equals(pageNorm, primaryNorm, StringComparison.OrdinalIgnoreCase)
                                ? primaryTex
                                : GetOrLoadTexture(source, packId, pageNorm, debugPrefix + "_" + p.Target + "_p" + f.Page, sharedTextures, ownedTextures);
                            if (!IsUnityObjectAlive(tex)) continue;

                            int tw = GetTextureWidthSafe(tex);
                            int th = GetTextureHeightSafe(tex);
                            int unityY = th - f.Y - f.Height;
                            if (f.X < 0 || unityY < 0 || f.X + f.Width > tw || unityY + f.Height > th) continue;

                            float px = f.HasPivot ? f.PivotX : fallbackPivotX;
                            float py = f.HasPivot ? f.PivotY : fallbackPivotY;
                            Sprite sp = CreateSpriteSafe(tex, new Rect(f.X, unityY, f.Width, f.Height), new Vector2(px, py), ppu);
                            if (!IsUnityObjectAlive(sp)) continue;
                            SetObjectNameSafe(sp, debugPrefix + "_" + f.Name);
                            ownedSprites.Add(sp);
                            result.Add(sp);
                        }
                    }
                    return result;
                }
                catch (Exception ex)
                {
                    log?.Warn($"加载序列图集失败 ({atlasRel}): {ex.Message}");
                    return result;
                }
            }

            // 2) 散帧列表模式（Frames）
            if (e.Frames != null && e.Frames.Count > 0)
            {
                var pivot = new Vector2(defaultPivotX, defaultPivotY);
                for (int i = 0; i < e.Frames.Count; i++)
                {
                    try
                    {
                        string rel = ContentPackRules.NormalizeRelativePath(e.Frames[i]);
                        Texture2D tex = GetOrLoadTexture(source, packId, rel, debugPrefix + "_f" + i, sharedTextures, ownedTextures);
                        if (!IsUnityObjectAlive(tex)) continue;
                        Sprite sp = CreateSpriteSafe(tex, new Rect(0, 0, GetTextureWidthSafe(tex), GetTextureHeightSafe(tex)), pivot, ppu);
                        if (!IsUnityObjectAlive(sp)) continue;
                        SetObjectNameSafe(sp, debugPrefix + "_f" + i);
                        ownedSprites.Add(sp);
                        result.Add(sp);
                    }
                    catch (Exception ex)
                    {
                        log?.Warn($"加载散帧失败 ({e.Frames[i]}): {ex.Message}");
                    }
                }
                return result;
            }

            // 3) 单张静态图片（FromFile）
            if (!string.IsNullOrEmpty(p.FromFile) && !BattleStageLogic.IsUsmPath(p.FromFile))
            {
                try
                {
                    string rel = ContentPackRules.NormalizeRelativePath(p.FromFile);
                    Texture2D tex = GetOrLoadTexture(source, packId, rel, debugPrefix + "_" + p.Target, sharedTextures, ownedTextures);
                    if (!IsUnityObjectAlive(tex)) return result;
                    Sprite sp = CreateSpriteSafe(tex, new Rect(0, 0, GetTextureWidthSafe(tex), GetTextureHeightSafe(tex)), new Vector2(defaultPivotX, defaultPivotY), ppu);
                    if (IsUnityObjectAlive(sp))
                    {
                        SetObjectNameSafe(sp, debugPrefix + "_static");
                        ownedSprites.Add(sp);
                        result.Add(sp);
                    }
                }
                catch (Exception ex)
                {
                    log?.Warn($"加载静态贴图失败 ({p.FromFile}): {ex.Message}");
                }
            }

            return result;
        }

        /// <summary>
        /// 为 AnimatedTexture 加载独立帧 Texture2D 列表，并保证每张 Texture2D.name 严格等于 assetKey（兼容 FairyGUI.GLoader 校验）。
        /// 图集模式会在加载期一次性切出独立帧纹理并立即销毁源图集纹理，以便 MaterialManager.RefreshMaterials 直接切换 mainTexture。
        /// </summary>
        public static List<Texture2D> LoadStandaloneFrameTextures(
            PlannedPatch p,
            string assetKey,
            ModLogger log,
            List<Texture2D> ownedTextures)
        {
            var result = new List<Texture2D>();
            var e = p?.Entry;
            var source = p?.Pack?.Source;
            if (e == null || source == null || string.IsNullOrEmpty(assetKey)) return result;

            // 1) 散帧模式（Frames）：每帧直接解码为非可读 GPU 纹理并命名 == assetKey
            if (e.Frames != null && e.Frames.Count > 0)
            {
                for (int i = 0; i < e.Frames.Count; i++)
                {
                    try
                    {
                        string rel = ContentPackRules.NormalizeRelativePath(e.Frames[i]);
                        byte[] bytes = source.ReadBytes(rel);
                        var nTex = AssetGateway.CreateNTexture(bytes, assetKey, readable: false);
                        if (nTex?.nativeTexture is Texture2D tex && IsUnityObjectAlive(tex))
                        {
                            nTex.destroyMethod = DestroyMethod.None;
                            nTex.Dispose();
                            SetObjectNameSafe(tex, assetKey);
                            ownedTextures.Add(tex);
                            result.Add(tex);
                        }
                    }
                    catch (Exception ex)
                    {
                        log?.Warn($"AnimatedTexture 散帧加载失败 ({assetKey} -> {e.Frames[i]}): {ex.Message}");
                    }
                }
                return result;
            }

            // 2) 图集模式（AtlasFile + AtlasData 或 Cols/Rows）：一次性切出独立帧 Texture2D
            string atlasRel = !string.IsNullOrEmpty(e.AtlasFile)
                ? e.AtlasFile
                : (!string.IsNullOrEmpty(p.FromFile) && (e.Cols > 0 || e.Rows > 0 || e.CellWidth > 0 || !string.IsNullOrEmpty(e.AtlasData)) ? p.FromFile : "");

            if (!string.IsNullOrEmpty(atlasRel))
            {
                var tempPages = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    string primaryNorm = ContentPackRules.NormalizeRelativePath(atlasRel);
                    Texture2D primaryTex = LoadReadableTexture(source, primaryNorm, assetKey);
                    if (!IsUnityObjectAlive(primaryTex)) return result;
                    tempPages[primaryNorm] = primaryTex;

                    List<AtlasFrame> frames = null;
                    List<string> pageImages = null;
                    if (!string.IsNullOrEmpty(e.AtlasData))
                    {
                        string jsonText = source.ReadText(ContentPackRules.NormalizeRelativePath(e.AtlasData));
                        if (CesiumJson.TryDeserialize(jsonText, out object node) && node is IDictionary<string, object> dict)
                            frames = AtlasParser.ParseFromJsonObject(dict, out pageImages);
                    }
                    else if (e.Cols > 0 || e.Rows > 0 || e.CellWidth > 0)
                    {
                        frames = AtlasParser.BuildGridFrames(
                            GetTextureWidthSafe(primaryTex),
                            GetTextureHeightSafe(primaryTex),
                            e.Cols,
                            e.Rows,
                            e.CellWidth,
                            e.CellHeight,
                            e.FrameCount,
                            0.5f,
                            0.5f);
                    }

                    if (frames != null)
                    {
                        for (int i = 0; i < frames.Count; i++)
                        {
                            var f = frames[i];
                            string pageNorm = (f.Page > 0 || !string.IsNullOrEmpty(f.Image))
                                ? CharacterAnimLogic.ResolveAtlasPagePath(primaryNorm, pageImages, f.Page, f.Image)
                                : primaryNorm;
                            if (!tempPages.TryGetValue(pageNorm, out var pageTex))
                            {
                                pageTex = LoadReadableTexture(source, pageNorm, assetKey);
                                tempPages[pageNorm] = pageTex;
                            }
                            if (!IsUnityObjectAlive(pageTex)) continue;

                            int tw = GetTextureWidthSafe(pageTex);
                            int th = GetTextureHeightSafe(pageTex);
                            int unityY = th - f.Y - f.Height;
                            if (f.X < 0 || unityY < 0 || f.X + f.Width > tw || unityY + f.Height > th) continue;

                            Texture2D frameTex = CropFrameSafe(pageTex, f.X, unityY, f.Width, f.Height, assetKey);
                            if (IsUnityObjectAlive(frameTex))
                            {
                                ownedTextures.Add(frameTex);
                                result.Add(frameTex);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    log?.Warn($"AnimatedTexture 图集切片失败 ({assetKey} -> {atlasRel}): {ex.Message}");
                }
                finally
                {
                    foreach (var kv in tempPages)
                    {
                        if (IsUnityObjectAlive(kv.Value))
                            DestroyUnityObjectSafe(kv.Value);
                    }
                }
                return result;
            }

            // 3) 兜底单图 FromFile
            if (!string.IsNullOrEmpty(p.FromFile))
            {
                try
                {
                    string rel = ContentPackRules.NormalizeRelativePath(p.FromFile);
                    byte[] bytes = source.ReadBytes(rel);
                    var nTex = AssetGateway.CreateNTexture(bytes, assetKey, readable: false);
                    if (nTex?.nativeTexture is Texture2D tex && IsUnityObjectAlive(tex))
                    {
                        nTex.destroyMethod = DestroyMethod.None;
                        nTex.Dispose();
                        SetObjectNameSafe(tex, assetKey);
                        ownedTextures.Add(tex);
                        result.Add(tex);
                    }
                }
                catch (Exception ex)
                {
                    log?.Warn($"AnimatedTexture 单图加载失败 ({assetKey} -> {p.FromFile}): {ex.Message}");
                }
            }

            return result;
        }

        private static Texture2D LoadReadableTexture(IContentPackSource source, string normRel, string debugName)
        {
            byte[] bytes = source.ReadBytes(normRel);
            var nTex = AssetGateway.CreateNTexture(bytes, debugName, readable: true);
            if (!(nTex?.nativeTexture is Texture2D tex) || !IsUnityObjectAlive(tex))
                return null;
            nTex.destroyMethod = DestroyMethod.None;
            nTex.Dispose();
            return tex;
        }

        public static Texture2D GetOrLoadTexture(
            IContentPackSource source,
            string packId,
            string normalizedRelPath,
            string debugName,
            Dictionary<string, Texture2D> sharedTextures,
            List<Texture2D> ownedTextures)
        {
            string cacheKey = packId + "\n" + normalizedRelPath;
            if (sharedTextures.TryGetValue(cacheKey, out var cached) && IsUnityObjectAlive(cached))
                return cached;

            byte[] bytes = source.ReadBytes(normalizedRelPath);
            var nTex = AssetGateway.CreateNTexture(bytes, debugName, readable: false);
            if (!(nTex?.nativeTexture is Texture2D tex) || !IsUnityObjectAlive(tex))
                return null;

            nTex.destroyMethod = DestroyMethod.None;
            nTex.Dispose();
            sharedTextures[cacheKey] = tex;
            ownedTextures.Add(tex);
            return tex;
        }

        public static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        public static void DestroyUnityObjectSafe(UnityEngine.Object obj)
        {
            if (!IsUnityObjectAlive(obj)) return;
            try { DestroyUnityObjectRaw(obj); }
            catch { }
        }

        private static int GetTextureWidthSafe(Texture2D tex)
        {
            try { return GetTextureWidthRaw(tex); }
            catch { return 0; }
        }

        private static int GetTextureHeightSafe(Texture2D tex)
        {
            try { return GetTextureHeightRaw(tex); }
            catch { return 0; }
        }

        private static Sprite CreateSpriteSafe(Texture2D tex, Rect rect, Vector2 pivot, float ppu)
        {
            try { return CreateSpriteRaw(tex, rect, pivot, ppu); }
            catch { return null; }
        }

        private static void SetObjectNameSafe(UnityEngine.Object obj, string name)
        {
            try { SetObjectNameRaw(obj, name); }
            catch { }
        }

        private static Texture2D CropFrameSafe(Texture2D src, int x, int unityY, int w, int h, string name)
        {
            try { return CropFrameRaw(src, x, unityY, w, h, name); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureWidthRaw(Texture2D tex) => tex.width;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureHeightRaw(Texture2D tex) => tex.height;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite CreateSpriteRaw(Texture2D tex, Rect rect, Vector2 pivot, float ppu) =>
            Sprite.Create(tex, rect, pivot, ppu, 0, SpriteMeshType.FullRect);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetObjectNameRaw(UnityEngine.Object obj, string name) => obj.name = name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture2D CropFrameRaw(Texture2D src, int x, int unityY, int w, int h, string name)
        {
            var pixels = src.GetPixels(x, unityY, w, h);
            var dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
            dst.name = name;
            dst.SetPixels(pixels);
            dst.Apply(false, true);
            return dst;
        }
    }
}
