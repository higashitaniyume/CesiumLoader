# 多语言支持（LanguageUnlockMod）

国服（PC / 安卓国服）与安卓日服可以在 **设置 → 屏幕 → 语言** 中选择简体中文、English、日本語或繁體中文。确认后游戏重新登录，并保存选择。首次安装默认保留原生语言，国服为简中，安卓日服为日文。Steam 国际服已有语言选择功能，模组不接管。

## 配置

文件位于 `mods/LanguageUnlockMod/config.json`。升级时保留已有配置。手动指定非原生语言后，下次启动会在配置表就绪后重新登录一次。

| 键 | 默认值 | 作用 |
| --- | --- | --- |
| `enabled` | `true` | 设为 `false` 恢复原生语言并停止接管下拉框，保留已选语言。 |
| `language` | `"auto"` | `auto` 或空值跟随客户端。也可指定 `zh` 简中、`en` 英文、`ja` 日文、`tc` 繁中。 |

角色语音仍由「设置 → 音量 → 角色语音」控制。

## 数据与回退

- 非原生语言的按钮和菜单由 `data/{zh,en,ja,tc}.xml` 提供。切回原生语言后，游戏恢复加载自己的 FairyGUI 文案。
- 切换时每张 STR 表最多抽取 16 行。目标列非空率超过 50% 时保留游戏正文。安卓日服 3.3.0 自带四语正文，切简中无需 `zh.pack`。
- 目标列不足时使用 `data/{en,ja,tc}.pack`，包内缺失的 ID 回退到客户端原生列。缺少必需的 XML 或正文包时保持当前语言，并记录错误。
- 切换前预检 TMP 字体。不可用的字体、横幅和商店推荐图优先回退到客户端原生素材，保留目录中已有的其他语言图片。

## 生成数据

使用安装了 UnityPy 的 Python。默认扫描 Steam 国际服目录 `8vJXnINT`。如果国际服缓存没有简中文案，可通过 `--zh-bundle` 指定包含 `Simplified Chinese` 的国服 Addressables 文件。以下命令从 CesiumLoader 根目录执行。

```powershell
python mods\LanguageUnlockMod\tools\build-language-data.py --zh-bundle D:\extract\CN\__data
```

仅更新简中 XML 时追加 `--zh-only`。也可同时传入 `--configs` 和 `--xml-dir` 读取已解包的 STR 表与 XML。生成工具去除 UTF-8 BOM，不修改客户端文件。
