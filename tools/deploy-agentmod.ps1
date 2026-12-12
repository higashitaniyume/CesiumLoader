<#
.SYNOPSIS
    构建并部署游戏内直出 Streamable HTTP MCP 模组 (McpBridgeMod) 到本机游戏目录，并打印 MCP 客户端直连配置。

.DESCRIPTION
    默认采用游戏进程内直出本机 Streamable HTTP MCP（http://127.0.0.1:24810/mcp），无需额外 MCP 外部进程：
      1. dotnet build mcp\AstralParty.Toys.MCP.Mod (Release) → 游戏内模组
      2. 校验游戏目录已安装 CesiumLoader（version.dll + CesiumLoader.dll + AstralParty_ModLoader\）
      3. 复制 McpBridgeMod.dll / McpBridgeMod.json / McpBridgeMod.pdb 到 <游戏目录>\AstralParty_ModLoader\mods\McpBridgeMod\
      4. 打印可直接粘贴到 MCP 客户端的 Streamable HTTP 配置与健康检查命令

    如需同时构建旧版 stdio 兼容进程（AstralParty.Toys.MCP.exe），可附加 -IncludeLegacyStdio 参数。

.PARAMETER GameDir
    游戏 exe 所在目录（含 AstralParty_CN.exe 与 version.dll）。默认国服 Steam 安装路径。

.PARAMETER IncludeLegacyStdio
    同时发布旧版 stdio MCP 兼容进程（AstralParty.Toys.MCP.exe）。

.PARAMETER SelfContained
    搭配 -IncludeLegacyStdio 使用：以自包含模式发布 AstralParty.Toys.MCP.exe。
#>
[CmdletBinding()]
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Astral Party\8vJXn6CN",
    [switch]$IncludeLegacyStdio,
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot   # modding\msvc

Write-Host "== 构建 McpBridgeMod (Release) =="
dotnet build (Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\AstralParty.Toys.MCP.Mod.csproj') -c Release --nologo | Out-Null
if ($LASTEXITCODE -ne 0) { throw "McpBridgeMod 构建失败" }

$dll = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\bin\Release\netstandard2.0\McpBridgeMod.dll'
$json = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\McpBridgeMod.json'
if (-not (Test-Path $dll)) { throw "找不到产物: $dll" }
if (-not (Test-Path $json)) { throw "找不到 sidecar: $json" }

$mcpExe = $null
if ($IncludeLegacyStdio) {
    Write-Host "== 构建旧版 stdio 兼容进程 AstralParty.Toys.MCP (Release) =="
    $mcpProj = Join-Path $repo 'mcp\AstralParty.Toys.MCP\AstralParty.Toys.MCP.csproj'
    $mcpArgs = @('publish', $mcpProj, '-c', 'Release', '--nologo')
    if ($SelfContained) { $mcpArgs += @('-r', 'win-x64', '--self-contained', 'true') }
    else { $mcpArgs += @('-r', 'win-x64', '--self-contained', 'false') }
    dotnet @mcpArgs | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "AstralParty.Toys.MCP 发布失败" }
    $mcpExe = Join-Path $repo 'mcp\AstralParty.Toys.MCP\bin\Release\net10.0\win-x64\publish\AstralParty.Toys.MCP.exe'
}

$missingLoader = @('version.dll', 'CesiumLoader.dll') | Where-Object { -not (Test-Path (Join-Path $GameDir $_)) }
if ($missingLoader) {
    Write-Warning "游戏目录缺少加载器文件: $($missingLoader -join ', ') (代理与核心必须成对)。"
    Write-Warning "请先用 AstralParty.Toys 的『模组』页安装加载器, 或部署 dist\modloader。"
}
$loaderDir = Join-Path $GameDir 'AstralParty_ModLoader'
if (-not (Test-Path $loaderDir)) { throw "找不到加载器目录: $loaderDir (请先安装加载器)" }

$proc = Get-Process -Name 'AstralParty_CN' -ErrorAction SilentlyContinue
if ($proc) { Write-Warning "检测到游戏正在运行 —— 新 DLL 需重启游戏才加载, 且可能占用文件导致复制失败。" }

$modDir = Join-Path $loaderDir 'mods\McpBridgeMod'
$legacyModDir = Join-Path $loaderDir 'mods\AstralParty.Toys.MCP.Mod'
$cfgDst = Join-Path $modDir 'config.json'
$legacyCfg = Join-Path $legacyModDir 'config.json'
New-Item -ItemType Directory -Path $modDir -Force | Out-Null
Copy-Item $dll  (Join-Path $modDir 'McpBridgeMod.dll')  -Force
Copy-Item $json (Join-Path $modDir 'McpBridgeMod.json') -Force

$pdb = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\bin\Release\netstandard2.0\McpBridgeMod.pdb'
if (Test-Path $pdb) { Copy-Item $pdb (Join-Path $modDir 'McpBridgeMod.pdb') -Force }

if (-not (Test-Path $cfgDst)) {
    $defaultCfg = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\config.json'
    if (Test-Path $legacyCfg) { Copy-Item $legacyCfg $cfgDst -Force }
    elseif (Test-Path $defaultCfg) { Copy-Item $defaultCfg $cfgDst -Force }
}
if (Test-Path $legacyModDir) {
    Remove-Item $legacyModDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "== 已清理旧版目录: $legacyModDir =="
}

$sdkDll = Join-Path $repo 'loader\CesiumLoader.SDK\bin\Release\netstandard2.0\CesiumLoader.SDK.dll'
$sdkDestDir = Join-Path $loaderDir 'sdk'
if ((Test-Path $sdkDll) -and (Test-Path $sdkDestDir)) {
    Copy-Item $sdkDll (Join-Path $sdkDestDir 'CesiumLoader.SDK.dll') -Force
    $sdkXml = [IO.Path]::ChangeExtension($sdkDll, '.xml')
    if (Test-Path $sdkXml) { Copy-Item $sdkXml (Join-Path $sdkDestDir 'CesiumLoader.SDK.xml') -Force }
    Write-Host "== 已同步 SDK: $sdkDestDir\CesiumLoader.SDK.dll =="
} else {
    Write-Warning "未同步 SDK(找不到 $sdkDll 或目标 $sdkDestDir)。"
}

Write-Host ""
Write-Host "== 已部署到: $modDir =="
Write-Host ""
Write-Host "MCP 客户端配置（Streamable HTTP 直连，无需外部进程）："
Write-Host (@{ mcpServers = @{ 'astralparty' = @{ url = 'http://127.0.0.1:24810/mcp' } } } | ConvertTo-Json -Depth 6)
Write-Host ""
Write-Host "启动游戏后可用以下任一命令确认本机服务就绪："
Write-Host "  Invoke-RestMethod http://127.0.0.1:24810/health"
Write-Host "  curl http://127.0.0.1:24810/health"
if ($mcpExe) {
    Write-Host ""
    Write-Host "旧版 stdio 兼容进程已发布: $mcpExe"
}
Write-Host ""
Write-Host "卸载: 删除 $modDir 目录即可（不影响加载器与其它模组）。"
