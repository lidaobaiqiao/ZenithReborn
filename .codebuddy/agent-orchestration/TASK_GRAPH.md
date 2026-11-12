# 任务图

本轮：完整版本持续开发，按 docs/完整版本开发路线.md 的 C01–C12 推进；docs/后续开发清单.md 仅为工程子清单。0.3.134 飞刃印记/高阶/实际联机与91项图鉴已实现，8854项、生产UI GPU和实际专服双客户端已通过并以同包备份安装。0.3.135主攻来源与跨族命中已完成：8873项及真实混编双客户端通过并安装。136肉前十六剑与流量误踢修复已安装（8961项+真实双客户端）；137旅程/六章已安装（9055项+生产UI与独立复核），138规格纠偏、共享专属与免疫实战修复已安装（9245项及真实双客户端）；139出生合同继续。总目标保持进行中。

状态枚举：`pending/ready/running/blocked/review/completed/failed`
类型：`modify`（owns 非空）/ `readonly`（owns 为空）

## 任务

（集成成功后清空。新任务开工时按四类依赖重新建图。）

## 下一阶段候选（未开工，仅登记，不代表已实装）

- 特效像素化第一阶段草案：新增独立开关 `VfxIsolation.PixelVfx`（不进 `Branches`/`Details`/`Parts`/`GlassParts`，避免破坏 61 项与默认全开断言）+ 新建特效像素规则层，把飞剑拖尾、剑影、星芒、碎光、飞刃光环等程序化绘制纳入与 UI 同一套 16 色板 / 整数对齐 / 点采样。
- 已知硬约束：不改 `.fx/.fxc/.fxh`（`check_vfx_ownership.py` 对 `build-manifest.json` 逐项校验哈希）；不新增 Mod 类型；服务端夹具不加载图形资产。
- 该草案在 2026-11-09 只完成只读盘点（总闸结构、绘制方式分类、贴图资产、改造分组、风险），未派实现、未改任何源码。

## 上一轮结论（供回退与验收参考）

- `55907bd`：29 张 UI 贴图统一 16 色板 + 2×2 硬像素 + 二值 alpha + VOID 描边；10 张新元件贴图；程序生成绘制改贴图驱动。风格规格唯一真源 `docs/剑魂UI贴图制作与替换手册.md`，生成脚本在仓库外 `LocalPixelAI/workflows/ui_style_pass.py` 与 `ui_pixel_kit.py`。
- 本轮（飞刃动效）：`FlyingBladeVisuals.cs` 增加掷出甩刃姿态、周期快慢旋转、刃尖短弧、方向尾流、命中快扩散与短闪、收回转向过渡，剑体基础绘制缩放 0.8→1.05；只改绘制姿态与特效，实际飞行、自旋 45 帧、射程、伤害、免疫与蓄刃规则不变。新增 `FlyingBladeRenderCheck`：`ZENITH_FLYING_BLADE_GPU` 指定目录，菜单中用生产绘制函数回放两把剑／明暗背景的 45 张固定输入帧。
- 验证：编译通过；飞刃行为夹具 30 项、全量 8568 项通过；GPU 回放记录包哈希 `6d85fce8…` 与本轮原生包相同。属 GPU 隔离回放，不等于自然操作、美术认可或真实多人。
- 边界（未变）：中文动态字体未点阵化；`BossPortraits/` 原版立绘不动；VFX 像素化未开工；自然操作/多人/性能未专项验证。

## 当前Codex运行时任务

138已完成集成/独立复核/9245项与真实双客户端，同包备份安装；其任务图已清理，细节保留在138版本记录。宿主无WorkBuddy TaskCreate，以下用collaboration agent_id映射。

| ID | 类型 | 交付物 | 前置 | 写集合 | 读取冻结 | 状态 | 运行时 |
|---|---|---|---|---|---|---|---|
| T139C | readonly | 出生诅咒与穿界差距定位 | 无 | 空 | git show2a1a3ff | completed | /root/review_138_contract |
| T139B | modify-candidate | FlyingBladeBirth候选与首包接入说明 | T139C | artifacts/139-birth-candidate/ | git show2a1a3ff | completed（未集成未运行） | /root/journey_review_137 |
| T139F | modify-candidate | 出生合同实际引擎夹具候选 | T139B | artifacts/139-birth-fixture/ | artifacts/139-birth-input九生产源码与候选 | running | /root/weapon_coverage_138 |
| T139I | root | 139出生/穿界/服务端门禁集成与验证发布 | T139B、T139F | 当前生产源码/地图/检查/记录；构建/游戏/安装唯一所有者 | 当前139待开工 | ready | root |

子代理不操作共享构建、游戏、安装或正式存档。候选不直接写生产。总目标按完整C01–C12保持活动。
