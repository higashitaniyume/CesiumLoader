using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CesiumLoader.SDK.Logging;
using UnityEngine;

namespace FontMod
{
    internal sealed class BuiltTmpFontBundle
    {
        internal object TmpFontAsset;
        internal BuiltTmpFontBundle RuntimeFallback;
        internal Action<string> PrepareText;
        internal object SourceUnityFont;
        internal string SourcePath;
        internal Material ClonedMaterial;
        internal string SourceDescription;
        internal int WarmupGlyphCount;
        internal int FallbackFilledCount;
        internal int MissingGlyphCount;
        internal int AtlasWidth;
        internal int AtlasHeight;
        internal int DeferredGlyphCount;

        internal void Destroy()
        {
            DestroyUnityObj(ClonedMaterial);
            ClonedMaterial = null;
            DestroyUnityObj(TmpFontAsset);
            TmpFontAsset = null;
            RuntimeFallback?.Destroy();
            RuntimeFallback = null;
            PrepareText = null;
            DestroyUnityObj(SourceUnityFont);
            SourceUnityFont = null;
        }

        private static void DestroyUnityObj(object obj)
        {
            try
            {
                UnityEngine.Object uo = obj as UnityEngine.Object;
                if (uo != null) UnityEngine.Object.Destroy(uo);
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// 运行时动态构建单图集 Dynamic SDF TMP_FontAsset（含同图集回退补字、GPU 队列上传、材质兜底与字重配置）。
    /// 全程通过 IL2CPP 保留的反射 API 调用，编译期零依赖 Unity.TextMeshPro.dll。
    /// </summary>
    internal sealed class TmpFontFactory
    {
        private const int GlyphRenderModeSdfaa = 4165; // 0x1045 = GlyphRenderMode.SDFAA
        private const int AtlasPopulationModeDynamic = 1;

        internal Type FontType;
        internal Type TmpFontAssetType;
        internal Type TmpTextType;
        internal Type TmpCharacterType;
        internal Type FontEngineType;
        internal Type AtlasPopulationModeType;
        internal Type GlyphRenderModeType;
        internal Type GlyphPackingModeType;

        private MethodInfo _pathFactory;
        private MethodInfo _updateAtlasQueueMethod;
        private MethodInfo _setTextureUploadModeMethod;
        private bool _resolved;

        internal bool EnsureTypesResolved(ModLogger log)
        {
            if (_resolved) return TmpFontAssetType != null && FontType != null;

            Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                Assembly a = asms[i];
                if (FontType == null) FontType = a.GetType("UnityEngine.Font");
                if (TmpFontAssetType == null) TmpFontAssetType = a.GetType("TMPro.TMP_FontAsset");
                if (TmpTextType == null) TmpTextType = a.GetType("TMPro.TMP_Text");
                if (TmpCharacterType == null) TmpCharacterType = a.GetType("TMPro.TMP_Character");
                if (FontEngineType == null) FontEngineType = a.GetType("UnityEngine.TextCore.LowLevel.FontEngine");
                if (AtlasPopulationModeType == null) AtlasPopulationModeType = a.GetType("TMPro.AtlasPopulationMode");
                if (GlyphRenderModeType == null) GlyphRenderModeType = a.GetType("UnityEngine.TextCore.LowLevel.GlyphRenderMode");
                if (GlyphPackingModeType == null) GlyphPackingModeType = a.GetType("UnityEngine.TextCore.LowLevel.GlyphPackingMode");
            }

            if (TmpFontAssetType != null)
            {
                _updateAtlasQueueMethod = TmpFontAssetType.GetMethod(
                    "UpdateAtlasTexturesForFontAssetsInQueue",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    Type.EmptyTypes,
                    null);
            }

            if (FontEngineType != null)
            {
                _setTextureUploadModeMethod = FontEngineType.GetMethod(
                    "SetTextureUploadMode",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(bool) },
                    null);
            }

            _resolved = FontType != null && TmpFontAssetType != null;
            if (_resolved)
            {
                _pathFactory = AndroidTmpFont.FindPathFactory(TmpFontAssetType, GlyphRenderModeType, AtlasPopulationModeType);
                log?.Info("游戏 TMP 路径型 CreateFontAsset: " + (_pathFactory == null ? "未找到" : _pathFactory.ToString()));
            }
            if (!_resolved && log != null)
            {
                log.Warn("尚未解析到 UnityEngine.Font / TMPro.TMP_FontAsset 运行时类型，稍后重试。");
            }
            return _resolved;
        }

        internal void FlushAtlasUploadQueue()
        {
            if (_updateAtlasQueueMethod == null) return;
            try { _updateAtlasQueueMethod.Invoke(null, null); }
            catch { }
        }

        internal void EnableImmediateTextureUpload()
        {
            if (_setTextureUploadModeMethod == null) return;
            try { _setTextureUploadModeMethod.Invoke(null, new object[] { true }); }
            catch { }
        }

        internal object CreateUnityFontFromPath(string filePath, ModLogger log)
        {
            if (FontType == null || string.IsNullOrEmpty(filePath)) return null;
            log?.Debug("尝试 new Font(path): " + filePath);
            try
            {
                ConstructorInfo ctor = FontType.GetConstructor(new[] { typeof(string) });
                if (ctor != null)
                {
                    object font = ctor.Invoke(new object[] { filePath });
                    if (font is UnityEngine.Object unityFont && unityFont != null)
                    {
                        SetHideFlags(font);
                        return font;
                    }
                }
            }
            catch (Exception e)
            {
                log?.Debug("new Font(path) 失败: " + AndroidFontJava.Error(e));
            }
            return null;
        }

        internal object CreateUnityFontFromOs(string family, string fallbackCsv, int size)
        {
            if (FontType == null || string.IsNullOrEmpty(family)) return null;
            try
            {
                if (!string.IsNullOrEmpty(fallbackCsv))
                {
                    MethodInfo arrMethod = FontType.GetMethod(
                        "CreateDynamicFontFromOSFont",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new[] { typeof(string[]), typeof(int) },
                        null);
                    if (arrMethod != null)
                    {
                        string[] candidates = FontNames.BuildCandidates(family, fallbackCsv);
                        object font = arrMethod.Invoke(null, new object[] { candidates, size });
                        if (font != null)
                        {
                            SetHideFlags(font);
                            return font;
                        }
                    }
                }

                MethodInfo singleMethod = FontType.GetMethod(
                    "CreateDynamicFontFromOSFont",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(string), typeof(int) },
                    null);
                if (singleMethod != null)
                {
                    object font = singleMethod.Invoke(null, new object[] { family, size });
                    if (font != null)
                    {
                        SetHideFlags(font);
                        return font;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        internal BuiltTmpFontBundle BuildDynamicTmpFont(
            ResolvedFontFile resolvedFile,
            string loaderRoot,
            string fontFamily,
            string fallbackFontsCsv,
            int samplingPointSize,
            int atlasPadding,
            int atlasSize,
            float fontScale,
            float normalWeight,
            float boldWeight,
            bool warmupCharset,
            object templateOriginalAsset,
            ModLogger log)
        {
            if (!EnsureTypesResolved(log)) return null;

            EnableImmediateTextureUpload();

            bool preferOsFirst = resolvedFile != null && !resolvedFile.ExplicitPath &&
                resolvedFile.FaceIndex > 0 && !string.IsNullOrEmpty(fontFamily);

            BuiltTmpFontBundle built = null;
            if (preferOsFirst)
            {
                built = TryBuildFromOsFont(fontFamily, resolvedFile, fallbackFontsCsv, samplingPointSize, atlasPadding, atlasSize, fontScale, normalWeight, boldWeight, warmupCharset, templateOriginalAsset, log);
                if (built == null && resolvedFile != null)
                {
                    built = TryBuildFromFilePath(resolvedFile, loaderRoot, fallbackFontsCsv, samplingPointSize, atlasPadding, atlasSize, fontScale, normalWeight, boldWeight, warmupCharset, templateOriginalAsset, log);
                }
            }
            else
            {
                if (resolvedFile != null)
                {
                    built = TryBuildFromFilePath(resolvedFile, loaderRoot, fallbackFontsCsv, samplingPointSize, atlasPadding, atlasSize, fontScale, normalWeight, boldWeight, warmupCharset, templateOriginalAsset, log);
                }
                if (built == null && !string.IsNullOrEmpty(fontFamily))
                {
                    built = TryBuildFromOsFont(fontFamily, resolvedFile, fallbackFontsCsv, samplingPointSize, atlasPadding, atlasSize, fontScale, normalWeight, boldWeight, warmupCharset, templateOriginalAsset, log);
                }
            }

            if (built != null)
            {
                var target = built.TmpFontAsset;
                var attempted = new HashSet<uint>();
                built.PrepareText = text =>
                {
                    if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fallbackFontsCsv)) return;
                    try
                    {
                        var lookup = GetPropertyValue(target, "characterLookupTable") as IDictionary;
                        if (lookup == null) return;
                        var needed = new System.Text.StringBuilder();
                        for (int i = 0; i < text.Length; i++)
                        {
                            int first = i;
                            uint code = CodePoint(text, ref i);
                            if (code >= 32 && !lookup.Contains(code) && attempted.Add(code))
                                needed.Append(text, first, i - first + 1);
                        }
                        if (needed.Length == 0) return;
                        InvokeTryAddCharacters(target, needed.ToString(), out string missing);
                        if (!string.IsNullOrEmpty(missing))
                            FillMissingGlyphsInSameAtlas(target, missing, fallbackFontsCsv, resolvedFile,
                                samplingPointSize, atlasPadding, log);
                    }
                    catch (Exception e) { log?.Debug("动态补字失败: " + e.Message); }
                };
                try
                {
                    var prop = target.GetType().GetProperty("fallbackFontAssetTable");
                    if (prop != null)
                    {
                        var list = prop.GetValue(target, null) as IList;
                        if (list == null && prop.CanWrite)
                        {
                            list = (IList)Activator.CreateInstance(prop.PropertyType);
                            prop.SetValue(target, list, null);
                        }
                        // One dynamic fallback atlas handles text outside the warmup set.
                        // Sharing the game's own asset afterwards also preserves game-specific glyphs.
                        if (list != null)
                        {
                            foreach (var entry in (fallbackFontsCsv ?? "").Split(','))
                            {
                                if (!FontPathSpec.IsPath(entry)) continue;
                                var candidate = FontFileResolver.Resolve(entry, "", "", "", loaderRoot, FontType, FontEngineType, null);
                                if (candidate == null || (candidate.FilePath == resolvedFile?.FilePath &&
                                    candidate.FaceIndex == resolvedFile.FaceIndex)) continue;
                                var fallback = TryBuildFromFilePath(candidate, loaderRoot, "", samplingPointSize,
                                    atlasPadding, Math.Min(atlasSize, 2048), fontScale, normalWeight, boldWeight,
                                    false, templateOriginalAsset, log);
                                if (fallback == null) continue;
                                built.RuntimeFallback = fallback;
                                list.Add(fallback.TmpFontAsset);
                                break;
                            }
                            if (templateOriginalAsset != null && !ReferenceEquals(templateOriginalAsset, target))
                                list.Add(templateOriginalAsset);
                        }
                    }
                }
                catch (Exception e) { log?.Warn("设置 TMP 动态回退失败: " + e.Message); }
            }
            return built;
        }

        private BuiltTmpFontBundle TryBuildFromFilePath(
            ResolvedFontFile resolvedFile,
            string loaderRoot,
            string fallbackFontsCsv,
            int samplingPointSize,
            int atlasPadding,
            int atlasSize,
            float fontScale,
            float normalWeight,
            float boldWeight,
            bool warmupCharset,
            object templateOriginalAsset,
            ModLogger log)
        {
            string desc = FontPathSpec.Format(resolvedFile.FilePath, resolvedFile.FaceIndex);
            // UnityEngine.Font(string) cannot select a nonzero TTC face.
            BuiltTmpFontBundle bundle = resolvedFile.FaceIndex == 0 ? BuildWithUnityFont(resolvedFile.FilePath) : null;
            if (bundle != null) return bundle;

            object pathAsset = AndroidTmpFont.CreateFromPath(_pathFactory, resolvedFile, samplingPointSize,
                atlasPadding, atlasSize, GlyphRenderModeType, GlyphRenderModeSdfaa, AtlasPopulationModeType, log);
            if (pathAsset != null)
            {
                bundle = CreateAndValidateTmpAsset(null, resolvedFile, fallbackFontsCsv, "TMP path:" + desc,
                    samplingPointSize, atlasPadding, atlasSize, fontScale, normalWeight, boldWeight, warmupCharset,
                    templateOriginalAsset, log, pathAsset);
                if (bundle != null)
                {
                    bundle.SourcePath = resolvedFile.FilePath;
                    log?.Debug("路径型 TMP 资产可直接用于 FairyGUI DynamicFont SDF 桥接。");
                    return bundle;
                }
            }

            if (resolvedFile.FaceIndex > 0)
            {
                log?.Debug("尝试提取独立 TTC 字面: " + desc);
                string standalone = AndroidFontCache.ExtractFace(resolvedFile.FilePath, resolvedFile.FaceIndex, loaderRoot, log);
                if (standalone != null) bundle = BuildWithUnityFont(standalone);
            }
            if (bundle == null) log?.Warn("无法从字体文件构建 TMP 资产: " + desc);
            return bundle;

            BuiltTmpFontBundle BuildWithUnityFont(string path)
            {
                object font = CreateUnityFontFromPath(path, log);
                if (font == null) return null;
                BuiltTmpFontBundle result = null;
                try
                {
                    result = CreateAndValidateTmpAsset(font, resolvedFile, fallbackFontsCsv, "file:" + desc,
                        samplingPointSize, atlasPadding, atlasSize, fontScale, normalWeight, boldWeight, warmupCharset,
                        templateOriginalAsset, log);
                    if (result != null) result.SourcePath = path;
                    return result;
                }
                finally
                {
                    if (result == null && font is UnityEngine.Object unityObject && unityObject != null)
                        UnityEngine.Object.Destroy(unityObject);
                }
            }
        }

        private BuiltTmpFontBundle TryBuildFromOsFont(
            string fontFamily,
            ResolvedFontFile resolvedFile,
            string fallbackFontsCsv,
            int samplingPointSize,
            int atlasPadding,
            int atlasSize,
            float fontScale,
            float normalWeight,
            float boldWeight,
            bool warmupCharset,
            object templateOriginalAsset,
            ModLogger log)
        {
            object unityFont = CreateUnityFontFromOs(fontFamily, null, samplingPointSize);
            if (unityFont == null)
            {
                if (log != null) log.Warn("CreateDynamicFontFromOSFont 失败: " + fontFamily);
                return null;
            }

            BuiltTmpFontBundle bundle = CreateAndValidateTmpAsset(
                unityFont,
                resolvedFile,
                fallbackFontsCsv,
                "osFont:" + fontFamily,
                samplingPointSize,
                atlasPadding,
                atlasSize,
                fontScale,
                normalWeight,
                boldWeight,
                warmupCharset,
                templateOriginalAsset,
                log);

            if (bundle == null)
            {
                UnityEngine.Object uo = unityFont as UnityEngine.Object;
                if (uo != null) UnityEngine.Object.Destroy(uo);
            }
            return bundle;
        }

        private BuiltTmpFontBundle CreateAndValidateTmpAsset(
            object unityFont,
            ResolvedFontFile primaryFile,
            string fallbackFontsCsv,
            string desc,
            int samplingPointSize,
            int atlasPadding,
            int atlasSize,
            float fontScale,
            float normalWeight,
            float boldWeight,
            bool warmupCharset,
            object templateOriginalAsset,
            ModLogger log,
            object pathAsset = null)
        {
            long tStart = NowTicks();
            object tmpAsset = pathAsset ?? InvokeCreateFontAsset(unityFont, samplingPointSize, atlasPadding, atlasSize, log);
            if (tmpAsset == null) return null;
            long tCreated = NowTicks();

            try
            {
                if (pathAsset == null && AtlasPopulationModeType != null)
                    SetPropertyIfExists(tmpAsset, "atlasPopulationMode", Enum.ToObject(AtlasPopulationModeType, AtlasPopulationModeDynamic));
                SetPropertyIfExists(tmpAsset, "isMultiAtlasTexturesEnabled", false);
                ClearFallbackList(tmpAsset);

                SetFieldIfExists(tmpAsset, "normalStyle", normalWeight);
                SetFieldIfExists(tmpAsset, "normalSpacingOffset", 0.0f);
                SetFieldIfExists(tmpAsset, "boldStyle", boldWeight);
                SetFieldIfExists(tmpAsset, "boldSpacing", 2.0f);
                SetFieldIfExists(tmpAsset, "italicStyle", (byte)15);

                if (Math.Abs(fontScale - 1.0f) > 0.001f)
                {
                    ApplyFaceInfoScale(tmpAsset, fontScale);
                }

                // 同步只预热首屏常用字集，其余字形交给 OnUpdate 的增量预热泵，
                // 避免主线程在 OnInitialize 单帧里为 ~1900 个字形连续阻塞。
                string warmup = warmupCharset ? GameCharset.CoreWarmup : (GameCharset.CoreAscii + "一二三四五六七八九十中文星币技能卡牌");
                string missingChars = "";
                InvokeTryAddCharacters(tmpAsset, warmup, out missingChars);
                long tWarmed = NowTicks();
                FlushAtlasUploadQueue();
                long tFlushed = NowTicks();

                int fallbackFilled = 0;
                if (!string.IsNullOrEmpty(missingChars) && log != null)
                {
                    var cp = new System.Text.StringBuilder();
                    for (int i = 0; i < missingChars.Length; i++)
                    {
                        if (i > 0) cp.Append(',');
                        cp.Append(((int)missingChars[i]).ToString("X4"));
                    }
                    log.Debug("同步预热缺字: " + missingChars.Length + " 个 [" + cp + "]");
                }
                if (!string.IsNullOrEmpty(missingChars))
                {
                    fallbackFilled = FillMissingGlyphsInSameAtlas(
                        tmpAsset,
                        missingChars,
                        fallbackFontsCsv,
                        primaryFile,
                        samplingPointSize,
                        atlasPadding,
                        log);
                }

                long tFilled = NowTicks();
                // missingChars 可能含重复码点（如同一标点出现两次），归零统计才能与回退补字数对齐。
                int remainingMissing = 0;
                if (!string.IsNullOrEmpty(missingChars))
                {
                    int distinctMissing = new HashSet<char>(missingChars).Count;
                    remainingMissing = Math.Max(0, distinctMissing - fallbackFilled);
                }

                Texture atlasTex = GetAtlasTexture(tmpAsset);
                int glyphCount = GetCharacterCount(tmpAsset);

                if (atlasTex == null || atlasTex.width < 128 || atlasTex.height < 128 || glyphCount < 10)
                {
                    if (log != null)
                    {
                        log.Warn("动态 TMP_FontAsset 校验未通过 (" + desc + "): glyphs=" + glyphCount
                            + ", atlas=" + (atlasTex == null ? "null" : (atlasTex.width + "x" + atlasTex.height)));
                    }
                    UnityEngine.Object uo = tmpAsset as UnityEngine.Object;
                    if (uo != null) UnityEngine.Object.Destroy(uo);
                    return null;
                }

                Material clonedMat = EnsureValidMaterial(tmpAsset, atlasTex, templateOriginalAsset, atlasPadding, log);

                SetHideFlags(tmpAsset);
                SetHideFlags(atlasTex);
                if (clonedMat != null) SetHideFlags(clonedMat);

                var bundle = new BuiltTmpFontBundle();
                bundle.TmpFontAsset = tmpAsset;
                bundle.SourceUnityFont = unityFont;
                bundle.ClonedMaterial = clonedMat;
                bundle.SourceDescription = desc;
                bundle.WarmupGlyphCount = glyphCount;
                bundle.FallbackFilledCount = fallbackFilled;
                bundle.MissingGlyphCount = remainingMissing;
                bundle.AtlasWidth = atlasTex.width;
                bundle.AtlasHeight = atlasTex.height;
                bundle.DeferredGlyphCount = warmupCharset ? GameCharset.DeferredWarmup.Length : 0;

                if (log != null)
                {
                    long tDone = NowTicks();
                    log.Debug("TMP 图集构建耗时明细: 创建资产=" + Ms(tStart, tCreated)
                        + "ms, 预热字形=" + Ms(tCreated, tWarmed)
                        + "ms, 图集上传=" + Ms(tWarmed, tFlushed)
                        + "ms, 回退补字=" + Ms(tFlushed, tFilled)
                        + "ms, 校验材质=" + Ms(tFilled, tDone) + "ms"
                        + ", 同步字形=" + glyphCount + ", 待增量=" + bundle.DeferredGlyphCount);
                }
                return bundle;
            }
            catch (Exception e)
            {
                if (log != null) log.Warn("初始化动态 TMP_FontAsset 异常 (" + desc + "): " + e.Message);
                UnityEngine.Object uo = tmpAsset as UnityEngine.Object;
                if (uo != null) UnityEngine.Object.Destroy(uo);
                return null;
            }
        }

        private object InvokeCreateFontAsset(object unityFont, int samplingPointSize, int atlasPadding, int atlasSize, ModLogger log)
        {
            try
            {
                if (GlyphRenderModeType != null && AtlasPopulationModeType != null)
                {
                    MethodInfo fullCtor = TmpFontAssetType.GetMethod(
                        "CreateFontAsset",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new[]
                        {
                            FontType,
                            typeof(int),
                            typeof(int),
                            GlyphRenderModeType,
                            typeof(int),
                            typeof(int),
                            AtlasPopulationModeType,
                            typeof(bool)
                        },
                        null);

                    if (fullCtor != null)
                    {
                        object renderMode = Enum.ToObject(GlyphRenderModeType, GlyphRenderModeSdfaa);
                        object popMode = Enum.ToObject(AtlasPopulationModeType, AtlasPopulationModeDynamic);
                        return fullCtor.Invoke(null, new object[]
                        {
                            unityFont,
                            samplingPointSize,
                            atlasPadding,
                            renderMode,
                            atlasSize,
                            atlasSize,
                            popMode,
                            false
                        });
                    }
                }

                MethodInfo simple = TmpFontAssetType.GetMethod(
                    "CreateFontAsset",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { FontType },
                    null);
                if (simple != null)
                {
                    return simple.Invoke(null, new object[] { unityFont });
                }
            }
            catch (TargetInvocationException tie)
            {
                if (log != null) log.Warn("CreateFontAsset 内部异常: " + (tie.InnerException != null ? tie.InnerException.Message : tie.Message));
            }
            catch (Exception e)
            {
                if (log != null) log.Warn("CreateFontAsset 调用异常: " + e.Message);
            }
            return null;
        }

        private void InvokeTryAddCharacters(object tmpAsset, string chars, out string missingChars)
        {
            missingChars = "";
            try
            {
                MethodInfo[] methods = tmpAsset.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
                MethodInfo best3 = null;
                MethodInfo best2 = null;
                for (int i = 0; i < methods.Length; i++)
                {
                    if (!string.Equals(methods[i].Name, "TryAddCharacters", StringComparison.Ordinal)) continue;
                    ParameterInfo[] ps = methods[i].GetParameters();
                    if (ps.Length == 3 && ps[0].ParameterType == typeof(string) && ps[1].IsOut && ps[2].ParameterType == typeof(bool))
                    {
                        best3 = methods[i];
                        break;
                    }
                    if (ps.Length == 2 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(bool))
                    {
                        best2 = methods[i];
                    }
                }

                if (best3 != null)
                {
                    object[] args = new object[] { chars, null, false };
                    best3.Invoke(tmpAsset, args);
                    missingChars = (args[1] as string) ?? "";
                    return;
                }
                if (best2 != null)
                {
                    best2.Invoke(tmpAsset, new object[] { chars, false });
                }
            }
            catch
            {
            }
        }

        private static uint CodePoint(string text, ref int index)
        {
            if (!char.IsSurrogatePair(text, index)) return text[index];
            uint code = (uint)char.ConvertToUtf32(text, index);
            index++;
            return code;
        }

        private int FillMissingGlyphsInSameAtlas(
            object tmpAsset,
            string missingChars,
            string fallbackFontsCsv,
            ResolvedFontFile primaryFile,
            int samplingPointSize,
            int atlasPadding,
            ModLogger log)
        {
            if (FontEngineType == null || TmpCharacterType == null || GlyphPackingModeType == null || GlyphRenderModeType == null)
            {
                return 0;
            }

            try
            {
                Texture2D atlasTex = GetAtlasTexture(tmpAsset) as Texture2D;
                if (atlasTex == null) return 0;

                object freeRects = GetPropertyValue(tmpAsset, "freeGlyphRects");
                object usedRects = GetPropertyValue(tmpAsset, "usedGlyphRects");
                IList glyphTable = GetPropertyValue(tmpAsset, "glyphTable") as IList;
                IDictionary glyphLookup = GetPropertyValue(tmpAsset, "glyphLookupTable") as IDictionary;
                IList charTable = GetPropertyValue(tmpAsset, "characterTable") as IList;
                IDictionary charLookup = GetPropertyValue(tmpAsset, "characterLookupTable") as IDictionary;

                if (freeRects == null || usedRects == null || glyphTable == null || glyphLookup == null || charTable == null || charLookup == null)
                {
                    return 0;
                }

                MethodInfo loadFace3 = FontEngineType.GetMethod(
                    "LoadFontFace",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(string), typeof(int), typeof(int) },
                    null);
                MethodInfo getGlyphIdx = FontEngineType.GetMethod(
                    "GetGlyphIndex",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(uint) },
                    null);
                MethodInfo tryAddGlyph = null;
                MethodInfo[] feMethods = FontEngineType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                for (int i = 0; i < feMethods.Length; i++)
                {
                    if (!string.Equals(feMethods[i].Name, "TryAddGlyphToTexture", StringComparison.Ordinal)) continue;
                    ParameterInfo[] ps = feMethods[i].GetParameters();
                    if (ps.Length == 8 && ps[0].ParameterType == typeof(uint))
                    {
                        tryAddGlyph = feMethods[i];
                        break;
                    }
                }

                if (loadFace3 == null || getGlyphIdx == null || tryAddGlyph == null) return 0;

                ConstructorInfo charCtor = null;
                ConstructorInfo[] ctors = TmpCharacterType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < ctors.Length; i++)
                {
                    ParameterInfo[] ps = ctors[i].GetParameters();
                    if (ps.Length == 3 && ps[0].ParameterType == typeof(uint))
                    {
                        charCtor = ctors[i];
                        break;
                    }
                }
                if (charCtor == null) return 0;

                var pending = new List<uint>();
                var seen = new HashSet<uint>();
                for (int i = 0; i < missingChars.Length; i++)
                {
                    uint u = CodePoint(missingChars, ref i);
                    if (u < 32 || charLookup.Contains(u)) continue;
                    if (seen.Add(u)) pending.Add(u);
                }
                if (pending.Count == 0) return 0;

                var fbFamilies = new List<string>();
                if (!string.IsNullOrEmpty(fallbackFontsCsv))
                {
                    string[] parts = fallbackFontsCsv.Split(',');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string p = parts[i].Trim();
                        if (p.Length > 0 && !fbFamilies.Contains(p)) fbFamilies.Add(p);
                    }
                }

                object packingMode = Enum.ToObject(GlyphPackingModeType, 0);
                object renderMode = Enum.ToObject(GlyphRenderModeType, GlyphRenderModeSdfaa);
                uint nextSyntheticGlyphIndex = 0x100000u;
                int totalFilled = 0;
                var usedFallbacks = new List<string>();

                PropertyInfo glyphIndexProp = null;
                PropertyInfo glyphAtlasIdxProp = null;
                PropertyInfo glyphScaleProp = null;

                for (int fi = 0; fi < fbFamilies.Count && pending.Count > 0; fi++)
                {
                    string entry = fbFamilies[fi];
                    bool path = FontPathSpec.IsPath(entry);
                    ResolvedFontFile fbFile = FontFileResolver.Resolve(
                        path ? entry : "", path ? "" : entry, "", "", "", FontType, FontEngineType, null);
                    if (fbFile == null) continue;
                    if (primaryFile != null
                        && string.Equals(fbFile.FilePath, primaryFile.FilePath, StringComparison.Ordinal)
                        && fbFile.FaceIndex == primaryFile.FaceIndex)
                    {
                        continue;
                    }

                    object errObj = loadFace3.Invoke(null, new object[] { fbFile.FilePath, samplingPointSize, fbFile.FaceIndex });
                    if (errObj == null || Convert.ToInt32(errObj) != 0) continue;

                    int filledByThis = 0;
                    var stillMissing = new List<uint>();

                    for (int ci = 0; ci < pending.Count; ci++)
                    {
                        uint unicode = pending[ci];
                        uint srcGlyphIdx = (uint)getGlyphIdx.Invoke(null, new object[] { unicode });
                        if (srcGlyphIdx == 0)
                        {
                            stillMissing.Add(unicode);
                            continue;
                        }

                        object[] addArgs = new object[]
                        {
                            srcGlyphIdx,
                            atlasPadding,
                            packingMode,
                            freeRects,
                            usedRects,
                            renderMode,
                            atlasTex,
                            null
                        };
                        object okObj = tryAddGlyph.Invoke(null, addArgs);
                        object glyph = addArgs[7];
                        if (!(okObj is bool) || !(bool)okObj || glyph == null)
                        {
                            stillMissing.Add(unicode);
                            continue;
                        }

                        if (glyphIndexProp == null)
                        {
                            Type gt = glyph.GetType();
                            glyphIndexProp = gt.GetProperty("index", BindingFlags.Public | BindingFlags.Instance);
                            glyphAtlasIdxProp = gt.GetProperty("atlasIndex", BindingFlags.Public | BindingFlags.Instance);
                            glyphScaleProp = gt.GetProperty("scale", BindingFlags.Public | BindingFlags.Instance);
                        }

                        uint synthIdx = nextSyntheticGlyphIndex++;
                        while (glyphLookup.Contains(synthIdx)) synthIdx = nextSyntheticGlyphIndex++;

                        if (glyphIndexProp != null) glyphIndexProp.SetValue(glyph, synthIdx, null);
                        if (glyphAtlasIdxProp != null) glyphAtlasIdxProp.SetValue(glyph, 0, null);
                        if (glyphScaleProp != null) glyphScaleProp.SetValue(glyph, 1.0f, null);

                        glyphTable.Add(glyph);
                        glyphLookup[synthIdx] = glyph;

                        object tmpChar = charCtor.Invoke(new object[] { unicode, tmpAsset, glyph });
                        if (tmpChar != null)
                        {
                            charTable.Add(tmpChar);
                            charLookup[unicode] = tmpChar;
                            filledByThis++;
                            totalFilled++;
                        }
                    }

                    if (filledByThis > 0) usedFallbacks.Add(fbFamilies[fi] + "+" + filledByThis);
                    pending = stillMissing;
                }

                if (totalFilled > 0)
                {
                    atlasTex.Apply(false, false);
                    if (log != null)
                    {
                        log.Info("已执行同图集 SDF 回退补字: 共补齐 " + totalFilled + " 字 ("
                            + string.Join(", ", usedFallbacks.ToArray()) + "), 仍缺 " + pending.Count + " 字");
                    }
                }

                if (primaryFile != null)
                {
                    loadFace3.Invoke(null, new object[] { primaryFile.FilePath, samplingPointSize, primaryFile.FaceIndex });
                }

                return totalFilled;
            }
            catch (Exception e)
            {
                if (log != null) log.Warn("同图集 SDF 回退补字异常: " + e.Message);
                return 0;
            }
        }

        private Material EnsureValidMaterial(object tmpAsset, Texture atlasTex, object templateOriginalAsset, int atlasPadding, ModLogger log)
        {
            FieldInfo matField = GetFieldRecursive(tmpAsset.GetType(), "material");
            if (matField == null) return null;

            Material current = matField.GetValue(tmpAsset) as Material;
            if (current != null && current.shader != null)
            {
                if (current.mainTexture == null) current.mainTexture = atlasTex;
                SetHideFlags(current);
                return null;
            }

            Material templateMat = templateOriginalAsset != null ? (matField.GetValue(templateOriginalAsset) as Material) : null;
            Material created = null;
            if (templateMat != null)
            {
                created = new Material(templateMat);
            }
            else
            {
                Shader sh = Shader.Find("TextMeshPro/Distance Field");
                if (sh == null) sh = Shader.Find("TextMeshPro/Mobile/Distance Field");
                if (sh == null) sh = Shader.Find("FairyGUI/TextMeshPro/Distance Field");
                if (sh != null) created = new Material(sh);
            }

            if (created != null)
            {
                created.mainTexture = atlasTex;
                if (created.HasProperty("_TextureWidth")) created.SetFloat("_TextureWidth", atlasTex.width);
                if (created.HasProperty("_TextureHeight")) created.SetFloat("_TextureHeight", atlasTex.height);
                if (created.HasProperty("_GradientScale")) created.SetFloat("_GradientScale", atlasPadding + 1);
                matField.SetValue(tmpAsset, created);
                if (log != null) log.Info("已为动态 TMP_FontAsset 补充克隆材质: " + (created.shader != null ? created.shader.name : "(null)"));
            }
            return created;
        }

        private static Texture GetAtlasTexture(object tmpAsset)
        {
            PropertyInfo p = tmpAsset.GetType().GetProperty("atlasTexture", BindingFlags.Public | BindingFlags.Instance);
            return p != null ? p.GetValue(tmpAsset, null) as Texture : null;
        }

        private static int GetCharacterCount(object tmpAsset)
        {
            PropertyInfo p = tmpAsset.GetType().GetProperty("characterTable", BindingFlags.Public | BindingFlags.Instance);
            if (p != null)
            {
                ICollection col = p.GetValue(tmpAsset, null) as ICollection;
                if (col != null) return col.Count;
            }
            return 0;
        }

        private static void ClearFallbackList(object tmpAsset)
        {
            try
            {
                PropertyInfo p = tmpAsset.GetType().GetProperty("fallbackFontAssetTable", BindingFlags.Public | BindingFlags.Instance);
                if (p != null)
                {
                    IList list = p.GetValue(tmpAsset, null) as IList;
                    if (list != null) list.Clear();
                }
            }
            catch
            {
            }
        }

        private static void ApplyFaceInfoScale(object tmpAsset, float factor)
        {
            try
            {
                PropertyInfo fiProp = tmpAsset.GetType().GetProperty("faceInfo", BindingFlags.Public | BindingFlags.Instance);
                if (fiProp == null || !fiProp.CanRead || !fiProp.CanWrite) return;
                object faceInfo = fiProp.GetValue(tmpAsset, null);
                if (faceInfo == null) return;
                PropertyInfo scaleProp = faceInfo.GetType().GetProperty("scale", BindingFlags.Public | BindingFlags.Instance);
                if (scaleProp == null || !scaleProp.CanRead || !scaleProp.CanWrite) return;
                float cur = (float)scaleProp.GetValue(faceInfo, null);
                if (cur <= 0f) cur = 1f;
                scaleProp.SetValue(faceInfo, cur * factor, null);
                fiProp.SetValue(tmpAsset, faceInfo, null);
            }
            catch
            {
            }
        }

        private static object GetPropertyValue(object obj, string name)
        {
            PropertyInfo p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return p != null ? p.GetValue(obj, null) : null;
        }

        private static void SetFieldIfExists(object dst, string fieldName, object value)
        {
            try
            {
                FieldInfo f = GetFieldRecursive(dst.GetType(), fieldName);
                if (f != null) f.SetValue(dst, value);
            }
            catch
            {
            }
        }

        private static FieldInfo GetFieldRecursive(Type t, string name)
        {
            while (t != null)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (f != null) return f;
                t = t.BaseType;
            }
            return null;
        }

        private static void SetPropertyIfExists(object obj, string name, object value)
        {
            try
            {
                PropertyInfo p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (p != null && p.CanWrite) p.SetValue(obj, value, null);
            }
            catch
            {
            }
        }

        /// <summary>
        /// 按时间预算增量预热剩余字形：从 chars 的 offset 开始，最多干 budgetMs 毫秒，
        /// 返回处理到的新 offset。块内缺字沿用与同步路径一致的同图集回退补字。
        /// </summary>
        internal int WarmupBudgeted(
            object tmpAsset,
            string chars,
            int offset,
            int budgetMs,
            string fallbackFontsCsv,
            ResolvedFontFile primaryFile,
            int samplingPointSize,
            int atlasPadding,
            ModLogger log)
        {
            if (tmpAsset == null || string.IsNullOrEmpty(chars)) return 0;
            if (offset < 0) offset = 0;
            if (offset >= chars.Length) return chars.Length;

            // 图集越满、单个字形的装箱与上传成本越高（实测 48 字块从 9ms 漲到 94ms），因此切小分片以封住单帧尖峰。
            const int ChunkSize = 8;
            long start = NowTicks();
            int pos = offset;
            int chunks = 0;
            long tAdd = 0;
            long tFill = 0;
            string pendingMissing = "";
            try
            {
                while (pos < chars.Length)
                {
                    int len = chars.Length - pos;
                    if (len > ChunkSize) len = ChunkSize;
                    string chunk = chars.Substring(pos, len);

                    string missing;
                    InvokeTryAddCharacters(tmpAsset, chunk, out missing);
                    if (!string.IsNullOrEmpty(missing)) pendingMissing += missing;

                    pos += len;
                    chunks++;
                    if (Ms(start, NowTicks()) >= budgetMs) break;
                }
                tAdd = Ms(start, NowTicks());

                // 缺字回退补字每帧最多一次：它会重新装载回退字面并把整张图集上传，
                // 按块逐次补字会把单帧成本放大数十倍。
                if (!string.IsNullOrEmpty(pendingMissing))
                {
                    long fillStart = NowTicks();
                    FillMissingGlyphsInSameAtlas(
                        tmpAsset, pendingMissing, fallbackFontsCsv, primaryFile,
                        samplingPointSize, atlasPadding, log);
                    tFill = Ms(fillStart, NowTicks());
                }

                // 不在这里全图集 flush：立即上传模式已在添加字形时上传，
                // 且 ModEntry.OnUpdate 每帧调用的 FlushDynamicAtlases 会补齐余下队列。
            }
            catch (Exception e)
            {
                if (log != null) log.Warn("增量预热字形异常: " + e.Message);
            }

            // 单帧耗时过高时才记录，避免每帧一行刷屏。
            long frameMs = Ms(start, NowTicks());
            if (log != null && chunks > 0 && frameMs >= 25)
            {
                log.Debug("增量预热分片: 块=" + chunks + ", 字符=" + (pos - offset)
                    + ", 缺字=" + pendingMissing.Length + ", 预热=" + tAdd
                    + "ms, 补字=" + tFill + "ms, 剩余=" + (chars.Length - pos));
            }

            return pos;
        }

        private static long NowTicks()
        {
            return DateTime.UtcNow.Ticks;
        }

        private static long Ms(long fromTicks, long toTicks)
        {
            long delta = toTicks - fromTicks;
            if (delta < 0) delta = 0;
            return delta / 10000L;
        }

        private static void SetHideFlags(object obj)
        {
            UnityEngine.Object uo = obj as UnityEngine.Object;
            if (uo != null) uo.hideFlags = HideFlags.HideAndDontSave;
        }
    }
}
