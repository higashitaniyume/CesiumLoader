using System.CommandLine;
using Apcsm.Services;
using CesiumLoader.SDK.Manifests;

namespace Apcsm.Commands
{
    internal static class NewCommand
    {
        public static Command Create(string cmdName)
        {
            var cmd = new Command("new", "生成 mod 项目模板(csproj + Analyzer + ModEntry + AssemblyInfo + sidecar + config + AGENTS.md + CI)");
            var nameArg = new Argument<string>("name") { Description = "mod 名(合法 C# 标识符, 不含空格/点)" };
            var outOpt = new Option<string>("--output", "-o") { Description = "输出目录(默认当前目录)", HelpName = "dir" };
            var authorOpt = new Option<string>("--author") { Description = "作者名" };
            var descOpt = new Option<string>("--desc") { Description = "mod 描述" };
            var noAgentOpt = new Option<bool>("--no-agent-rules") { Description = "不生成模组级 AGENTS.md" };
            var noCiOpt = new Option<bool>("--no-ci") { Description = "不生成 .github/workflows/release.yml" };
            var withGameRefsOpt = new Option<bool>("--with-game-refs") { Description = "创建后立即拉取游戏热更引用 refs/game/" };
            var refsSourceOpt = new Option<string>("--refs-source") { Description = "本地 CesiumLoader 仓库或游戏引用目录(配合 --with-game-refs)" };

            cmd.Add(nameArg);
            cmd.Add(outOpt);
            cmd.Add(authorOpt);
            cmd.Add(descOpt);
            cmd.Add(noAgentOpt);
            cmd.Add(noCiOpt);
            cmd.Add(withGameRefsOpt);
            cmd.Add(refsSourceOpt);

            cmd.SetAction(parseResult =>
            {
                string name = parseResult.GetValue(nameArg);
                string outDir = parseResult.GetValue(outOpt) ?? ".";
                string author = parseResult.GetValue(authorOpt) ?? "";
                string desc = parseResult.GetValue(descOpt) ?? "";
                bool noAgent = parseResult.GetValue(noAgentOpt);
                bool noCi = parseResult.GetValue(noCiOpt);
                bool withGameRefs = parseResult.GetValue(withGameRefsOpt);
                string refsSource = parseResult.GetValue(refsSourceOpt);

                return Execute(cmdName, name, outDir, author, desc, !noAgent, !noCi, withGameRefs, refsSource);
            });

            return cmd;
        }

        public static int Execute(
            string cmdName,
            string name,
            string outDir,
            string author,
            string desc,
            bool generateAgentRules,
            bool generateCi,
            bool withGameRefs,
            string refsSource)
        {
            if (!ModProjectLocator.IsValidModId(name))
            {
                Console.Error.WriteLine($"非法 mod 名 '{name}': 须以字母或下划线开头，仅含字母/数字/下划线");
                return 1;
            }

            string dir = Path.Combine(outDir, name);
            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Console.Error.WriteLine($"目录已存在且非空: {dir}");
                return 1;
            }
            Directory.CreateDirectory(dir);

            string sdkVersion = SdkVersion.Current;
            string refsDir = Path.Combine(dir, "refs");
            Directory.CreateDirectory(refsDir);

            string sdkDll = ModProjectLocator.FindSdkDll();
            bool sdkDocs = false;
            if (sdkDll != null)
            {
                File.Copy(sdkDll, Path.Combine(refsDir, "CesiumLoader.SDK.dll"), true);
                string sdkXml = Path.ChangeExtension(sdkDll, ".xml");
                if (File.Exists(sdkXml))
                {
                    File.Copy(sdkXml, Path.Combine(refsDir, "CesiumLoader.SDK.xml"), true);
                    sdkDocs = true;
                }
            }

            string analyzerDll = ModProjectLocator.FindAnalyzerDll();
            if (analyzerDll != null)
            {
                File.Copy(analyzerDll, Path.Combine(refsDir, "CesiumLoader.Analyzers.dll"), true);
            }

            // 1. csproj
            string csproj = $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>netstandard2.0</TargetFramework>
                    <AssemblyName>{{name}}</AssemblyName>
                    <RootNamespace>{{name}}</RootNamespace>
                    <LangVersion>latest</LangVersion>
                    <Nullable>disable</Nullable>
                  </PropertyGroup>
                  <ItemGroup>
                    <!-- CesiumLoader.SDK 与 Roslyn 静态分析器: {{cmdName}} new / refs 自动维护在 refs\ -->
                    <Reference Include="CesiumLoader.SDK">
                      <HintPath>refs\CesiumLoader.SDK.dll</HintPath>
                      <Private>false</Private>
                    </Reference>
                    <Analyzer Include="refs\CesiumLoader.Analyzers.dll" Condition="Exists('refs\CesiumLoader.Analyzers.dll')" />

                    <!-- 游戏热更程序集(可选): 运行 `{{cmdName}} refs` 即可拉取到 refs\game\ 并自动生效 -->
                    <Reference Include="AstralParty.Runtime" Condition="Exists('refs\game\AstralParty.Runtime.dll')">
                      <HintPath>refs\game\AstralParty.Runtime.dll</HintPath>
                      <Private>false</Private>
                    </Reference>
                    <Reference Include="UnityEngine.CoreModule" Condition="Exists('refs\game\UnityEngine.CoreModule.dll')">
                      <HintPath>refs\game\UnityEngine.CoreModule.dll</HintPath>
                      <Private>false</Private>
                    </Reference>
                    <Reference Include="UniTask" Condition="Exists('refs\game\UniTask.dll')">
                      <HintPath>refs\game\UniTask.dll</HintPath>
                      <Private>false</Private>
                    </Reference>
                    <Reference Include="Google.Protobuf.Runtime" Condition="Exists('refs\game\Google.Protobuf.Runtime.dll')">
                      <HintPath>refs\game\Google.Protobuf.Runtime.dll</HintPath>
                      <Private>false</Private>
                    </Reference>
                  </ItemGroup>
                </Project>
                """;
            File.WriteAllText(Path.Combine(dir, name + ".csproj"), csproj);

            // 2. ModEntry.cs
            string entry = $$"""
                using CesiumLoader.SDK.Configuration;
                using CesiumLoader.SDK.Gameplay;
                using CesiumLoader.SDK.Logging;
                using CesiumLoader.SDK.Manifests;
                using CesiumLoader.SDK.Mods;

                namespace {{name}}
                {
                    /// <summary>
                    /// {{name}} —— 由 {{cmdName}} CLI 生成的模组模板。
                    /// </summary>
                    public static class ModEntry
                    {
                        public static void Main()
                        {
                            SdkManifest.ExportSidecar();
                            ModBase.Run(OnInit, tag: "{{name}}");
                        }

                        /// <summary>
                        /// 配置默认值与说明（唯一真源，必须提供简体中文说明，其他语言可选）。
                        /// 既在初始化时调用，也由 `{{cmdName}} sync` 在构建期离线导出到 config.json。
                        /// </summary>
                        [ModConfigDefaults]
                        public static void PopulateDefaults(ModConfig cfg)
                        {
                            if (cfg == null) return;
                            cfg.SetDefault("enabled", true, ConfigDoc.Of("总开关：开启后生效。"));
                        }

                        private static void OnInit()
                        {
                            var cfg = ModConfig.ForModId("{{name}}");
                            PopulateDefaults(cfg);
                            cfg.SaveIfDirty();

                            if (!cfg.GetBool("enabled", true))
                            {
                                SdkLog.Info("{{name}}", "配置已禁用本模组");
                                return;
                            }

                            SdkLog.Info("{{name}}", "=== {{name}} 初始化完成 ===");

                            GameEvents.CardUsed += (pid, cardId, remain) =>
                                SdkLog.Info("{{name}}", $"玩家 {pid} 出牌 {Names.Card(cardId)} (剩 {remain} 张)");
                            GameEvents.StartAutoHook();
                        }
                    }
                }
                """;
            File.WriteAllText(Path.Combine(dir, "ModEntry.cs"), entry);

            // 3. AssemblyInfo.cs
            string asmInfo = $$"""
                using CesiumLoader.SDK.Manifests;

                [assembly: ModManifest("{{name}}", "1.0.0", "{{author}}", "{{desc}}",
                    Permissions = ModPermission.ReadGameState,
                    SdkVersion = "{{sdkVersion}}",
                    Platforms = ModPlatform.Windows | ModPlatform.Android)]
                """;
            File.WriteAllText(Path.Combine(dir, "AssemblyInfo.cs"), asmInfo);

            // 4. Sidecar JSON
            var sidecar = new ModSidecar
            {
                Id = name,
                Name = name,
                Version = "1.0.0",
                Author = author,
                Description = desc,
                Permissions = (int)ModPermission.ReadGameState,
                SdkVersion = sdkVersion,
                Platforms = new List<string> { "windows", "android" }
            };
            File.WriteAllText(Path.Combine(dir, name + ".json"), SidecarService.SerializeJson(sidecar));

            // 5. config.json
            string defaultCfg = """
                {
                  "enabled": true,
                  "_comments": {
                    "enabled": {
                      "zh-Hans": "总开关：开启后生效。"
                    }
                  }
                }
                """;
            File.WriteAllText(Path.Combine(dir, "config.json"), defaultCfg);

            // 6. .gitignore
            File.WriteAllText(Path.Combine(dir, ".gitignore"), "bin/\nobj/\nrefs/\n*.zip\n");

            // 7. README.md
            File.WriteAllText(Path.Combine(dir, "README.md"),
                $"# {name}\n\n{desc}\n\n## 构建与打包\n\n```powershell\n{cmdName} refs\n{cmdName} build\n{cmdName} package\n```\n");

            // 8. AGENTS.md (AI 编程助手约束)
            if (generateAgentRules)
            {
                string agentsMd = $$"""
                    # {{name}} 开发与 AI 协作约定

                    本模组运行于《吉星派对》Unity IL2CPP + HybridCLR 热更环境（`netstandard2.0`）。

                    ## 硬性约束（编译期由 CesiumLoader.Analyzers 拦截，CESIUM001–CESIUM007）
                    - **禁止使用被 HybridCLR AOT 裁剪的 BCL/IO 类型（`CESIUM001` / `CESIUM002`）**：禁止 `HttpClient`、`WebClient`、`UdpClient`、`ZipArchive`、`ZipFile`、`System.Reflection.Emit`、`System.Threading.Mutex`、`ConcurrentBag<T>`、`System.Timers.Timer`、`FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo`、`Assembly.ManifestModule`/`Location`/`CodeBase`/`GetExportedTypes`/`DefinedTypes`、两参 `Assembly.GetType`/`Type.GetType`、`ReflectionTypeLoadException.Types`、`AppDomain.CurrentDomain.BaseDirectory`、`AppContext.BaseDirectory`、`DateTimeOffset.To/FromUnixTime*`、`EventInfo.Add/RemoveEventHandler`、任意 `[DllImport]` / P/Invoke。
                    - **避免运行期受限 API（`CESIUM007`）**：禁止依赖托管 TLS 的 `ClientWebSocket`/`SslStream`/`WebRequest.Create`（游戏已裁剪 `UnityEngine.TLSModule`），避免 `Expression<T>.Compile()`、`Process.Start`、`Assembly.LoadFrom`/`LoadFile` 与移动端裁剪的 `(int)decimal`。
                    - **安全替代**：HTTPS 使用 `UnityEngine.Networking.UnityWebRequest`；文件读写使用单参数 `File.ReadAllText` / `File.WriteAllText` / `File.AppendAllText` / `File.ReadAllBytes`；本机回环通信使用原生 `System.Net.Sockets.Socket`；路径使用 `CesiumLoader.SDK.IO.Path`（`SdkPath`）；时间戳使用 `DateTime.UtcNow`。
                    - **RPC 回调协作（`CESIUM003` / `CESIUM006`）**：不要直接覆写 `GameEvents` 已接管的 20 个回调槽位；监听其他下行 `*S2CRPC` 槽位时使用 `RpcCallbackHub.Subscribe` / `Intercept`。
                    - **Unity ECall 隔离（`CESIUM004`）**：不要在含 `try/catch` 的同一方法里直接调用 `Time.*` / `Camera.*` / `Transform.*` / `GameObject.Find` 等 Unity ECall；改用 SDK 服务或拆到 `[MethodImpl(MethodImplOptions.NoInlining)]` 独立方法。
                    - **全量 API 兼容性与开发 Skill**：
                      - 模组开发 Skill：https://github.com/higashitaniyume/CesiumLoader/blob/master/skills/cesium-mod-dev/SKILL.md
                      - API 兼容性总览与全量可用/不可用清单：https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/API-Compatibility-Overview.md

                    ## 运行时稳定性、审核准则与发布市场
                    - **模组市场投稿发布**：https://forge.hiynet.com
                    - **完整开发与审核准则**：https://forge.hiynet.com/guidelines （仓库镜像：https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/MOD-REVIEW-CHECKLIST.md）
                    - **启动门与单例**：`ModBase.Run(...)` 保持默认启动上限（30000ms），不要传入极短超时绕过 `StartupGate`；访问延迟初始化的游戏单例（如 `SimpleSingletonProvider<T>`）前先检查 `.hasInstance`。
                    - **对象契约与资源释放**：复用/借用游戏对象池、UI 或组件时遵守原版释放契约（如特效池走 `ReleaseEffect()`）；所有模组自建的原生资源（`Material`/`Texture2D`/`DontDestroyOnLoad` 等）、独立 UI、协程与句柄须在替换、切场及 `ModBase.OnUnload()` 时显式清理；重试逻辑须设上限。
                    - **线程、性能与跨局**：`ModBase.OnUpdate()` 已在主线程运行，勿再冗余调用 `MainThread.Post`；优先用 `OnSceneLoaded`/`OnSceneUnloaded` 和 `GameEvents` 驱动状态与跨局重置，避免高频全树遍历与无缓存反射；真实时间计时一律用 `DateTime.UtcNow`。
                    - **权威数据与热重载**：使用权威 ID、`Slot` 与类型枚举而非脆弱的数组下标或文本匹配；`OnConfigChanged()` 应让配置改动即时生效（关闭开关时撤销已生效的 UI/效果）。
                    - **配置与元数据唯一真源**：
                      - 版本号与元信息写在 `AssemblyInfo.cs` 的 `[assembly: ModManifest(...)]`，构建时由 `{{cmdName}} sync` 自动同步到 `{{name}}.json`（若覆写 `ModBase.Version`/`Name`/`Description`，须与之一致）；
                      - 默认配置项与说明写在 `[ModConfigDefaults]` 方法中，**必须提供简体中文说明（`zh-Hans`）**，如 `ConfigDoc.Of("说明")`，其他语言（`zh-Hant`/`en`/`ja`）可选；
                      - 键位类配置项名称**必须以 `Key` 结尾**（否则 Toys 不会渲染按键捕获控件）。

                    ## 常用 CLI 命令
                    ```powershell
                    {{cmdName}} refs                # 拉取/刷新 SDK 与游戏热更引用
                    {{cmdName}} check               # 静态与配置一致性预检（支持 --json）
                    {{cmdName}} build --deploy      # 编译、同步 sidecar/config 并部署到游戏目录
                    {{cmdName}} package             # 打分发 zip（含 DLL/PDB/sidecar/config/资源）
                    {{cmdName}} logs --errors       # 读取最近一次启动会话的错误日志
                    {{cmdName}} shell status        # 非交互查询运行中的 CesiumLoader 状态
                    ```
                    """;
                File.WriteAllText(Path.Combine(dir, "AGENTS.md"), agentsMd);
            }

            // 9. GitHub Actions CI
            if (generateCi)
            {
                string wfDir = Path.Combine(dir, ".github", "workflows");
                Directory.CreateDirectory(wfDir);
                string wf = $$"""
                    name: Release

                    on:
                      push:
                        tags:
                          - "v*"
                      workflow_dispatch:

                    permissions:
                      contents: write

                    jobs:
                      build:
                        runs-on: windows-latest
                        steps:
                          - uses: actions/checkout@v4
                          - uses: actions/setup-dotnet@v4
                            with:
                              dotnet-version: '10.0.x'
                          - name: Install apcsm
                            run: dotnet tool install -g apcsm
                          - name: Fetch refs
                            run: apcsm refs
                          - name: Check and build
                            run: |
                              apcsm build -c Release
                              apcsm check
                          - name: Package
                            run: apcsm package --stable-alias -o dist
                          - uses: actions/upload-artifact@v4
                            with:
                              name: mod-package
                              path: dist/*.zip
                    """;
                File.WriteAllText(Path.Combine(wfDir, "release.yml"), wf);
            }

            Console.WriteLine($"已生成 mod 项目: {dir}");
            if (sdkDll != null)
            {
                Console.WriteLine("  SDK 已附带在 refs\\CesiumLoader.SDK.dll");
                Console.WriteLine(sdkDocs
                    ? "  SDK XML 文档已附带在 refs\\CesiumLoader.SDK.xml"
                    : "  ⚠ 未找到 CesiumLoader.SDK.xml");
            }
            else
            {
                Console.WriteLine("  ⚠ 未找到 CesiumLoader.SDK.dll，请运行 `" + cmdName + " refs` 拉取");
            }

            if (analyzerDll != null)
                Console.WriteLine("  Roslyn 分析器已附带在 refs\\CesiumLoader.Analyzers.dll (编译期拦截 HybridCLR 坑)");

            if (withGameRefs || !string.IsNullOrEmpty(refsSource))
            {
                int rc = RefsCommand.Execute(dir, refsSource, null, "auto", false, false);
                if (rc != 0) return rc;
            }

            Console.WriteLine($"  下一步: {cmdName} build " + dir);
            return 0;
        }
    }
}
