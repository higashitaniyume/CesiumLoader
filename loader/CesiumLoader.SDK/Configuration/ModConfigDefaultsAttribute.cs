using System;

namespace CesiumLoader.SDK.Configuration
{
    /// <summary>
    /// 标记模组中用于注册配置默认值与多语言说明的静态方法（签名应为
    /// <c>static void Populate(ModConfig config)</c> 或 <c>static bool Populate(ModConfig config)</c>）。
    ///
    /// 该方法既可在模组初始化时调用，也可由 <c>apcsm sync</c> 在构建期离线调用，
    /// 以 C# 源码作为唯一真源自动生成或更新 <c>config.json</c> 及四语 <c>_comments</c>。
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class ModConfigDefaultsAttribute : Attribute
    {
    }
}
