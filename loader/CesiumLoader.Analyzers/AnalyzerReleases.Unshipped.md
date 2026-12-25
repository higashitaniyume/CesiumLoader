; Unshipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
CESIUM001 | HybridCLR | Error | Stripped HybridCLR BCL type or member (curated + full CN ∪ INT netstandard2.0 catalog)
CESIUM002 | HybridCLR | Error | Unsupported HybridCLR System.IO type
CESIUM003 | CesiumLoader.RPC | Warning | SDK-managed RPC callback overwrite
CESIUM004 | CesiumLoader.UnityInterop | Warning | Unity ECall inside try block
CESIUM005 | CesiumLoader.Config | Warning | Hotkey config key naming
CESIUM006 | CesiumLoader.RPC | Warning | Direct S2C RPC callback assignment (prefer RpcCallbackHub)
CESIUM007 | HybridCLR | Warning | Runtime-restricted or cross-region/platform-risky API (IL2CPP/Android/CN-vs-INT compatibility)
