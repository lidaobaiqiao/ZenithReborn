# 剑魂 UI 贴图制作与替换手册

本文记录当前 **0.3.132 开发候选** 的实际源码和素材，不代表玩家已认可美术。

目标：**让生图贴图成为界面主体**，而不是叠加的淡装饰。深色底、粗颗粒像素硬边、有限色板，金属角饰与宝石作为点缀；文字、锁定状态、选择状态和操作区域必须保持清晰。2026-11-09 起按此方向重做，此前「只加一圈细金边 / 透明度压到 0.035」的做法已被否决。

主体化三条事实：`SoulUIStyle.RoundedBox` 对大面板用 `Pixel/Panel.png` 经 `NinePatchScaled` 九宫格铺满（源切角 8px 放大到屏幕 24px，形成粗颗粒硬像素）；面板内芯与整页底层用 `Pixel/Backdrop.png` 经 `TileFill` 平铺；`SoulUIDecor` 的剑徽、按钮、槽位、边框与页脚横条已提亮到可见强度。中文仍是原版动态字体，没有点阵化。

## 先看哪里

- 当前贴图目录：`ZenithReborn/Assets/UI/Decor/`；旧像素方案素材：`ZenithReborn/Assets/UI/Pixel/`。
- 装饰的加载与绘制：`ZenithReborn/SoulUIDecor.cs`；边框调用来自 `SoulUIStyle.cs`，按钮和选中导航来自 `SoulUIInformation.cs`，主攻剑位来自 `SoulUIArmoryScene.cs`。
- 绘制基元、三切片函数与采样规则：`ZenithReborn/SoulUIPixel.cs`。开关 `VfxIsolation.UIDecor` 和 `VfxIsolation.PixelUI` 当前默认打开。
- 素材加载失败时会缓存空值并跳过装饰；替换文件后需重新打包并重启测试客户端，不能只在运行中覆盖 PNG 就判断替换结果。

## 统一风格规格（2026-11-09 起，本手册为单一真源）

本次对全部 UI 贴图（`Decor/` 装饰元件与 `Pixel/` 面板织纹）做统一风格重制，并在 `ZenithReborn/Assets/UI/Pixel/` 新增 10 张共享元件贴图。所有 UI 贴图必须同时满足：

- **16 色调色板**（RGB，不允许第 17 色）：`VOID 8,13,20`；`NAVY0 11,17,26`；`NAVY1 20,32,51`；`NAVY2 30,49,71`；`STEEL 59,85,115`；`SLATE 106,134,163`；`GOLD0 92,74,44`；`GOLD1 143,116,64`；`GOLD2 206,187,143`；`GOLD3 240,223,174`；`CYAN0 28,95,116`；`CYAN1 49,150,173`；`CYAN2 116,224,244`；`CYAN3 182,244,255`；`WHITE 242,240,230`；`RED 217,95,95`。
- **2×2 硬像素网格**：以 2×2 美术像素为最小绘制单位，硬边对齐。
- **二值 alpha**：像素要么全不透明、要么全透明，无半透明过渡。**豁免（team-lead 裁决）**：`Glow.png` / `Veil.png` 是乘色遮罩（`RGB==A` 灰度台阶语义），不受「16 色调色板 / 二值 alpha」约束——灰度值同时写入 RGB 与 Alpha，靠档位形成硬台阶；若强行压成 16 色 + 二值硬边会退化成实心板。T5 / 复核口径请勿把这两张的非二值灰度台阶判为缺陷。
- **1 美术像素 VOID 描边**：向形状**外扩**（膨胀）1 美术像素，新增像素设为 `VOID`（alpha 255）；**不替换形状最外圈原有的颜色**（不是把最外圈改画成 VOID）。
- **无抗锯齿、无渐变**：不使用平滑/插值色，放大保持硬边。

生成脚本位于仓库外 `C:/Users/15537/Documents/Codex/LocalPixelAI/workflows/ui_style_pass.py`（现有 19 张贴图风格统一）与 `ui_pixel_kit.py`（新元件套件生成）。**重制前后对比图以 `before_after.png`（19 行：左原图 / 右新图 + 文件名）为准**，配套 `stats.txt` 与 `原始备份/`（Decor 14 + Pixel 5 原图），均在两脚本 `OUT` / `OUT_PREVIEW` 常量指向的 `.../outputs/UI贴图统一/` 交付目录（当前完整路径 `C:/Users/15537/Documents/Codex/2026-11-07/referenced-chatgpt-conversation-this-is-an-2/outputs/UI贴图统一/`，以脚本常量为准）。同目录另有 `00_改造前_贴图联系表.png` / `01_统一后_贴图联系表.png` / `02_新套件放大检查.png` 三张中文命名联系表，以及 `kit_preview.png`（10 张新套件联系表：前 9 张 3×3 + 底部整行 `Ring.png` 大格），均由其他 agent 产出、用于肉眼验收，不是本手册所指的 `before_after.png` 对比图。脚本与对比图均不随模组打包，用于批量重制；下方「用本地工作流替换」的 ComfyUI 流程用于单件生图候选，两者用途不同。

## 正在使用的素材

尺寸是文件的实际像素尺寸，不是屏幕显示尺寸。所有图片均为 PNG；透明区域以 PNG 的 alpha 为准。

| 文件 | 当前尺寸 | 用途和替换约束 |
|---|---:|---|
| `Decor/OrnateCorner.png` | 30×30 | 左上角原图，另外三角通过水平和／或垂直镜像得到。内容应允许镜像；绘制尺寸为 18×18。 |
| `Decor/OrnateTopV2.png` | 44×20 | 面板上下水平边；竖直翻转用于下边。按约 20×10 屏幕像素重复，末段裁切源图。左右端必须可衔接。 |
| `Decor/OrnateSideV2.png` | 20×44 | 面板左右竖直边；水平翻转用于右边。按约 10×20 屏幕像素重复，末段裁切源图。上下端必须可衔接。 |
| `Decor/OrnateJewel.png` | 48×28 | 大面板上边中心宝石，屏幕上绘制 48×22，顶部会伸出面板 5 像素。主体以外应透明；不得放入不可镜像的文字。 |
| `Decor/OrnateAction.png` | 144×40 | 宽至少 210、高至少 30 的动作按钮及符合条件的选中导航；水平三切片，源图左右各 12 像素保留，中间横向拉伸。中间只能放适合拉伸的底板，不能放字、宝石或不可拉伸的纹样。图片目前不透明。 |
| `Decor/OrnateSlot.png` | 64×64 | 前 10 个主攻剑位的底座，整图缩放到剑位矩形；武器图标、锁和编号另外绘制。底座中心要留出清晰空间，外围透明；选中、普通和锁定主要靠绘制亮度区别。 |
| `Decor/SoulCrestV2.png` | 96×96 | 宽屏信息页标题的剑徽，整图绘制到 32×32；主体外透明。配阵主页使用自己的标题，不调用这一处。 |
| `Decor/Divider.png` | 384×119 | 页脚或魂域分隔处的低透明度横纹，整图横向拉伸到目标宽度、高度 6 像素。若换成复杂图案，检查被压扁后的效果。 |
| `Decor/Constellation.png` | 256×256 | 非配阵页面的低透明度背景纹，透明底。不能影响文字对比度。 |
| `Decor/Blade.png` | 448×473 | 配阵页极淡的背景剑形水印，透明底。不得挡住剑位。 |
| `Pixel/Frame.png` | 48×48 | 九宫格通用方框，替代中小面板 `SteppedBox` 逐行矩形；四角与四边切片固定、中心拉伸，中心区域透明不遮内容。 |
| `Pixel/Plate.png` | 32×32 | 无缝深底纹理，经 `TileFill` 平铺替代大块 `Box` 纯色填充；四边必须无缝衔接。 |
| `Pixel/Rule.png` | 16×4 | 水平细线，横向拉伸替代长 `Line` / `Border` 细线；拉伸方向不得出现接缝或变形。 |
| `Pixel/Glow.png` | 64×64 | 灰度径向硬台阶光晕，`RGB=A`（灰度同时写入 RGB 与 Alpha），替代运行时 `SetData` 生成；整图缩放绘制。**豁免 16 色/二值 alpha**（乘色遮罩，见「统一风格规格」）。 |
| `Pixel/Veil.png` | 128×128 | 灰度圆形遮罩，`RGB=A`，替代 `EnsureVeil` 的 `SetData`；整图缩放绘制。**豁免 16 色/二值 alpha**（乘色遮罩，见「统一风格规格」）。 |
| `Pixel/Shard.png` | 36×52 | 碎晶图标，替代运行时多边形填充；主体外透明。 |
| `Pixel/Glyphs.png` | 96×96 | 4×4 图标图集，每格 24×24，格顺序按 `SoulGlyph` 枚举；替代 `Glyph` 矢量绘制，格间不留缝。中性 `WHITE` 剪影 + `VOID` 描边，颜色完全由调用点 tint 决定——图集自带青/金双色时，乘香槟金或紫色 tint 后主线会偏绿发脏，故统一为中性剪影。 |
| `Pixel/Progress.png` | 32×16 | 九宫格状态条 / 进度条；左右端固定、中段横向拉伸，按填充比例裁中段。 |
| `Pixel/Tab.png` | 64×24 | 页签底板，替代选中下划线 / 页签底；按页签宽度横向缩放。 |
| `Pixel/Ring.png` | 256×256 | 透明环带，替代整圆 `Arc` 分段折线；整图按角度旋转 / 缩放绘制，环外全透明。 |

`DrawOrnateFrame` 当前只作用于宽至少 210、高至少 110 且背景 alpha 至少 180 的 `RoundedBox`；它可能覆盖多个信息页中的大面板，而不只是配阵页。角、边或宝石任一加载失败时，整个华丽边框跳过。窄屏仍需检查边框与标题、文字及裁剪边界的关系。

## 保留但当前不作为上述主体使用

- `Decor/OrnateTop.png`（22×20）和 `OrnateSide.png`（20×22）是 V2 镜像平铺纹理的原始裁片，保留以便重新制作；当前边框读取的是 `V2` 名称。
- `Decor/Crest.png`、`Decor/Corner.png` 为旧装饰，当前 `DrawHeader` 读取 `SoulCrestV2`，不绘制旧角饰。
- **上述「未使用」状态已于 2026-11-09 改变，并在统一风格重制后进一步扩充**：`Pixel/Panel.png`（大面板九宫格铺满）、`Pixel/Backdrop.png`（内芯与整页平铺）、`Pixel/Footer.png`（页脚）、`Pixel/Header.png`（浮窗标题）均按统一风格规格重制并保留原职责；`Pixel/` 另新增 `Frame`/`Plate`/`Rule`/`Glow`/`Veil`/`Shard`/`Glyphs`/`Progress`/`Tab`/`Ring` 十张共享元件，全部进入生产绘制路径（详见上表）。**只有 `Pixel/Emblem.png` 仍是未启用的剑徽候选**（标题栏实际读取 `Decor/SoulCrestV2.png`）。
- 在本机生成目录中，`codex-takeover/v4-panel_00001_.png` 是当前金属边框裁片的来源；`v6-button_00001_.png` 和 `v6-slot_00001_.png` 分别是按钮、剑位候选来源。它们是外部工作流输出，不随模组打包。之前的 `v4-ring`、`v5-ring` 剑阵圆环方案因杂乱或结构错误未启用。

## 用本地工作流替换

1. 先备份要改的 PNG 和相关源码；为每一组新图使用新的输出名。当前旧版备份在 `artifacts/ui-takeover-20261108-original/`，其中不包含之后新增的所有候选素材。
2. 使用 `C:/Users/15537/Documents/Codex/LocalPixelAI/start.bat` 启动本机 ComfyUI，使用其 `workflows/zenith_api.json` 或图形工作流生成素材。更改提示词、种子、LoRA 强度时保留参数和原图；一次先检查一件素材，不直接批量覆盖工程文件。
3. 检查主体是否完整、透明抠图是否误删亮色，以及实际目标大小下的像素轮廓。白底抠图只能作为草稿，不能假定自动结果可靠；应保留原图、处理结果和预览。
4. 制作边条时可使用以下命令；脚本对水平图做左右镜像拼接、竖直图做上下镜像拼接，保留原 alpha，另输出四次平铺预览。**边界像素一致不等于雕纹自然**，仍需观察预览与游戏截图。输出到新目录，确认后再替换工程文件。

   ```powershell
   & 'C:/Users/15537/Documents/Codex/LocalPixelAI/postprocess-venv/Scripts/python.exe' tools/ui_texture_tiles.py --horizontal ZenithReborn/Assets/UI/Decor/OrnateTop.png --vertical ZenithReborn/Assets/UI/Decor/OrnateSide.png --outdir artifacts/ui-texture-tiles-v2
   ```

5. 按上表检查切片宽度、比例和透明区域。改尺寸会影响采样细节；更改三切片宽度、屏幕尺寸或命中区须同步改代码并验证，不能只替换素材后假定兼容。加载器会缓存贴图：重新构建包、重新启动隔离客户端再看。
6. 原生编译生产模组和检查模组，做隔离 UI 检查并检查实际 GPU 截图。至少核对宽屏配阵、填充剑库、选中与锁定剑位、信息页、窄屏、按钮启用／禁用和文字截断。`checks/run_information_ui_render.ps1` 会在其自行启动的测试进程未正常退出时强制结束该进程；项目硬规则禁止强杀游戏，执行前应改用不强杀的隔离启动方式，不得影响玩家正在运行的游戏。
7. 运行 `python checks/build_file_index.py`、`python checks/map_freshness.py` 和 `python checks/map_audit.py`；新增、删除或更名素材要同步更新索引。记录所测包哈希、截图路径、失败项和是否已安装；截图或脚本通过不等于自然操作、多人或用户美术验收。

## 本轮范围与后续

本轮把贴图从「细边装饰」升级为「界面主体」，保留全部面板内容与交互几何：`RoundedBox` 大面板走 `Panel` 九宫格铺满 + `Backdrop` 内芯平铺，`DrawPageSurface` 铺整页织纹，`SoulUIDecor` 提亮剑徽/按钮/槽位/边框并接入页脚横条。此前「只改进边条接缝」的范围已结束。2026-11-09 起进一步按「统一风格规格」重制全部 UI 贴图并新增 10 张共享元件。

已知边界，后续若要继续打磨：`Constellation.png` 与 `SoulCrestV2.png` 不透明占比只有约 0.01 / 0.05，素材本身近乎全透明，提亮代码透明度也补不回来，需要重做这两张 png；`Footer.png`、`OrnateAction.png`、`OrnateSlot.png` 全不透明，压到 16px 高或提亮后可能形成实心色带、压低白字对比，需在窄屏与不同分辨率下逐项看截图；`DrawOrnateFrame` 在旧浮窗信息页可能与 `Panel` 九宫格边框叠成双层。中文点阵化仍不可行（无字体资源、布局耦合 `MeasureString`）。

**统一风格覆盖边界（明确不纳入）**：`ZenithReborn/Assets/UI/BossPortraits/` 是原版 Boss 立绘，刻意不纳入本次 UI 风格统一，保持原图；中文仍是原版动态字体，未点阵化；`VfxLibrary/` 与战斗特效（飞剑拖尾、星芒、滤镜等）仍未像素化，属于下一阶段范围。
