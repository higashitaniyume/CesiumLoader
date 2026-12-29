using System;
using System.Reflection;
using CesiumLoader.SDK.Logging;

namespace FontMod
{
    internal static class AndroidTmpFont
    {
        internal static MethodInfo FindPathFactory(Type asset, Type renderMode, Type populationMode)
        {
            if (asset == null || renderMode == null || populationMode == null) return null;
            MethodInfo method = asset.GetMethod("CreateFontAsset",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { typeof(string), typeof(int), typeof(int), typeof(int), renderMode,
                    typeof(int), typeof(int), populationMode, typeof(bool) }, null);
            return method != null && asset.IsAssignableFrom(method.ReturnType) ? method : null;
        }

        internal static object CreateFromPath(MethodInfo factory, ResolvedFontFile file, int point,
            int padding, int atlasSize, Type renderMode, int sdfaa, Type populationMode, ModLogger log)
        {
            if (factory == null) return null;
            try
            {
                object mode = Enum.IsDefined(populationMode, "DynamicOS") ?
                    Enum.Parse(populationMode, "DynamicOS") : Enum.ToObject(populationMode, 1);
                log?.Debug("尝试路径型 TMP CreateFontAsset: " + FontPathSpec.Format(file.FilePath, file.FaceIndex));
                return factory.Invoke(null, new object[]
                {
                    file.FilePath, file.FaceIndex, point, padding, Enum.ToObject(renderMode, sdfaa),
                    atlasSize, atlasSize, mode, false,
                });
            }
            catch (Exception e)
            {
                log?.Debug("路径型 TMP CreateFontAsset 失败: " + AndroidFontJava.Error(e));
                return null;
            }
        }
    }
}
