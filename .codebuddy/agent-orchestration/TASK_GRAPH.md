# 任务图

2026-11-16：145 永夜护弧、主线剑九场景与飞刃／剑灵生命周期已集成，生产包 `dc12c626…` 经同包 10963 项回归、图鉴GPU和真实三端验证后备份安装；旧包备份 `artifacts/backups/20261116-215245`。伪造来源负例未验证，实体剑联机、自然游玩、音效听感和完整 C01–C12 继续。下一阶段先定位肉前飞刃逐剑内容，不将局部交付作为整体完成。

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

142已集成并正式备份安装：349本批/9987全量，96合同/45旧飞刃/107UI+6短斩生产GPU、五场景真实专服双客户端同包通过；17种基于真实正例的反例拒绝，源码/141归档167项对账。SHA256 5a1d1c99…，备份20261114-165240。三次失败原始回执保留，修复抖动门、原生共享reader边界、首次接触位置先同步、退场标志在AI前被清。任务集成后清理；总体C01–C12继续，未标完整目标完成。

并行复核在额度中止前已交候选，root逐段核对并接续原生/图形/真实多人验证；不得将中止状态冒称代理最终实测。下一批主线合成剑按新依赖图启动。

## 143主线合成剑内容

| ID | 类型 | 交付物 | 前置 | 写集合 | 读取冻结 | 状态 | 运行时 |
|---|---|---|---|---|---|---|---|
| T143N | readonly | 真永夜/真断钢/泰拉原生ItemCheck与射弹合同 | 142已提交安装 | artifacts/143-native-survey/仅调查输出 | git show617f587与本机tModLoader.dll只读 | completed（本机原生静态调查冻结） | /root/review_138_contract |
| T143D | readonly | 三剑当前缺口/归属与升级组合接口 | 142已提交安装 | artifacts/143-integration-survey/仅调查输出 | git show617f587 | completed（617f587调查冻结） | /root/weapon_coverage_138 |
| T143I | root | 三剑独立内容与升级联动、说明与分级验证 | T143N/T143D | MainlineSwordRules/Special/Spawn/Payload、共享提供资格/旧Terra迁移/说明；唯一构建/游戏/安装 | 617f587检查点 | running | root |

| T143C | modify-candidate | 核心985第8帧双真合流控制器 | 原生与接口明确 | artifacts/143-confluence-candidate/ | artifacts/143-confluence-contract.md+git show617f587 | running | /root/weapon_coverage_138 |
| T143F0 | modify-candidate | 原生三剑AI/实际伤害基线与985缺参反例 | 原生调查冻结 | artifacts/143-native-check-candidate/ | artifacts/143-native-survey+git show617f587 | running | /root/review_138_contract |
| T143R4 | readonly | 主线三剑已有半成品来源/时序/原生行为审查 | 当前源码冻结 | 空 | artifacts/143-continuation-review 及git show617f587 | running | mainline_review |
| T143L | readonly | 剑灵迟加入/断线/重连夹具可运行性与证据缺口 | 当前源码冻结 | 空 | artifacts/143-continuation-review 及git show617f587 | running | living_review |
| T143M | modify-candidate | 三剑真实来源/前缀/原生AI/合流隔离回归 | 候选接口冻结 | artifacts/143-mainline-check-candidate/ | artifacts/143-mainline-test-input | running | mainline_checks |
| T143L2 | modify-candidate | 剑灵真实连接夹具修正与来源取证 | T143L审查 | artifacts/143-living-mp-candidate/ | artifacts/143-living-review-snapshot | running | living_review |
