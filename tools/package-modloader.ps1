<#
.SYNOPSIS
    本地复刻 release-modloader.yml 的打包流程，产出可发布的 cesium-loader 发布包。

.DESCRIPTION
    与 CI (.github\workflows\release-modloader.yml) 保持同一套步骤，便于打 tag 前先在本地验证：
      1. MSBuild 构建原生加载器两个工程 (version.dll 代理 + CesiumLoader.dll 核心, Release x64;
         另编一份 Debug x64 供调试包)
      2. dotnet 构建托管层: CesiumLoader.Bootstrap / CesiumLoader.SDK / 各 mod
      3. 刷新 dist\modloader\ 分发布局(tools\stage-modloader-dist.ps1, CI 复用同一份脚本)
      4. 组装 staging\ 部署布局 + README.txt
      5. 生成 cesium-loader.json 清单(含每个文件的 SHA256)
      6. 构建 cesium CLI 自包含单文件 → sdk-staging\ + README.txt
      7. 打包 zip: cesium-loader-<版本>.zip / cesium-loader.zip
                   cesium-loader-debug-<版本>.zip / cesium-loader-debug.zip (Debug 版加载器)
                   cesium-sdk-tools-<版本>.zip / cesium-sdk-tools.zip
                   cesium-default-skins-<版本>.zip / cesium-default-skins.zip

    所有程序集都在本机现场构建: 编译期需要的游戏程序集随仓库放在 refs\game\, 所以
    git clone 之后不需要任何本地提取目录就能跑完整条流程。

    符号(.pdb): 每一份随包 dll 都配一个同目录同名 .pdb(version.pdb / bootstrap / SDK / 各 mod),
    并且都进清单做哈希校验。理由: 用户端崩溃只有一个栈帧地址时, 没有 pdb 就只能看到偏移;
    有了 pdb 才能把 mod 的异常栈还原到具体文件行。缺符号只警告不阻塞发布(见 tools\stage-modloader-dist.ps1)。

    XML 文档: SDK 同时随包附带 CesiumLoader.SDK.xml, 与 dll 同名同目录, 这样第三方 mod 作者
    在 IDE 里引用 SDK 时能看到类型/成员的注释。加载器包与 SDK 工具包都包含它。

    版本号单一来源: loader\CesiumLoader.SDK\Manifests\SdkVersion.cs 里的 SdkVersion.Current。
    加载器版本与之一致(加载器横幅同时打印两者, 见 config.h 的 loaderVersion)。

.PARAMETER Version
    覆盖版本号(默认从 ModManifest.cs 读取)。

.PARAMETER OutputDir
    产物输出目录(默认 dist\release)。

.PARAMETER SkipBuild
    跳过编译, 只用 dist\modloader\ 里已有的产物打包(快速重打包)。

.EXAMPLE
    pwsh -File tools\package-modloader.ps1
    pwsh -File tools\package-modloader.ps1 -SkipBuild
#>
[CmdletBinding()]
param(
    [string] $Version,
    [string] $OutputDir = 'dist\release',
    [switch] $SkipBuild
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

# 内置 mod: 随加载器一起分发(mods\{ModId}\{ModId}.dll + sidecar)。
# 清单来源: tools\builtin-mods.json —— 单一来源, CI 的 release-modloader.yml 也读同一个文件,
# 避免出现"本地打包有、CI 发布包漏"的两份清单(新增内置 mod 时只改这一个 json)。
$BuiltInMods = @(
    (Get-Content (Join-Path $PSScriptRoot 'builtin-mods.json') -Raw | ConvertFrom-Json) |
        ForEach-Object { [string]$_ }
)
if ($BuiltInMods.Count -eq 0) { throw 'tools\builtin-mods.json 里没有内置 mod, 请先补上' }

function Write-Step([string] $text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }

# ---------------------------------------------------------------- 版本号
function Resolve-Version
{
    if ($Version) { return $Version }
    $manifest = Join-Path $repo 'loader\CesiumLoader.SDK\Manifests\SdkVersion.cs'
    $m = [regex]::Match([System.IO.File]::ReadAllText($manifest), 'Current\s*=\s*"([0-9]+\.[0-9]+\.[0-9]+)"')
    if (-not $m.Success) { throw "无法从 SdkVersion.cs 解析 SdkVersion.Current, 请用 -Version 显式指定" }
    return $m.Groups[1].Value
}

# ---------------------------------------------------------------- MSBuild 定位
function Resolve-MSBuild
{
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere)
    {
        $path = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath 2>$null
        if ($path)
        {
            $candidate = Join-Path $path.Trim() 'MSBuild\Current\Bin\MSBuild.exe'
            if (Test-Path $candidate) { return $candidate }
        }
    }
    # 兜底: 常见安装位置
    foreach ($probe in (Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\MSBuild.exe" -ErrorAction SilentlyContinue))
    {
        return $probe.FullName
    }
    throw '找不到 MSBuild.exe, 请安装 Visual Studio (含 C++ 生成工具) 或改用 -SkipBuild 复用已有产物'
}

$version = Resolve-Version
Write-Host "CesiumLoader 发布打包" -ForegroundColor Green
Write-Host "  版本    : $version"
Write-Host "  输出目录: $OutputDir"
Write-Host "  内置 mod: $($BuiltInMods -join ', ')"

# ---------------------------------------------------------------- 1/2 构建
if (-not $SkipBuild)
{
    Write-Step '1. 构建原生加载器 (version.dll 代理 + CesiumLoader.dll 核心, Release x64)'
    $msbuild = Resolve-MSBuild
    Write-Host "  MSBuild: $msbuild"
    # 两个工程都要编: 代理是薄劫持层, 核心是加载器主体。两者必须成对分发(见 loader\shared\cesium_core_abi.h)。
    & $msbuild 'loader\CesiumLoader.Proxy\CesiumLoader.Proxy.vcxproj' /p:Configuration=Release /p:Platform=x64 /m /nologo /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "代理 version.dll 构建失败 (exit $LASTEXITCODE)" }
    & $msbuild 'loader\CesiumLoader\CesiumLoader.vcxproj' /p:Configuration=Release /p:Platform=x64 /m /nologo /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "核心 CesiumLoader.dll 构建失败 (exit $LASTEXITCODE)" }
    $nativeDir = 'bin\Release'
    foreach ($nativeName in 'version.dll', 'CesiumLoader.dll')
    {
        if (-not (Test-Path (Join-Path $nativeDir $nativeName))) { throw "$nativeName 未生成: $nativeDir\$nativeName" }
    }

    # Debug 版加载器(发布产物里的可选包): 与正式包同一套布局, 两个 DLL 都换成 Debug 构建。
    Write-Host '  构建 Debug 版加载器 (Proxy + Core, Debug x64)'
    & $msbuild 'loader\CesiumLoader.Proxy\CesiumLoader.Proxy.vcxproj' /p:Configuration=Debug /p:Platform=x64 /m /nologo /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "Debug 版代理构建失败 (exit $LASTEXITCODE)" }
    & $msbuild 'loader\CesiumLoader\CesiumLoader.vcxproj' /p:Configuration=Debug /p:Platform=x64 /m /nologo /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "Debug 版核心构建失败 (exit $LASTEXITCODE)" }
    foreach ($nativeName in 'version.dll', 'CesiumLoader.dll')
    {
        if (-not (Test-Path (Join-Path 'bin\Debug' $nativeName))) { throw "Debug 版 $nativeName 未生成" }
    }

    # 解包基线可能保留较旧时间戳；必须强制重编，避免增量缓存保留旧游戏枚举常量。
    Write-Step '2. 构建托管层 (Bootstrap / SDK / Analyzers / mods / cesium CLI)'
    dotnet build 'loader\CesiumLoader.Analyzers\CesiumLoader.Analyzers.csproj' -c Release -t:Rebuild --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Analyzers 构建失败' }
    dotnet build 'loader\CesiumLoader.Bootstrap\CesiumLoader.Bootstrap.csproj' -c Release -t:Rebuild --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Bootstrap 构建失败' }
    dotnet build 'loader\CesiumLoader.SDK\CesiumLoader.SDK.csproj' -c Release -t:Rebuild --nologo
    if ($LASTEXITCODE -ne 0) { throw 'SDK 构建失败' }
    foreach ($mod in $BuiltInMods)
    {
        dotnet build "mods\$mod\$mod.csproj" -c Release -t:Rebuild --nologo
        if ($LASTEXITCODE -ne 0) { throw "$mod 构建失败" }
    }

    Write-Step '3. 刷新 dist\modloader\ 分发布局'
    # 与 CI 共用同一份脚本: 布局规则(哪些文件、sidecar 从哪来、符号成对复制)只维护一处。
    & (Join-Path $PSScriptRoot 'stage-modloader-dist.ps1') -NativeDir $nativeDir -Configuration Release
    if ($LASTEXITCODE -ne 0) { throw "刷新 dist 失败 (exit $LASTEXITCODE)" }
}
else
{
    Write-Step '跳过编译 (-SkipBuild): 复用 dist\modloader\'
}

# ---------------------------------------------------------------- 4/5 组装 + 清单
Write-Step '4. 组装部署布局 (staging)'
if (Test-Path 'staging') { Remove-Item 'staging' -Recurse -Force }
foreach ($sub in @('AstralParty_ModLoader\sdk', 'AstralParty_ModLoader\mods', 'AstralParty_ModLoader\logs', 'AstralParty_ModLoader\bootstrap'))
{
    New-Item -ItemType Directory -Path "staging\$sub" -Force | Out-Null
}
Copy-Item 'dist\modloader\version.dll' 'staging\version.dll' -Force
# 加载器核心: 与代理必须成对分发、同目录(代理按自身目录找核心)。
Copy-Item 'dist\modloader\CesiumLoader.dll' 'staging\CesiumLoader.dll' -Force

# 版权声明与 AGPL-3.0 全文: 游戏 exe 目录(两个 DLL 同级)与 AstralParty_ModLoader 各一份。
# 直接从仓库根取, 这样 -SkipBuild 复用旧 dist 时也能补上这两个文件。
Copy-Item 'CesiumLoader-NOTICE.txt' 'staging\CesiumLoader-NOTICE.txt' -Force
Copy-Item 'LICENSE' 'staging\CesiumLoader-LICENSE.txt' -Force
Copy-Item 'CesiumLoader-NOTICE.txt' 'staging\AstralParty_ModLoader\CesiumLoader-NOTICE.txt' -Force
Copy-Item 'LICENSE' 'staging\AstralParty_ModLoader\CesiumLoader-LICENSE.txt' -Force

Copy-Item 'dist\modloader\AstralParty_ModLoader\doorstop_config.json' 'staging\AstralParty_ModLoader\doorstop_config.json' -Force
Copy-Item 'dist\modloader\AstralParty_ModLoader\bootstrap\CesiumLoader.Bootstrap.dll' 'staging\AstralParty_ModLoader\bootstrap\CesiumLoader.Bootstrap.dll' -Force
Copy-Item 'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.dll' 'staging\AstralParty_ModLoader\sdk\CesiumLoader.SDK.dll' -Force
# XML 文档与 dll 同名同目录, 引用该 dll 的 IDE 才会显示注释。
Copy-Item 'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.xml' 'staging\AstralParty_ModLoader\sdk\CesiumLoader.SDK.xml' -Force

# 更新日志随包：Toys CI 从这里同步进程序集做离线兜底，不进 SHA256 清单（同 README.txt）。
Copy-Item 'CHANGELOG.md' 'staging\CHANGELOG.md' -Force

# 符号: dist 里已经和 dll 配好对了(见第 3 步), 这里原样搬进 staging。
# 缺哪个就在下面的清单过滤里统一警告 —— 符号不全不该拦住发布。
foreach ($pdb in @(
        'dist\modloader\version.pdb',
        'dist\modloader\CesiumLoader.pdb',
        'dist\modloader\AstralParty_ModLoader\bootstrap\CesiumLoader.Bootstrap.pdb',
        'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.pdb'))
{
    if (Test-Path -LiteralPath $pdb)
    {
        Copy-Item -LiteralPath $pdb -Destination ('staging\' + $pdb.Substring('dist\modloader\'.Length)) -Force
    }
}

$manifestFiles = @(
    'staging/version.dll',
    'staging/version.pdb',
    'staging/CesiumLoader.dll',
    'staging/CesiumLoader.pdb',
    'staging/CesiumLoader-NOTICE.txt',
    'staging/CesiumLoader-LICENSE.txt',
    'staging/AstralParty_ModLoader/CesiumLoader-NOTICE.txt',
    'staging/AstralParty_ModLoader/CesiumLoader-LICENSE.txt',
    'staging/AstralParty_ModLoader/doorstop_config.json',
    'staging/AstralParty_ModLoader/bootstrap/CesiumLoader.Bootstrap.dll',
    'staging/AstralParty_ModLoader/bootstrap/CesiumLoader.Bootstrap.pdb',
    'staging/AstralParty_ModLoader/sdk/CesiumLoader.SDK.dll',
    'staging/AstralParty_ModLoader/sdk/CesiumLoader.SDK.pdb',
    'staging/AstralParty_ModLoader/sdk/CesiumLoader.SDK.xml'
)
foreach ($mod in $BuiltInMods)
{
    $from = "dist\modloader\AstralParty_ModLoader\mods\$mod"
    $to = "staging\AstralParty_ModLoader\mods\$mod"
    New-Item -ItemType Directory -Path $to -Force | Out-Null
    Copy-Item "$from\$mod.dll" "$to\$mod.dll" -Force
    Copy-Item "$from\$mod.json" "$to\$mod.json" -Force
    if (Test-Path -LiteralPath "$from\$mod.pdb") { Copy-Item "$from\$mod.pdb" "$to\$mod.pdb" -Force }
    $manifestFiles += "staging/AstralParty_ModLoader/mods/$mod/$mod.dll"
    $manifestFiles += "staging/AstralParty_ModLoader/mods/$mod/$mod.json"
    $manifestFiles += "staging/AstralParty_ModLoader/mods/$mod/$mod.pdb"
    if (Test-Path -LiteralPath "$from\sounds") {
        $toSounds = "$to\sounds"
        if (Test-Path -LiteralPath $toSounds) { Remove-Item -LiteralPath $toSounds -Recurse -Force }
        Copy-Item "$from\sounds" $toSounds -Recurse -Force
        foreach ($file in Get-ChildItem $toSounds -File) {
            $manifestFiles += "staging/AstralParty_ModLoader/mods/$mod/sounds/$($file.Name)"
        }
    }
    # 数据包(多语言文字、图标素材等): 与 CI 的 release-modloader.yml 保持一致, 要进包并进 SHA256 清单
    # (清单会被 Toys 用来校验安装, 漏掉的文件等于没发)。
    if (Test-Path -LiteralPath "$from\data") {
        $toData = "$to\data"
        if (Test-Path -LiteralPath $toData) { Remove-Item -LiteralPath $toData -Recurse -Force }
        Copy-Item "$from\data" $toData -Recurse -Force
        foreach ($file in Get-ChildItem $toData -File) {
            $manifestFiles += "staging/AstralParty_ModLoader/mods/$mod/data/$($file.Name)"
        }
    }
}

# 只把真正落盘的文件写进清单。两个理由:
#   1) 符号缺失时不会让 Get-FileHash 崩掉, 也不会在清单里留一个 zip 里没有的条目;
#   2) 清单必须与 zip 内容严格一致 —— Toys 安装时会按清单逐个校验 mods/** 的 SHA256。
$missingSymbols = @($manifestFiles | Where-Object { $_.EndsWith('.pdb') -and -not (Test-Path -LiteralPath $_) })
$manifestFiles = @($manifestFiles | Where-Object { Test-Path -LiteralPath $_ })
foreach ($m in $missingSymbols) { Write-Warning "符号缺失, 本次发布不含: $m" }
$symbolCount = @($manifestFiles | Where-Object { $_.EndsWith('.pdb') }).Count

$modList = ($BuiltInMods | ForEach-Object { "mods\{$_}\{$_}.dll" }) -join ' / '
$readme = @(
    "cesium-loader-$version",
    "- version.dll                          → 复制到游戏 exe 目录 (Doorstop 式代理加载器)",
    "- CesiumLoader.dll                     → 复制到游戏 exe 目录 (加载器核心: 配置/变速/日志/模组编排)",
    "                                         ⚠ 两个 DLL 必须成对更新且保持同目录, 缺一个或版本不匹配时",
    "                                           游戏照常启动, 只是模组不加载(原因写在 AstralParty_ModLoader\logs\proxy-*.log)",
    "- CHANGELOG.md                         → 更新日志(Toys 用它做离线兜底)",
    "- AstralParty_ModLoader\doorstop_config.json → 加载器配置 (enabled=false 可完全禁用)",
    "- AstralParty_ModLoader\bootstrap\     → 托管引导程序 (先于 SDK/mods 加载)",
    "- AstralParty_ModLoader\sdk\           → SDK 依赖",
    "- AstralParty_ModLoader\mods\          → 用户 mod (每 mod 一个文件夹: mods\{ModId}\{ModId}.dll)",
    "  随包内置: $modList",
    "TurnFocusMod 在轮到自己/匹配成功时置前; 默认不播放提示音, 在 mods\TurnFocusMod\config.json 的 soundFile 填 WAV 路径后启用(随包附带示例音 sounds\your-turn.wav)。",
    "AutoThanksMod 默认启用: 队友治疗、给牌或转星币给你时自动发送原版感谢短语，默认 2 秒真实时间冷却。",
    "HideHudMod 默认启用: 长按反引号键（Tab 上方）隐藏战斗 HUD，松开恢复；可在 config.json 改成按一下切换，并分别开关手牌、怪物信息、头像与其他 HUD。",
    "ChatDurationMod 默认启用: 战斗中的快捷消息与表情按真实时间停留 15 秒(可在 config.json 调整)，变速不会缩短停留时间。",
    "HomeBottomBarMod 默认启用: 主页底栏隐藏公告，设置左移一位，最右侧增加退出按钮（沿用游戏原生退出确认）。",
    "UnlockFrameRateMod 默认启用: 在游戏「设置→屏幕→帧率」列表追加 144/165/240/360/不限帧 选项，选中后由游戏自己应用。",
    "- AstralParty_ModLoader\mods\{ModId}\{ModId}.json → mod sidecar (id/版本/权限/enabled 开关/依赖)",
    "- *.pdb (version.pdb / CesiumLoader.pdb / bootstrap / sdk / mods\*) → 符号文件(与同名 dll 配对):",
    "  把 dll 的崩溃栈还原成文件行号用, 删掉不影响运行; 调试器会自动在 dll 同目录找它。",
    "- AstralParty_ModLoader\sdk\CesiumLoader.SDK.xml → SDK 的 XML 文档(与 dll 同名):",
    "  写 mod 时在 IDE 里悬停/补全即可看到类型与成员注释; 删掉不影响加载器运行。",
    "- AstralParty_ModLoader\logs\          → 日志目录",
    "- CesiumLoader-NOTICE.txt / CesiumLoader-LICENSE.txt → 版权声明与 AGPL-3.0 全文",
    "  (游戏 exe 目录与 AstralParty_ModLoader 各一份; 安装即表示同意该协议)",
    "解压到游戏 exe 目录即完成安装。",
    "默认皮肤单独提供: cesium-default-skins.zip，解压到同一游戏 exe 目录。",
    "加载器包内置 ContentPatcherMod；可通过 AstralParty.Toys 在「自定义 → Content Patcher」中管理卡面、角色与音效内容包。",
    "从旧版升级: 请删除游戏目录下的 winmm.dll (旧代理), 换成 version.dll。",
    "⚠ 与本加载器互斥: 旧版独立变速器也使用 version.dll(speedhack-rs) —— 不要同时安装!",
    "  CesiumLoader 已内置变速引擎(加载器功能, 非 mod): 改 doorstop_config.json 的",
    "  speedhackBaseSpeed 即可(2.0=全程2倍速, 1.0=正常; 倍率下限 1.0, 不支持减速), 或直接用 AstralParty.Toys 的模组页面开关。",
    "  游戏内实时调整: 内置 mod 变速(SpeedHackMod) —— Delete 在 1.0x 与刚才的倍率之间切换(再按一次切回), Alt+= / Alt+- 调倍率(最低 1.0x)。"
) -join [Environment]::NewLine
Set-Content -Path 'staging\README.txt' -Value $readme -Encoding UTF8

# ---------------------------------------------------------------- 4b Debug 包准备
# Debug 包要在清单生成之后才能组装(见下面 5b): 它需要一份用 Debug dll/pdb 哈希重写的清单,
# 否则 Toys 的「导入发布包」会因为缺少/不匹配 cesium-loader.json 直接拒绝。
# 两个 DLL 都取 Debug 构建(代理 + 核心), 缺任一个就整体跳过 Debug 包。
$debugProxyDll = 'bin\Debug\version.dll'
$debugProxyPdb = 'bin\Debug\version.pdb'
$debugCoreDll = 'bin\Debug\CesiumLoader.dll'
$debugCorePdb = 'bin\Debug\CesiumLoader.pdb'
$debugAvailable = (Test-Path -LiteralPath $debugProxyDll) -and (Test-Path -LiteralPath $debugCoreDll)
if (-not $debugAvailable)
{
    Write-Warning '未找到 Debug 版 version.dll / CesiumLoader.dll, 跳过 cesium-loader-debug 包(需要 -SkipBuild 前先构建 Debug)'
}

Write-Step '5. 生成 cesium-loader.json 清单'
$fileMap = [ordered]@{}
foreach ($file in $manifestFiles)
{
    $rel = $file.Substring('staging/'.Length) -replace '\\', '/'
    $fileMap[$rel] = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
}
$manifest = [ordered]@{
    name     = 'CesiumLoader'
    version  = $version
    tag      = "modloader-$version"
    repo     = 'higashitaniyume/CesiumLoader'
    layout   = 'game-dir'
    built_at = (Get-Date).ToUniversalTime().ToString('o')
    files    = $fileMap
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -Path 'staging\cesium-loader.json' -Encoding UTF8

# ---------------------------------------------------------------- 5b Debug 包布局
# 与正式包同布局, 换掉两个 dll + 两个 pdb + 一份说明; 清单也用同一份, 把这四个文件的哈希
# 换成 Debug 版本, 并标记 channel=debug。这样 Toys 的「导入发布包」能正常校验并安装。
if ($debugAvailable)
{
    Write-Step '5b. 组装 Debug 版布局 (debug-staging)'
    if (Test-Path 'debug-staging') { Remove-Item 'debug-staging' -Recurse -Force }
    New-Item -ItemType Directory -Path 'debug-staging' -Force | Out-Null
    Copy-Item 'staging\*' 'debug-staging\' -Recurse -Force
    Copy-Item $debugProxyDll 'debug-staging\version.dll' -Force
    Copy-Item $debugCoreDll 'debug-staging\CesiumLoader.dll' -Force
    foreach ($pair in @(@($debugProxyPdb, 'debug-staging\version.pdb'), @($debugCorePdb, 'debug-staging\CesiumLoader.pdb')))
    {
        if (Test-Path -LiteralPath $pair[0]) { Copy-Item $pair[0] $pair[1] -Force }
        else { Write-Warning "Debug 版符号缺失: $($pair[0])" }
    }
    $debugReadme = (Get-Content (Join-Path $PSScriptRoot 'debug-loader-README.txt') -Raw).Replace('{{VERSION}}', $version)
    Set-Content -Path 'debug-staging\README.txt' -Value $debugReadme -Encoding UTF8

    # 用 Debug 文件的实际哈希重写清单: Toys 会逐个校验 required 项, 哈希不一致会拒绝安装。
    # 代理与核心四个文件(两个 dll + 同名 pdb)都要重写 —— 漏一个就会因为哈希对不上被拒装。
    $debugManifest = Get-Content 'staging\cesium-loader.json' -Raw | ConvertFrom-Json
    foreach ($debugName in 'version.dll', 'version.pdb', 'CesiumLoader.dll', 'CesiumLoader.pdb')
    {
        $debugFile = "debug-staging\$debugName"
        if (Test-Path -LiteralPath $debugFile)
        {
            $debugManifest.files | Add-Member -NotePropertyName $debugName `
                -NotePropertyValue (Get-FileHash $debugFile -Algorithm SHA256).Hash.ToLowerInvariant() -Force
        }
        else
        {
            Write-Warning "Debug 包不含 $debugName"
        }
    }
    $debugManifest | Add-Member -NotePropertyName 'channel' -NotePropertyValue 'debug' -Force
    $debugManifest | ConvertTo-Json -Depth 4 | Set-Content -Path 'debug-staging\cesium-loader.json' -Encoding UTF8

    Write-Host "  Debug 包已组装: version.dll $((Get-Item $debugProxyDll).Length) bytes + CesiumLoader.dll $((Get-Item $debugCoreDll).Length) bytes + 说明 + 专用清单"
}

# ---------------------------------------------------------------- 6 SDK 工具包
Write-Step '6. 组装 SDK 工具包 (sdk-staging)'
if (Test-Path 'sdk-tools') { Remove-Item 'sdk-tools' -Recurse -Force }
dotnet publish 'tools\cesium\CesiumCli.csproj' -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o sdk-tools --nologo
if ($LASTEXITCODE -ne 0) { throw 'cesium CLI 发布失败' }
if (-not (Test-Path 'sdk-tools\apcsm.exe') -and -not (Test-Path 'sdk-tools\cesium.exe')) { throw 'apcsm.exe / cesium.exe 未生成' }

if (Test-Path 'sdk-staging') { Remove-Item 'sdk-staging' -Recurse -Force }
New-Item -ItemType Directory -Path 'sdk-staging\docs', 'sdk-staging\examples\ActivityLogMod' -Force | Out-Null
if (Test-Path 'sdk-tools\apcsm.exe') {
    Copy-Item 'sdk-tools\apcsm.exe' 'sdk-staging\apcsm.exe' -Force
    Copy-Item 'sdk-tools\apcsm.exe' 'sdk-staging\cesium.exe' -Force
} else {
    Copy-Item 'sdk-tools\cesium.exe' 'sdk-staging\apcsm.exe' -Force
    Copy-Item 'sdk-tools\cesium.exe' 'sdk-staging\cesium.exe' -Force
}
Copy-Item 'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.dll' 'sdk-staging\CesiumLoader.SDK.dll' -Force
Copy-Item 'loader\CesiumLoader.SDK\LICENSE' 'sdk-staging\LICENSE' -Force
# XML 文档: 与 dll 同名同目录, 引用该 dll 的项目才能看到注释(cesium new 也会一起复制)。
Copy-Item 'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.xml' 'sdk-staging\CesiumLoader.SDK.xml' -Force
if (Test-Path -LiteralPath 'loader\CesiumLoader.Analyzers\bin\Release\netstandard2.0\CesiumLoader.Analyzers.dll')
{
    Copy-Item 'loader\CesiumLoader.Analyzers\bin\Release\netstandard2.0\CesiumLoader.Analyzers.dll' 'sdk-staging\CesiumLoader.Analyzers.dll' -Force
}
# SDK 的符号一起给: 模组作者单步进 SDK 内部时(比如追 SdkLog/事件派发)才有行号。
if (Test-Path -LiteralPath 'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.pdb')
{
    Copy-Item 'dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.pdb' 'sdk-staging\CesiumLoader.SDK.pdb' -Force
}
git -c core.quotepath=false ls-files -- 'docs/*.md' | ForEach-Object { Copy-Item -LiteralPath $_ -Destination 'sdk-staging/docs/' -Force }
if ($LASTEXITCODE -ne 0) { throw '无法枚举 SDK 文档' }
if (Test-Path -LiteralPath 'AGENTS.md') { Copy-Item -LiteralPath 'AGENTS.md' -Destination 'sdk-staging\AGENTS.md' -Force }
Copy-Item 'mods\ActivityLogMod\ModEntry.cs', 'mods\ActivityLogMod\AssemblyInfo.cs', 'mods\ActivityLogMod\ActivityLogMod.csproj' 'sdk-staging\examples\ActivityLogMod\' -Force
$sdkReadme = @(
    "cesium SDK 工具包 $version",
    "SDK 许可: LICENSE (MIT, 仅适用于 CesiumLoader.SDK 源码与程序集)",
    "其他工具、文档和示例按各自适用的许可使用；本工具包并非整体以 MIT 授权。",
    "",
    "包含:",
    "- apcsm.exe / cesium.exe → mod 脚手架、预检、部署、日志、Shell 与打包 CLI (win-x64 自包含, 无需本机 .NET)",
    "- CesiumLoader.SDK.dll  → mod 开发引用 (编译期绑定; apcsm new / refs 会自动附带进项目)",
    "- CesiumLoader.SDK.xml  → SDK 的 XML 文档 (与 dll 同名: IDE 里悬停/补全可见注释)",
    "- CesiumLoader.SDK.pdb  → SDK 符号 (调试时能单步进 SDK 内部并看到行号)",
    "- CesiumLoader.Analyzers.dll → Roslyn 编译期静态分析器 (热更裁剪 API / 回调覆盖 / ECall 规范检查)",
    "- AGENTS.md             → 面向 AI Agent 与开发者的模组开发指南",
    "- docs\                 → SDK 文档",
    "- examples\ActivityLogMod\ → 示例 mod 源码 (行为日志, 最简单)",
    "",
    "快速开始:",
    "  apcsm new MyMod --author 你 --desc ""第一个mod""   # 生成项目模板(自动附带 SDK 与分析器)",
    "  apcsm refs MyMod                                   # 拉取或刷新 SDK、分析器与游戏热更引用",
    "  apcsm build MyMod                                  # 构建 (需本机 dotnet SDK)",
    "  apcsm check MyMod                                  # 离线预检清单、配置与包结构",
    "  apcsm deploy MyMod                                 # 构建并部署到游戏模组目录",
    "  apcsm package MyMod -o dist                        # 打包分发",
    "  apcsm --help                                       # 全部命令与帮助"
) -join [Environment]::NewLine
Set-Content -Path 'sdk-staging\README.txt' -Value $sdkReadme -Encoding UTF8

# ---------------------------------------------------------------- 7 打包
Write-Step '7. 打包 zip'
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$loaderZip = Join-Path $OutputDir "cesium-loader-$version.zip"
$loaderLatest = Join-Path $OutputDir 'cesium-loader.zip'
$sdkZip = Join-Path $OutputDir "cesium-sdk-tools-$version.zip"
$sdkLatest = Join-Path $OutputDir 'cesium-sdk-tools.zip'
foreach ($z in @($loaderZip, $loaderLatest, $sdkZip, $sdkLatest)) { if (Test-Path $z) { Remove-Item $z -Force } }

Compress-Archive -Path 'staging\*' -DestinationPath $loaderZip -CompressionLevel Optimal
Copy-Item $loaderZip $loaderLatest -Force
Compress-Archive -Path 'sdk-staging\*' -DestinationPath $sdkZip -CompressionLevel Optimal
Copy-Item $sdkZip $sdkLatest -Force

# Debug 版加载器包(可选产物): 与正式包同布局, 换掉两个 dll + 两个 pdb。
if (Test-Path 'debug-staging\version.dll')
{
    $debugZip = Join-Path $OutputDir "cesium-loader-debug-$version.zip"
    $debugLatest = Join-Path $OutputDir 'cesium-loader-debug.zip'
    foreach ($z in @($debugZip, $debugLatest)) { if (Test-Path $z) { Remove-Item $z -Force } }
    Compress-Archive -Path 'debug-staging\*' -DestinationPath $debugZip -CompressionLevel Optimal
    Copy-Item $debugZip $debugLatest -Force
}

# 独立默认皮肤包：与 CI 共用校验，加载器包禁止包含 skins。
& (Join-Path $PSScriptRoot 'package-default-skins.ps1') -Version $version -OutputDir $OutputDir

Write-Host ''
Get-ChildItem $OutputDir -File | Select-Object Name, @{n='KB';e={[math]::Round($_.Length/1KB,1)}}, @{n='SHA256';e={(Get-FileHash $_.FullName -Algorithm SHA256).Hash.Substring(0,16)}} | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
Write-Host "打包完成: $OutputDir" -ForegroundColor Green
Write-Host "  清单版本: $((Get-Content 'staging\cesium-loader.json' -Raw | ConvertFrom-Json).version)"
Write-Host "  符号文件: $symbolCount 个 (.pdb 与对应 dll 同目录, 并已写进清单)"
Write-Host "  发布提示: 打 tag 后 CI 会用同一套步骤构建并发布 GitHub Release:"
Write-Host "    git tag modloader-$version && git push origin modloader-$version"
