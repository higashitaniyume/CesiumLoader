// config.h - Doorstop 式配置 (doorstop_config.json)
//
// 加载器从 AstralParty_ModLoader\doorstop_config.json 读取配置。
// 所有字段可选, 解析失败/缺失时使用默认值 —— 配置损坏不会阻止游戏启动。

#pragma once

#include <string>

struct LoaderConfig
{
    // 总开关: false 时加载器完全静默(不弹控制台、不加载任何 mod), 游戏原样运行
    bool enabled = true;

    // 托管引导程序: 原生层只负责加载这一个 DLL 并调用入口
    std::string bootstrapAssembly = "CesiumLoader.Bootstrap.dll";
    std::string bootstrapType = "CesiumLoader.Bootstrap.Bootstrap";
    std::string bootstrapMethod = "Main";

    // 编排层选择:
    //   false (默认): 原生层直接加载 sdk/mods 并调用入口 —— 可靠路径,
    //                  用 il2cpp 原生 API, 不受 HybridCLR AOT 反射裁剪影响。
    //   true (实验):   原生层只加载 bootstrap DLL, 由托管代码编排一切。
    //                  注意: HybridCLR 会裁剪部分反射 API (如 Assembly.GetType),
    //                  托管编排可能不可用; 此开关用于实验/验证。
    bool useManagedBootstrap = false;

    // 多 profile: 把游戏读写账号/存档/回放的目录重定向到独立目录, 便于一份安装记多套账号。
    //   ""    (默认) = 不重定向, 游戏写自己的 LocalLow\feimo\AstralParty_CN
    //   "P2"  = 重定向到 LocalLow\feimo\AstralParty_CN_profiles\P2
    //   "D:\AP\P2"  = 绝对路径 = 直接把 profile 放到指定目录(可以在别的盘)
    // 环境变量 CESIUM_PROFILE 优先于本字段(启动脚本用, 不必改配置文件)。
    //
    // 说明:
    //   - 重定向在本进程内完成(CreateFileW 等前缀改写), 不复制任何游戏文件;
    //   - 首次使用某 profile 时会创建目录, 并把 com.unity.addressables(下载缓存,
    //     约 7 GB)硬链接过去, 避免重新下载; 账号令牌与 SaveFile.es3 不会共用;
    //   - PlayerPrefs(分辨率、自动登录标记等)在注册表 HKCU\Software\feimo\<product>,
    //     目前**不隔离**(各 profile 共用);
    //   - 同时开多个实例需要不同的 exe 路径(UnityPlayer 的单实例互斥与 exe 路径绑定),
    //     且各自打开 Steam 绕过。
    std::string profile;

    // 多 profile 窗口标题: 在游戏窗口标题后追加 " · <profile 名>"
    // (例如 "吉星派对 · P2"), 方便同时开多个实例时从任务栏 / Alt+Tab 分辨。
    // 默认开; 只在选了 profile 时生效。关掉只影响标题显示, 目录隔离照常。
    bool profileWindowTitle = true;

    // 等待超时(秒)
    unsigned gameAssemblyTimeoutSec = 60;   // GameAssembly.dll 出现
    unsigned domainTimeoutSec = 30;         // il2cpp domain 就绪
    unsigned hybridclrTimeoutSec = 60;      // HybridCLR 热更(AstralParty.Runtime)就绪

    // 控制台
    bool consoleEnabled = true;             // 是否分配控制台窗口
    bool consoleTopmost = false;            // 控制台窗口是否置顶(默认不置顶: 置顶会一直压着游戏)

    // CesiumLoader Debug Shell: 在控制台里输入命令, 查环境/看日志/改配置
    // (loader.<字段> 或 <ModId>.<键>)。默认**打开**; 关掉只影响命令输入, 控制台照常显示日志。
    // shell 里可热改: set loader.debugShell false
    bool debugShell = true;


    // mod 日志 -> 控制台 转发线程
    bool forwardActivityLog = true;

    // ---------- 调试辅助 ----------

    // 等调试器附加后再继续引导(默认关)。Steam 启动的游戏不能由 VS 直接 F5, 而引导线程
    // 从 DllMain 之后 1.5s 就开始跑, 手动附加常常赶不上最早的几步。打开本开关后, 引导
    // 线程会停在开跑之前等调试器(IsDebuggerPresent, 每 100ms 轮询), 一旦检测到就主动
    // 断下来(__debugbreak), 让你在继续执行前从容下断点。
    // 注意: 打开却没附加调试器时, 游戏会白等 debugWaitTimeoutSec 秒才继续。
    bool debugWaitForDebugger = false;

    // 等调试器的超时(秒); 超出范围 [1, 3600] 按默认值处理。
    unsigned debugWaitTimeoutSec = 120;

    // SDK / mod 日志级别, 在加载 SDK 与 mod **之前**注入环境变量 CESIUM_LOG_LEVEL
    // (SdkLog 只读环境变量, 而 Steam 启动的游戏继承的是 Steam 进程的环境 —— 临时 setx
    // 要连 Steam 一起重启才生效, 写在这里改完重启游戏即可)。
    //   "inherit"(默认) = 不动环境变量, 沿用用户自己设的值
    //   "Debug" / "Info" / "Warn" / "Error" / "Fatal" = 覆盖
    // Debug 级别会输出 SDK 与 mod 的每帧/每事件日志, 排查完记得改回去。
    std::string logLevel = "inherit";

    // 崩溃转储: 致命原生异常(访问冲突/栈溢出/堆损坏等)时在加载器目录的 crash\ 下写
    // <会话>.dmp 与同名 .txt(异常码、地址、线程号 + 崩溃时的加载器环境信息)。
    // 由 dbghelp.dll 的 MiniDumpWriteDump 生成, 可直接用 VS 打开看原生栈 ——
    // 游戏本体在这类崩溃上只会留一行 Player.log。
    // 默认开; 只在致命码、且没有调试器附加时落盘(有调试器时交给调试器, 不抢现场)。
    bool crashDumpEnabled = true;

    // true = 连完整内存一起导出(文件可能几 GB)。默认只导线程栈 + 模块列表,
    // 足够看"崩在哪条调用链上"; 需要看托管堆/局部变量时才打开。
    bool crashDumpFullMemory = false;

    // 原生看门狗: 主线程的 Rip/Rsp 连续 nativeWatchdogTimeoutSec 秒不变(且游戏窗口在前台)时,
    // 自动写一份 hang dump(crash\hang-<会话>.dmp + 同名 .txt)。
    // 卡死不会产生异常, 崩溃处理器抓不到 —— 这是"游戏无响应"时唯一能拿到现场的原生路径。
    // 默认关: 卡死时它会主动落盘(每段停滞 0.5–2 MB), 排障时再打开。
    bool nativeWatchdogEnabled = false;

    // 停滞判定阈值(秒), 建议 20–60。小于 10 秒容易撞上加载画面。
    unsigned nativeWatchdogTimeoutSec = 30;

    // 变速引擎基础倍率: 加载器 hook 装好后立即应用, 一直保持。
    // 1.0 = 正常(默认), 2.0 = 全程 2 倍速。**低于 1 倍(减速)被硬性禁止** ——
    // 写 0.5 之类的值会被当成非法并退回 1.0(见 speedhack.h 的 kSpeedMin)。
    // 设为 1.0 或 0 则不启用基础倍率(SpeedHackMod 可用热键临时变速)。
    double speedhackBaseSpeed = 1.0;

    // 变速控制 UDP 通道(127.0.0.1 临时端口，CESIUM_SPEED_PORT)。默认开:
    // mod 侧的热更程序集无法 P/Invoke, 只能通过文件请求倍率 ——
    // 关掉它等于"游戏内热键变速"不可用(基础倍率仍然生效)。
    bool speedControlEnabled = true;

    // 窗口置前控制通道(本地 UDP 127.0.0.1 动态端口)。默认开:
    // 热更程序集无法 P/Invoke user32, "轮到自己回合时置前"由同进程原生加载器执行,
    // mod 通过 UDP 发请求。每进程一个端口, 多开互不干扰。关掉只影响该功能。
    bool windowControlEnabled = true;

    // 原生音频控制通道(UDP 端口 + <audio>\request.txt / state.txt)。
    // Astral Party 为 IL2CPP 构建且裁剪了 AudioSource 方法，热更程序集无法 P/Invoke，
    // 由原生加载器提供底层音效与背景音乐播放。
    // 实际启动条件 = 编译期总开关 kEnableAudioControl(audio/audioctl.h) 与本键同时为真；
    // 本键关系到"自定义音效/BGM 替换"是否可用，关掉只是不启动该通道，不影响游戏本体音效。
    bool audioControlEnabled = true;

    // Steam 自杀门绕过(见 steamhack.h)。默认**关** —— 正常由 Steam 启动时用不到;
    // 需要"不开 Steam 也能进游戏"时再手动打开。
    // 环境变量 CESIUM_STEAM_BYPASS ("1"/"true" 或 "0"/"false") 优先于本字段及
    // steamBypassMatchmaking / steamBypassLobbyQuery (多开按实例隔离用, 不必改配置文件)。
    bool steamBypassEnabled = false;

    // TapTap 版(测试版)绕过(见 taptaphack.h)。默认**关** —— TapTap 是托管 async 链,
    // 只做 IsLaunchedFromTapTapPC + Restart 两个 hook, 在 Steam 版上自然不命中, 不影响原行为。
    // 环境变量 CESIUM_TAPTAP_BYPASS ("1"/"true" 或 "0"/"false") 优先于本字段及
    // tapTapBypassRestartCheck (多开按实例隔离用, 不必改配置文件)。
    bool tapTapBypassEnabled = false;

    // TapTap 附加保险(默认关): 让 taptap_api.dll 的 TapSDK_RestartAppIfNecessary 恒返回 0。
    bool tapTapBypassRestartCheck = false;

    // TapTap 登录 stub(默认关): 让 TapSDK_Init / TapUser_AsyncAuthorize /
    // TapSDK_GetClientID / TapUser_GetOpenID 回可被调用的"空成功"值。
    bool tapTapBypassLogin = false;

    // 附加保险(默认关): 让 steam_api64.dll 的 SteamAPI_RestartAppIfNecessary
    // 恒返回 0。它本是 Steamworks 的无害样板调用, 万一退出判断不在 Awake() 里也能兜住。
    // 仅在 steamBypassEnabled 为 true 时才有意义。
    bool steamBypassRestartCheck = false;

    // Steam 大厅匹配绕过(阶段2, 默认**关**) —— 修"Steam 全关时点创建房间/加入房间毫无反应"。
    // 实测异常(BnSdk 错误上报):
    //     NullReferenceException
    //     UI.UICom_CreateRoom.RequestCreateRoom ()
    //     ... --- End of stack trace from previous location ---
    //     Steamworks.SteamMatchmaking.CreateLobbyAsync (System.Int32 maxMembers)
    // 即真实 CreateLobbyAsync 在 Steam 未初始化时自己抛 NRE, 这个 async 异常把建房间流程整个吃掉。
    // 本开关把 CreateLobbyAsync / JoinLobbyAsync 换成"返回一个已完成、结果为 null 的 Task<Lobby?>",
    // 游戏侧 LobbyId 保持 0(= "无 Steam 大厅", 协议合法)后正常建房/进房。
    // 只受本开关控制(与 steamBypassEnabled / steamBypassRestartCheck 互不影响)。
    // 设为 false = 恢复原版行为(创建/加入房间仍会因 async 异常而无反应)。
    bool steamBypassMatchmaking = false;

    // 阶段3(默认**关**): 把 AOT 方法 System.Nullable`1<Steamworks.Data.Lobby>::get_HasValue()
    // 换成"恒返回 false"。
    // 为什么还需要它: CreateLobbyAsync 已经返回了"已完成的空 Task<Lobby?>", 但
    // il2cpp_runtime_invoke 把 Nullable<Lobby> 参数编组进 Task<T>..ctor(T) 时 hasValue 落成了
    // 非零, 于是 await 回来后 val.HasValue 为 true, 游戏继续走 Lobby.SetPublic() 并抛
    // NullReferenceException(实测栈: UI.UICom_CreateRoom.RequestCreateRoom -> Steamworks.Data.Lobby.SetPublic)。
    // RequestCreateRoom 在热更程序集里由 HybridCLR 解释执行, val.HasValue 是一次真实的方法调用,
    // 所以能挂原生 hook; 强制 false 后 steamLobbyId 保持 0(协议里"无 Steam 大厅"合法值),
    // RequestCreateC2S 正常发出。语义自洽: Steam 不存在时任何 Lobby? 都不该有值。
    // 仅在 steamBypassMatchmaking 为 true 时有意义。false = 不挂钩(游戏退回 SetPublic 的 NRE)。
    bool steamBypassLobbyHasValue = false;

    // ---------- 更新检查(实现见 update/update.h) ----------
    //
    // 加载器启动后在**后台线程**拉一次 GitHub Release 的静态 version.json, 把结果写进
    // <loader>\update\state.json, 并在控制台打一行 [update]。内置模组 UpdateNoticeMod
    // 读那个文件在游戏里显示提示; 关掉这里只是不再自动联网(不装该模组时完全无感)。
    //
    // **每次游戏启动都会真的联网检查一次**: 没有"距上次不足 N 小时就复用缓存"的时间冷却。
    // 检查只是一次静态 version.json 的 GET(不占 GitHub API 配额), 而加载器与 SDK/内置模组
    // 是强耦合的(热更后必须整包重编译), 玩家手里的旧版撞上新版游戏会出现"模组起不来"这类
    // 看似 bug 的现象 —— 提前提示更新, 比事后排查便宜。想让游戏完全不查, 关掉本开关即可。
    bool updateCheckEnabled = true;

    // 清单地址。默认取 GitHub Release 的 latest/download 静态资产(CI 每次发布都带),
    // 不请求 GitHub REST API —— 无配额、无鉴权。换成自己的地址也能工作, 只要字段同名。
    std::string updateCheckUrl =
        "https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/version.json";

    // 镜像策略(国内直连 GitHub 经常超时):
    //   "auto"(默认) = 先直连, 失败后自动用 https://gh-proxy.com/ 前缀再试一次
    //   "off" / "none" / "direct" = 只直连
    //   其它非空字符串 = 当作镜像前缀(自动补尾随 /), 同样先直连再走它
    std::string updateCheckMirror = "auto";

    // 单条请求的超时(秒), 范围 [2, 60]; 越界按默认 8 处理。
    // 注意这是"读+连"单次的上限, 直连+镜像两条通道最坏会各等满一次。
    unsigned updateCheckTimeoutSec = 8;

    // 当前分发的 SDK 版本(SemVer)。加载器用它校验 mod 声明的 SdkVersion,
    // 不兼容(mod 要求更高版本)时拒绝加载该 mod 并记录警告。
    // 发布新版 SDK 时手动更新此字段 + dist\sdk\CesiumLoader.SDK.dll。
    // 方案C 主方案(默认 "auto"): 造"已完成的空 Task<Lobby?>"时, Task<T>..ctor(T) 的调用方式。
    //
    // 实测根因(上一轮已定位, 不再调研): il2cpp_runtime_invoke 给 Task<T>..ctor(Nullable<Lobby>)
    // 传值类型参数时**编组不正确** —— 传进去的 Nullable 的 hasValue 落成了非零
    // (安装期探针里 il2cpp_field_get_value_object 返回的是**非空**装箱对象, 而"空 Nullable"
    //  按 .NET 语义装箱应得 NULL)。于是 await 回来后 val.HasValue 被判成 true, 游戏执行
    // UICom_CreateRoom.cs:136 的 Steamworks.Data.Lobby.SetPublic() 并抛 NullReferenceException。
    // **不再试图用 runtime_invoke 修它**, 改为直接按原生 ABI 调 ctor 的 methodPointer。
    //
    // 取值:
    //   "auto"  (默认) = 先走 direct(原生 ABI 直调), 探针校验(IsCompleted / get_Result /
    //                    hasValue 诊断)失败则**自动退回** invoke, 并在日志里说明走的哪条路;
    //   "direct"       = 只用 direct; 校验失败即不挂钩(游戏行为与原版一致);
    //   "invoke"       = 只用 il2cpp_runtime_invoke(旧行为)。
    // 非法取值按 "auto" 处理并记日志。仅在 steamBypassMatchmaking 为 true 时有意义。
    std::string steamBypassTaskCtorMode = "auto";

    // 方案B(备用安全网, **默认关**): 把 Steamworks.Data.Lobby 上会抛异常的方法挂成无害:
    //   1) Lobby.SetPublic()       -> no-op
    //   2) Lobby.SetJoinable(bool) -> no-op(不解引用 thisPtr)
    //   3) Lobby.Id: 先判定是字段还是属性 —— 若是**属性**(存在 get_Id)则 get_Id() 恒返回 0
    //      (SteamId 零值); 若是**字段**则只记日志(字段不可 hook), 不硬来。
    //
    // ★★★ 为什么默认**关**(实机教训, **不要改回 true**) ★★★
    //   实机验证: 本开关置 true(其余配置与已验证通过的配置完全一致)会导致**游戏启动早期崩溃** ——
    //   退出码 0xC0000005(访问冲突), 崩溃模块 GameAssembly.dll, 而崩溃前最后一条日志正是
    //   方案B 的 "Lobby.get_Id 首次被拦截"。把本开关改回 false 后, 同样配置下游戏完全正常:
    //   启动成功、登录成功、点"创建房间"成功进房, Player.log 里 NullReferenceException = 0。
    //   => true 是**地雷值**: 任何缺省本键的旧配置都会踩到它, 所以这里的默认值必须是 false。
    //
    // ★ 为什么现在**不需要**它
    //   主解法(方案C)已把 Task 的结果构造成**真正的空 Nullable**(HasValue=false), 于是游戏侧
    //   UICom_CreateRoom 的 `if (val.HasValue) { ... }` 整块被跳过, Lobby.SetPublic() /
    //   Lobby.SetJoinable() **根本不会被调用** —— 没有任何异常需要它兜。
    //
    // ★ 它现在的定位: **备用安全网**
    //   只有"哪天 hasValue 又变回 true"(游戏更新、方案C 的 ABI 假设失效等)时才可能有用。
    //   若要启用, 请**自行在实机上验证启动不崩**(它自己就是实测过的崩溃源), 不要因为"看起来更保险"
    //   就打开。仅在 steamBypassMatchmaking 为 true 时有意义(阶段2 没装就没有空 Task 可返回)。
    bool steamBypassLobbyMethods = false;

    // 阶段5(默认**关**): 把 AOT 方法 Steamworks.Data.LobbyQuery::RequestAsync() 换成
    // "恒返回一个**预建好的、结果为长度 0 的 Lobby[] 的已完成 Task<Lobby[]>**"。
    //
    // 故障(实机实测, 6 条 NRE, 栈顶就是本方法):
    //     NullReferenceException
    //     GameLogic.RoomLogic.OnExitRoomS2CServerCallBack (party.protocol.ExitRoomS2C model, int, bool)
    //     Core.Net.NetManager.Update ()
    //     Steamworks.Data.LobbyQuery.RequestAsync ()            <- NRE 真正抛出点
    //   **更正文档里此前标为"未实测"的那一点**: NRE 抛在 `await ...RequestAsync()` 上,
    //   **不是** `SteamMatchmaking.LobbyList` 取值本身; 危害也不是"最坏是访问违例", 而是
    //   **await 之后的代码全部不执行** —— 真实功能缺失。
    //
    // 游戏侧(decomp_full\GameLogic\RoomLogic.cs:381-401; :545-573 同构):
    //     if (model.Dissolve || model.PlayerId == self) {
    //         LobbyQuery lobbyList = SteamMatchmaking.LobbyList;
    //         Lobby[] array = await ((LobbyQuery)(ref lobbyList)).RequestAsync();   // <- 这里抛 NRE
    //         if (array != null && array.Length > 0) { ...Leave()... }              // 长度 0 -> 整段跳过
    //     }
    //     roomController.UpdateRoomByExit(...);        // :398 <- 之前被跳过
    //     if (self || model.Dissolve) ClearRoomInfo(); // :401 <- 之前被跳过
    //
    // 本开关返回长度 0 的数组后 `array != null && array.Length > 0` 为 false -> 跳过 Steam 大厅清理
    // -> :398 / :401 / :567-573 正常执行(本地房间状态清掉、被踢提示弹出、返回房间列表页)。
    //
    // 影响面为零: 全仓 grep 确认全游戏**只有这 2 处**调用 LobbyQuery.RequestAsync
    // (RoomLogic.cs:384 与 :554), 所以只挂钩这一个方法。
    //
    // 它是**独立**的一层(与 steamBypassEnabled / steamBypassRestartCheck / steamBypassMatchmaking /
    // steamBypassLobbyHasValue / steamBypassLobbyMethods 互不影响): 不依赖阶段2 的动态返回值工厂,
    // 只受本开关控制。设为 false = 恢复原版行为(退房/解散/被踢时 await 之后的代码仍会被 NRE 跳过)。
    bool steamBypassLobbyQuery = false;

    std::string sdkVersion = "4.1.19";

    // 加载器自身版本(SemVer)。与发布 tag (modloader-<版本>) 对应, 启动横幅会打印。
    // 与 sdkVersion 独立递增: 改动引导/互操作/打包时递增此值。
    static constexpr const char* loaderVersion = "4.1.19";
};

// 从 config_path 读取配置。文件不存在/解析失败返回默认配置(不抛异常)。
LoaderConfig load_config(const std::wstring& config_path);

namespace cesium::config
{
using ::LoaderConfig;
using ::load_config;
}


