<#
.SYNOPSIS
    构建并部署"AI agent 接管桥接"(AstralParty.Toys.MCP.Mod) + MCP server 到本机, 并打印 MCP 客户端配置。

.NOTES
    ⚠ 实验性/未完成功能, **不在**加载器发布包里(tools\builtin-mods.json 只有四个内置 mod):
    装加载器、装内置 mod 都不会带上它, 只有你手动跑本脚本才会装。
    装完后 mod 的 config.json 里 enableActions 默认是 **false(只读)**, 想让它动手必须自己改成 true。
    真机只验证到"只读链路", 窗口级与真实下发没验完 —— 详见 mcp\README.md 的状态章节。

.DESCRIPTION
    这是 mcp\ 这一块的部署入口(与加载器本体、其它内置 mod 分开)。步骤:
      1. dotnet build mcp\AstralParty.Toys.MCP.Mod (Release)  → 游戏内 mod
      2. dotnet build mcp\AstralParty.Toys.MCP      (Release)  → stdio MCP server
      3. 校验游戏目录已装加载器(version.dll + AstralParty_ModLoader\)
      4. 复制 AstralParty.Toys.MCP.Mod.dll/.json 到 <游戏exe目录>\AstralParty_ModLoader\mods\AstralParty.Toys.MCP.Mod\
      5. 打印可直接粘进 MCP 客户端的 JSON 配置

    注意:
      - 游戏目录多在 Program Files, 可能需要管理员身份运行; 部署前请先退出游戏。
      - 这个 mod **不在** tools\builtin-mods.json 里(发布包默认不带 AI 接管能力),
        所以它是"可选安装": 想用就部署, 不想用就删掉 mods\AstralParty.Toys.MCP.Mod\ 目录。
      - 部署完记得确认动作总开关: enableActions 默认 **false**(只读)。
        想让 agent 动手操作，用 aptmcp_control 或改 mod 的 config.json 把 enableActions 设成 true。

.PARAMETER GameDir
    游戏 exe 所在目录(含 AstralParty_CN.exe 与 version.dll)。默认国服 Steam 安装路径。

.PARAMETER SelfContained
    MCP server 用自包含方式发布(不依赖目标机装 .NET 10 运行时, 体积大一些)。
#>
[CmdletBinding()]
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Astral Party\8vJXn6CN",
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot   # modding\msvc

Write-Host "== 构建 AstralParty.Toys.MCP.Mod (Release) =="
dotnet build (Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\AstralParty.Toys.MCP.Mod.csproj') -c Release --nologo | Out-Null
if ($LASTEXITCODE -ne 0) { throw "AgentMod 构建失败" }

Write-Host "== 构建 AstralParty.Toys.MCP (Release) =="
$mcpProj = Join-Path $repo 'mcp\AstralParty.Toys.MCP\AstralParty.Toys.MCP.csproj'
$mcpArgs = @('publish', $mcpProj, '-c', 'Release', '--nologo')
if ($SelfContained) { $mcpArgs += @('-r', 'win-x64', '--self-contained', 'true') }
else { $mcpArgs += @('-r', 'win-x64', '--self-contained', 'false') }
dotnet @mcpArgs | Out-Null
if ($LASTEXITCODE -ne 0) { throw "MCP server 发布失败" }

$dll = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\bin\Release\netstandard2.0\AstralParty.Toys.MCP.Mod.dll'
$json = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\AstralParty.Toys.MCP.Mod.json'
if (-not (Test-Path $dll)) { throw "找不到产物: $dll" }
if (-not (Test-Path $json)) { throw "找不到 sidecar: $json" }

$mcpExe = Join-Path $repo 'mcp\AstralParty.Toys.MCP\bin\Release\net10.0\win-x64\publish\AstralParty.Toys.MCP.exe'
if (-not (Test-Path $mcpExe)) { throw "找不到 MCP server: $mcpExe" }

# 加载器是两个原生 DLL(代理 version.dll + 核心 CesiumLoader.dll), 必须成对存在:
# 只有代理时游戏照常启动但不加载任何 mod —— 装完 mod 会完全看不到效果。
$missingLoader = @('version.dll', 'CesiumLoader.dll') | Where-Object { -not (Test-Path (Join-Path $GameDir $_)) }
if ($missingLoader) {
    Write-Warning "游戏目录缺少加载器文件: $($missingLoader -join ', ') (代理与核心必须成对)。"
    Write-Warning "请先用 AstralParty.Toys 的『模组』页安装加载器, 或部署 dist\modloader。"
}
$loaderDir = Join-Path $GameDir 'AstralParty_ModLoader'
if (-not (Test-Path $loaderDir)) { throw "找不到加载器目录: $loaderDir (请先安装加载器)" }

$proc = Get-Process -Name 'AstralParty_CN' -ErrorAction SilentlyContinue
if ($proc) { Write-Warning "检测到游戏正在运行 —— 新 DLL 需重启游戏才加载, 且可能占用文件导致复制失败。" }

$modDir = Join-Path $loaderDir 'mods\AstralParty.Toys.MCP.Mod'
$legacyModDir = Join-Path $loaderDir 'mods\AstralParty.AgentMod'
$cfgDst = Join-Path $modDir 'config.json'
$legacyCfg = Join-Path $legacyModDir 'config.json'
New-Item -ItemType Directory -Path $modDir -Force | Out-Null
Copy-Item $dll  (Join-Path $modDir 'AstralParty.Toys.MCP.Mod.dll')  -Force
Copy-Item $json (Join-Path $modDir 'AstralParty.Toys.MCP.Mod.json') -Force
# 符号: 桥接是实验性代码, 排障基本都要看栈行号(存在才复制, 不影响部署)
$pdb = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\bin\Release\netstandard2.0\AstralParty.Toys.MCP.Mod.pdb'
if (Test-Path $pdb) { Copy-Item $pdb (Join-Path $modDir 'AstralParty.Toys.MCP.Mod.pdb') -Force }
# 若首次迁移且目标无 config.json，优先沿用旧版目录的 config.json，其次写入默认配置。
if (-not (Test-Path $cfgDst)) {
    $defaultCfg = Join-Path $repo 'mcp\AstralParty.Toys.MCP.Mod\config.json'
    if (Test-Path $legacyCfg) { Copy-Item $legacyCfg $cfgDst -Force }
    elseif (Test-Path $defaultCfg) { Copy-Item $defaultCfg $cfgDst -Force }
}
if (Test-Path $legacyModDir) {
    Remove-Item $legacyModDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "== 已清理旧版目录: $legacyModDir =="
}

# 桥接用的是 SDK 的 GameEvents.RawAction(第 16 个事件)。SDK 旧了会 MissingMethodException,
# 所以和其它 mod 的部署脚本一样, 顺手把 SDK 同步过去。
$sdkDll = Join-Path $repo 'loader\CesiumLoader.SDK\bin\Release\netstandard2.0\CesiumLoader.SDK.dll'
$sdkDestDir = Join-Path $loaderDir 'sdk'
if ((Test-Path $sdkDll) -and (Test-Path $sdkDestDir)) {
    Copy-Item $sdkDll (Join-Path $sdkDestDir 'CesiumLoader.SDK.dll') -Force
    # XML 文档与 dll 同名同目录, 引用该 dll 的 IDE 才会显示注释。
    $sdkXml = [IO.Path]::ChangeExtension($sdkDll, '.xml')
    if (Test-Path $sdkXml) { Copy-Item $sdkXml (Join-Path $sdkDestDir 'CesiumLoader.SDK.xml') -Force }
    Write-Host "== 已同步 SDK: $sdkDestDir\CesiumLoader.SDK.dll =="
} else {
    Write-Warning "未同步 SDK(找不到 $sdkDll 或目标 $sdkDestDir); 桥接依赖 GameEvents.RawAction, 旧 SDK 会报 MissingMethodException。"
}

# 排障用: 打印 server 实际会用的桥接目录, 免得两侧目录不一致。
Write-Host ""
Write-Host "== 已部署到: $modDir =="
Write-Host "== MCP server: $mcpExe =="
Write-Host ""
Write-Host "MCP 客户端配置(Claude Desktop / 任意 MCP host):"
Write-Host (@{ mcpServers = @{ 'astral-party' = @{ command = $mcpExe } } } | ConvertTo-Json -Depth 6)
Write-Host ""
Write-Host "启动游戏后先跑一次自检(能看到『心跳: 活着』就说明通了):"
Write-Host "  & '$mcpExe' --print-config"
Write-Host ""
Write-Host "卸载: 删除 $modDir 目录即可(不影响加载器与其它 mod)。"
