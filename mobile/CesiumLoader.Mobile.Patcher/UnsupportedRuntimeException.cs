namespace CesiumLoader.Mobile.Patcher;

/// <summary>表示目标热更程序集的结构或运行时布局不受当前注入方式支持。</summary>
public sealed class UnsupportedRuntimeException : Exception
{
    public UnsupportedRuntimeException(string message) : base(message) { }
    public UnsupportedRuntimeException(string message, Exception innerException) : base(message, innerException) { }
}
