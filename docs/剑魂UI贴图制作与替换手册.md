# 剑魂 UI 贴图制作与替换手册

本文记录当前 **0.3.132 开发候选** 的实际源码和素材，不代表玩家已认可美术，也不代表正式安装包已包含这些改动。目标风格为华丽奇幻：深色底、金属雕纹、宝石和剑元素；文字、锁定状态、选择状态和操作区域必须保持清晰。

## 先看哪里

- 当前贴图目录：`ZenithReborn/Assets/UI/Decor/`；旧像素方案素材：`ZenithReborn/Assets/UI/Pixel/`。
- 装饰的加载与绘制：`ZenithReborn/SoulUIDecor.cs`；边框调用来自 `SoulUIStyle.cs`，按钮和选中导航来自 `SoulUIInformation.cs`，主攻剑位来自 `SoulUIArmoryScene.cs`。
- 绘制基元、三切片函数与采样规则：`ZenithReborn/SoulUIPixel.cs`。开关 `VfxIsolation.UIDecor` 和 `VfxIsolation.PixelUI` 当前默认打开。
- 素材加载失败时会缓存空值并跳过装饰；替换文件后需重新打包并重启测试客户端，不能只在运行中覆盖 PNG 就判断替换结果。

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

`DrawOrnateFrame` 当前只作用于宽至少 210、高至少 110 且背景 alpha 至少 180 的 `RoundedBox`；它可能覆盖多个信息页中的大面板，而不只是配阵页。角、边或宝石任一加载失败时，整个华丽边框跳过。窄屏仍需检查边框与标题、文字及裁剪边界的关系。

## 保留但当前不作为上述主体使用

- `Decor/OrnateTop.png`（22×20）和 `OrnateSide.png`（20×22）是 V2 镜像平铺纹理的原始裁片，保留以便重新制作；当前边框读取的是 `V2` 名称。
- `Decor/Crest.png`、`Decor/Corner.png` 为旧装饰，当前 `DrawHeader` 读取 `SoulCrestV2`，不绘制旧角饰。
- `Pixel/Header.png` 仍由浮窗标题路径读取；`Pixel/Panel.png`、`Footer.png`、`Emblem.png` 和 `Backdrop.png` 保留接口与文件，当前生产绘制路径没有使用它们作为实际面板或列表底图。不要仅看属性定义就认为已启用。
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

本轮只改进面板边条的循环接缝和末段裁切，保留原有面板内容与交互。按钮、剑位、背景和整体风格仍是候选；后续可逐项替换，避免一次把完整生图压到界面上。边框素材的雕纹重复、镜像对称感、角与边的衔接以及不同分辨率的实际观感仍需在截图中逐项检查。
