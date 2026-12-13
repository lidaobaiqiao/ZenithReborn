# 剑宿字形来源

四套图集都是从下列上游字体重新烘焙的位图与度量。对应的 SIL Open Font License 1.1 随图集保留，完整原始字体不进入模组包。

| 图集 | 上游字体与版本 | 烘焙参数 | 许可文件 |
|---|---|---|---|
| `InkTitle` | [思源宋体 CN Heavy 2.003](https://github.com/adobe-fonts/source-han-serif/releases/tag/2.003R)，© 2017–2024 Adobe，保留字体名 Source | 72 px | [SourceHanSerif-OFL.txt](SourceHanSerif-OFL.txt) |
| `InkBody` | [Noto Serif SC 2.003-H1](https://github.com/notofonts/noto-cjk/blob/985fa52c81c1d6692ccdd82bc3656e8fb932fd89/google-fonts/NotoSerifSC%5Bwght%5D.ttf)，© 2017–2024 Adobe | 38 px，字重 500 | [NotoSerifSC-OFL.txt](NotoSerifSC-OFL.txt) |
| `InkKai` | [霞鹜文楷 Regular 1.521](https://github.com/lxgw/LxgwWenKai/releases/tag/v1.521)，© 2021–2025 LXGW，© 2020 The Klee Project Authors | 38 px | [LXGWWenKai-OFL.txt](LXGWWenKai-OFL.txt) |
| `RealmTitle` | 同 `InkBody` 的 Noto Serif SC | 72 px，字重 500；仅收录 21 境题名，独立图集 | [NotoSerifSC-OFL.txt](NotoSerifSC-OFL.txt) |

## 重新烘焙

把原始字体下载到本地开发目录。需要 Node.js 和 `fontkit@3.0.0`：不设 `FONTKIT_DIR` 时从系统临时目录下的 `zr-fontkit` 加载，也可以用 `FONTKIT_DIR` 指向装了它的目录。生成字集还要读本机 tModLoader 里的简体中文名（物品、NPC），安装目录取环境变量 `ZENITH_TML_ROOT`、仓库根 `local.props` 的 `TmlRoot`、默认安装位置三者中先找到的一个。以下文件名与下载源对应，校验值为 SHA-256。

| 文件名 | SHA-256 |
|---|---|
| [SourceHanSerifCN-Heavy.otf](https://raw.githubusercontent.com/adobe-fonts/source-han-serif/2.003R/SubsetOTF/CN/SourceHanSerifCN-Heavy.otf) | `053e911fdb1a55d4d8512a1f11203f1fb9a7291e34bc260474b8c80358c69fa6` |
| [NotoSerifSC-VF.ttf](https://raw.githubusercontent.com/notofonts/noto-cjk/985fa52c81c1d6692ccdd82bc3656e8fb932fd89/google-fonts/NotoSerifSC%5Bwght%5D.ttf) | `050080d9255a86808f2945bffac582b31ef32bc36411ce29563b4961670c66f9` |
| [LXGWWenKai-Regular.ttf](https://github.com/lxgw/LxgwWenKai/releases/download/v1.521/LXGWWenKai-Regular.ttf) | `b64b7add297672bf04c54ce229678ddf09b4f9671cb1ece1f24c868f4226edd0` |

```powershell
python checks/build_ink_charset.py
node checks/build_ink_font_atlas.js artifacts/jiansu-font-sources/SourceHanSerifCN-Heavy.otf InkTitle 72 artifacts/InkTitle-charset.txt
node checks/build_ink_font_atlas.js artifacts/jiansu-font-sources/NotoSerifSC-VF.ttf InkBody 38 artifacts/InkBody-charset.txt 500
node checks/build_ink_font_atlas.js artifacts/jiansu-font-sources/LXGWWenKai-Regular.ttf InkKai 38 artifacts/InkKai-charset.txt
node checks/build_ink_font_atlas.js artifacts/jiansu-font-sources/NotoSerifSC-VF.ttf RealmTitle 72 artifacts/RealmTitle-charset.txt 500
python checks/build_ink_charset.py --check
```

全量检查会重新收集字集，并校验已烘焙的字形、四张图集尺寸和合计 24 MiB 预算（按 RGBA 解压尺寸）。各图集收录的范围：

- `InkBody`、`InkKai`：整个模组源码里的字符串字面量、本地化文件、游戏自带的简体中文名（物品名、NPC 名），以及上面列出的固定字样。
- `InkTitle`：图鉴里本模组物品的名字、各页印章与预览标题、游戏物品名。剑籍标题行和剑名印章画的是游戏里的物品名（`Item.Name`），它不带词缀，所以词缀不收。
- `RealmTitle`：只有 21 个境名。

图集外的字符（例如其它模组的物品名）逐字退回游戏字体，并记入 `SoulUI.jMissingGlyphs`；三页实机探针（`run_jiansu_world_render.ps1 -Books`）走完页面后要求这份记录是空的，本模组自己的文字缺字会直接报失败。

## 只写日志的文字

字集只收界面上会显示的文字。只写进日志、或只供检查工具读取的状态文字不上屏，在字面量所在行的行尾写注释 `// 诊断文字不上屏`，采集时会跳过这一行里的字面量，每次运行也会把跳过的文字打印出来备查。一行只放一条不上屏的字面量；界面上要显示的文字不能这样标，缺字时应当重新烘焙图集。图集预算和烘焙参数不因日志文字变化。
