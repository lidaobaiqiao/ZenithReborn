# 剑宿字形来源

三套图集都是从下列上游字体重新烘焙的位图与度量。对应的 SIL Open Font License 1.1 随图集保留，完整原始字体不进入模组包。

| 图集 | 上游字体与版本 | 烘焙参数 | 许可文件 |
|---|---|---|---|
| `InkTitle` | [思源宋体 CN Heavy 2.003](https://github.com/adobe-fonts/source-han-serif/releases/tag/2.003R)，© 2017–2024 Adobe，保留字体名 Source | 72 px | [SourceHanSerif-OFL.txt](SourceHanSerif-OFL.txt) |
| `InkBody` | [Noto Serif SC 2.003-H1](https://github.com/notofonts/noto-cjk/blob/985fa52c81c1d6692ccdd82bc3656e8fb932fd89/google-fonts/NotoSerifSC%5Bwght%5D.ttf)，© 2017–2024 Adobe | 38 px，字重 500 | [NotoSerifSC-OFL.txt](NotoSerifSC-OFL.txt) |
| `InkKai` | [霞鹜文楷 Regular 1.521](https://github.com/lxgw/LxgwWenKai/releases/tag/v1.521)，© 2021–2025 LXGW，© 2020 The Klee Project Authors | 38 px | [LXGWWenKai-OFL.txt](LXGWWenKai-OFL.txt) |

## 重新烘焙

把原始字体下载到本地开发目录。需要 Node.js 和 `fontkit@3.0.0`，通过 `FONTKIT_DIR` 指向安装了它的目录。以下文件名与下载源对应，校验值为 SHA-256。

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
python checks/build_ink_charset.py --check
```

全量检查会重新收集图鉴名称、剑宿文案和所用界面说明，并校验已烘焙的字形、图集尺寸和 16 MiB 预算。运行时新出现的模组物品名称，按接入页面的字体覆盖范围处理。

## 只写日志的文字

字集只收界面上会显示的文字。只写进日志、或只供检查工具读取的状态文字不上屏，在字面量所在行的行尾写注释 `// 诊断文字不上屏`，采集时会跳过这一行里的字面量，每次运行也会把跳过的文字打印出来备查。一行只放一条不上屏的字面量；界面上要显示的文字不能这样标，缺字时应当重新烘焙图集。图集预算和烘焙参数不因日志文字变化。
