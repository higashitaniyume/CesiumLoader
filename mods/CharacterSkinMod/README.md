# 角色皮肤（CharacterSkinMod）

按角色把官方皮肤替换成自定义图片、动画与文案，支持多套方案分别启用。

## 功能

- **皮肤方案**：一个方案可以包含多条规则，每条规则绑定「角色 + 目标皮肤」（目标皮肤为 0 表示该角色所有皮肤），并指向一个自定义资源包。
- **可替换内容**：立绘、头像、角色卡、战斗内小人（`Idle` / `Walk` / `Fight-*` 等动作的逐帧序列）、角色名/昵称/简介/台词，以及技能与卡牌的文案。
- **官方动画沿用**：资源包里没给的帧会保留游戏原版帧，只需要替换想改的部分；帧的锚点与像素密度默认沿用原帧（`UseOriginalSpriteLayout`），也可以在 `Layout` 里统一覆盖。
- **自定义文案**：`Texts` 里的文本会同时写入简中、繁中、英文、日文、韩文五个语言槽；没给的槽位保留官方文案。

## 配置

`config.json` 位于模组目录（启用时为 `mods/CharacterSkinMod/config.json`，停用后在 `disabled_mods/CharacterSkinMod/config.json`）：

| 字段 | 说明 |
| --- | --- |
| `Enabled` | 总开关：关闭后不加载任何角色皮肤 |
| `ActiveSchemeId` | 当前启用的方案 ID，对应 `AstralParty_ModLoader/character-skin-schemes/<ID>/character-scheme.json` |
| `ActivePackages` | 旧版皮肤包列表；设置 `ActiveSchemeId` 后不再使用 |

**改完配置需要重启游戏**：方案只在模组初始化时读取一次，不会热重载。

## 目录布局

```
AstralParty_ModLoader/
  character-skin-schemes/<方案 ID>/character-scheme.json   方案：规则列表
  character-skins/<皮肤包 ID>/character-skin.json          皮肤包：图片、动画、文案清单
  character-skins/<皮肤包 ID>/images/…                     图片
  character-skins/<皮肤包 ID>/animations/…                 逐帧动画
```

方案里每条规则通过 `CustomPackageId` 指向 `character-skins/` 下的目录；规则中的 `HeroId` 必须与皮肤包清单里的 `HeroId` 一致。

## 制作皮肤包

在 Toys 的「自定义 → 角色皮肤」里选择角色、导入图片或动画并保存方案即可，方案与皮肤包会自动写入上面的两个目录。手工编辑时注意：

- 资源路径必须位于皮肤包目录内，不允许绝对路径、盘符与 `..`。
- 动画帧率与循环方式写在 `character-skin.json` 的 `Animations` 里，`Fps` 默认 30。

## 已知限制

- 同一个角色、同一个目标皮肤只能有一条规则；多条规则命中同一份共享资源（角色名、地图立绘、角色卡）时方案校验会拒绝冲突，需要把相关规则放进同一个方案并指向同一份资源。
- `Media`（自定义语音/视频/特效）尚未接入，配置了也保留原版资源。
- 只替换本地显示，不影响其他玩家看到的形象。
