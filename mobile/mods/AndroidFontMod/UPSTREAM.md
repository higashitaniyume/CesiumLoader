# CesiumLoader FontMod

本分叉基于 CesiumLoader FontMod 1.1.0，来源提交为
[`2fc16f67cde03eb302f7a8ddbca0069700395e85`](https://github.com/higashitaniyume/CesiumLoader/tree/2fc16f67cde03eb302f7a8ddbca0069700395e85/mods/FontMod)。
安卓版独立发布到市场，模组 ID 为 `AndroidFontMod`（程序集 `AndroidFontMod.dll`），与 Windows 内置的 `FontMod` 互不覆盖；C# 命名空间保留 `FontMod`，方便与上游同步。许可证为 AGPL-3.0。

| 上游文件 | 安卓分叉改动 |
| --- | --- |
| `AssemblyInfo.cs`、`AndroidFontMod.json`（原 `FontMod.json`） | 设置安卓平台、显示名和版本，保留 SDK 最低版本与权限。 |
| `config.json`、`FontSettings.cs` | 加入安卓默认值、主题与 TTC 设置，兼容 Windows 默认回退串，同时比较运行时主题和回退链。 |
| `FontConfigDocs.cs` | 更新配置描述，加入主题跟随、TTC 和系统回退说明。 |
| `ModEntry.cs` | 订阅 SDK 配置变更事件，在游戏线程解析及检查主题，应用后回填状态。跳过 Windows 字体导出和后台预加载。 |
| `FontFileResolver.cs` | 支持路径的 `#编号` 和默认字面，使用安卓可用的接口读取和写入字库索引。 |
| `FontReplacement.cs` | 将运行时字库及回退链传给上游渲染管线，提供应用和缓存状态。旧字体列表写入沿用安卓原子写入接口。 |
| `DynamicBridgeTmpFont.cs` | 在旧版 FairyGUI 文本准备阶段按需补充新出现的字形。 |
| `TmpFontFactory.cs` | 探测路径型 TMP 创建方法，支持 TTC 抽面、同图集补字、动态回退字库和原游戏字体回退。 |
| `AndroidFontMod.csproj`（原 `FontMod.csproj`）、`README.md` | 使用安卓仓库的构建配置和发行版 SDK。说明安卓版安装、配置及兼容性。 |

`AndroidThemeFont.cs`、`AndroidFontsXml.cs`、`FontPathSpec.cs`、`AndroidFontJava.cs`、`AndroidFontCache.cs`、`AndroidTmpFont.cs` 和 `TtcFace.cs` 承载安卓新增逻辑。
