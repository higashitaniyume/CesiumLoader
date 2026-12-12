using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Speed;

// mod 元数据: 程序集级声明(权威位置, 读取时不触发类型加载, 兼容 HybridCLR)。
//
// 权限说明:
//   ReadGameState —— 读局面(玩家/怪物/手牌/buff)与 FairyGUI 诊断;
//   GameActions   —— **敏感**: 代替玩家发 C2S(投骰/移动/用牌/选筹码), 仅在 enableActions=true 时放行;
//   SpeedHack     —— **敏感**: aptmcp_speed 工具(复用加载器变速通道);
//   FileWrite     —— 写自己的 config.json;
//   FileSystem    —— 写轻量端点发现文件(%LocalAppData%\AstralParty_ModLoader\agent\endpoints\<pid>.json)、
//                    读取加载器日志(aptmcp_dev_logs)及可选旧版文件通道。
[assembly: ModManifest("AstralParty.Toys MCP 服务", "2.0.0", "CesiumLoader",
    "在游戏进程内直接提供本机 Streamable HTTP MCP 服务(http://127.0.0.1:24810/mcp)，无需外部 MCP 进程即可让 AI agent 观测/接管对局与执行开发诊断（默认只读，enableActions=false）",
    Permissions = ModPermission.ReadGameState | ModPermission.GameActions | ModPermission.SpeedHack | ModPermission.FileWrite | ModPermission.FileSystem,
    SdkVersion = "4.3.0",
    Platforms = ModPlatform.Windows)]
