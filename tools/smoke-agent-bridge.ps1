<#
.SYNOPSIS
  AI 接管桥接的离线端到端冒烟: 真的 AstralParty.Toys.MCP.exe + 假游戏。

.DESCRIPTION
  不需要游戏、不需要加载器、不需要对局 —— 用一个临时桥接目录扮演"游戏内 mod",
  然后拿**真正发布出来的 MCP server** 走一遍完整 stdio 会话:

    initialize → tools/list → aptmcp_status/state/pending(读假状态)
      → aptmcp_move(真写命令文件) → 假游戏回执 → 工具返回 ok
      → aptmcp_control / aptmcp_emergency_stop / aptmcp_resume(真写 control.json)
      → 心跳过期后动作工具必须拒绝下发

  覆盖的是"文件契约 + JSON-RPC 协议"这两层最容易在真机上翻车的地方:
    - 桥接目录解析(环境变量 CESIUM_AGENT_DIR)
    - state.json / bridge.json 的字段名与大小写
    - 命令文件名 {seq:D8}-{id}.json、结果文件名 {id}.json、两侧文件都要被清掉
    - Pending.Kind 是游戏侧的小写 camelCase 常量('none'/'move'/'selectRelic'…), 且两侧大小写不敏感
    - 心跳过期时 server 必须拒绝下发命令(并且不留下垃圾命令文件)

  跑法: pwsh -NoProfile -File tools\smoke-agent-bridge.ps1
  成功时最后一行是 [smoke] === 全部通过 ===。
  失败时列出每条断言, 并以退出码 1 结束。

.PARAMETER Exe
  指定 AstralParty.Toys.MCP.exe。默认取仓库里已发布的 framework-dependent 产物;
  不存在就现场 dotnet publish 一份到临时目录。

.PARAMETER Keep
  保留临时桥接目录(排查用), 并在结尾打印路径。

.NOTES
  server 的日志走 stderr, 会直接混在这份输出里(前缀一般是 MCP 自己的日志),
  断言只写在 stdout —— 这也是为什么这个脚本不重定向子进程的 stderr(避免管道写满死锁)。
#>
[CmdletBinding()]
param(
    [string]$Exe,
    [switch]$Keep
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

# ============================== 断言小工具 ==============================

$script:Passed = 0
$script:Failed = New-Object System.Collections.Generic.List[string]

function Assert-That {
    param([string]$Name, [bool]$Condition, [string]$Detail = '')
    if ($Condition) {
        $script:Passed++
        Write-Host "  [ok]   $Name" -ForegroundColor DarkGreen
    } else {
        $script:Failed.Add(($Name + $(if ($Detail) { "  ($Detail)" } else { '' })))
        Write-Host "  [FAIL] $Name" -ForegroundColor Red
        if ($Detail) { Write-Host "         $Detail" -ForegroundColor DarkRed }
    }
}

function Write-Utf8NoBom {
    param([string]$Path, [string]$Text)
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

# 时间戳必须与 AgentBridgeLayout.NowMs() 同一个纪元: 它是 DateTime.UtcNow.Ticks / 10000,
# 也就是"自 0001-01-01 起的毫秒", **不是** Unix 毫秒([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds())。
# 用错纪元会让心跳年龄算出天文数字, server 会判成"没有心跳"。
function Get-BridgeNowMs {
    return [long]([DateTime]::UtcNow.Ticks / [TimeSpan]::TicksPerMillisecond)
}

# ============================== 准备桥接目录 ==============================

$bridge = Join-Path ([System.IO.Path]::GetTempPath()) ('astral-agent-smoke-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$commands = Join-Path $bridge 'commands'
$results = Join-Path $bridge 'results'
New-Item -ItemType Directory -Path $bridge, $commands, $results -Force | Out-Null

Write-Host '[smoke] 桥接目录: ' -NoNewline
Write-Host $bridge -ForegroundColor Cyan

# ============================== 找 server ==============================

$published = Join-Path $repo 'mcp\AstralParty.Toys.MCP\bin\Release\net10.0\win-x64\publish\AstralParty.Toys.MCP.exe'
if (-not $Exe) { $Exe = $published }
if (-not (Test-Path $Exe)) {
    Write-Host '[smoke] 没找到已发布的 server, 现场 publish(framework-dependent)...'
    $out = Join-Path $bridge '_publish'
    & dotnet publish (Join-Path $repo 'mcp\AstralParty.Toys.MCP\AstralParty.Toys.MCP.csproj') -c Release -r win-x64 `
        --self-contained false -o $out --nologo | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'AstralParty.Toys.MCP 发布失败' }
    $Exe = Join-Path $out 'AstralParty.Toys.MCP.exe'
}
if (-not (Test-Path $Exe)) { throw "找不到 MCP server: $Exe" }
Write-Host "[smoke] server: $Exe"

# ============================== 假游戏(mod 的替身) ==============================

$fakeGame = Start-Job -ArgumentList $bridge -ScriptBlock {
    param($bridge)
    $commands = Join-Path $bridge 'commands'
    $results = Join-Path $bridge 'results'
    $log = Join-Path $bridge 'fakegame.log'

    function Write-Utf8NoBom {
        param([string]$Path, [string]$Text)
        [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
    }

    Write-Utf8NoBom -Path (Join-Path $bridge 'fakegame.ready') -Text 'ready'

    $deadline = (Get-Date).AddSeconds(120)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path (Join-Path $bridge 'fakegame.stop')) { break }
        $files = @(Get-ChildItem -Path $commands -Filter '*.json' -ErrorAction SilentlyContinue | Sort-Object Name)
        foreach ($f in $files) {
            # 与 AgentBridgeLayout.CommandFileName / ResultPath 同一套命名
            $id = ($f.Name -replace '^\d{8}-', '') -replace '\.json$', ''
            $body = Get-Content -LiteralPath $f.FullName -Raw -Encoding UTF8
            Add-Content -LiteralPath $log -Value $body -Encoding UTF8
            $result = '{"Schema":1,"Id":"' + $id + '","Ok":true,"Code":"ok","Detail":"已发送(假游戏)","LatencyMs":3}'
            Write-Utf8NoBom -Path (Join-Path $results ($id + '.json')) -Text $result
            Remove-Item -LiteralPath $f.FullName -Force
        }
        Start-Sleep -Milliseconds 10
    }
}

# 等假游戏就绪
$ready = Join-Path $bridge 'fakegame.ready'
for ($i = 0; $i -lt 200 -and -not (Test-Path $ready); $i++) { Start-Sleep -Milliseconds 50 }
if (-not (Test-Path $ready)) { throw '假游戏没能启动' }

# ============================== 假状态(字段名必须与 mod 写的一致) ==============================

function Write-Heartbeat {
    param([int]$AgeMs = 120)
    $now = Get-BridgeNowMs
    $hb = [ordered]@{
        Schema = 1; ModVersion = '1.0.0'; SdkVersion = '2.2.5'; ProcessId = 4242
        StartedAtMs = $now - 60000; LastTickMs = $now - $AgeMs; TickCount = 999; StateSeq = 42
        AgentDir = $bridge; Scene = 'RoomScene'; InRoom = $true; InBattle = $false
        CommandsExecuted = 0; CommandsRejected = 0
    }
    Write-Utf8NoBom -Path (Join-Path $bridge 'bridge.json') -Text ($hb | ConvertTo-Json -Compress)
}

function Write-State {
    # Kind 用真机契约里的小写 camelCase 常量('move'/'none'/'selectRelic'…, 见 AgentPendingKind)。
    # 真机证据: 2026-10-01 抓到的 state.json 里就是 "Kind": "none" —— 桥接模型里没有枚举,
    # 全是 string 常量, 所以不存在"CesiumJson 把枚举写成 PascalCase"这回事。
    param([string]$Kind = 'move', [long]$Sn = 5027)
    $now = Get-BridgeNowMs
    $st = [ordered]@{
        Schema = 1; StateSeq = 7; Scene = 'RoomScene'; InRoom = $true; InBattle = $false
        IsMyTurn = $true; CurrentSn = $Sn; NotMove = $false
        Self = [ordered]@{ PlayerId = 1001; Nick = '冒烟夹具'; Gold = 12; HandCount = 2 }
        Pending = [ordered]@{
            Kind = $Kind; Actionable = $true; Sn = $Sn; Source = 'RawAction'
            SinceMs = $now - 800; DeadlineMs = $now + 4500; RemainingMs = 4500
            Candidates = @(
                [ordered]@{ Id = 3; Name = '地块 3'; Kind = 'land' },
                [ordered]@{ Id = 7; Name = '地块 7'; Kind = 'land'; Price = 3 },
                [ordered]@{ Id = 11; Name = '地块 11'; Kind = 'land'; SoldOut = $true }
            )
            Options = @('aptmcp_move {"landId":<id>}')
            Notes = @('离线冒烟夹具')
        }
    }
    Write-Utf8NoBom -Path (Join-Path $bridge 'state.json') -Text ($st | ConvertTo-Json -Depth 8 -Compress)
}

Write-Heartbeat
Write-State

# ============================== 拉起 server(stdin/stdout = JSON-RPC) ==============================

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $Exe
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $false     # 直接继承, 避免管道写满(见 .NOTES)
$psi.UseShellExecute = $false
$psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
$psi.EnvironmentVariables['CESIUM_AGENT_DIR'] = $bridge

$proc = [System.Diagnostics.Process]::Start($psi)
$script:NextId = 0

function Invoke-Mcp {
    param([string]$Method, $Params, [int]$TimeoutSec = 25)
    $script:NextId++
    $msg = [ordered]@{ jsonrpc = '2.0'; id = $script:NextId; method = $Method }
    if ($null -ne $Params) { $msg.params = $Params }
    $proc.StandardInput.WriteLine(($msg | ConvertTo-Json -Depth 12 -Compress))
    $proc.StandardInput.Flush()

    $task = $proc.StandardOutput.ReadLineAsync()
    if (-not $task.Wait([TimeSpan]::FromSeconds($TimeoutSec))) { throw "等 $Method 响应超时" }
    $line = $task.Result
    if ($null -eq $line) { throw "${Method}: server 关掉了 stdout" }
    return ($line | ConvertFrom-Json)
}

function Invoke-Tool {
    param([string]$Name, [string]$ArgsJson = '{}', [int]$TimeoutSec = 25)
    $r = Invoke-Mcp -Method 'tools/call' -TimeoutSec $TimeoutSec -Params ([ordered]@{
            name = $Name; arguments = (ConvertFrom-Json $ArgsJson)
        })
    $res = $r.result
    $text = ''
    if ($res -and $res.content) { $text = ($res.content | ForEach-Object { $_.text }) -join "`n" }
    return [pscustomobject]@{ Text = $text; IsError = [bool]($res.isError); Raw = $r }
}

$exitCode = 0
try {
    # ------------------------------ 1. 握手 ------------------------------
    Write-Host '[smoke] --- MCP 握手 / 工具清单 ---'
    $init = Invoke-Mcp -Method 'initialize' -Params ([ordered]@{
            protocolVersion = '2025-06-18'
            capabilities    = [ordered]@{}
            clientInfo      = [ordered]@{ name = 'smoke'; version = '1.0.0' }
        })
    Assert-That 'initialize 协商到 2025-06-18' ($init.result.protocolVersion -eq '2025-06-18') "实际 $($init.result.protocolVersion)"
    Assert-That 'initialize 返回 serverInfo' ([bool]$init.result.serverInfo.name) ''

    $proc.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')
    $proc.StandardInput.Flush()

    $list = Invoke-Mcp -Method 'tools/list' -Params ([ordered]@{})
    $tools = @($list.result.tools)
    Assert-That 'tools/list 返回 48 个工具(43 对局 + 5 开发诊断)' ($tools.Count -eq 48) "实际 $($tools.Count)"
    Assert-That '包含 3.3.0-2.0.0 新增窗口工具(建筑商店/选卡/筹码争夺)' `
        (((@($tools.name) -contains 'aptmcp_buy_plant') -and (@($tools.name) -contains 'aptmcp_select_plant_card') -and
          (@($tools.name) -contains 'aptmcp_select_card') -and (@($tools.name) -contains 'aptmcp_relic_contend_select') -and
          (@($tools.name) -contains 'aptmcp_relic_contend_confirm'))) ''
    Assert-That '包含 5 个 aptmcp_dev_* 只读开发诊断工具' `
        (((@($tools.name) -contains 'aptmcp_dev_mods') -and (@($tools.name) -contains 'aptmcp_dev_diagnostics') -and
          (@($tools.name) -contains 'aptmcp_dev_inspect_ui') -and (@($tools.name) -contains 'aptmcp_dev_logs') -and
          (@($tools.name) -contains 'aptmcp_dev_shell'))) ''
    Assert-That '工具名统一 aptmcp_ 前缀' (@($tools | Where-Object { $_.name -notlike 'aptmcp_*' }).Count -eq 0) ''
    Assert-That '包含 aptmcp_move 与 aptmcp_emergency_stop' `
        ((@($tools.name) -contains 'aptmcp_move') -and (@($tools.name) -contains 'aptmcp_emergency_stop')) ''
    Assert-That '包含战斗三件套(询问/出牌/闪避)' `
        (((@($tools.name) -contains 'aptmcp_ask_battle') -and (@($tools.name) -contains 'aptmcp_use_card') -and
          (@($tools.name) -contains 'aptmcp_battle_choice'))) ''
    Assert-That '包含地块/选点四件套(加油站/追击/商人/选点)' `
        (((@($tools.name) -contains 'aptmcp_stop_or_continue') -and (@($tools.name) -contains 'aptmcp_pursue_monster') -and
          (@($tools.name) -contains 'aptmcp_vendor_buy_card') -and (@($tools.name) -contains 'aptmcp_select_point'))) ''
    Assert-That '包含地块应答三件套(复活队友/机制选择/医院) + 炮台/占卜/赌场/抽奖/追地/投票' `
        (((@($tools.name) -contains 'aptmcp_revive_teammate') -and (@($tools.name) -contains 'aptmcp_select_mechanism') -and
          (@($tools.name) -contains 'aptmcp_hospital_check') -and (@($tools.name) -contains 'aptmcp_battery_pick') -and
          (@($tools.name) -contains 'aptmcp_divination_pick') -and (@($tools.name) -contains 'aptmcp_gamble_guess') -and
          (@($tools.name) -contains 'aptmcp_gamble_dice') -and (@($tools.name) -contains 'aptmcp_lottery_pick') -and
          (@($tools.name) -contains 'aptmcp_pursue_player') -and (@($tools.name) -contains 'aptmcp_assist_vote_select') -and
          (@($tools.name) -contains 'aptmcp_assist_vote_sure'))) ''

    # ------------------------------ 2. 只读工具读假状态 ------------------------------
    Write-Host '[smoke] --- 只读工具 ---'
    $status = Invoke-Tool 'aptmcp_status'
    Assert-That 'aptmcp_status 判定桥接活着' ($status.Text -match '桥接活着') $status.Text
    Assert-That 'aptmcp_status 报出场景' ($status.Text -match 'RoomScene') ''

    $state = Invoke-Tool 'aptmcp_state'
    Assert-That 'aptmcp_state 原样回状态' ($state.Text -match 'StateSeq"\s*:\s*7') ''
    Assert-That 'aptmcp_state 带出玩家昵称' ($state.Text -match '冒烟夹具') ''

    $pending = Invoke-Tool 'aptmcp_pending'
    Assert-That 'aptmcp_pending 识别出移动窗口' ($pending.Text -match '待响应:\s*move') $pending.Text
    Assert-That 'aptmcp_pending 列出候选与价格' (($pending.Text -match '\[0\] 3') -and ($pending.Text -match '价格 3')) ''
    Assert-That 'aptmcp_pending 标出售罄' ($pending.Text -match '已售罄') ''
    Assert-That 'aptmcp_pending 给出可用操作' ($pending.Text -match 'aptmcp_move') ''

    # 真机契约: 没有窗口时 Kind = 'none'(小写, 实测值)
    Write-State -Kind 'none' -Sn 0
    $none = Invoke-Tool 'aptmcp_pending'
    Assert-That 'Kind=none 判为没有窗口' ($none.Text -match '没有需要你响应') $none.Text

    # 大小写容错(防御): 哪一侧哪天写成 PascalCase, 也不该被当成一个名叫 None 的真窗口
    Write-State -Kind 'None' -Sn 0
    $nonePc = Invoke-Tool 'aptmcp_pending'
    Assert-That 'Kind=None(大小写容错) 同样判为没有窗口' ($nonePc.Text -match '没有需要你响应') $nonePc.Text
    Write-State -Kind 'move' -Sn 5027

    # ------------------------------ 3. 动作工具真往返 ------------------------------
    Write-Host '[smoke] --- 命令通道往返 ---'
    $move = Invoke-Tool 'aptmcp_move' '{"landId":7,"sn":5027}'
    Assert-That 'aptmcp_move 拿到假游戏回执' ($move.Text -match '已发送\(假游戏\)') $move.Text
    Assert-That 'aptmcp_move 未报错' (-not $move.IsError) ''

    $cmdLog = Join-Path $bridge 'fakegame.log'
    $logged = if (Test-Path $cmdLog) { Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8 } else { '' }
    Assert-That '命令文件里 tool=move' ($logged -match '"tool"\s*:\s*"move"') $logged
    Assert-That '命令文件里带上了 landId=7' ($logged -match '"landId"\s*:\s*7') $logged
    Assert-That '命令文件带 seq 与 issuedAtMs' (($logged -match '"seq"') -and ($logged -match '"issuedAtMs"')) ''
    Assert-That '命令文件已被清掉' (@(Get-ChildItem $commands -Filter '*.json' -ErrorAction SilentlyContinue).Count -eq 0) ''
    Assert-That '结果文件也被接走(不残留)' (@(Get-ChildItem $results -Filter '*.json' -ErrorAction SilentlyContinue).Count -eq 0) ''

    # 战斗三件套也各走一次真往返(参数必须原样落到命令文件里)
    $ask = Invoke-Tool 'aptmcp_ask_battle' '{"accept":true,"sn":5047}'
    Assert-That 'aptmcp_ask_battle 往返成功' ((-not $ask.IsError) -and ($ask.Text -match '已发送\(假游戏\)')) $ask.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=ask_battle 且 accept=true' `
        (($logged -match '"tool"\s*:\s*"ask_battle"') -and ($logged -match '"accept"\s*:\s*true')) $logged

    $choice = Invoke-Tool 'aptmcp_battle_choice' '{"dodge":false,"sn":5039}'
    Assert-That 'aptmcp_battle_choice 往返成功' ((-not $choice.IsError) -and ($choice.Text -match '已发送\(假游戏\)')) $choice.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=battle_choice 且 dodge=false' `
        (($logged -match '"tool"\s*:\s*"battle_choice"') -and ($logged -match '"dodge"\s*:\s*false')) $logged

    $pass = Invoke-Tool 'aptmcp_use_card' '{"pass":true,"sn":5035}'
    Assert-That 'aptmcp_use_card pass 往返成功' ((-not $pass.IsError) -and ($pass.Text -match '已发送\(假游戏\)')) $pass.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=use_card 且 pass=true' `
        (($logged -match '"tool"\s*:\s*"use_card"') -and ($logged -match '"pass"\s*:\s*true')) $logged

    $noArg = Invoke-Tool 'aptmcp_ask_battle' '{}'
    Assert-That 'aptmcp_ask_battle 缺 accept 时直接报错(不下发)' ($noArg.IsError -eq $true) $noArg.Text

    # 地块/选点四件套(5077 加油站 / 5213 追击 / 5323 商人买卡 / 5067 控移选点)也各走一次真往返
    $soc = Invoke-Tool 'aptmcp_stop_or_continue' '{"stop":true,"sn":5077}'
    Assert-That 'aptmcp_stop_or_continue 往返成功' ((-not $soc.IsError) -and ($soc.Text -match '已发送\(假游戏\)')) $soc.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=stop_or_continue 且 stop=true' `
        (($logged -match '"tool"\s*:\s*"stop_or_continue"') -and ($logged -match '"stop"\s*:\s*true')) $logged

    $pur = Invoke-Tool 'aptmcp_pursue_monster' '{"monsterId":1080857,"sn":5213}'
    Assert-That 'aptmcp_pursue_monster 往返成功' ((-not $pur.IsError) -and ($pur.Text -match '已发送\(假游戏\)')) $pur.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=pursue_monster 且 monsterId 原样(64 位)' `
        (($logged -match '"tool"\s*:\s*"pursue_monster"') -and ($logged -match '"monsterId"\s*:\s*1080857')) $logged

    $ven = Invoke-Tool 'aptmcp_vendor_buy_card' '{"buy":true,"sn":5323}'
    Assert-That 'aptmcp_vendor_buy_card 往返成功' ((-not $ven.IsError) -and ($ven.Text -match '已发送\(假游戏\)')) $ven.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=vendor_buy_card 且 buy=true' `
        (($logged -match '"tool"\s*:\s*"vendor_buy_card"') -and ($logged -match '"buy"\s*:\s*true')) $logged

    $pt = Invoke-Tool 'aptmcp_select_point' '{"point":4,"sn":5067}'
    Assert-That 'aptmcp_select_point 往返成功' ((-not $pt.IsError) -and ($pt.Text -match '已发送\(假游戏\)')) $pt.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=select_point 且 point=4' `
        (($logged -match '"tool"\s*:\s*"select_point"') -and ($logged -match '"point"\s*:\s*4')) $logged

    $purNoArg = Invoke-Tool 'aptmcp_pursue_monster' '{}'
    Assert-That 'aptmcp_pursue_monster 缺 monsterId/pass 时报错(不下发)' ($purNoArg.IsError -eq $true) $purNoArg.Text

    # 地块应答三件套(5233 复活队友 / 5259 机制选择 / 5093 医院)也各走一次真往返
    $rev = Invoke-Tool 'aptmcp_revive_teammate' '{"revive":true,"sn":5233}'
    Assert-That 'aptmcp_revive_teammate 往返成功' ((-not $rev.IsError) -and ($rev.Text -match '已发送\(假游戏\)')) $rev.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=revive_teammate 且 revive=true' `
        (($logged -match '"tool"\s*:\s*"revive_teammate"') -and ($logged -match '"revive"\s*:\s*true')) $logged

    $mech = Invoke-Tool 'aptmcp_select_mechanism' '{"select":true,"sn":5259}'
    Assert-That 'aptmcp_select_mechanism 往返成功' ((-not $mech.IsError) -and ($mech.Text -match '已发送\(假游戏\)')) $mech.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=select_mechanism 且 select=true' `
        (($logged -match '"tool"\s*:\s*"select_mechanism"') -and ($logged -match '"select"\s*:\s*true')) $logged

    $hos = Invoke-Tool 'aptmcp_hospital_check' '{"sn":5093}'
    Assert-That 'aptmcp_hospital_check 往返成功' ((-not $hos.IsError) -and ($hos.Text -match '已发送\(假游戏\)')) $hos.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=hospital_check 且不带业务参数(唯一合法上行)' `
        (($logged -match '"tool"\s*:\s*"hospital_check"') -and ($logged -notmatch '"check"')) $logged

    # 炮台选目标(5063): 两种上行各走一次
    $bat = Invoke-Tool 'aptmcp_battery_pick' '{"targetIds":[1001,2002],"sn":5063}'
    Assert-That 'aptmcp_battery_pick(选目标) 往返成功' ((-not $bat.IsError) -and ($bat.Text -match '已发送\(假游戏\)')) $bat.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=battery_pick 且 targetIds 原样(数组)' `
        (($logged -match '"tool"\s*:\s*"battery_pick"') -and ($logged -match '"targetIds"\s*:\s*\[\s*1001\s*,\s*2002\s*\]')) $logged

    $batLeave = Invoke-Tool 'aptmcp_battery_pick' '{"leave":true,"sn":5063}'
    Assert-That 'aptmcp_battery_pick(离开) 往返成功' ((-not $batLeave.IsError) -and ($batLeave.Text -match '已发送\(假游戏\)')) $batLeave.Text
    $logged = Get-Content -LiteralPath $cmdLog -Raw -Encoding UTF8
    Assert-That '命令文件里 tool=battery_pick 且 leave=true' `
        (($logged -match '"tool"\s*:\s*"battery_pick"') -and ($logged -match '"leave"\s*:\s*true')) $logged

    $batNoArg = Invoke-Tool 'aptmcp_battery_pick' '{}'
    Assert-That 'aptmcp_battery_pick 缺 targetIds/leave 时报错(不下发)' ($batNoArg.IsError -eq $true) $batNoArg.Text

    # 占卜(5069): 带下标与不带参数(默认第 0 张)各走一次
    # 注意 fakegame.log 是**累积**日志(每个命令一行), 所以要只看最后一行
    $div = Invoke-Tool 'aptmcp_divination_pick' '{"index":1,"sn":5069}'
    Assert-That 'aptmcp_divination_pick(选下标) 往返成功' ((-not $div.IsError) -and ($div.Text -match '已发送\(假游戏\)')) $div.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=divination_pick 且 index=1' `
        (($lastLine -match '"tool"\s*:\s*"divination_pick"') -and ($lastLine -match '"index"\s*:\s*1')) $lastLine

    $divDef = Invoke-Tool 'aptmcp_divination_pick' '{}'
    Assert-That 'aptmcp_divination_pick 不传参数也往返成功(默认第 0 张)' `
        ((-not $divDef.IsError) -and ($divDef.Text -match '已发送\(假游戏\)')) $divDef.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=divination_pick 且不带业务参数(默认第 0 张)' `
        (($lastLine -match '"tool"\s*:\s*"divination_pick"') -and ($lastLine -notmatch '"index"')) $lastLine

    # 赌场(5081 押注 / 5083 掷骰): 押注三种写法 + 不选边报错 + 掷骰
    $gg = Invoke-Tool 'aptmcp_gamble_guess' '{"guessCode":2,"sn":5081}'
    Assert-That 'aptmcp_gamble_guess(guessCode) 往返成功' ((-not $gg.IsError) -and ($gg.Text -match '已发送\(假游戏\)')) $gg.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=gamble_guess 且 guessCode=2' `
        (($lastLine -match '"tool"\s*:\s*"gamble_guess"') -and ($lastLine -match '"guessCode"\s*:\s*2')) $lastLine

    $gge = Invoke-Tool 'aptmcp_gamble_guess' '{"guess":"even","sn":5081}'
    Assert-That 'aptmcp_gamble_guess(guess=even) 往返成功' ((-not $gge.IsError) -and ($gge.Text -match '已发送\(假游戏\)')) $gge.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=gamble_guess 且 guess=even 原样落盘' `
        (($lastLine -match '"tool"\s*:\s*"gamble_guess"') -and ($lastLine -match '"guess"\s*:\s*"even"')) $lastLine

    $ggNoArg = Invoke-Tool 'aptmcp_gamble_guess' '{}'
    Assert-That 'aptmcp_gamble_guess 不选边就报错(要花星币, 不下发)' ($ggNoArg.IsError -eq $true) $ggNoArg.Text

    $gd = Invoke-Tool 'aptmcp_gamble_dice' '{"sn":5083}'
    Assert-That 'aptmcp_gamble_dice 往返成功' ((-not $gd.IsError) -and ($gd.Text -match '已发送\(假游戏\)')) $gd.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=gamble_dice 且不带业务参数' `
        (($lastLine -match '"tool"\s*:\s*"gamble_dice"') -and ($lastLine -notmatch '"guess')) $lastLine

    # 抽奖(5041): 指定号码 / 不传(让桥接按超时口径补)
    $lp = Invoke-Tool 'aptmcp_lottery_pick' '{"numbers":[3,5],"sn":5041}'
    Assert-That 'aptmcp_lottery_pick(指定号码) 往返成功' ((-not $lp.IsError) -and ($lp.Text -match '已发送\(假游戏\)')) $lp.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=lottery_pick 且 numbers 原样(数组)' `
        (($lastLine -match '"tool"\s*:\s*"lottery_pick"') -and ($lastLine -match '"numbers"\s*:\s*\[\s*3\s*,\s*5\s*\]')) $lastLine

    $lpDef = Invoke-Tool 'aptmcp_lottery_pick' '{}'
    Assert-That 'aptmcp_lottery_pick 不传号码也往返成功(按超时口径补)' `
        ((-not $lpDef.IsError) -and ($lpDef.Text -match '已发送\(假游戏\)')) $lpDef.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=lottery_pick 且不带 numbers' `
        (($lastLine -match '"tool"\s*:\s*"lottery_pick"') -and ($lastLine -notmatch '"numbers"')) $lastLine

    # 追击地块(5033): 追人 / 停留 / 两个都不给就报错
    $pp = Invoke-Tool 'aptmcp_pursue_player' '{"playerId":2002,"sn":5033}'
    Assert-That 'aptmcp_pursue_player(追人) 往返成功' ((-not $pp.IsError) -and ($pp.Text -match '已发送\(假游戏\)')) $pp.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=pursue_player 且 playerId 原样(64 位)' `
        (($lastLine -match '"tool"\s*:\s*"pursue_player"') -and ($lastLine -match '"playerId"\s*:\s*2002')) $lastLine

    $ppStay = Invoke-Tool 'aptmcp_pursue_player' '{"stay":true,"sn":5033}'
    Assert-That 'aptmcp_pursue_player(停留) 往返成功' ((-not $ppStay.IsError) -and ($ppStay.Text -match '已发送\(假游戏\)')) $ppStay.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=pursue_player 且 stay=true' `
        (($lastLine -match '"tool"\s*:\s*"pursue_player"') -and ($lastLine -match '"stay"\s*:\s*true')) $lastLine

    $ppNoArg = Invoke-Tool 'aptmcp_pursue_player' '{}'
    Assert-That 'aptmcp_pursue_player 缺 playerId/stay 时报错(不下发)' ($ppNoArg.IsError -eq $true) $ppNoArg.Text

    # 助力投票(5309 两步): 选路(side / monsterId) + 确认 + 不选就报错
    $avs = Invoke-Tool 'aptmcp_assist_vote_select' '{"side":"left","sn":5309}'
    Assert-That 'aptmcp_assist_vote_select(side) 往返成功' ((-not $avs.IsError) -and ($avs.Text -match '已发送\(假游戏\)')) $avs.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=assist_vote_select 且 side=left 原样落盘' `
        (($lastLine -match '"tool"\s*:\s*"assist_vote_select"') -and ($lastLine -match '"side"\s*:\s*"left"')) $lastLine

    $avm = Invoke-Tool 'aptmcp_assist_vote_select' '{"monsterId":8201301,"sn":5309}'
    Assert-That 'aptmcp_assist_vote_select(monsterId) 往返成功' ((-not $avm.IsError) -and ($avm.Text -match '已发送\(假游戏\)')) $avm.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=assist_vote_select 且 monsterId 原样(64 位)' `
        (($lastLine -match '"tool"\s*:\s*"assist_vote_select"') -and ($lastLine -match '"monsterId"\s*:\s*8201301')) $lastLine

    $avNoArg = Invoke-Tool 'aptmcp_assist_vote_select' '{}'
    Assert-That 'aptmcp_assist_vote_select 缺 side/monsterId 时报错(不下发)' ($avNoArg.IsError -eq $true) $avNoArg.Text

    $avSure = Invoke-Tool 'aptmcp_assist_vote_sure' '{"sn":5309}'
    Assert-That 'aptmcp_assist_vote_sure 往返成功' ((-not $avSure.IsError) -and ($avSure.Text -match '已发送\(假游戏\)')) $avSure.Text
    $lastLine = @(Get-Content -LiteralPath $cmdLog -Encoding UTF8) | Select-Object -Last 1
    Assert-That '命令文件里 tool=assist_vote_sure 且不带业务参数' `
        (($lastLine -match '"tool"\s*:\s*"assist_vote_sure"') -and ($lastLine -notmatch '"side"')) $lastLine

    # ------------------------------ 4. 开关闸门 ------------------------------
    Write-Host '[smoke] --- 安全开关(control.json) ---'
    $null = Invoke-Tool 'aptmcp_control' '{"enableActions":false,"reason":"冒烟"}'
    $ctl = Get-Content -LiteralPath (Join-Path $bridge 'control.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-That 'aptmcp_control 写只读开关' ($ctl.EnableActions -eq $false) ($ctl | ConvertTo-Json -Compress)
    Assert-That 'control.json 保持 PascalCase(两侧契约)' ((Get-Content -LiteralPath (Join-Path $bridge 'control.json') -Raw) -match '"EnableActions"') ''

    $null = Invoke-Tool 'aptmcp_emergency_stop' '{"reason":"冒烟急停"}'
    $ctl = Get-Content -LiteralPath (Join-Path $bridge 'control.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-That 'aptmcp_emergency_stop 置 PauseActions' ($ctl.PauseActions -eq $true) ''

    $null = Invoke-Tool 'aptmcp_resume'
    $ctl = Get-Content -LiteralPath (Join-Path $bridge 'control.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-That 'aptmcp_resume 清 PauseActions' ($ctl.PauseActions -eq $false) ''
    Assert-That 'aptmcp_resume 不动只读开关' ($ctl.EnableActions -eq $false) ''

    # ------------------------------ 5. 心跳过期必须拒绝下发 ------------------------------
    Write-Host '[smoke] --- 心跳过期保护 ---'
    Write-Heartbeat -AgeMs 60000
    $stale = Invoke-Tool 'aptmcp_move' '{"landId":7,"sn":5027}'
    Assert-That '心跳过期时动作工具报错' ($stale.IsError -eq $true) $stale.Text
    Assert-That '错误里说明是心跳问题' ($stale.Text -match '心跳') $stale.Text
    Assert-That '心跳过期时没有留下命令文件' (@(Get-ChildItem $commands -Filter '*.json' -ErrorAction SilentlyContinue).Count -eq 0) ''

    Write-Heartbeat   # 恢复
    $again = Invoke-Tool 'aptmcp_move' '{"landId":11,"sn":5027}'
    Assert-That '心跳恢复后又能下发' ($again.Text -match '已发送\(假游戏\)') $again.Text
}
finally {
    try { Write-Utf8NoBom -Path (Join-Path $bridge 'fakegame.stop') -Text 'stop' } catch { }
    try { if (-not $proc.HasExited) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } catch { }
    try { Stop-Job $fakeGame -ErrorAction SilentlyContinue; Remove-Job $fakeGame -Force -ErrorAction SilentlyContinue } catch { }
}

Write-Host ''
if ($script:Failed.Count -gt 0) {
    Write-Host "[smoke] === 失败 $($script:Failed.Count) 项 / 通过 $($script:Passed) 项 ===" -ForegroundColor Red
    foreach ($f in $script:Failed) { Write-Host "  - $f" -ForegroundColor Red }
    if ($Keep) { Write-Host "[smoke] 现场保留在: $bridge" }
    else { Remove-Item -Recurse -Force $bridge -ErrorAction SilentlyContinue }
    exit 1
}

Write-Host "[smoke] === 全部通过 ($($script:Passed) 项断言) ===" -ForegroundColor Green
if ($Keep) { Write-Host "[smoke] 现场保留在: $bridge" }
else { Remove-Item -Recurse -Force $bridge -ErrorAction SilentlyContinue }
exit 0
