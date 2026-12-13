#!/usr/bin/env python3
"""把建图调查报告合并成 docs/FILE_INDEX.md。

输入目录优先 `docs/archive/codebase-map-survey-2026-11-03/`（入库的只读副本），
该目录不存在时回退 `artifacts/codebase-map/`（历史产物位置，被 .gitignore 排除）。
两者内容相同；用入库副本是为了让"克隆后重建索引"这件事可复现。

一、为什么要脚本
    9 份调查报告（A~I）各自带一张六列索引表，合计约 690 行。手抄会漂移、会漏、
    会与报告不一致。本脚本每次从报告原文重新抽取，索引永远是报告的投影。

二、抽取规则（对格式差异容错）
    1. 只在"表头第一列是 `文件路径` / `路径`"的表格里取行；表格以外的一切表格
       （开关表、分组统计表、覆盖矩阵）一律不碰。
    2. 列名按表头映射，不按位置硬编码：
         文件路径/路径 → 路径   类型 → 类型   所属模块 → 所属模块
         文件职责/职责 → 职责   关键关联 → 关联   分析状态/状态 → 状态
       报告只给 3 列（文件路径/类型/职责）时，其余三列留空。
    3. 首列清洗：去掉反引号；`a` / `b` 这类多文件行只取第一个代码段，
       其后（`+ .Abstractions`、`（3 个）`）视为说明文字丢弃。
    4. 路径解析顺序：已有根前缀（ZenithReborn/ checks/ docs/ tools/ VfxLibrary/）
       直接采信；否则套该报告的默认前缀（F 组用 checks/ZenithPrototypeCheck/）；
       含 `*` 的按 glob 展开成逐个成员行（成员各自成行，职责沿用分组行）；
       含 `...` 的省略写法（I 组第三方包）不猜路径，改为继承上一行的目录出一行
       "目录分组"；解析不到磁盘实体的路径不写进索引，只在运行时告警。

三、合并规则
    - 同一个路径在多个报告里出现：保留"职责"最长的一条，状态列追加 `多代理交叉`。
    - 分组展开出的成员若与独立行同名，按同上规则合并。

四、分节（6 节，按路径前缀）
    ① ZenithReborn/*.cs
    ② ZenithReborn 的 Asset / Localization / build.txt / csproj + 仓库根文件
    ③ checks/**
    ④ docs/**
    ⑤ tools/**
    ⑥ VfxLibrary（不逐文件，只给分组统计并指向输入目录下的 vfx-library-manifest.txt）

五、覆盖口径与排除规则
    排除口径与 checks/map_audit.py 保持同一套（见下方 EXCLUDE_ANY_DIRS /
    EXCLUDE_FILE_SUFFIXES / EXCLUDE_TOOL_ROOTS / EXCLUDE_HISTORY_PATHS）：*/__pycache__/
    与 *.pyc 这类 Python 运行时缓存不收进索引。
    本脚本不扫描全盘做分母，只从报告表格与补写行按磁盘现实生成；glob 展开出的成员
    会先过一遍排除，避免把运行时缓存混进来。
    VfxLibrary/、artifacts/、*-profile/、*-playtest/、bin/、obj/、tools/{ilspy,xnbcli,xnbcli-binary}
    不进审计分母；报告里针对这些目录的分组/统计行仍照实收录（不影响覆盖率，只影响可读性）。
    工具与本地产物不进分母：.agent-teams/（本机代理团队状态）、.claude/ 与 .idea/（编辑器配置）、
    artifacts-清单.csv（根目录临时清单导出）、*.miora（代理生成的记忆文件），它们由工具随时生成或重写。
    历史回退点不进分母：docs/魂域UI重做方案.md 是 11-27 那次界面方向的稿子，已被用户否定，
    由 fd61dcee 作为回退点保存；它不描述现行模块，写进索引会让人沿着被否定的方向做。
    注意 ZenithReborn/SoulPalette.cs 虽然同样来自 fd61dcee，但它是**现行**界面统一调色板的真源
    （SoulUI* 与 SoulDomainUI 等 17 个文件从这里取色），因此照常进索引，不当历史文件隐藏。

六、如何更新
    改完源码 / 改完调查报告后：
        python checks/build_file_index.py && python checks/map_audit.py

七、用法
    python checks/build_file_index.py             # 重建 docs/FILE_INDEX.md
    python checks/build_file_index.py --check     # 只报告差异，不写文件（CI 用）
"""

from __future__ import annotations

import argparse
import datetime
import re
import sys
from pathlib import Path

REPORT_DIR_REL = "docs/archive/codebase-map-survey-2026-11-03"
FALLBACK_REPORT_DIR_REL = "artifacts/codebase-map"
OUT_REL = "docs/FILE_INDEX.md"
VFX_MANIFEST_NAME = "vfx-library-manifest.txt"

# 归档目录里的 README.md 是目录说明，不是调查报告，不参与抽取
REPORT_SKIP = {"README.md"}


def report_dir(root: Path) -> Path:
    """调查报告（及同目录清单）的输入目录：优先入库副本，缺失时回退 artifacts/。"""
    archived = root / REPORT_DIR_REL
    return archived if archived.is_dir() else root / FALLBACK_REPORT_DIR_REL

# 报告里出现、但只写相对文件名的分组：给一个默认前缀
DEFAULT_PREFIX = {
    "F-": "checks/ZenithPrototypeCheck/",   # 夹具体系 94 行全部只写文件名
}

ROOT_PREFIXES = ("ZenithReborn/", "checks/", "docs/", "tools/", "VfxLibrary/")

# 调查报告是只读历史快照；源码变化后的职责修订集中放这里，再生成索引。
CURRENT_DUTY_OVERRIDES = {
    "ZenithReborn/WoodBondForge.cs": "锻根共生层数、补斩与清理；共享中继已独立到WoodBondRelay，三羁绊直伤由WoodBondHit.Strike共用广播",
    "ZenithReborn/WoodBondCore.cs": "四羁绊有效组合与真实命中上下文；腐林凋蚀为用户指定魔光/永夜；WoodBondHit.Strike统一直接伤害和服务器广播",
    "ZenithReborn/SoulSource.cs": "剑魂与原主槽身份及衍生继承，TryResolve集中重判当前合法来源，实际命中交给环境、实战记录与试炼",
    "ZenithReborn/SoulUIMemories.cs": "成长三分组、十剑路线和魂芯收藏；当前旅程与可执行操作交给SoulJourney/SoulUIJourney，封印列表复用共享章节",
    "ZenithReborn/description.txt": "模组列表的当前产品说明与中英文基础操作，0.3.137替换过时的玻璃研究说明",
    "ZenithReborn/WoodCombat.cs": "玩家/魂隔离的8种木质贡献与DoT、转移预算、NPC同步；调用PrehardOreWood处理新快照催化和自有强度，网络同处收发ForgeBonus与催化次数",
    "ZenithReborn/SoulBlade.cs": "实体主剑首包前绑定轨迹与诅咒，处理剑影姿态、碰撞、次数预算和绘制；专属派发在SoulWeaponSpecial，来源在SoulSource",
    "checks/ZenithPrototypeCheck/FlyingBladeCheck.cs": "飞刃41项隔离检查：名册、数量分阶、蓄刃、互斥、阶段同步往返与同帧结束、非拥有端命中保护、死亡/离线/换魂/容量收敛及中文名加载；已纳入全量回归",
    "checks/run_flying_blade_check.ps1": "独立目录原生构建两包并运行102项飞刃隔离检查，不触碰正式人物世界；不是图形或真实多人验证",
    "ZenithReborn/FlyingBladeShot.cs": "飞刃三阶段与生命周期；OnSpawn 取得来源魂，extra AI 同步阶段、计时和命中事件；真实命中交印记模块，表现委托 FlyingBladeVisuals",
    "ZenithReborn/FlyingBladeHand.cs": "按剑魂身份管理蓄刃、死亡/换魂/容量收敛；8把缩短蓄刃，创建首包写入完整阶位，本地齐射与主飞剑互斥",
    "ZenithReborn/SoulUIPages.cs": "主导航身份唯一来源，含武器寄宿、特性、成长、环境和武器图鉴；旧物取回仅按条件进入",
    "checks/ZenithPrototypeCheck/InformationUiRenderCheck.cs": "生产信息UI离屏GPU绘制与合成输入，覆盖既有工作区及武器图鉴宽/窄屏和筛选，不写入人物或世界",
    "ZenithReborn/FlyingBladeVisuals.cs": "飞刃纯视觉层：掷出甩刃姿态、短扇剑影、方向尾流、退场收尾与命中表现调度，保留三个 VfxIsolation 开关",
    "ZenithReborn/SoulCurses.cs": "18 位个人铭刻、6 组诅咒分级、出剑数与命中次数、特性入口、诅咒存档网络及通用地形几何SoulTerrain.SolidAt/Sweep；旧穿地深度惩罚已删除，偏锋与薄刃分别由独立模块负责",
}

# 与 checks/map_audit.py 的排除口径保持一致：Python 运行时缓存不收进索引。
# 本脚本不扫描全盘做分母，这里只用于过滤 glob 展开出的成员，避免报告通配行把
# __pycache__/*.pyc 之类的缓存文件混进 docs/FILE_INDEX.md。
EXCLUDE_ANY_DIRS = {"__pycache__"}
EXCLUDE_FILE_SUFFIXES = (".pyc",)
# 工具与本地产物：由代理/编辑器随时生成或重写，不是项目资产（口径见 checks/map_audit.py 同名表）。
EXCLUDE_TOOL_ROOTS = (".agent-teams/", ".claude/", ".idea/")
EXCLUDE_TOOL_FILES = ("artifacts-清单.csv",)
EXCLUDE_TOOL_SUFFIXES = (".miora",)
# 历史回退点：fd61dcee 保存的 11-27 旧方向稿子，已被用户否定（见交接文档第 3 节末）。
# 它不描述现行模块，写进索引会让人沿着被否定的方向继续做。
# 注意 ZenithReborn/SoulPalette.cs 虽然同样出自 fd61dcee，但它是现行统一调色板的真源、
# 被 17 个 SoulUI* 与 SoulDomainUI 取色，属于现行模块，不在此列。
EXCLUDE_HISTORY_PATHS = ("docs/魂域UI重做方案.md",)


def is_excluded_rel(rel: str) -> bool:
    """判断相对路径是否属于运行时缓存、工具产物或历史回退点，命中则不应写进索引。"""
    parts = rel.split("/")
    if any(name in EXCLUDE_ANY_DIRS for name in parts[:-1]):
        return True
    if rel.startswith(EXCLUDE_TOOL_ROOTS):
        return True
    if parts[-1] in EXCLUDE_TOOL_FILES or parts[-1].endswith(EXCLUDE_TOOL_SUFFIXES):
        return True
    if rel in EXCLUDE_HISTORY_PATHS:
        return True
    return parts[-1].endswith(EXCLUDE_FILE_SUFFIXES)


HEADER_ALIASES = {
    "文件路径": "path",
    "路径": "path",
    "类型": "type",
    "所属模块": "module",
    "文件职责": "duty",
    "职责": "duty",
    "关键关联": "rel",
    "关联": "rel",
    "分析状态": "status",
    "状态": "status",
}

STATUS_JOIN = "；"
CROSS_MARK = "多代理交叉"

# 报告无法产出、只能在这里登记的文件（索引自身与本脚本）
STATIC_ROWS = [
    {
        "path": "docs/FILE_INDEX.md",
        "type": "自动生成的索引入口",
        "module": "索引",
        "duty": "全仓文件的唯一人工索引：6 节表格，由 checks/build_file_index.py 从 docs/archive/codebase-map-survey-2026-11-03/ 的 9 份调查报告抽取合并，覆盖率由 checks/map_audit.py 审计",
        "rel": "checks/build_file_index.py、checks/map_audit.py、docs/archive/codebase-map-survey-2026-11-03/",
        "status": "生成物",
    },
    {
        "path": "checks/build_file_index.py",
        "type": "构建脚本（Python 标准库）",
        "module": "索引",
        "duty": "抽取 9 份报告的六列索引表 → 去重合并 → 按前缀分 6 节 → 写 docs/FILE_INDEX.md；输入目录优先 docs/archive/codebase-map-survey-2026-11-03/，缺失时回退 artifacts/codebase-map/；支持 --check 只报差异",
        "rel": "docs/archive/codebase-map-survey-2026-11-03/*.md、docs/FILE_INDEX.md",
        "status": "已验证",
    },
    {
        "path": "checks/map_audit.py",
        "type": "审计脚本（Python 标准库）",
        "module": "索引",
        "duty": "索引覆盖率审计：磁盘分母 vs docs/FILE_INDEX.md 已索引集合，报覆盖率、未索引清单、失效路径；并核对 VfxLibrary 清单",
        "rel": "docs/FILE_INDEX.md、docs/archive/codebase-map-survey-2026-11-03/vfx-library-manifest.txt",
        "status": "已验证",
    },
]

# 2026-11-03 首次建图的调查原始记录（9 份报告 + 2 份清单 + 目录说明），入库为只读副本。
# 这些文件不在任何报告的索引表里（报告索引的是源码，不是自己），只能在这里登记。
# 少了它们索引仍能生成，但会缺 12 行、覆盖率掉到 98.2%，所以必须逐条列。
SURVEY_ARCHIVE_ROWS = [
    {
        "path": REPORT_DIR_REL + "/README.md",
        "type": "Markdown 目录说明",
        "module": "建图调查归档",
        "duty": "本目录的说明与纪律：2026-11-03 首次建图的原始调查报告为什么从 artifacts/ 复制入库、为什么只读不得修改、以及克隆仓库后如何复现 docs/FILE_INDEX.md",
        "rel": "checks/build_file_index.py、checks/map_audit.py、docs/FILE_INDEX.md",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/A-soul-core.md",
        "type": "调查报告（Markdown，488 行）",
        "module": "建图调查归档",
        "duty": "A 组：剑魂核心（soul-core）32 个 `.cs` 的模块级说明 + 逐文件六列索引；开篇声明按建图当天的磁盘状态描述，不把未提交改动当异常",
        "rel": "docs/FILE_INDEX.md 第一节、docs/CODEBASE_MAP.md",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/B-families.md",
        "type": "调查报告（Markdown，515 行）",
        "module": "建图调查归档",
        "duty": "B 组：族系统（木质 / 矿石 / 飞刃 / 神圣天堂 / 剑灵 / 环境属性 / 归属标签）39 个 `.cs`；给出「族计数只有一个真源 SoulSupport.FamilyItems」等 4 条阅读前提",
        "rel": "docs/FILE_INDEX.md 第一节、SoulSupport.cs、docs/环境族E1-21环境与武器映射.md",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/C-ui.md",
        "type": "调查报告（Markdown，267 行）",
        "module": "建图调查归档",
        "duty": "C：UI 层 22 个文件 22/22 通读；说明 `SoulUI` 这个 `ModSystem` 按「界面区域 + 职责层」拆成 18 个 partial 的切割逻辑",
        "rel": "docs/FILE_INDEX.md 第一节、SoulUI.cs、docs/ARCHITECTURE.md",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/D-render-vfx.md",
        "type": "调查报告（Markdown，509 行）",
        "module": "建图调查归档",
        "duty": "D：渲染 / 特效 / 着色器 / 资产——32 个渲染相关 `.cs` + `Assets/**` + `Localization/*.hjson` + `build.txt` + csproj，按特效总闸等组划分",
        "rel": "docs/FILE_INDEX.md 第一、二节、docs/武器分类表-常规与非常规.md",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/E-checks-scripts.md",
        "type": "调查报告（Markdown，566 行）",
        "module": "建图调查归档",
        "duty": "E：`checks/` 编排脚本与静态检查 93 项（37 `.ps1` + 54 `.py` + 2 个项目文件）；含覆盖统计、逐条索引、主线与 5 个核心脚本的调用/断言顺序、9 条坑",
        "rel": "docs/FILE_INDEX.md 第三节、checks/、AGENTS.md",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/F-checks-fixtures.md",
        "type": "调查报告（Markdown，451 行）",
        "module": "建图调查归档",
        "duty": "F：`checks/ZenithPrototypeCheck/` 夹具体系 94 个 `.cs` 的逐条索引，条目取自各检查的 `check(...)` 描述串；开篇纠正「100 个 `.cs`」的误计",
        "rel": "docs/FILE_INDEX.md 第三节、checks/ZenithPrototypeCheck/",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/G-docs-current.md",
        "type": "调查报告（Markdown，319 行）",
        "module": "建图调查归档",
        "duty": "G：`docs/` 顶层 64 篇现行文档的现状建图（不含 `docs/archive/` 的 116 篇），源码基线 `build.txt` = 0.3.131",
        "rel": "docs/FILE_INDEX.md 第四节、docs/",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/H-docs-archive.md",
        "type": "调查报告（Markdown，312 行）",
        "module": "建图调查归档",
        "duty": "H：`docs/archive/` 116 篇历史归档的索引 + 仓库根 5 个文件（`AGENTS.md`/`README.md`/`CODEBUDDY.md`/`.gitignore`/`.gitattributes`）；归档类型统一记「历史归档」",
        "rel": "docs/FILE_INDEX.md 第二节第四小节、docs/archive/",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/I-tools-vfx.md",
        "type": "调查报告（Markdown，632 行）",
        "module": "建图调查归档",
        "duty": "I：`tools/`（222 文件、5 个子目录）与 `VfxLibrary/`（11756 文件）；文件数与分组统计全部由 shell 命令生成，同目录 vfx-library-manifest.txt 是它的产物",
        "rel": "docs/FILE_INDEX.md 第五、六节、vfx-library-manifest.txt",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/vfx-library-manifest.txt",
        "type": "逐文件清单（纯文本，11756 行）",
        "module": "建图调查归档",
        "duty": "`VfxLibrary/` 的 11756 条相对路径快照；审计第五部分比对「清单行数 = 去重行数 = 磁盘文件数」，不一致默认只告警，`--strict-vfx` 可升级为失败",
        "rel": "I-tools-vfx.md、checks/map_audit.py 第五部分",
        "status": "归档副本·只读",
    },
    {
        "path": REPORT_DIR_REL + "/archived-oneoff-manifest.txt",
        "type": "分组成员清单（纯文本，20 行）",
        "module": "建图调查归档",
        "duty": "`checks/archived-oneoff/` 20 个一次性脚本的成员清单；索引里只占一行分组行，map_audit.py 把它展开成成员后才算已索引（分母不变）",
        "rel": "F-checks-fixtures.md 5.1~5.2、checks/map_audit.py 的 GROUP_MANIFESTS",
        "status": "归档副本·只读",
    },
]


# 报告没有覆盖、由人工核对补写的条目（每一条都按源码/正文核过，不是占位符）。
# 补写条目在状态列标 `人工补写`，方便与报告来源的条目区分。
SUPPLEMENT_ROWS = [
    ('ZenithReborn/SoulPalette.cs', '剑魂界面统一调色板', '界面 / 主题', '极简高对比主题的唯一真源：底色、面板、三档文字、青金主色、传奇暖金与各族/羁绊保留色；只集中颜色常量，不参与布局与绘制', 'SoulUI、SoulDomainUI、SoulUIStyle、SoulUIArmory、SoulUIInformation', '现行（17 个 SoulUI* 与 SoulDomainUI 取色）'),
    ('ZenithReborn/SoulUIJiansuSearch.cs', '剑宿页内查找', '界面 / 剑宿', '接收游戏文字输入，按页保留剑库、武器图鉴、特性和环境查询，切页或关闭释放键盘焦点', 'SoulUIJiansuLibrary、SoulUIWeaponCatalogue、SoulUIArchive、EnvironmentUI', '交互'),
    ('ZenithReborn/SoulUIJiansuLibrary.cs', '剑宿剑库与剑珠', '界面 / 剑宿', '宽屏排出单列剑珠并管理书签：按下只记来源、移过阈值才起拖、原地抬起才开关剑籍，筛选与排序走菜单；紧凑档仍是分组列表的绘制、筛选和滚动。每帧开头算一次书签占位，供天幕避让共用', 'SoulUIJiansu、SoulUIJiansuHosting、SoulUIJiansuDetailMotion、SoulArmoryPreview', '交互 V2'),
    ('ZenithReborn/SoulUIJiansuHosting.cs', '剑宿寄宿输入', '界面 / 剑宿', '预览天幕落点与剑星交换，锁定原背包物品，复用真实寄宿和取回流程', 'SoulUIJiansuLibrary、SoulDomainUI、SoulJiansuPlacement', '阶段 E'),
    ('checks/ZenithPrototypeCheck/JiansuHostingProbe.cs', '剑宿寄宿实机检查', '验证体系 / 界面', '同一流程按排版分流：紧凑档走列表与顶栏，宽屏走剑珠、筛选菜单、更多与设置菜单和点选剑籍，按实际输入测试寄宿、交换、取回、满背包、锁槽、重复剑及陈旧拖拽；剑籍里的按钮只能在图形客户端核对，无界面回归改走 Shift 快捷取回并分开记结果', 'JiansuWorldRenderCheck、run_jiansu_world_render.ps1', '交互 V2（改写后未执行）'),
    ('ZenithReborn/SoulJiansuLayout.cs', '剑宿正式剑位布局', '剑魂 / 剑宿', '按真实武器、合法槽位、默认锚点、存档坐标和避让求解剑星的稳定位置', 'SoulItemJiansuPositions、SoulJiansuPlacement、SoulJiansuTracks', '阶段 D'),
    ('ZenithReborn/SoulJiansuTracks.cs', '剑宿成轨与战斗攻速', '剑魂 / 剑宿', '建立有效同族近邻连线（设计坐标 240 内），参与成轨的非支援剑位各加 4% 攻速、最多 12%，接入原版攻速', 'SoulJiansuLayout、WeaponFamilyTags、SoulCadence、SoulUIJiansu', '阶段 F（用户已确认）'),
    ('checks/ZenithPrototypeCheck/JiansuTrackCheck.cs', '剑宿成轨回归', '验证体系 / 剑宿', '同族、距离、支援、槽位、封顶、原生发射及图形端拖拽提交的检查', 'SwingCheck、JiansuWorldRenderCheck、JiansuMultiplayerCheck', '阶段 F'),
    ('ZenithReborn/SoulJiansuPlacement.cs', '剑宿画布与排布几何', '界面 / 剑宿', '按游戏界面缩放换算天幕与存档坐标，处理星位命中框、天幕边界、非重叠落点和临时让位', 'SoulUIJiansu、SoulUIJiansuArrangement', '阶段 D'),
    ('ZenithReborn/SoulUIJiansuArrangement.cs', '剑宿排布输入', '界面 / 剑宿', '屏蔽游戏输入前处理选星、拖动、预设和归位，松手提交单星坐标', 'SoulJiansuPlacement、SoulItemJiansuPositions、SoulInput', '阶段 D'),
    ('checks/ZenithPrototypeCheck/JiansuArrangementProbe.cs', '剑宿多分辨率排布夹具', '验证体系 / 界面', '模拟正式输入逐星点击、核对命中框、拖动与临时让位，并原生保存后读回坐标', 'JiansuWorldRenderCheck、SoulUIJiansuArrangement', '阶段 D'),
    ('checks/ZenithPrototypeCheck/JiansuMultiplayerCheck.cs', '剑宿三端星轨同步夹具', '验证体系 / 联机', '核验默认与拖动后的坐标、同族星轨、攻速及同一主攻弹体在三端的身份', 'MultiplayerFixtureSession、run_flying_multiplayer.ps1', '阶段 D'),
    ('ZenithReborn/SoulItemJiansuPositions.cs', '剑宿阵型存档和装备同步', '剑魂 / 存档', '按稳定编号记录天幕坐标与阵型，兼容无坐标旧档、克隆、重铸和前缀重建，随正式装备更新三端同步', 'SoulItem、SoulUIJiansuView、HeroPrefixCompat', '阶段 D'),
    ('checks/ZenithPrototypeCheck/JiansuPositionCheck.cs', '剑宿坐标回归', '验证体系 / 存档', '核对全部真实剑位、原生物品往返、旧档默认、坏数据回落和复制独立性', 'SoulItemJiansuPositions、SoulUIJiansuView', '阶段 C'),
    ('checks/ZenithSaveRoundTrip/JiansuSaveProbe.cs', '剑宿跨包存档探针', '验证体系 / 存档', '真实角色档写入两魂坐标，摘要对照旧字段并核对新档读取、旧版重存与备份恢复', 'SaveRoundTripProbe、run_save_roundtrip.ps1', '阶段 C'),
    ('ZenithReborn/SoulUIJiansu.cs', '剑宿帧入口与顶栏', '界面 / 剑宿', '每帧排出星位、剑库与书签占位后按观星或常驻路径绘制，统一画布坐标、字体批次、像素武器与旧界面回退；顶栏含页签、排布／寄宿、「更多」与设置菜单，世界难度的确认和取消在提示期间优先处理', 'SoulUI、SoulUIJiansuSky、SoulUIJiansuPanels、SoulUIJiansuLibrary', '交互 V2'),
    ('ZenithReborn/SoulUIJiansuNavigation.cs', '剑宿跨页导航', '界面 / 剑宿', '共享顶栏、页签切换、工具入口和浏览历史，正文保留各页阅读位置', 'SoulUI、SoulUIJiansu、SoulUIPages、SoulDomainUI', '交互'),
    ('ZenithReborn/SoulUIJiansuView.cs', '剑宿只读剑位视图', '界面 / 剑宿', '映射正式布局和成轨结果，预览拖动让位、双星换位及出剑次序', 'SoulJiansuLayout、SoulJiansuTracks、WeaponFamilyTags', '阶段 B'),
    ('ZenithReborn/SoulUIJiansuCompact.cs', '剑宿窄屏排版', '界面 / 剑宿', '按实际像素缩放调整页签、剑库、底部提示和详情，保留天幕与剑位投影', 'SoulUIJiansu、SoulUIJiansuLibrary、SoulUIJiansuPanels', '交互语言'),
    ('ZenithReborn/SoulUIJiansuFormation.cs', '剑宿星座与落点提示', '界面 / 剑宿', '按族提取最短生成树，展示拖动前后剑魂攻速', 'SoulUIJiansuEvents、SoulUIJiansuHosting', '交互语言'),
    ('ZenithReborn/SoulUIJiansuMotion.cs', '剑宿时序和联动', '界面 / 剑宿', '客户端动效偏好、游戏时间、焦点切换、滚动定位与可打断的位置过渡', 'SoulUIJiansu、SoulUIJiansuLibrary', '交互语言'),
    ('ZenithReborn/SoulUIJiansuEvents.cs', '剑宿事件动效', '界面 / 剑宿', '寄宿与取回的物品轨迹、星芒涟漪、成轨和光点传播', 'SoulUIJiansuMotion、SoulUIJiansuHosting', '交互语言'),
    ('ZenithReborn/SoulUIJiansuDetailMotion.cs', '剑宿剑籍与详情过渡', '界面 / 剑宿', '宽屏剑籍的建立、切换、退场与拖动暂藏，入场和退场未完成时拦住按钮；紧凑档沿用金丝引线、旧详情淡出、竖排标题、分段出现和换剑对比', 'SoulUIJiansuMotion、SoulUIJiansuPanels', '交互 V2'),
    ('checks/ZenithPrototypeCheck/JiansuMotionProbe.cs', '剑宿动效验收', '验证体系 / 界面', '在世界图层分别统计静置、拖拽和改选帧率，按游戏时间采集连续帧并核对取回落点', 'JiansuWorldRenderCheck、JiansuArrangementProbe', '交互语言'),
    ('ZenithReborn/SoulUIJiansuSky.cs', '剑宿天幕绘制', '界面 / 剑宿', '静态底图退路、二十八宿、观星与辨剑状态、暂停和暗位，调用成轨与焦点动画；宿名只避让剑星与当前可见的界面，观星时只避让剑星', 'SoulUIJiansuAtmosphere、SoulInkFont', '星空 V3'),
    ('ZenithReborn/SoulUIJiansuAtmosphere.cs', '剑宿星空氛围', '界面 / 剑宿', '读取界面状态得到每帧只读快照，平滑鼠标视差，绘制分层星点与近尘；觉醒进度首次绘制取真实状态，之后只在时钟前进时渐变', 'SoulUIJiansuNebula、SoulUIJiansuMeteors', '星空 V3'),
    ('ZenithReborn/SoulUIJiansuNebula.cs', '剑宿星云', '界面 / 剑宿', '生成云层、噪声和远星纹理，用 ZRJiansuNebula 合成内部流动，失败时退回静态底图', 'ZRJiansuNebula.fx', '星空 V3'),
    ('ZenithReborn/SoulUIJiansuMeteors.cs', '剑宿流星', '界面 / 剑宿', '稀疏调度微流星和银白流星，避开剑星、当前可见的书签和剑籍，观星时只避让剑星；不进入寄宿飞行', 'SoulUIJiansuAtmosphere、SoulUIJiansuLibrary', '星空 V3'),
    ('ZenithReborn/Assets/Effects/ZRJiansuNebula.fx', '剑宿星云着色器', '界面 / 剑宿', '按视差和绝对时间采样云层、暗尘与远星，不移动剑位', 'ZRJiansuNebula.fxc', '星空 V3'),
    ('ZenithReborn/Assets/Effects/ZRJiansuNebula.fxc', '剑宿星云编译结果', '界面 / 剑宿', 'ZRJiansuNebula.fx 的 fx_2_0 编译产物，随模组打包', 'checks/compile_effects.py', '星空 V3'),
    ('ZenithReborn/SoulUIJiansuPanels.cs', '剑宿详情栏', '界面 / 剑宿', '展示有效寄宿、逐剑数值、族阶位、下一目标和取回按钮', 'SoulUIJiansuHosting、BondSnapshot、SoulProgress', '阶段 E'),
    ('checks/ZenithPrototypeCheck/JiansuWorldRenderCheck.cs', '剑宿实机隔离夹具', '验证体系 / 界面', '从真实世界图层回放剑宿和旧界面切换，核对数据只读与截图摘要；三页探针与动效采集的入口在阶段开关之前分派给各自的文件', 'SoulUIJiansu、run_jiansu_world_render.ps1', '阶段 B'),
    ('checks/run_jiansu_world_render.ps1', '剑宿实机回放入口', '验证体系 / 界面', '默认沿用本机分辨率和游戏界面缩放，在隔离图形客户端核对缩放、受测包和截图；-Books 走成长、环境、图鉴与特性名录，要求每步的页面状态断言通过且没有缺字', 'JiansuWorldRenderCheck、JiansuBooksProbe', '阶段 B'),
    ('ZenithReborn/SoulInkFont.cs', '离线烘焙字形绘制器', '界面 / 字体', '加载 Assets/UI/Ink 下的字形图集与度量，逐字贴图绘制横排与竖排文字，不经过游戏字体；Covers 判断一段文字是否整段收齐，图集外的字由 SoulUI.JText 逐字退回游戏字体并记入缺字记录', 'SoulUI、InkFontRenderCheck', '图形客户端最小验证通过'),
    ('checks/build_ink_charset.py', '剑宿分字集与缺字检查', '验证体系 / 界面', '生成各图集字集：正文与楷体收全模组字面量、本地化和游戏内的中文名（物品、NPC），标题另收图鉴名、印章与预览标题，画景题名只收境名；全量检查核对度量有效、缺字与四图集合计 24 MiB 预算；行尾注释「诊断文字不上屏」的日志与检查读数不进字集，并逐条打印备查', 'build_ink_font_atlas.js、game_names.py、run_wood_checks.ps1', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/InkTitle.png', '标题字形图集', '界面 / 字体', '思源宋体 Heavy 72px 字形贴图，供 SoulInkFont 逐字贴图', 'SoulInkFont、build_ink_font_atlas.js', '图形客户端最小验证通过'),
    ('ZenithReborn/Assets/UI/Ink/InkBody.png', '正文字形图集', '界面 / 字体', 'Noto Serif SC 2.003-H1、字重 500、38px 字形贴图', 'SoulInkFont、build_ink_font_atlas.js', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/InkKai.png', '楷体字形图集', '界面 / 字体', '霞鹜文楷 Regular 1.521、38px 字形贴图', 'SoulInkFont、build_ink_font_atlas.js', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/SOURCES.md', '字形来源与复烘命令', '界面 / 字体', '记录图集所用上游字体、版本、SHA-256、许可证、烘焙命令，以及只写日志的文字不进字集的约定', 'build_ink_charset.py、build_ink_font_atlas.js', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/SourceHanSerif-OFL.txt', '思源宋体许可', '界面 / 字体', '思源宋体的 SIL OFL 1.1 正文', 'SOURCES.md、InkTitle.png', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/NotoSerifSC-OFL.txt', 'Noto Serif SC 许可', '界面 / 字体', 'Noto Serif SC 的版权声明和 SIL OFL 1.1 正文', 'SOURCES.md、InkBody.png', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/LXGWWenKai-OFL.txt', '霞鹜文楷许可', '界面 / 字体', '霞鹜文楷的版权声明和 SIL OFL 1.1 正文', 'SOURCES.md、InkKai.png', '阶段 A'),
    ('ZenithReborn/Assets/UI/Ink/InkTitle.bin', '标题字形度量', '界面 / 字体', 'InkTitle 的字号、字位、前进宽度与基线偏移，文件头 INKF1', 'SoulInkFont、build_ink_font_atlas.js', '图形客户端最小验证通过'),
    ('ZenithReborn/Assets/UI/Ink/InkBody.bin', '正文字形度量', '界面 / 字体', 'InkBody 的字号、字位、前进宽度与基线偏移，文件头 INKF1', 'SoulInkFont、build_ink_font_atlas.js', '图形客户端最小验证通过'),
    ('ZenithReborn/Assets/UI/Ink/InkKai.bin', '楷体字形度量', '界面 / 字体', 'InkKai 的字号、字位、前进宽度与基线偏移，文件头 INKF1', 'SoulInkFont、build_ink_font_atlas.js', '图形客户端最小验证通过'),
    ('checks/build_ink_font_atlas.js', '字形图集烘焙脚本', '验证体系 / 界面', '用 fontkit 取字形轮廓并按非零环绕规则光栅化，写出 PNG 图集与 .bin 度量；fontkit 位置由环境变量 FONTKIT_DIR 指定', 'build_ink_charset.py、fontkit', '已使用'),
    ('checks/ZenithPrototypeCheck/InkFontRenderCheck.cs', '字形图形验证夹具', '验证体系 / 界面', '加载真实打包的三套图集，在游戏 GPU 上绘制两种分辨率的横排、竖排和小字号样张，记录纹理规格及包摘要', 'SoulInkFont、run_ink_font_gpu.ps1', '阶段 A'),
    ('docs/剑宿界面-实现交接.md', '剑宿界面实现交接', '文档 / 界面', '界面重做「剑宿」的交接入口：阶段 A–F 的分工、设计规格、分阶段工作与已知问题，以及 V2、V3 对旧规格的逐条覆盖关系、实现状态与安装验证记录', 'SoulInkFont、SoulUI*', '现行'),
    ('docs/剑宿界面-交互语言.md', '剑宿界面交互语言', '文档 / 界面', '剑宿界面的动效、三栏联动、回应操作与两侧信息排法的规格：时间档位与曲线、视觉元素的含义、剑星状态、动效词汇表、左右两栏的排法、参照依据、验收方式；开头列出 V2、V3 之后哪些条目仍有效', '剑宿界面-实现交接、SoulUIJiansu*', '现行'),
    ('docs/剑宿设计-交互V2.md', '剑宿交互设计 V2', '文档 / 界面', '宽屏剑阵主页面的现行交互规格原文：单列剑珠与书签、按需剑籍、点选与起拖的分界、空间与轮廓、实施顺序', '剑宿设计决策记录、剑宿界面-实现交接', '现行'),
    ('docs/剑宿设计-动态星空V3.md', '剑宿动态星空设计 V3', '文档 / 界面', '动态星空的现行规格原文：构图与图层视差、星云演化、远星与近尘、环境流星、背景对玩家状态的读取、渲染契约与交付要求', '剑宿设计-交互V2、SoulUIJiansuAtmosphere', '现行'),
    ('docs/剑宿设计决策记录.md', '剑宿设计决策记录', '文档 / 界面', '登记已定下的十条现行决策、阶段 F 的确认原话与星轨参数、实现中据此澄清的两处', '剑宿设计-交互V2、剑宿设计-动态星空V3、剑宿界面-实现交接', '现行'),
    ('checks/run_ink_font_gpu.ps1', '字形图集图形验证', '验证体系 / 界面', '起隔离图形客户端，在主菜单离屏绘制烘焙字形并与原版字体对照截图', 'InkFontRenderCheck', '候选验证中'),
    ('ZenithReborn/SoulCadence.cs', '单调攻速成长', '战斗 / 攻速', '按个人三组机械铭刻从0.65恢复至1.00，三组齐后Flow最高1.20；保留森林和迅捷支援乘区', 'SoulProgress、SoulItem、SoulCurseDescriptions', '真实ItemCheck单调时钟与全量回归验证'),
    ('ZenithReborn/LivingArmamentProgression.cs', '剑灵成长规则', '剑灵 / 成长', '8成员按1/2/4/6/8计数、索敌/跟随/攻速/分敌/阵型及下一档说明；不增加伤害倍率', 'LivingArmamentFamily、LivingArmament、SoulUILivingPanel', '127项专项与固定90帧矩阵通过'),
    ('ZenithReborn/LivingArmamentTargeting.cs', '剑灵索敌分配', '剑灵 / 索敌', '按范围与剑位选择最近目标或分配多个目标；单目标保持集火', 'LivingArmamentProgression、LivingArmament', '127项专项通过'),
    ('ZenithReborn/LivingArmamentTraffic.cs', '剑灵首包来源与流量', '剑灵 / 网络来源', '召唤体和代理原版子弹首包绑定魂、真实槽、武器和主攻序号；服务端重判来源与有界配额', 'SoulSource、SoulProjectileTraffic、LivingArmament', '127项专项及真实联机07通过'),
    ('ZenithReborn/SoulUILivingPanel.cs', '剑灵成长面板', '界面 / 剑灵', '只读展示名册、五档成长、有效剑灵数量及下一档说明', 'LivingArmamentProgression、SoulUIArchive', 'living-panel-04实际GPU通过'),
    ('checks/ZenithPrototypeCheck/BuildCompositionCheck.cs', '跨体系构筑逐把矩阵', '验证体系 / 构筑', '105类型×六主攻特殊槽及共用支援；身份、槽位、独立伤害、重复拒绝、组合存取/网络/重铸/HERO', 'SoulItem、SoulSource、SoulSupport、WoodCrown', '735用例与612合法主攻出生'),
    ('checks/ZenithPrototypeCheck/LivingProgressionCheck.cs', '剑灵成长隔离检查', '验证体系 / 剑灵', '成员阈值、真实分配和下一档说明及存档只读检查', 'LivingArmamentProgression、LivingArmamentTargeting', '127项专项通过'),
    ('checks/ZenithPrototypeCheck/LivingEquipmentCheck.cs', '剑灵装备隔离检查', '验证体系 / 剑灵', '对照真实物品与代理的前缀、近战手套、附魔和蜂群', 'LivingWeaponProxy、LivingProxyOwnerState', '127项专项通过'),
    ('checks/ZenithPrototypeCheck/LivingRemotePresentationCheck.cs', '剑灵远端表现隔离检查', '验证体系 / 剑灵', '首包来源、同步长度、无远端背包只读表现、阵型残影和拥有端失魂退休反例', 'LivingArmament、LivingArmamentTraffic', '127项专项通过'),
    ('checks/ZenithPrototypeCheck/LivingLifecycleMultiplayerCheck.cs', '剑灵连接生命周期探针', '验证体系 / 剑灵', '真实生成、迟加入、断线、旧攻击清理、直接命中计数和同角色重连；编号复用需另核来源', 'MultiplayerFixtureSession、LivingArmament', 'flying-mp-143-living-07四端报告通过'),
    ('checks/run_living_armament_check.ps1', '剑灵专项启动', '验证体系 / 剑灵', '隔离原生编译、127项剑灵专项及188行固定90帧代理对照', 'LivingProgressionCheck、LivingMeleeMatrix', '127项专项与188行矩阵通过'),
    ('docs/0.3.144-构筑组合与单调攻速.md', '版本开发验收', '版本记录 / 构筑与成长', '105种735用例、612合法主攻出生、18圣林重复拒绝、组合持久化与真实ItemCheck单调攻速', 'SoulCadence、BuildCompositionCheck、后续开发清单', 'O02/G01本项验收，正式安装仍142'),
    ('docs/0.3.143-剑灵正式名册与生命周期.md', '版本开发验收', '版本记录 / 剑灵', '八把名册、五档成长、首包流量、远端表现、失败轮次、127项专项、188行矩阵、GPU和真实联机证据', 'LivingArmamentFamily、完整版本开发路线', 'L01/L02本项验收，正式安装仍142'),
    ('ZenithReborn/FlyingBladeLifecycle.cs', '飞刃连接生命周期', '飞刃族 / 网络', '本机进世界清临时蓄刃；断线退休自有飞刃并请求同步，只清离开玩家印记，不改持久剑魂数据', 'FlyingBladeHand、FlyingBladeShot、FlyingBladeMarks', '143隔离与真实三进程通过'),
    ('checks/ZenithPrototypeCheck/FlyingBladeLifecycleCheck.cs', '飞刃生命周期隔离检查', '验证体系 / 飞刃', '十项反例覆盖临时状态、不可逆退休、其他玩家印记、SoulId与逐剑伤害不变和重连主动发射', 'FlyingBladeLifecycle、FlyingBladeMarkLedger', '113项飞刃专项通过'),
    ('checks/ZenithPrototypeCheck/FlyingLifecycleMultiplayerCheck.cs', '飞刃生命周期真实多人', '验证体系 / 飞刃', '真实专服、拥有端、迟到旁观端和同角色重连进程，核查过期事件、活动退出清理、旧伤害和重连新命中', 'MultiplayerFixtureSession、run_flying_multiplayer.ps1', '143最终三进程报告通过'),
    ('docs/0.3.143-飞刃连接生命周期.md', '版本开发验收', '版本记录 / 飞刃', '连接生命周期实现、失败轮次、113项专项、真实迟加入断线重连和未发布边界', 'FlyingBladeLifecycle、完整版本开发路线', '143开发验收，正式安装仍142'),
    ('ZenithReborn/MainlineConfluence.cs', '泰拉核心合流状态', '主线合成剑 / 网络', '合流许可、第八帧时钟和仅一次消费，读写单调状态并拒绝晚包倒退回补发', 'MainlineSwordPayload、MainlineSwordSpecial', '144受控联机通过'),
    ('ZenithReborn/MainlineSwordRules.cs', '主线合成剑规则', '主线合成剑 / 数据', '永夜、真永夜、真断钢和泰拉的角色、冷却、主体上限、伤害比例与合流组合唯一规则表', 'SoulWeaponProvider、MainlineSwordSpecial', '145永夜开发中'),
    ('ZenithReborn/MainlineSwordSpawn.cs', '主线弹体出生来源', '主线合成剑 / 出生', '在首包前携带弹体角色、支援身份、原始伤害快照和合流许可', 'MainlineSwordPayload、SoulSource', '144受控联机通过'),
    ('ZenithReborn/MainlineSwordEffects.cs', '主线剑出生反馈', '主线合成剑 / 表现', '按出生角色播放客户端反馈，本地与远端首次确认各一次', 'MainlineSwordPayload、SoundEngine', '145开发中'),
    ('docs/0.3.147-环境发现提示.md', '版本记录', '版本记录 / 环境探索', '自然发现地点提示、增量反馈与旅程说明的实现及验证边界', 'EnvironmentDiscovery、EnvironmentUI、SoulJourney', '147开发中'),
    ('ZenithReborn/SoulCombatReview.cs', '剑魂实战记录', '配阵 / 实战反馈', '本地首击计时、短时结束提示、命中秒数与两场比较', 'SoulSource、SoulUICombatReview、SoulCombatReviewHud', '169开发中'),
    ('ZenithReborn/SoulUICombatReview.cs', '实战记录页', '配阵 / 实战界面', '固定开始与结果选择区，两场均伤对照及独立滚动伤害明细', 'SoulCombatReview、SoulUIPages', '168开发中'),
    ('checks/ZenithPrototypeCheck/SoulCombatReviewCheck.cs', '实战记录回归', '验证体系 / 构筑', '实际弹体命中、有效归属、命中秒数边界与两次结果对照', 'SoulCombatReview、SoulSource', '168开发中'),
    ('docs/0.3.155-剑魂实战记录.md', '版本记录', '版本记录 / 配阵', '拥有端真实主槽弹体伤害计时与两场对照', 'SoulCombatReview、SoulUICombatReview', '155开发中'),
    ('ZenithReborn/SoulSurvivalTrial.cs', '生存试炼状态', '终局 / 试炼', '单机及服务器的三段计时、按根去重、伤害计数、退出结算和角色成绩', 'SoulTrialNetwork、SoulSurvivalStrike、SoulSource', '159开发中'),
    ('ZenithReborn/SoulUISurvivalTrial.cs', '生存试炼入口和成绩页', '终局 / 界面', '显示规则与奖励，处理开始、主动退出和成绩查阅', 'SoulUIMemories、SoulUIPages、SoulSurvivalTrial', '156开发中'),
    ('ZenithReborn/SoulTrialHud.cs', '魂域试炼战斗提示', '终局 / 界面', '提供三类试炼的进度、危险与精确御剑小地图可见状态', 'SoulSurvivalTrial、SoulGauntletTrial、SoulPrecisionTrial、SoulBattleHud', '169开发中'),
    ('ZenithReborn/SoulBattleHud.cs', '战斗提示布局', '界面 / 战斗提示', '统一安排试炼和实战记录的只读战斗提示，避让原版小地图', 'SoulTrialHud、SoulCombatReviewHud', '169开发中'),
    ('ZenithReborn/SoulCombatReviewHud.cs', '实战记录战斗提示', '配阵 / 实战界面', '将只读计时状态映射为等待、记录、完成和中止提示', 'SoulCombatReview、SoulBattleHud', '169开发中'),
    ('checks/ZenithPrototypeCheck/SoulSurvivalTrialCheck.cs', '生存试炼回归', '验证体系 / 试炼', '实际命中与受伤、计时边界、终止条件和角色成绩回读', 'SoulSurvivalTrial、SoulSource', '156开发中'),
    ('docs/0.3.156-魂域生存试炼.md', '版本记录', '版本记录 / 终局', '生存试炼规则、游戏内入口、隔离验证及仍待完成的试炼', 'SoulSurvivalTrial、完整版本开发路线', '156开发中'),
    ('ZenithReborn/SoulTrialAccess.cs', '魂域试炼入口约束', '终局 / 试炼', '按模式检查复生与持用身份、单机或服务器权限和三类试炼互斥', 'SoulSurvivalTrial、SoulGauntletTrial、SoulPrecisionTrial', '159开发中'),
    ('ZenithReborn/SoulGauntletTrial.cs', '魂域连战进度与成绩', '终局 / 试炼', '单机和专服波次、休整、成员归属、断线清场和角色最快成绩', 'SoulTrialArena、SoulGauntletFoe、SoulTrialNetwork', '160开发中'),
    ('ZenithReborn/SoulTrialArena.cs', '魂域试炼落点', '终局 / 试炼', '共享地形、液体、视线和世界边界检查，选取连战波次落点', 'SoulGauntletTrial、SoulPrecisionTrial、Collision', '158开发中'),
    ('ZenithReborn/SoulGauntletFoe.cs', '连战魂影NPC', '终局 / 试炼', '追击与蓄势冲锋，专服出生与实体同步，拥有者死亡结算和无掉落', 'SoulGauntletTrial、SoulTrialCombat、SoulSource', '160开发中'),
    ('ZenithReborn/SoulUIGauntletTrial.cs', '连战入口和成绩页', '终局 / 界面', '查看规则、发起或退出连战，查看个人最快成绩及称号', 'SoulUIMemories、SoulGauntletTrial', '157开发中'),
    ('checks/ZenithPrototypeCheck/SoulGauntletTrialCheck.cs', '魂域连战回归', '验证体系 / 试炼', '实际NPC生成、AI和弹体致死、时限、成员退出和成绩回读', 'SoulGauntletTrial、SoulGauntletFoe', '157开发中'),
    ('docs/0.3.157-魂域连战.md', '版本记录', '版本记录 / 终局', '连战波次、试炼魂影、个人成绩及验证边界', 'SoulGauntletTrial、完整版本开发路线', '157开发中'),
    ('ZenithReborn/SoulPrecisionTrial.cs', '精确御剑成绩与步骤', '终局 / 试炼', '单机和专服六步靶号、按轮核验碰撞与误击、清靶和个人成绩', 'SoulTrialArena、SoulPrecisionShot、SoulTrialStrikeLedger', '161开发中'),
    ('ZenithReborn/SoulPrecisionShot.cs', '精确御剑弹体步骤', '终局 / 试炼', '实体剑与飞刃首包绑定场次、步骤和准星，阻止旧剑、改靶及旁靶误计', 'SoulPrecisionTrial、SoulPrimaryCombat', '161开发中'),
    ('ZenithReborn/SoulPrecisionTarget.cs', '精确御剑剑靶', '终局 / 试炼', '同步场次和靶号、本人目标标记、限幅受击与断线清靶', 'SoulPrecisionTrial、SoulTrialCombat', '161开发中'),
    ('ZenithReborn/SoulUIPrecisionTrial.cs', '精确御剑界面', '终局 / 界面', '显示规则、步骤与个人成绩，处理开始和退出', 'SoulUIMemories、SoulPrecisionTrial', '158开发中'),
    ('checks/ZenithPrototypeCheck/SoulPrecisionTrialCheck.cs', '精确御剑回归', '验证体系 / 试炼', '实体剑和飞刃实际轨迹、同剑去重、无效主槽、时限与成绩回读', 'SoulPrecisionTrial、SoulPrecisionTarget', '158开发中'),
    ('docs/0.3.158-精确御剑.md', '版本记录', '版本记录 / 终局', '精确御剑的靶号、分步规则、计分与验收范围', 'SoulPrecisionTrial、完整版本开发路线', '158开发中'),
    ('ZenithReborn/SoulTrialNetwork.cs', '魂域试炼网络消息', '终局 / 网络', '按连接分发三类试炼进退、命中报告和个人状态快照', 'ZenithReborn.HandlePacket、SoulTrialMode', '161开发中'),
    ('ZenithReborn/SoulSurvivalStrike.cs', '生存试炼服务器击中核验', '终局 / 网络', '近期原版打击观察、出生令牌、来源和实际服务器姿态接触', 'CavernSwordTarget、SoulSource、SoulSurvivalTrial', '159开发中'),
    ('checks/ZenithPrototypeCheck/SoulSurvivalNetworkCheck.cs', '生存试炼联机合同回归', '验证体系 / 试炼', '在隔离引擎走服务器原版打击、受伤、收到报告、断线与拥有端回执', 'SoulTrialNetwork、SoulSurvivalTrial、SoulSurvivalStrike', '159开发中'),
    ('checks/ZenithPrototypeCheck/SurvivalTrialMultiplayerCheck.cs', '生存试炼真实联机', '验证体系 / 试炼', '专服与两个图形客户端核验迟加入、独立试炼、活动中离线和同角色再连接通关', 'run_flying_multiplayer.ps1、MultiplayerFixtureSession、SoulSurvivalTrial', '159开发中'),
    ('docs/0.3.159-生存试炼联机.md', '版本记录', '版本记录 / 终局', '生存试炼专服结算、进入退出和实测边界', 'SoulTrialNetwork、完整版本开发路线', '159开发中'),
    ('ZenithReborn/SoulGauntletSnapshot.cs', '魂域连战个人快照', '终局 / 网络', '限定波次、剩余数量、休整和通关帧数的读写边界', 'SoulGauntletTrial、SoulTrialNetwork', '160开发中'),
    ('ZenithReborn/SoulTrialCombat.cs', '魂域试炼跨玩家隔离', '终局 / 网络', '按魂影或剑靶归属过滤原版NPC打击与直接伤害', 'SoulGauntletFoe、SoulPrecisionTarget、WoodBondHit、FlyingBladeMarks', '161开发中'),
    ('checks/ZenithPrototypeCheck/SoulGauntletNetworkCheck.cs', '魂域连战联机合同回归', '验证体系 / 试炼', '同地点开场、攻击过滤、断线清理、三波和回执去重', 'SoulTrialCombat、SoulGauntletSnapshot', '160开发中'),
    ('checks/ZenithPrototypeCheck/GauntletTrialMultiplayerCheck.cs', '魂域连战真实联机', '验证体系 / 试炼', '真实三端测试迟加入、攻击隔离、断线保留其他场次与重连通关', 'run_flying_multiplayer.ps1、MultiplayerFixtureSession、SoulGauntletTrial', '160开发中'),
    ('docs/0.3.160-魂域连战联机.md', '版本记录', '版本记录 / 终局', '魂影归属、波次同步、退出清场与验收边界', 'SoulGauntletTrial、完整版本开发路线', '160开发中'),
    ('ZenithReborn/SoulPrecisionSnapshot.cs', '精确御剑个人快照', '终局 / 网络', '校验步骤、标记、误击、时间和结算的短消息格式', 'SoulPrecisionTrial、SoulTrialNetwork', '161开发中'),
    ('ZenithReborn/SoulTrialStrikeLedger.cs', '试炼打击观察与匹配', '终局 / 网络', '共享原版近期受击、出生身份、合法来源和服务器碰撞姿态验证', 'SoulSurvivalTrial、SoulPrecisionTrial、CavernSwordTarget', '161开发中'),
    ('checks/ZenithPrototypeCheck/SoulPrecisionNetworkCheck.cs', '精确御剑联机合同回归', '验证体系 / 试炼', '真实引擎源首包、限幅受击、首包选靶不可改、错场号和个人快照去重', 'SoulPrecisionShot、SoulPrecisionSnapshot、SoulTrialNetwork', '161开发中'),
    ('checks/ZenithPrototypeCheck/PrecisionTrialMultiplayerCheck.cs', '精确御剑真实联机', '验证体系 / 试炼', '专服双客户端迟加入、攻击隔离、重连六步与实际实体剑、飞刃分项', 'run_flying_multiplayer.ps1、MultiplayerFixtureSession、SoulPrecisionTrial', '161开发中'),
    ('docs/0.3.161-精确御剑联机.md', '版本记录', '版本记录 / 终局', '双端靶序、选靶和碰撞复核、隔离验证边界', 'SoulPrecisionTrial、完整版本开发路线', '161开发中'),
    ('ZenithReborn/SoulBuildRecommendations.cs', '阶段构筑推荐', '配阵 / 方案', '依个人进度给续航、群攻、追击建议，校验真实持有与换入生效', 'SoulItem、SoulArmoryPreview、SoulUIBuildGuide', '154开发中'),
    ('ZenithReborn/SoulUIBuildGuide.cs', '构筑推荐页', '配阵 / 方案界面', '显示主攻和补强、持有状态、图鉴和寄宿预览入口', 'SoulBuildGuide、SoulUIPages', '154开发中'),
    ('checks/ZenithPrototypeCheck/SoulBuildGuideCheck.cs', '构筑推荐回归', '验证体系 / 构筑', '八段个人进度、缺项、真实位置、暂停与合法预览，检查物品引用保持', 'SoulBuildGuide、SoulArmoryPreview', '154开发中'),
    ('docs/0.3.154-阶段构筑推荐.md', '版本记录', '版本记录 / 配阵', '个人阶段三方向和真实寄宿预览', 'SoulBuildGuide、SoulUIBuildGuide', '154开发中'),
    ('ZenithReborn/SoulBuildNotes.cs', '角色配阵笔记', '配阵 / 方案', '按剑魂身份保存三套武器类型和剑位，实时比较可用位置，不持有物品', 'SoulItem、SoulUIBuildNotes', '153开发中'),
    ('ZenithReborn/SoulUIBuildNotes.cs', '配阵笔记页', '配阵 / 方案界面', '显示角色记录、更新确认、真实物品位置和剑位导航', 'SoulBuildNotes、SoulUIPages', '153开发中'),
    ('checks/ZenithPrototypeCheck/SoulBuildNotesCheck.cs', '配阵笔记回归', '验证体系 / 构筑', '多魂隔离、暂停与随身位置、物品引用及角色标签往返', 'SoulBuildNotes、Item、TagIO', '153开发中'),
    ('docs/0.3.153-配阵笔记.md', '版本记录', '版本记录 / 配阵', '每魂三套只读配阵记录和真实武器位置对照', 'SoulBuildNotes、SoulUIBuildNotes', '153开发中'),
    ('ZenithReborn/CandySwordRecovery.cs', '糖棒剑回甘', '肉前武器 / 治疗', '首击资格、禁疗与同魂冷却，调用原有治疗预算入口', 'EarlySwordCombat、EarlySwordRules、WoodPlayer', '152开发中'),
    ('ZenithReborn/EarlyScimitarReturn.cs', '异域弯刀牵线回刃', '肉前武器 / 弹体', '回程方向、实心墙阻挡、限程与硬像素绘制', 'EarlySwordCombat、EarlySwordRules、EarlySwordPayload', '152开发中'),
    ('docs/0.3.152-糖棒续航与弯刀回刃.md', '版本记录', '版本记录 / 肉前武器', '糖棒剑限额回复与异域弯刀回程碰撞验证', 'CandySwordRecovery、EarlyScimitarReturn、EarlySwordCheck', '152开发中'),
    ('ZenithReborn/EarlyKatanaSweep.cs', '武士刀掠阵横斩', '肉前武器 / 弹体', '按角度扫掠、墙体阻挡及像素刃光', 'EarlySwordRules、EarlySwordCombat、EarlySwordPayload', '151开发中'),
    ('docs/0.3.151-武士刀掠阵横斩.md', '版本记录', '版本记录 / 肉前武器', '武士刀横斩与墙体、原目标和主体预算验证', 'EarlyKatanaSweep、EarlySwordCheck', '151开发中'),
    ('docs/0.3.150-持续伤害环境发现.md', '版本记录', '版本记录 / 环境探索', '持续伤害死亡当帧参与登记及隔离世界修复前后对照', 'EnvironmentDotDiscovery、EnvironmentCombatCheck', '150开发中'),
    ('ZenithReborn/EnvironmentDotDiscovery.cs', '持续伤害发现登记', '环境属性 / 探索', '死亡当帧校验贡献者，按剑魂身份向拥有端同步新增发现', 'EnvironmentPlayer、WoodCombat、EnvironmentDiscovery', '162开发中'),
    ('checks/ZenithPrototypeCheck/EnvironmentDiscoveryMultiplayerCheck.cs', '持续伤害发现联机验收', '验证体系 / 环境探索', '专服正常帧结算流血，覆盖旁观端、双端实体剑实际命中、原版蠕虫分节归属', 'EnvironmentDotDiscovery、MultiplayerFixtureSession、run_flying_multiplayer.ps1', '162开发中'),
    ('docs/0.3.162-环境发现联机同步.md', '版本记录', '版本记录 / 环境探索', '世界跨帧持续伤害与贡献者剑魂发现回执的同包三端复现和验证', 'EnvironmentDotDiscovery、完整版本开发路线', '162开发中'),
    ('docs/0.3.163-环境适应与机制说明.md', '版本记录', '版本记录 / 环境探索', '共享实战倍率、适应削弱来源及主动领域的界面验证', 'EnvironmentRules、EnvironmentPlayer、EnvironmentUI', '163开发中'),
    ('ZenithReborn/EarlyMuramasaCross.cs', '村正交锋留痕', '武器 / 专属攻击', '固定落点的两条错时斩线，共用碰撞与绘制端点并受墙阻挡', 'EarlySwordRules、EarlySwordPayload、EarlySwordCombat', '164开发中'),
    ('docs/0.3.164-村正交锋留痕.md', '版本记录', '版本记录 / 武器', '村正专属交叉斩、主攻与支援来源及实际验证范围', 'EarlyMuramasaCross、EarlySwordCheck、武器全集实现覆盖', '164开发中'),
    ('ZenithReborn/EarlyLightsBaneAmbush.cs', '魔光剑幽影合刃', '武器 / 专属攻击', '实际首击点的两侧加速扫掠，统一单主体命中预算', 'EarlySwordRules、EarlySwordPayload、EarlySwordTerrain', '165开发中'),
    ('ZenithReborn/EarlySwordTerrain.cs', '短斩地形边界', '武器 / 专属攻击', '村正与魔光剑的绘制端点和攻击可达距离共用原版视线', 'EarlyMuramasaCross、EarlyLightsBaneAmbush', '165开发中'),
    ('docs/0.3.165-魔光剑幽影合刃.md', '版本记录', '版本记录 / 武器', '魔光剑专属合刃、腐林守恒及主攻支援的验收证据', 'EarlyLightsBaneAmbush、EarlySwordCheck、武器全集实现覆盖', '165开发中'),
    ('checks/ZenithPrototypeCheck/BuildNotesUiRenderCheck.cs', '配阵笔记生产界面回放', '验证体系 / 界面', '检查配阵笔记可见入口、列表滚轮、定位、确认、多魂和后续导航', 'SoulUIBuildNotes、InformationUiRenderCheck', '166开发中'),
    ('docs/0.3.166-配阵笔记操作与滚动.md', '版本记录', '版本记录 / 界面', '配阵笔记固定操作、独立列表和剑魂切换', 'SoulUIBuildNotes、BuildNotesUiRenderCheck', '166开发中'),
    ('docs/0.3.167-构筑推荐查阅与寄宿返回.md', '版本记录', '版本记录 / 界面', '构筑推荐方向选择与图鉴、寄宿预览的返回路径', 'SoulUIBuildGuide、SoulUIWeaponCatalogue、BuildNotesUiRenderCheck', '167开发中'),
    ('checks/ZenithPrototypeCheck/SoulCombatReviewWorldCheck.cs', '实战记录图形世界检查', '验证体系 / 实战反馈', '验证两场真实20秒战斗、试炼同屏和实战中止提示', 'SoulCombatReview、SoulBattleHud、run_soul_flight_world.ps1', '169开发中'),
    ('docs/0.3.168-实战记录比较与世界验收.md', '版本记录', '版本记录 / 构筑', '实战记录比较口径及两场世界证据', 'SoulCombatReview、SoulUICombatReview、SoulCombatReviewWorldCheck', '168开发中'),
    ('docs/0.3.169-实战记录战斗提示.md', '版本记录', '版本记录 / 构筑', '实战状态提示、试炼同屏与隔离世界验收', 'SoulCombatReviewHud、SoulBattleHud、SoulCombatReviewWorldCheck', '169开发中'),
    ('ZenithReborn/PhaseSwordRules.cs', '两档相位武器规则', '武器 / 相位剑', '引用两档七色图鉴组，提供共享阶段能力与色调', 'WeaponCatalogue、EarlySwordRules、SoulTraits', '170开发中'),
    ('ZenithReborn/PhaseSwordCombat.cs', '相位武器首击派发', '武器 / 相位剑', '选择自身或有效支援，按真实主槽快照与同档冷却发出剑光', 'SoulPrimaryCombat、SoulWeaponProcState、EarlySwordSpecial', '170开发中'),
    ('ZenithReborn/PhaseSwordCut.cs', '相位剑光弹体', '武器 / 相位剑', '陨石向前扫掠，晶光仅回程伤害，两档按同一截墙路径绘制和碰撞', 'PhaseSwordRules、EarlySwordTerrain、EarlySwordPayload', '170开发中'),
    ('checks/ZenithPrototypeCheck/PhaseSwordCheck.cs', '相位两档引擎专项', '验证体系 / 相位剑', '两档七色、实体剑和飞刃首击、有效支援、碰撞、地形和主体预算', 'EarlySwordCheck、PhaseSwordCut、PhaseSwordRules', '170开发中'),
    ('docs/0.3.170-两档相位剑光.md', '版本记录', '版本记录 / 武器', '两档相位剑光行为、图鉴分组与实战证据', 'PhaseSwordCombat、PhaseSwordRules、PhaseSwordCut', '170开发中'),
    ('ZenithReborn/FalconBreakerRules.cs', '猎鹰刃与毁灭刃规则', '武器 / 追斩与重斩', '集中数值、生命门槛、时序与游戏内说明', 'EarlySwordRules、SoulTraits', '171开发中'),
    ('ZenithReborn/FalconBreakerCombat.cs', '追斩与重斩派发', '武器 / 追斩与重斩', '合法首击后查找可见次目标或判断高生命原目标，再消费同魂冷却', 'SoulPrimaryCombat、SoulWeaponProvider、EarlySwordSpecial', '171开发中'),
    ('ZenithReborn/FalconWingCut.cs', '回翼追斩弹体', '武器 / 追斩与重斩', '弧形追斩、墙碰停斩和单帧扫掠', 'FalconBreakerRules、FalconBreakerEffects、EarlySwordPayload', '171开发中'),
    ('ZenithReborn/BreakerFall.cs', '镇锋重斩弹体', '武器 / 追斩与重斩', '定点预兆与砸击，左右端点截墙，共用两个主体预算', 'FalconBreakerRules、FalconBreakerEffects、EarlySwordTerrain、EarlySwordPayload', '171开发中'),
    ('ZenithReborn/FalconBreakerEffects.cs', '追斩与重斩绘制', '武器 / 追斩与重斩', '读取真实弧线和冲击端点绘制青色翼迹及暖色重刃', 'FalconWingCut、BreakerFall', '171开发中'),
    ('checks/ZenithPrototypeCheck/FalconBreakerCheck.cs', '追斩与重斩专项', '验证体系 / 武器', '检查两条组织的自身／支援、实际选靶、墙体、血量门槛与首包', 'EarlySwordCheck、FalconBreakerRules、FalconWingCut、BreakerFall', '171开发中'),
    ('docs/0.3.171-猎鹰追斩与毁灭重刃.md', '版本记录', '版本记录 / 武器', '两把剑的条件、动效、真实主槽和联机证据', 'FalconBreakerRules、完整版本开发路线', '171开发中'),
    ('ZenithReborn/SequenceBladeRules.cs', '短弯刀与钥匙剑连击规则', '武器 / 连击', '集中换靶、锁定、判定时窗、数值和显示说明', 'EarlySwordRules、SoulTraits', '172开发中'),
    ('ZenithReborn/SequenceBladePlayer.cs', '连击接触状态', '武器 / 连击', '维护每种能力的上一击、同魂、时间和服务器目标身份', 'SequenceBladeCombat', '172开发中'),
    ('ZenithReborn/SequenceBladeCombat.cs', '连击首击派发', '武器 / 连击', '短弯刀连接合法异目标落点，钥匙剑比对同一低生命主体', 'SoulPrimaryCombat、SequenceBladePlayer、CavernSwordTarget', '172开发中'),
    ('ZenithReborn/CutlassCrosscut.cs', '跳舷连斩弹体', '武器 / 连击', '连接两个落点，截墙长度用于每帧碰撞和绘制', 'SequenceBladeRules、EarlySwordTerrain、SequenceBladeEffects', '172开发中'),
    ('ZenithReborn/KeybrandSeal.cs', '破锁回击弹体', '武器 / 连击', '蓄光后结算定点回击，载荷校验原目标出生令牌', 'SequenceBladeRules、EarlySwordPayload、SequenceBladeEffects', '172开发中'),
    ('ZenithReborn/SequenceBladeEffects.cs', '短弯刀与钥匙剑表现', '武器 / 连击', '显示首次接触微光、青绿连斩和定点金色钥印', 'CutlassCrosscut、KeybrandSeal', '172开发中'),
    ('checks/ZenithPrototypeCheck/SequenceBladeCheck.cs', '短弯刀与钥匙剑专项', '验证体系 / 武器', '真实两次首击、时间边界、地形、低生命与同槽重用反例', 'EarlySwordCheck、SequenceBladeCombat、EarlySwordPayload', '172开发中'),
    ('docs/0.3.172-短弯刀与钥匙剑连击.md', '版本记录', '版本记录 / 武器', '两把连击武器的规则、表现和同包验证', 'SequenceBladeRules、完整版本开发路线', '172开发中'),
    ('checks/isolated_tml_mod_set.ps1', '隔离档配套模组准备', '验证体系 / 隔离公共', '集中工坊包路径，按正式启用清单复制联机配置及包并汇集运行回执', 'run_flying_multiplayer.ps1、run_soul_flight_world.ps1、MultiplayerModSetCheck', '172联机补验'),
    ('checks/ZenithPrototypeCheck/MultiplayerModSetCheck.cs', '实际模组装载回执', '验证体系 / 联机公共', '通过引擎实际加载清单及本地摘要核验专服、拥有者、观察者和重连进程', 'MultiplayerFixtureSession、isolated_tml_mod_set.ps1', '172联机补验'),
    ('docs/0.3.172-配套模组多人验证.md', '版本验证补记', '版本记录 / 兼容', '记录正式配套模组在实际隔离专服和客户端的场景及证据边界', 'MultiplayerModSetCheck、完整版本开发路线', '172联机补验'),
    ('checks/ZenithSaveRoundTrip/build.txt', '旧档探针模组描述', '验证体系 / 存档兼容', '以正式归档作为原生构建依赖，两个版本共用探针包', 'SaveRoundTripProbe、run_save_roundtrip.ps1', '172旧档补验'),
    ('checks/ZenithSaveRoundTrip/SaveRoundTripProbe.cs', '原生存档跨版探针', '验证体系 / 存档兼容', '隔离专服驱动角色与世界读写，并核对寄宿物品、暂停槽、个人和世界进度', 'SoulItem、SoulDifficulty、LunarSummonRecovery', '172旧档补验'),
    ('checks/run_save_roundtrip.ps1', '跨版本与备份恢复编排', '验证体系 / 存档兼容', '核验正式和候选包摘要、编排隔离专服、生成两组备份和逐阶段回执', 'ZenithSaveRoundTrip、package_install.py', '172旧档补验'),
    ('docs/0.3.172-旧档升级和回退验证.md', '版本验证补记', '版本记录 / 兼容', '记录归档旧版到候选的真实文件读写、暂停槽和备份恢复证据', 'run_save_roundtrip.ps1、完整版本开发路线', '172旧档补验'),
    ('ZenithReborn/FlyingBladeImpactEffects.cs', '飞刃命中表现', '飞刃族 / 绘制', '按实际接触坐标、方向和事件年龄绘制阶梯短闪与像素碎片，受弹幕透明度约束', 'FlyingBladeVisuals、FlyingBladeImpactState', '173开发中'),
    ('docs/0.3.173-飞刃命中表现.md', '版本记录', '版本记录 / 表现', '记录飞刃命中节拍、残影与退场以及对应运行证据', 'FlyingBladeImpactEffects、FlyingBladeRenderCheck', '173开发中'),
    ('ZenithReborn/FlyingBladePixels.cs', '飞刃像素绘制', '飞刃族 / 绘制', '普通命中与印记爆发共用像素网格和固定色板，沿用原批次', 'FlyingBladeImpactEffects、FlyingBladeMarkEffects', '174开发中'),
    ('ZenithReborn/FlyingBladeMarkEffects.cs', '印记视觉播放', '飞刃族 / 绘制', '五向波前、实际范围刻度、两档层次与有限寿命', 'FlyingBladeMarkBurst、FlyingBladeFamily、FlyingBladePixels', '174开发中'),
    ('checks/ZenithPrototypeCheck/FlyingBladeMarkRenderCheck.cs', '印记 GPU 读回', '验证体系 / 飞刃', '直接调用真实爆发表现弹幕，比较两档半径、明暗背景和寿命清场的像素', 'FlyingBladeRenderCheck、FlyingBladeMarkBurst', '174开发中'),
    ('docs/0.3.174-飞刃印记爆发表现.md', '版本记录', '版本记录 / 表现', '记录五层印记的两档表现、共享半径与真实联机证据', 'FlyingBladeMarkEffects、FlyingBladeMarkRenderCheck', '174开发中'),
    ('ZenithReborn/ColdSwordRules.cs', '双霜武器参数', '武器 / 寒霜', '统一寒霜剑双棱和冰雪镰刀两道霜环的数值与说明', 'EarlySwordRules、ColdSwordCombat', '175开发中'),
    ('ZenithReborn/ColdSwordCombat.cs', '双霜首击协调', '武器 / 寒霜', '定位真实落点、验证提供者及冷却并按主槽快照派发', 'SoulPrimaryCombat、EarlySwordSpecial', '175开发中'),
    ('ZenithReborn/ColdSwordEffects.cs', '双霜像素表现', '武器 / 寒霜', '双棱前锋与两道驻留霜环按地形约束绘制', 'FrostbrandFork、IceSickleField', '175开发中'),
    ('ZenithReborn/FrostbrandFork.cs', '双棱裂锋弹体', '武器 / 寒霜', '两条独立截墙的分岔扫掠，共用主体预算并排除原根', 'ColdSwordRules、EarlySwordTerrain、EarlySwordPayload', '175开发中'),
    ('ZenithReborn/IceSickleField.cs', '驻霜回旋弹体', '武器 / 寒霜', '首击地点固定，两道霜环分时生效并受实墙阻挡', 'ColdSwordRules、EarlySwordPayload', '175开发中'),
    ('checks/ZenithPrototypeCheck/ColdSwordCheck.cs', '双霜隔离碰撞', '验证体系 / 武器', '自身与支援两路径、首包快照、同魂冷却、双棱截墙、霜环内外圈与预算', 'EarlySwordCheck、ColdSwordCombat', '175开发中'),
    ('docs/0.3.175-寒霜剑与冰雪镰刀.md', '版本记录', '版本记录 / 武器', '记录寒霜剑与冰雪镰刀玩法、参数和验收', 'ColdSwordRules、完整版本开发路线', '175开发中'),
    ('ZenithReborn/EnvironmentDotResolution.cs', '原生持续伤害致死入口', '环境之力 / 发现', '跟踪原生回复扣减进入根节点无互动致死的上下文，排除同帧直接击败', 'EnvironmentDotDiscovery、Terraria.NPC', '176开发中'),
    ('docs/0.3.176-环境击败归属.md', '版本记录', '版本记录 / 环境', '记录同帧直接击败回归、混合持续伤害及分节结算', 'EnvironmentDotResolution、完整版本开发路线', '176开发中'),
    ('checks/reproducible_build.py', '可复现生产构建', '验证体系 / 发布', '固定 .NET SDK、源路径和隔离配置，使用 tModLoader 原生封装并整理本模组包', 'ZenithReborn.csproj、tmod_archive、run_wood_checks.ps1', '177开发中'),
    ('checks/source_archive.py', '确定性源码归档', '验证体系 / 发布', '固定 ZIP 路径顺序、时间、权限和压缩，复用发布素材排除规则', 'package_install.py、reproducible_build.py', '177开发中'),
    ('docs/0.3.177-可复现构建.md', '版本记录', '版本记录 / 发布', '记录可复现构建入口、工具链、产物摘要和实际运行验收', 'reproducible_build.py、source_archive.py', '177开发中'),
    ('ZenithReborn/EnvironmentDiscovery.cs', '自然环境发现提示', '环境属性 / 探索', '集中提供21环境自然发现地点及新增收藏名称', 'EnvironmentRules、EnvironmentAttributes、EnvironmentUI、EnvironmentPlayer', '147开发中'),
    ('docs/0.3.149-短锋实际命中修复.md', '版本记录', '版本记录 / 肉前武器', '短锋首次主命中触发、左右多距离实际碰撞与验证边界', 'EarlySwordCombat、EarlyGladiusThrust、EarlySwordCheck', '149开发中'),
    ('docs/0.3.148-罗马短剑突刺.md', '版本记录', '版本记录 / 肉前武器', '罗马短剑突刺、支援来源及环境反馈边界的实现与验证', 'EarlyGladiusThrust、EarlySwordRules、EnvironmentDiscovery', '148开发中'),
    ('ZenithReborn/EarlyGladiusThrust.cs', '罗马短剑短锋突刺', '肉前武器 / 弹体', '短程刺出与收势、单目标和像素绘制，伤害及来源由肉前载荷管理', 'EarlySwordRules、EarlySwordPayload、EarlySwordSpecial', '148开发中'),
    ('ZenithReborn/AntlionSandTooth.cs', '颌骨剑砂牙弹体', '肉前武器 / 弹体', '短程抛射、轻微下坠与像素砂牙绘制；来源与命中预算由肉前载荷管理', 'EarlySwordRules、EarlySwordPayload', '146开发中'),
    ('ZenithReborn/EarlyVolcanoFlash.cs', '火山无伤短闪', '肉前武器 / 表现', '火山主命中后的短暂同步视觉，不参与伤害与主攻收益', 'EarlySwordCombat、SoulSource', '146开发中'),
    ('docs/0.3.145-永夜护弧.md', '版本记录', '版本记录 / 主线合成剑', '永夜护弧实现、同包隔离及九场景联机和UI证据', '完整版本开发路线、MainlineSwordRules', '145开发记录'),
    ('docs/0.3.146-颌骨剑砂牙.md', '版本记录', '版本记录 / 肉前武器', '颌骨剑砂牙实现、同包隔离图形与局部多人证据及失败边界', '完整版本开发路线、AntlionSandTooth', '146开发记录'),
    ('ZenithReborn/MainlineSwordSpecial.cs', '主线能力释放协调', '主线合成剑 / 战斗', '按实际提供者冷却释放永夜护弧、夜弧、旋刃、破晓和泰拉核心，保留出生D与来源', 'SoulPrimaryCombat、SoulWeaponProcState', '145永夜开发中'),
    ('ZenithReborn/MainlineSwordPayload.cs', '主线弹体具名载荷', '主线合成剑 / 网络', '管理五种原生弹体的角色、主体预算、免疫、穿甲与出生快照，保留原生运动和贴图', 'MainlineConfluence、SoulPrimaryCombat', '145永夜开发中'),
    ('ZenithReborn/SoulWeaponProvider.cs', '具名武器提供资格', '共享战斗 / 来源', '只从有效主槽或支援解析能力提供者，排除暂停和取回物品', 'SoulItem.TraitMains、SoulItem.TraitSupports', '既有半成品，未验收'),
    ('checks/flying_contract_evidence.py', '飞刃合同证据', '验证体系 / 发布', '五场景真实三端来源/逐身份账本/退场/5000归来与96帧尺寸淡出；严格PNG摘要解码', 'catalogue_evidence、release_evidence', '142分级通过，见版本记录'),
    ('checks/ZenithPrototypeCheck/FlyingContractMultiplayerCheck.cs', '飞刃合同真实多人', '验证体系 / 飞刃合同', '五场景实际主槽/合法尺寸词缀、断锋3/5/解除、旧新轮退场、5000旅程与归来留锋；三端只读采样', 'FlyingBladeHitRelay、MultiplayerFixtureSession', '142五场景真实三端通过'),
    ('ZenithReborn/FlyingBladeHitRelay.cs', '飞刃命中报告', '飞刃族 / 网络', '全阶action15序号/ownerTick与旧13固定帧，真实身份/接触、按段去重/按根断锋与印记；不接管伤害包', 'FlyingBladeCombat、FlyingBladeMarks、ZenithReborn.HandlePacket', '142专项通过'),
    ('checks/ZenithPrototypeCheck/FlyingContractsCheck.cs', '四合同引擎检查', '验证体系 / 飞刃合同', '实际Damage限次、Begin旧新轮、森林与尺寸首包、Range/5000双程与取消超时', 'FlyingBladeShot、EarlySwordCheck', '142专项通过'),
    ('checks/ZenithPrototypeCheck/FlyingContractProtocolCheck.cs', '扩展兼容检查', '验证体系 / 飞刃合同', '旧141前缀/18字节可选扩展、逐字节截短与短尾归属、不复活已取消状态', 'FlyingBladeFlight、FlyingBirthCheck', '142专项通过'),
    ('checks/ZenithPrototypeCheck/FlyingHitRelayCheck.cs', '命中报告检查', '验证体系 / 飞刃合同', 'server不代owner伤害、3/5/解除、7/8帧、非法来源与根代独立/别名', 'FlyingBladeHitRelay', '142专项通过'),
    ('checks/ZenithPrototypeCheck/FlyingContractRenderCheck.cs', '飞刃合同GPU', '验证体系 / 飞刃合同', '两武器明暗/1与固定1.5缩放、自然三阶段及实际Retire八帧/碰撞/图片摘要', 'FlyingBladeVisuals、FlyingBladeShot', '142同包96帧GPU通过'),
    ('checks/run_menu_render.ps1', '菜单回放启动', '验证体系 / 图形公共', '共享隔离包/配置/工坊与正常退出，互斥UI/旧飞刃45/飞刃合同96三入口', 'run_information_ui_render.ps1、FlyingContractRenderCheck', '142同包三入口正常退出'),

    ("ZenithReborn/FlyingBladeFlight.cs", "飞刃出生旅程", "飞刃族 / 出生", "共享Reach选点、族基础/扩展行程与动态寿命、宿主环境Scale，首包快照与非法输入收敛", "FlyingBladeHand、FlyingBladeShot、SoulPrimarySpawn", "142分级通过，见版本记录"),
    ("docs/0.3.142-飞刃诅咒与出生成长.md", "版本记录", "版本记录 / 飞刃", "断锋真实命中、旧轮归鞘取消、范围/尺寸出生快照与森林伤害消费", "完整版本开发路线、FlyingBladeFlight", "142已安装，完整路线继续"),
    ('checks/cavern_sword_evidence.py', '双剑发布证据', '验证体系 / 发布', '四场景同魂/真实来源、权威授控与实际收发包/原根追斩/图片；旧专项隔离', 'catalogue_evidence、release_evidence', '141同包通过'),
    ('checks/ZenithPrototypeCheck/CavernSwordRenderCheck.cs', '短斩GPU测量', '验证体系 / 表现', '实际生产绘制的明暗背景/预兆与出刀，测量像素边界并绑定图片SHA', 'CavernSwordEffects、InformationUiRenderCheck', '141六帧通过'),

    ('checks/catalogue_evidence.py', '图鉴图片证据', '验证体系 / 发布', '逐剑图鉴布局矩阵与真实PNG解码/尺寸/摘要共用检查', 'early_sword_evidence、cavern_sword_evidence', '141开发中'),
    ('checks/mainline_multiplayer_evidence.py', '主线剑多人证据', '验证体系 / 主线合成剑', '按同一弹体身份对照真实三端来源及包哈希', 'MainlineSwordMultiplayerCheck', '开发中'),
    ('checks/antlion_evidence.py', '颌骨剑多人证据', '验证体系 / 肉前武器', '核对真实三端共同砂牙身份、实际命中、来源和截图摘要', 'EarlySwordMultiplayerCheck、release_evidence', '146开发中'),
    ('checks/volcano_flash_evidence.py', '火山短闪多人证据', '验证体系 / 肉前武器', '区分实际火山命中和三端无伤短闪身份、来源与截图', 'EarlyVolcanoFlash、release_evidence', '146开发中'),
    ('checks/lifecycle_evidence.py', '连接生命周期证据', '验证体系 / 多人', '核对飞刃和剑灵迟加入、断线清理、其他玩家正对照及同包重连', 'FlyingLifecycleMultiplayerCheck、LivingLifecycleMultiplayerCheck、release_evidence', '146开发中'),
    ('checks/ZenithPrototypeCheck/AntlionSandRenderCheck.cs', '砂牙图形检查', '验证体系 / 肉前武器', '在明暗背景与不同方向实际调用生产砂牙绘制并检查边界', 'AntlionSandTooth、InformationUiRenderCheck', '146开发中'),
    ('checks/ZenithPrototypeCheck/EarlyVolcanoRenderCheck.cs', '火山短闪图形检查', '验证体系 / 肉前武器', '明暗背景下逐帧实际绘制无伤短闪并验证边界', 'EarlyVolcanoFlash、InformationUiRenderCheck', '146开发中'),
    ('checks/ZenithPrototypeCheck/MainlineSwordMultiplayerCheck.cs', '主线剑多人夹具', '验证体系 / 主线合成剑', '九阶段自身与支援、合流的真实专服双客户端采样', 'MultiplayerFixtureSession、MainlineSwordPayload', '开发中'),
    ('checks/ZenithPrototypeCheck/MainlineSwordCheck.cs', '主线剑专项', '验证体系 / 主线合成剑', '实体剑和飞刃派发、来源、伤害、合流及网络载荷反例', 'MainlineSwordSpecial、MainlineSwordPayload', '隔离验证中'),
    ('checks/ZenithPrototypeCheck/NativeMainlineCheck.cs', '主线原生弹体专项', '验证体系 / 主线合成剑', '原生弹体更新、命中、碰撞与寿命的隔离引擎对照', 'Projectile.Update、MainlineSwordRules', '隔离验证中'),
    ('checks/ZenithPrototypeCheck/CavernSwordCheck.cs', '双剑引擎专项', '验证体系 / 洞穴双剑', '真实派发/130断言、骨控协议正反例、首击迁移和远剑影回归、锁定追斩取消', 'CavernSwordRules、BoneSwordRelay、EarlySwordCheck', '141专项130通过'),
    ('checks/ZenithPrototypeCheck/CavernSwordMultiplayerCheck.cs', '双剑真实多人', '验证体系 / 洞穴双剑', '四阶段真实发射/物品迁移，权威控制及原根追斩；只读测量生产PostAI及NPC收发状态', 'MultiplayerFixtureSession、CavernSwordTarget、CavernBloodCut', '真实失败已记录，修复复测中'),
    ('docs/0.3.141-洞穴双剑与权威断步.md', '版本记录', '版本记录 / 洞穴双剑', '骨剑权威断步/出生Token及屠刀追斩、共享预算归属与分级证据', 'CavernSwordRules、完整版本开发路线', '141开发中'),

    ('ZenithReborn/BoneSwordRelay.cs', 'BoneSwordRelay', '战斗 / 权威请求', '骨剑action14仅带真实主攻/目标出生令牌，服务端重判来源/资格/抗控与预算', 'CavernSwordRules、SoulPrimaryCombat、SoulSource', '141开发中'),
    ('ZenithReborn/CavernSwordTarget.cs', 'CavernSwordTarget', '洞穴武器 / 目标', '权威出生Token同步与12/6帧水平断步、150帧共享抗控', 'CavernSwordRules、SoulPrimaryCombat、SoulSource', '141开发中'),
    ('ZenithReborn/CavernSwordRules.cs', 'CavernSwordRules', '洞穴武器 / 规则', '骨剑/屠刀的参数、有效提供条件和说明唯一来源', 'CavernSwordRules、SoulPrimaryCombat、SoulSource', '141开发中'),
    ('ZenithReborn/CavernSwordCombat.cs', 'CavernSwordCombat', '洞穴武器 / 命中', '公共首击协调后的骨控请求与原主体半血追斩出生', 'CavernSwordRules、SoulPrimaryCombat、SoulSource', '141开发中'),
    ('ZenithReborn/CavernBloodCut.cs', 'CavernBloodCut', '洞穴武器 / 弹体', '延迟10帧后只斩原根一次，出生令牌/越距/死亡/换魂取消与短像素表现', 'CavernSwordRules、SoulPrimaryCombat、SoulSource', '141开发中'),
    ('ZenithReborn/CavernSwordEffects.cs', 'CavernSwordEffects', '洞穴武器 / 表现', '仅绘制实际短控窗口的脚边骨色夹线', 'CavernSwordRules、SoulPrimaryCombat、SoulSource', '141开发中'),

    ("checks/early_sword_evidence.py", "四剑发布证据", "验证体系 / 发布", "四剑16场景图片解码/摘要与8种真实多人场景的同魂来源检查；与旧飞刃证据分开", "release_evidence.py、package_install.py", "140已实测"),
    ("checks/ZenithPrototypeCheck/MultiplayerFixtureSession.cs", "多人只读会话", "验证体系 / 联机公共", "共享真实连接、稳定魂身份、包摘要及回缓冲，不持有战斗场景", "FlyingBladeMultiplayerCheck、EarlySwordMultiplayerCheck", "140同包实测通过"),
    ("checks/ZenithPrototypeCheck/EarlySwordMultiplayerCheck.cs", "四剑真实多人", "验证体系 / 肉前四剑", "七目标/4000服务器同步帧，自身与支援八case，实际命中分解/来源/两端图片与同包绑定", "MultiplayerFixtureSession、EarlySwordPayload、run_flying_multiplayer.ps1", "140同包实测通过"),
    ("checks/ZenithPrototypeCheck/EarlySwordCheck.cs", "四剑引擎专项", "验证体系 / 肉前四剑", "真实实体/飞刃时机、首次预算、来源/暴击/支援/冷却/残缺、首包与主体上限", "EarlySwordRules、EarlySwordPayload、SoulWeaponProcState", "140引擎验证通过"),
    ("ZenithReborn/EarlySwordRules.cs", "肉前单剑规则", "肉前武器 / 规则", "九剑类型、触发时机、自身/支援参数与说明的唯一真源，不另增种族", "EarlySwordSpecial、EarlySwordCombat、SoulTraits、SoulUIWeaponCatalogue", "146开发中"),
    ("ZenithReborn/SoulWeaponProcState.cs", "四剑状态", "肉前武器 / 预算", "同玩家同魂/提供武器冷却及每个真实主攻实例的一次命中预算，过期回收，不靠换持物重置", "EarlySwordRules、EarlySwordCombat、EarlySwordSpecial", "140开发中"),
    ("ZenithReborn/EarlySwordSpawn.cs", "衍生出生上下文", "肉前武器 / 来源", "首包前携提供者与排除主体，继承真正主槽而非冒用支援类型", "EarlySwordPayload、SoulSource", "140开发中"),
    ("ZenithReborn/EarlySwordPayload.cs", "衍生命中合同", "武器 / 衍生载荷", "具名单剑共用：首包类型、原目标排除、原生独立免疫和不同主体预算", "EarlySwordSpawn、EarlySwordRules、SoulPrimaryCombat.IndependentHit", "171开发中"),
    ("ZenithReborn/EarlySwordSpecial.cs", "四剑释放", "肉前武器 / 释放", "既有释放节点的冰箭与草叶；原版已核验AI，伤害沿真实主槽快照", "SoulWeaponSpecial、EarlySwordRules、SoulWeaponProcState", "140开发中"),
    ("ZenithReborn/EarlySwordCombat.cs", "肉前单剑命中协调", "肉前武器 / 命中", "肉前具名武器首次实际主命中派发攻击或治疗，归属与残缺检查、同魂冷却协调", "SoulPrimaryCombat、SoulPrimaryHitBudget、EarlySwordPayload", "146开发中"),
    ("ZenithReborn/EarlyCactusNeedle.cs", "棘刺弹体", "肉前武器 / 表现", "共享距离/速度推导寿命，直线单穿与当前批次硬像素尖棘；不切换材质状态", "EarlySwordRules、EarlySwordPayload", "140开发中"),
    ("ZenithReborn/SoulWeaponTooltips.cs", "四剑提示", "肉前武器 / 说明", "物品提示读取规则真源，定宽换行，不复制能力或伤害计算", "EarlySwordRules", "140开发中"),
    ("ZenithReborn/EarlySwordEffects.cs", "四剑声音", "肉前武器 / 表现", "提供者每次触发一次短促原版声音，与子弹数量分离，服务端不播放", "EarlySwordCombat、EarlySwordSpecial", "140开发中"),
    ("checks/ZenithPrototypeCheck/EarlySwordNativeCheck.cs", "四剑引擎检查", "验证体系 / 肉前四剑", "复用实际ItemCheck并捕获OnSpawn参数，刷新冰箭/草叶/火山的原版弹体及真实Update生命周期", "LivingMeleeMatrix.Trial、Projectile.Update", "140引擎验证通过"),
    ("docs/0.3.140-肉前四剑与原生行为.md", "版本记录", "版本记录 / 肉前四剑", "四剑实际内容、原生行为刷新、职责与分级验收", "完整版本开发路线、武器全集实现覆盖", "开发中"),
    ("ZenithReborn/FlyingBladeBirth.cs", "出生快照", "飞刃族 / 诅咒", "每把固定偏锋/薄刃结果，复用唯一随机入口与上界，首包/更新包读写及非法输入收敛", "SoulDeviation、SoulThinblade、SoulPrimarySpawn、FlyingBladeShot", "139已验收；分级证据见记录"),
    ("checks/ZenithPrototypeCheck/FlyingBirthCheck.cs", "出生引擎夹具", "验证体系 / 飞刃诅咒", "真实Launch逐把出生、方向、概率阶段、网络快照与实际残缺命中保护", "FlyingBladeBirth、FlyingBladeHand", "139已验收；分级证据见记录"),
    ("checks/ZenithPrototypeCheck/FlyingBreachCheck.cs", "穿界引擎夹具", "验证体系 / 飞刃诅咒", "五项实际AI及Damage：出生墙内、出墙布防、横穿、一生一次、原缓入门限", "FlyingBladeCombat、SoulTerrain、SoulBreach", "139已验收；分级证据见记录"),
    ("checks/ZenithPrototypeCheck/FlyingBirthServerCheck.cs", "出生服务端夹具", "验证体系 / 飞刃诅咒", "木质/腐林/环境/印记四类真实接收帧，各有有效与残缺正反例", "SoulPrimaryCombat.IsThinbladeDisabled、WoodCombat、WoodBondRelay、EnvironmentPlayer、FlyingBladeMarks", "139已验收；分级证据见记录"),
    ("docs/0.3.139-飞刃出生诅咒与穿界.md", "版本记录", "版本记录 / 飞刃诅咒", "出生与首包合同、穿界布防、服务端残缺上报拒绝及分级证据", "完整版本开发路线", "139已验收；分级证据见记录"),
    ("ZenithReborn/SoulWeaponSpecial.cs", "共享专属射弹", "战斗 / 材料武器", "实体剑/飞刃共用十材料与支援专属派发，沿用来源快照/冷却，修养蜂人早退和星怒方向", "SoulBlade、FlyingBladeCombat、SoulPlayer、WoodPlayer", "138已验收；分级证据见记录"),
    ("ZenithReborn/WoodBondRelay.cs", "羁绊中继", "木质族 / 网络", "独立action12收发、魔光/永夜映射，核对真实魂/主槽/序号/弹幕与当前持魂，不接受客户端D", "SoulSource.TryResolve、WoodBondCore/Forge/Rot/Ember", "138已验收；分级证据见记录"),
    ("checks/ZenithPrototypeCheck/SwordSpecialCheck.cs", "专属引擎夹具", "验证体系 / 材料武器", "115项实际实体剑/飞刃AI生成、9把材料武器、快照/来源/单次/支援冷却/旁观保护与星怒方向", "SoulWeaponSpecial、FlyingBladeCombat", "138已验收；分级证据见记录"),
    ("checks/ZenithPrototypeCheck/WoodBondContractCheck.cs", "木质合同夹具", "验证体系 / 木质", "73项真实主攻凋蚀、灰烬主体去重、独立免疫与NPC禁伤、服务器正反帧", "WoodBondRelay、SoulSource.TryResolve", "138已验收；分级证据见记录"),
    ("docs/0.3.138-跨族专属射弹与木质合同.md", "版本记录", "版本记录 / 跨族合同", "既定规格纠偏、共享专属射弹、木质来源重判和直伤广播、分级验证", "完整版本开发路线、武器全集实现覆盖", "138已验收；分级证据见记录"),

    ("docs/武器全集实现覆盖.md", "冻结覆盖表", "内容制作 / 武器全集", "冻结136提交21e8e5c逐项核对91项103类型，区分具名规则/局部与漂移/代理/待专属；两处规格反证和下一批制作组", "WeaponCatalogue、完整版本开发路线", "已核对；非最终验收"),
    ("ZenithReborn/SoulJourney.cs", "旅程模型", "成长 / 引导", "基于当前剑魂事实组织可执行目标，真实主攻、魂芯、主线、复生缺项与探索续接，不保存额外任务进度", "SoulProgress、SoulItem、EnvironmentRules", "候选验证中"),
    ("ZenithReborn/SoulMemoryStories.cs", "六章叙事", "成长 / 封印记忆", "按真实个人铭刻阶段提供回忆，旧档解咒能力与叙事进度分离", "SoulBossUnlockView", "候选验证中"),
    ("ZenithReborn/SoulUIJourney.cs", "UI partial", "成长 / 操作", "旅程卡导航/原魂芯入口、共享章节排版；封印焦点延迟到新分组完成测量后定位，不用旧路线高度裁剪", "SoulJourney、SoulMemoryStories、SoulUIMemories", "候选验证中"),
    ("checks/ZenithPrototypeCheck/SoulJourneyCheck.cs", "旅程夹具", "验证体系 / 成长", "94项目标条件、真实普通主槽、永久复生、六章全组合、旧档能力与快照只读检查", "SoulJourney、SoulMemoryStories", "候选验证中"),
    ("checks/ZenithPrototypeCheck/JourneyUiRenderCheck.cs", "生产UI回放", "验证体系 / 成长", "捕获生产命中框后点击五类旅程入口；10个临时场景及窄屏末组连续帧目标可见性，读取快照不变", "InformationUiRenderCheck", "候选验证中"),
    ("docs/0.3.137-旅程指引与封印记忆.md", "版本记录", "版本记录 / 成长", "旅程操作路径、六章记忆、窄屏定位修复与9055项/生产GPU/独立复核和备份安装", "完整版本开发路线", "已安装"),

    ("ZenithReborn/SoulProjectileTraffic.cs", "创建流量预算", "联机 / 剑魂来源", "服务器核验真实主槽、类型和伤害边界后按独立配额退回一次原版新实体计数；更新/非法/超额不退，不改阈值", "SoulSource.ReceiveExtraAI、SoulSpawnQuota", "本轮修复"),
    ("checks/ZenithPrototypeCheck/SoulProjectileTrafficCheck.cs", "创建流量夹具", "验证体系 / 联机", "令牌恢复/突发上限、真实首包一次计数、更新不重退、伪造/负槽号/错序号/异常伤害拒绝与原阈值保留", "SoulProjectileTraffic、SoulSource", "本轮实现"),
    ("ZenithReborn/PrehardOreTypes.cs", "肉前矿石资料", "矿石族 / 肉前", "16项短阔剑资料、有效寄宿位掩码与整数帧参数", "SoulTraits、SoulUIWeaponCatalogue、PrehardOreCombat", "本轮实现"),
    ("ZenithReborn/PrehardOreCombat.cs", "肉前矿石战斗", "矿石族 / 肉前", "主攻穿甲/暴击/弱化与合法命中、真实来源附属伤害和回火", "SoulPrimaryCombat、SoulSource", "本轮实现"),
    ("ZenithReborn/PrehardOreState.cs", "短时纯状态", "矿石族 / 肉前", "铁护额度与同魂冷却、原来源主槽回火的时效和单次消费", "PrehardOrePlayer、BlessingHost", "本轮实现"),
    ("ZenithReborn/PrehardOrePlayer.cs", "玩家生命周期", "矿石族 / 肉前", "合法主攻授盾、换魂清除、实际受伤后消费而非预览消费", "PrehardOreState、PrehardOreGuard", "本轮实现"),
    ("ZenithReborn/PrehardOreGuard.cs", "增益显示", "矿石族 / 肉前", "铁护图标与剩余额度说明，不反向授予状态或保存", "PrehardOrePlayer", "本轮实现"),
    ("ZenithReborn/PrehardOreWood.cs", "跨族连接", "矿石族 / 木质", "催化每四次新快照与淬毒众彩自有强度，不放大转移预算", "WoodCombat", "本轮实现"),
    ("ZenithReborn/PrehardOreTooltips.cs", "物品提示", "矿石族 / 资料", "读取同一16剑权威说明并换行显示", "PrehardOreTypes", "本轮实现"),
    ("checks/ZenithPrototypeCheck/PrehardOreCheck.cs", "肉前矿石夹具", "验证体系 / 矿石", "74项有效槽、来源隔离、实际修饰器、铁护、快照及网络边界", "PrehardOreCombat、WoodCombat、Check", "本轮实现"),
    ("docs/0.3.136-肉前矿石十六剑.md", "版本记录", "版本记录 / 肉前矿石", "首版16剑规则、职责归属与分级证据", "PrehardOreTypes、完整版本开发路线", "本轮实现"),

    ("ZenithReborn/SoulSource.cs", "GlobalProjectile 来源总线", "战斗 / 来源", "剑魂身份与武器/序号/槽号、衍生继承、环境首击与通用乘区；网络首包调用独立创建预算", "SoulPrimaryCombat、SoulPrimarySpawn、EnvironmentPlayer", "本轮拆出"),
    ("ZenithReborn/SoulPrimarySpawn.cs", "物品来源上下文", "战斗 / 生成", "继承原版ItemUse并携带真实寄宿对象、实体剑选点、飞刃出生快照，在首包前应用", "SoulItem.EmitBlade、SoulBlade、FlyingBladeHand、SoulSource", "159开发中"),
    ("ZenithReborn/SoulPrimaryCombat.cs", "主攻协调", "战斗 / 命中", "实体剑与飞刃共用的主攻识别、生成来源绑定、木矿/落星/祝福派发；不接管运动和碰撞预算", "SoulBlade、FlyingBladeCombat、各族命中入口", "本轮拆分"),
    ("ZenithReborn/FlyingBladeCombat.cs", "飞刃主攻预算", "飞刃族 / 交互", "逐根实际正伤害次数与断锋门、报告按段拒重放、独立首击收益与矿石资格、祝福生命周期", "SoulPrimaryCombat、FlyingBladeShot", "本轮实现"),
    ("checks/ZenithPrototypeCheck/FlyingBladeCrossCheck.cs", "飞刃混编夹具", "验证体系 / 飞刃", "真实槽位/重复类型来源、木质/支援/百炼/落星/充能/环境、重复帧与多敌人预算及衍生排除", "SoulPrimaryCombat、FlyingBladeCombat", "本轮实现"),
    ("docs/0.3.135-主攻来源与飞刃跨族.md", "版本记录", "版本记录 / 跨族", "来源与命中协调拆分、飞刃首击预算、真实主槽首包及分级证据", "SoulPrimaryCombat、FlyingBladeCombat", "已安装"),
    ("checks/release_evidence.py", "Python 发布证据", "验证体系 / 发布", "按包哈希匹配生产UI与三进程联机，拒绝失败/端数模式身份异常；铁护DoT需三端快照与实际抵挡及创建预算证据", "package_install.py", "本轮实现"),
    ("docs/0.3.134-飞刃印记与武器图鉴.md", "版本记录", "版本记录 / 飞刃与图鉴", "印记、8/10把阶位、首包与爆发广播修复、91项图鉴和分级验收记录", "FlyingBladeMarks、WeaponCatalogue、完整版本开发路线", "已安装；分级证据见版本记录"),
    ("ZenithReborn/WeaponCatalogue.cs", "C# 权威资料", "武器全集 / 资料", "正式91项武器与103种物品类型、阶段和获取提示；相位颜色合组，真实持有只读查询", "SoulUIWeaponCatalogue、WeaponFamilyTags", "本轮实现"),
    ("ZenithReborn/SoulUIWeaponCatalogue.cs", "UI partial", "武器全集 / 界面", "独立武器图鉴页面，持有/有效寄宿/缺项与阶段筛选，固定列表详情分别滚动", "WeaponCatalogue、SoulUIPages、SoulInfoLayout", "本轮实现"),
    ("checks/ZenithPrototypeCheck/WeaponCatalogueCheck.cs", "名册夹具", "验证体系 / 武器全集", "91项边界、103类型可寄宿、颜色合组、两例外、暂停槽持有与查询不改物品", "WeaponCatalogue、Check", "本轮实现"),
    ("ZenithReborn/FlyingBladeImpactState.cs", "C# 事件状态", "飞刃族 / 网络", "逐弹幕命中事件序号、年龄、位置与方向；拒绝重复、旧序号、过期回放及非法坐标", "FlyingBladeShot、FlyingBladeVisuals", "本轮实现"),
    ("ZenithReborn/FlyingBladeMarkLedger.cs", "C# 纯状态", "飞刃族 / 印记", "逐根敌人的玩家/剑魂隔离账本，五层触发、三秒续期、三十帧爆发冷却、逐飞刃八帧节流", "FlyingBladeMarks、FlyingBladeMarkCheck", "本轮实现"),
    ("ZenithReborn/FlyingBladeMarks.cs", "GlobalNPC + 网络入口", "飞刃族 / 印记", "印记同步、范围直伤与根实体去重；旧OnHit/Receive转发FlyingBladeHitRelay，不复制通用报告协议", "ZenithReborn.HandlePacket action 13、FlyingBladeShot、FlyingBladeMarkBurst", "本轮实现"),
    ("ZenithReborn/FlyingBladeMarkBurst.cs", "纯表现 ModProjectile", "飞刃族 / 绘制", "服务端广播无伤害播放弹幕，本地按年龄绘制并触发一次声音", "FlyingBladeMarks、FlyingBladeMarkEffects", "174开发中"),
    ("checks/ZenithPrototypeCheck/FlyingBladeNetworkCheck.cs", "字节流夹具", "验证体系 / 飞刃", "命中事件去重、过期、乱序、零方向和非法坐标隔离检查", "FlyingBladeImpactState", "本轮实现"),
    ("checks/ZenithPrototypeCheck/FlyingBladeMarkCheck.cs", "印记夹具", "验证体系 / 飞刃", "账本来源隔离、阈值/过期/冷却、真实范围伤害、无递归表现、客户端拒绝结算", "FlyingBladeMarks、FlyingBladeMarkLedger", "本轮实现"),
    ("checks/ZenithPrototypeCheck/FlyingBladeMultiplayerCheck.cs", "三进程联机夹具", "验证体系 / 飞刃", "专用隔离世界的服务器、拥有者、旁观者驱动与固定目标；真实连接验证旋转、爆发及命中事件", "checks/run_flying_multiplayer.ps1", "验收中"),
    ("checks/run_flying_multiplayer.ps1", "PowerShell 联机编排", "验证体系 / 飞刃", "复制旧隔离档，启动本地专用服务器和两个图形客户端，收集三端记录并正常退出", "FlyingBladeMultiplayerCheck", "验收中"),
    ("docs/完整版本开发路线.md", "产品开发总路线", "完整版本 / 规划", "用户纠正后的完整内容范围 C01–C12：武器全集、全程成长、攻击组织、探索、终局试炼与发布标准", "docs/后续开发清单.md", "开发主目标"),
    ("docs/后续开发清单.md", "开发工作台", "开发计划", "全权开发后的剩余实现、发布验证与推进顺序；每项保留完成状态和证据边界", "CODEBUDDY.md、docs/CHANGELOG.md", "持续维护"),
    ("docs/0.3.133-飞刃状态同步与生命周期.md", "版本记录", "版本记录 / 飞刃", "飞刃阶段同步、拥有者失效、蓄刃身份与容量收敛、中文缺口修订及证据边界", "FlyingBladeShot、FlyingBladeHand、FlyingBladeCheck", "本轮实现"),
    ("checks/ZenithPrototypeCheck/FlyingBladeRenderCheck.cs", "GPU 固定输入回放", "验证体系 / 飞刃",
     "ZENITH_FLYING_BLADE_GPU 回放两把剑的明暗飞出、自旋、收回，并核对命中像素格、方向、年龄和透明度，输出 45 帧加 6 张专项与包摘要",
     "FlyingBladeVisuals、FlyingBladeShot.Stage", "已编译；GPU 结果见本轮记录"),
    # --- 仓库根 ---
    ("AGENTS.md", "Markdown 硬规则 + 版本状态流水",
     "仓库根", "不可让渡的硬规则与逐版本状态：每条记录安装版本、验证证据等级、未验证面；新版本往顶部追加，旧内容降级为历史",
     "CODEBUDDY.md 用 `@AGENTS.md` 导入；docs/CHANGELOG.md、docs/AGENTS状态历史.md", "人工补写"),
    ("CODEBUDDY.md", "Markdown 项目入口",
     "仓库根", "CodeBuddy 的项目入口：环境事实、目录职责、命令、权威顺序（源码 > 文档 > 记忆）、协作偏好与文档指针",
     "AGENTS.md、README.md、.codebuddy/rules/", "人工补写"),
    ("README.md", "Markdown 面向人的说明",
     "仓库根", "面向玩家的功能说明与验证证据分级（编译 / 服务端夹具 / 无图形客户端验证），并声明“注释必须中文”的协作规则",
     "docs/CHANGELOG.md、artifacts/install-result.json", "人工补写"),
    (".gitattributes", "Git 属性",
     "仓库根", "统一换行策略（`* text=auto`，源码与文本强制 LF）并声明 `*.tmod`/`*.png` 为二进制，避免跨平台 diff 污染",
     "需与新目录中的二进制资产同步", "人工补写"),
    (".gitignore", "Git 忽略规则",
     "仓库根", "忽略 `**/bin/`、`**/obj/`、7 个 `*-profile/`、`*-playtest/` 隔离运行目录；这些目录同样被 checks/map_audit.py 排除出索引分母",
     "与 checks/map_audit.py 的排除规则必须一致", "人工补写"),
    # --- 模组元数据 ---
    ("ZenithReborn/description.txt", "tModLoader 模组描述",
     "工程元数据", "模组列表里显示的描述文本，随版本手写更新（当前停在 0.3.112 的玻璃材质说明，落后于 build.txt 的 0.3.131）",
     "ZenithReborn/build.txt（版本号在此）、README.md", "人工补写"),
    # --- 夹具工程资产 ---
    ("checks/ZenithPrototypeCheck/Assets/Baselines/SwordFlow0379.fxc", "编译后的像素着色器（二进制）",
     "夹具资产·基线", "0.3.79 剑流的冻结基线着色器，仅供隔离 GPU 对照读回，不接入生产模组",
     "provenance.json、checks/run_archived_vfx_capture.ps1", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/Baselines/SwordFlow0380.fxc", "编译后的像素着色器（二进制）",
     "夹具资产·基线", "0.3.80 剑流的冻结基线着色器，与 0379 做回归差分对照",
     "provenance.json、SwordFlow0379.fxc", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/Baselines/provenance.json", "JSON 溯源记录",
     "夹具资产·基线", "登记两份基线 fxc 的来源（`artifacts/ZenithReborn-0.3.80-source.zip` 内的 `ZRSwordFlow.fxc`）与 sha256，并声明“仅隔离 GPU 对照，不进入生产模组”",
     "SwordFlow0379.fxc、SwordFlow0380.fxc", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/LiquidGlass.fx", "HLSL 着色器源码",
     "夹具资产·液态玻璃", "液态玻璃研究原型：屏幕画布按宽 2 高 1 的等尺度表面坐标，条带只提供高度、由最终梯度形成同一法线，再算面光反射与背景折射；不接入生产刀光",
     "LiquidGlass.fxc、checks/compile_liquid_glass.py", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/LiquidGlass.fxc", "编译后的着色器（二进制）",
     "夹具资产·液态玻璃", "LiquidGlass.fx 的 fxc 编译产物，由夹具在运行时加载",
     "LiquidGlass.fx、checks/compile_liquid_glass.py", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/LiquidGlassPerfBase.fx", "HLSL 着色器源码",
     "夹具资产·液态玻璃", "性能检查的同网格基线：保留相同投影、采样、覆盖与混合，但跳过液态高度与光学计算，用于扣掉几何/带宽成本",
     "LiquidGlassPerfBase.fxc、checks/compile_liquid_glass_perf.py", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/LiquidGlassPerfBase.fxc", "编译后的着色器（二进制）",
     "夹具资产·液态玻璃", "LiquidGlassPerfBase.fx 的 fxc 编译产物",
     "LiquidGlassPerfBase.fx", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/LiquidGlassTrail.fxc", "编译后的着色器（二进制）",
     "夹具资产·液态玻璃", "LiquidGlassTrail.fx 的 fxc 编译产物",
     "LiquidGlassTrail.fx", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/LiquidGlassTrail.fx", "HLSL 着色器源码",
     "夹具资产·液态玻璃", "真实轨迹网格试验：UV 梯度由检查端在世界像素空间按共享顶点汇总（不能用单位方向替代尺度）；世界到屏幕矩阵只含旋转与等比缩放，平移与投影不作用于折射方向",
     "LiquidGlassTrail.fxc、checks/compile_liquid_glass_trail.py", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/ParameterProbe.fx", "HLSL 着色器源码",
     "夹具资产·探针", "固定分支探针：按 `uProbeMode` 输出纯色，只用于确认浮点参数确实提交到了像素着色器",
     "ParameterProbe.fxc、checks/compile_liquid_glass_parameter_probe.py", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/ParameterProbe.fxc", "编译后的着色器（二进制）",
     "夹具资产·探针", "ParameterProbe.fx 的 fxc 编译产物",
     "ParameterProbe.fx", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/Sentinel.fx", "HLSL 着色器源码",
     "夹具资产·探针", "哨兵着色器：恒定输出品红，只用于确认隔离测试中的像素着色器执行与读回路径通了",
     "Sentinel.fxc、checks/compile_liquid_glass_sentinel.py", "人工补写"),
    ("checks/ZenithPrototypeCheck/Assets/LiquidGlass/Sentinel.fxc", "编译后的着色器（二进制）",
     "夹具资产·探针", "Sentinel.fx 的 fxc 编译产物",
     "Sentinel.fx", "人工补写"),
    ("checks/ZenithPrototypeCheck/Localization/en-US_Mods.ZenithPrototypeCheck.hjson", "本地化文件（空）",
     "夹具工程元数据", "夹具模组的英文本地化表，当前是空文件（2 字节）；夹具文案全部硬编码在 C# 里，不走本地化",
     "checks/ZenithPrototypeCheck/Localization/ 目录", "人工补写"),
    # --- 顶层导航文档（本轮并行编写） ---
    ("docs/ARCHITECTURE.md", "Markdown 架构总览",
     "导航文档", "19 模块边界表（负责/不负责/核心文件）、三条端到端链路（战斗·挥臂到五族派发 / UI·开魂域到改槽同步 / 构建·改源码到安装）、模块级 Mermaid 依赖图、8 条共享状态单一入口、15×11 依赖矩阵、6 条修改爆炸半径、13 条硬坑一行式。核心行号锚点：`SoulItem.cs:82`(Active)、`SoulSupport.cs:43`(FamilyItems)、`VfxIsolation.cs:8`(总闸)、`SoulBlade.cs:14`(SoulSource)、`ZenithReborn.cs:18`(HandlePacket)、`ZenithPrototypeCheck/Check.cs:11`(夹具总调度)",
     "docs/CODEBASE_MAP.md、docs/HOTSPOTS.md、artifacts/codebase-map/", "人工补写"),
    ("docs/CODEBASE_MAP.md", "Markdown 代码地图",
     "导航文档", "全仓结构总图：模块清单、目录职责、文件到模块的归属，是其余导航文档的事实底座",
     "docs/ARCHITECTURE.md、docs/FILE_INDEX.md", "人工补写"),
    ("docs/HOTSPOTS.md", "Markdown 热区速查",
     "导航文档", "按“要改某类东西”组织的文件:行号速查表，并逐条列出改动会连带打破什么",
     "docs/CODEBASE_MAP.md、docs/PROBLEM_INDEX.md", "人工补写"),
    ("docs/PROBLEM_INDEX.md", "Markdown 问题反向索引",
     "导航文档", "从玩家/开发者看到的现象反查优先检查的符号，并给出能复现或证伪该分支的夹具/脚本",
     "docs/HOTSPOTS.md、checks/ 夹具", "人工补写"),
    # --- 本轮新增源码（2026-11-04，调查报告归档时尚不存在，按源码逐条核对补写） ---
    ("ZenithReborn/LivingProxyOwnerState.cs", "C# 源码（状态复制 / ModSystem）",
     "剑灵·活体武器代理", "活体武器代理的玩家数值复制与蝙蝠棍治疗转发：LivingProxyOwnerState.Copy 把各伤害类的伤害/暴击/攻速/护穿/击退、手套与饰品字段、buff 与 ownedProjectileCounts 数组从真实玩家拷进代理玩家（数组用 Array.Copy 后清尾，不共享可变数组）；LivingProxyHealing 用 On_Player.Heal 钩子把原版蝙蝠棍命中回血从代理转发给真实玩家",
     "LivingArmament.cs、LivingWeaponProxy.cs、checks/ZenithPrototypeCheck/LivingBatHealCheck.cs", "人工补写"),
    ("checks/ZenithPrototypeCheck/LivingBatHealCheck.cs", "C# 夹具（静态断言）",
     "夹具·活体武器代理", "对照原版蝙蝠棍命中回血：独立服务端构造真人与代理两种 Trial，断言真人基准命中回血 1、代理命中后真实玩家回血 1、同一次挥击不重复回血、满血不超上限、无效目标不触发、真实玩家普通使用不受转发影响；用占满 combatText 槽规避无字体资源的绘制",
     "ZenithReborn/LivingProxyOwnerState.cs（LivingProxyHealing）、Check.cs", "人工补写"),
    ("checks/ZenithPrototypeCheck/LivingProjectileOwnershipCheck.cs", "C# 夹具（静态断言）",
     "夹具·活体武器代理", "从生产召唤槽发射真实原版弹幕（铜短剑/长矛/附魔回旋镖/泰拉刃/飞刀/吸血鬼刀），核对代理身份绑定与还原：断言弹幕由召唤体实际生成、依附型身份判定（吸血鬼刀除外）、AI 后恢复真实玩家与鼠标位置、近战弹幕位置依附远处代理、飞刀在召唤体结束后恢复真实玩家回收",
     "LivingChannelProjectile.cs、LivingArmament.cs、Check.cs", "人工补写"),
    # --- 建图维护链（2026-11-05 新增：让地图被自动使用并保持新鲜） ---
    ("checks/map_query.py", "Python 脚本（只读检索）",
     "建图维护", "按关键词检索 docs/FILE_INDEX.md 六列索引，输出「模块 / 文件 / 职责」；路径 3 分、模块 2 分、职责关联 1 分，并按目录优先级把源码排在文档前；支持 --module / --file / --json / --limit，用来替代全库 grep",
     "docs/FILE_INDEX.md、.codebuddy/rules/01-codebase-map.md", "人工补写"),
    ("checks/map_freshness.py", "Python 脚本（校验）",
     "建图维护", "五项校验：A 索引与磁盘是否一致（调 build_file_index --check）、B 文档里 `文件:行号` 是否存在与越界、C CODEBASE_MAP 基线版本 vs build.txt、D 源码/夹具/checks 脚本计数、E 回归项数 vs wood-check.txt（只警告）；有 ERROR 退出码 1，供 pre-commit 与回归使用",
     "checks/build_file_index.py、checks/hooks/pre-commit、docs/CODEBASE_MAP.md", "人工补写"),
    ("checks/install_git_hooks.ps1", "PowerShell 脚本（安装）",
     "建图维护", "把 checks/hooks/pre-commit 复制到 .git/hooks/pre-commit；钩子本身不入库，新克隆的仓库要重跑一次",
     "checks/hooks/pre-commit", "人工补写"),
    ("checks/hooks/pre-commit", "sh 钩子模板",
     "建图维护", "提交前跑 checks/map_freshness.py，地图落后即阻断提交（git commit --no-verify 可绕过）；优先用项目约定的 runtime python，缺失时回退 PATH 上的 python",
     "checks/map_freshness.py、checks/install_git_hooks.ps1", "人工补写"),
    # --- 多人协作与本机上手（2026-11-05 新增） ---
    ("checks/dev_setup.ps1", "PowerShell 脚本（上手配置）",
     "协作与上手", "新克隆仓库的一键配置：按 -LoaderRoot > ZENITH_TML_ROOT > local.props > 默认值确定 tModLoader 路径，写 local.props、装 git 钩子、准备 Luminance、编译；幂等可重跑，配合 docs/协作开发指南.md",
     "local.props、checks/install_git_hooks.ps1、checks/prepare_luminance.py、docs/协作开发指南.md", "人工补写"),
    ("docs/协作开发指南.md", "Markdown 流程文档",
     "协作与上手", "两人及以上共写时的同步流程：权限开放方式、首次上手、分支 + PR 节奏、冲突高发点与处理、不可提交清单、换行符与证据分级约定",
     "CODEBUDDY.md、checks/dev_setup.ps1、.gitignore", "人工补写"),
    ("checks/ZenithPrototypeCheck/LivingParryCheck.cs", "C# 夹具（剑灵招架）",
     "验证体系", "对照真人与剑灵代理的真实近战命中与一次性招架增益，断言两者命中判定一致",
     "LivingWeaponProxy.cs、LivingArmamentCheck.cs", "人工补写"),
    ("checks/ZenithPrototypeCheck/LivingWallCollisionCheck.cs", "C# 夹具（视线遮挡）",
     "验证体系", "用真实方块与弹幕伤害路径比较玩家与剑灵代理的视线判定，防止代理穿墙出手",
     "LivingWeaponProxy.cs、LivingParryCheck.cs", "人工补写"),
    # --- 2026-11-05 新增：攻速普查、剑灵子代视线与攻速设计起草 ---
    ("checks/ZenithPrototypeCheck/LivingChildSightCheck.cs", "C# 夹具 + 独立服务端入口",
     "验证体系 / 剑灵", "剑灵代理子代弹幕的视线判定隔离夹具；由 PostAddRecipes 读 ZENITH_CHILD_SIGHT_REPORT 单独启动，落 PASS/FAIL 后退出，不进主套件",
     "LivingWeaponProxy.cs、checks/ZenithPrototypeCheck/Check.cs", "人工补写"),
    ("checks/ZenithPrototypeCheck/SwordMatrixCheck.cs", "C# 只读普查",
     "验证体系 / 数值", "遍历全部原版可寄宿近战物品，逐项记录 damage/useTime/useAnimation/knockBack/crit/shoot 与族归属，输出 sword-matrix.json；只读引擎数据，不改游戏行为与存档，供攻速与数值曲线推演",
     "checks/run_sword_matrix.ps1、docs/攻速成长曲线-起草稿.md", "人工补写"),
    ("checks/run_sword_matrix.ps1", "PowerShell 编排（隔离 profile）",
     "验证体系 / 数值", "用隔离 profile 加载源码包跑剑矩阵普查（ZENITH_SWORD_MATRIX=1），输出 JSON；只读引擎数据，不触碰正式存档；tModLoader 路径按 ZENITH_TML_ROOT > local.props > 默认值解析",
     "checks/ZenithPrototypeCheck/SwordMatrixCheck.cs、checks/ZenithPrototypeCheck/Check.cs", "人工补写"),
    ("docs/攻速成长曲线-起草稿.md", "Markdown 方案比较与实施指针",
     "版本记录 / 攻速", "方案A已于0.3.144由开发方定稿实装；正文保留起草时调查与候选比较，当前公式、参数和证据以SoulCadence及144记录为准",
     "ZenithReborn/SoulCadence.cs、docs/0.3.144-构筑组合与单调攻速.md", "人工补写"),
    ("ZenithReborn/SoulDeviation.cs", "C# 静态类（偏锋诅咒）",
     "诅咒/难度", "偏锋的数值与随机入口：MaxOffset 按个人 Boss 记录数分三档（0→48、1→24、≥2→0）并尊重 LegacyReleased，图鉴当前阶段说明取它的实战真值；MaxOffsetAt 仅供 Boss 解锁界面的未来阶段预览；NextOffset 用 Main.rand 生成圆形分布 radius=Max*(0.35+0.65*sqrt(u))、角度 0~2π，每把飞剑生成时调用一次",
     "SoulItem.EmitBlade、SoulBlade.CurseOffset、SoulCurseDescriptions.cs", "人工补写"),
    ("checks/ZenithPrototypeCheck/DeviationCheck.cs", "C# 夹具（偏锋）",
     "验证体系 / 偏锋", "隔离夹具：三档上限与旧档兼容、256 次采样的半径环与四象限覆盖、每剑独立性、CurseOffset 的 SendExtraAI/ReceiveExtraAI 往返、TraitEnabled 恒 true 后全部主剑特性生效、AI 前后运动参数不变；2026-11-07 追加当前阶段说明与实战同源、旧档位不误显 24 像素、未来阶段预览不被剑魂状态污染、缚身保底文案护栏",
     "SoulDeviation.cs、SoulBlade.cs、checks/ZenithPrototypeCheck/Check.cs", "人工补写"),
    ("docs/0.3.131-偏锋诅咒.md", "Markdown 版本记录",
     "版本记录 / 偏锋", "0.3.131 实装记录：设计定义、替换范围、保留枚举整数/按 Boss 记录数三档/独立 CurseOffset 字段/多人同步四项实现决策、验证结果与待实战调参说明；§7 追加 2026-11-07 当前说明口径修正与 README 缚身保底文案同批修复",
     "ZenithReborn/SoulDeviation.cs、ZenithReborn/SoulCurses.cs、docs/CHANGELOG.md", "人工补写"),
    ("docs/剑灵衍生弹幕视线修复-开发记录.md", "Markdown 开发记录（候选）",
     "版本记录 / 剑灵", "剑灵代理发射原版 933 衍生剑气的视线判定修复记录：LivingChannelProjectile 拆分 Origin/Proxy 身份、伤害回调期间建立可嵌套来源上下文、CanHitWithMeleeWeapon 检查时临时切到代理；文档自述为开发候选，未打包安装、未经自然游玩验收",
     "ZenithReborn/LivingChannelProjectile.cs、checks/ZenithPrototypeCheck/LivingChildSightCheck.cs", "人工补写"),
    # --- 0.3.132 薄刃诅咒（2026-11-06 新增） ---
    ("ZenithReborn/SoulThinblade.cs", "C# 静态类（薄刃诅咒）",
     "诅咒/难度", "第四道诅咒的概率与随机入口：EffectiveChance 按 CurseStage 给 Cursed .70 / Weakened .90 / 解除与祝福 1；Roll 在每把飞剑生成时掷一次 Main.rand.NextFloat()，只读本魂阶段，无保底与动态补偿",
     "SoulItem.EmitBlade、SoulBlade.ThinbladeDisabled、SoulCurseDescriptions.cs", "人工补写"),
    ("docs/0.3.132-薄刃诅咒.md", "Markdown 版本记录",
     "版本记录 / 薄刃", "0.3.132 实装记录：设计定义、替换阻隔的范围、枚举改名但整数位置不变、四阶段全可达、CanHitNPC 统一命中资格拦截、残缺语义字段、多人同步、地形惩罚移除与穿界祝福解耦、验证结果与待实战调参说明",
     "ZenithReborn/SoulThinblade.cs、ZenithReborn/SoulBlade.cs、docs/CHANGELOG.md", "人工补写"),
    ("checks/ZenithPrototypeCheck/ThinbladeCheck.cs", "C# 夹具（薄刃）",
     "验证体系 / 薄刃", "隔离夹具：四阶段有效概率与 Boss 位对应、2000 次固定种子采样的比例与每剑独立性、CanHitNPC 一票否决且不消耗命中次数、ThinbladeDisabled 默认值与 extra AI 往返、与偏锋 CurseOffset 共存、地形惩罚移除后不再 Retire、穿界祝福链在改名后仍可达",
     "ZenithReborn/SoulThinblade.cs、ZenithReborn/SoulBlade.cs、checks/ZenithPrototypeCheck/Check.cs", "人工补写"),
    # --- 界面装饰层（2026-11-07 新增，本机生图模型产出素材） ---
    ("ZenithReborn/SoulUIDecor.cs", "C# 静态类（界面装饰）",
     "UI 层 / 装饰", "纯绘制装饰层：使用本地生图制作的面板边框、按钮、剑位底座及剑徽等素材，分片平铺或缩放绘制；本轮把剑徽/按钮/槽位/边框提亮到可见强度并接入页脚横条；带 UIDecor 总闸、服务端 Main.dedServ 早退、贴图加载失败缓存 null 静默跳过；魂域模式再降一档透明度，不改任何布局与命中框",
     "SoulUIStyle.cs、SoulDomainUI.cs、VfxIsolation.cs、Assets/UI/Decor/", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/Crest.png", "PNG 透明贴图",
     "UI 装饰资产", "圆形剑徽硬边像素元件（生图模型产出、有限色板、最近邻缩放），用于宽屏标题栏中央", "SoulUIDecor.DrawHeader", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/SoulCrestV2.png", "PNG 透明贴图",
     "UI 装饰资产", "本地像素生成流产出的剑徽候选，经透明背景处理后用于宽屏标题", "SoulUIDecor.DrawHeader", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateCorner.png", "PNG 透明贴图", "UI 装饰资产", "本地生成的金属面板角饰", "SoulUIDecor.DrawOrnateFrame", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateTop.png", "PNG 透明贴图", "UI 装饰资产", "本地生成的面板水平边饰", "SoulUIDecor.DrawOrnateFrame", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateTopV2.png", "PNG 贴图", "UI 装饰资产", "镜像拼接的可循环面板水平边条", "SoulUIDecor.DrawOrnateFrame", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateSideV2.png", "PNG 贴图", "UI 装饰资产", "镜像拼接的可循环面板竖直边条", "SoulUIDecor.DrawOrnateFrame", "人工补写"),
    ("tools/ui_texture_tiles.py", "Python 脚本", "UI 资产工具", "制作对称循环边条并输出平铺预览", "docs/剑魂UI贴图制作与替换手册.md", "人工补写"),
    ("docs/剑魂UI贴图制作与替换手册.md", "Markdown 文档", "UI 资产文档", "UI 贴图职责、尺寸、替换、生成和验证步骤，以及统一风格规格（16 色调色板 / 2×2 硬像素 / 二值 alpha / 无抗锯齿无渐变）与资产族切片约束的单一真源", "SoulUIDecor.cs、tools/ui_texture_tiles.py", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateSide.png", "PNG 透明贴图", "UI 装饰资产", "本地生成的面板竖直边饰", "SoulUIDecor.DrawOrnateFrame", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateJewel.png", "PNG 透明贴图", "UI 装饰资产", "本地生成的面板宝石", "SoulUIDecor.DrawOrnateFrame", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateAction.png", "PNG 透明贴图", "UI 装饰资产", "本地生成的动作按钮底板", "SoulUIDecor.DrawActionPlate", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/OrnateSlot.png", "PNG 透明贴图", "UI 装饰资产", "本地生成的剑位金属底座", "SoulUIDecor.DrawSlotPlate", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Panel.png", "PNG 贴图", "UI 面板主体资产", "完整双层边框像素面板；大面板由 NinePatchScaled 九宫格铺满（源切角 8px 放大到屏幕 24px），贴图成为界面主体而非细边装饰", "SoulUIPixel.Panel、SoulUIStyle.RoundedBox", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Header.png", "PNG 贴图", "UI 面板主体资产", "浮窗标题栏像素横条，StretchH 横向三切片", "SoulUIPixel.HeaderBar", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Footer.png", "PNG 贴图", "UI 面板主体资产", "页脚装饰横条，StretchH 横向三切片后叠细分隔纹", "SoulUIPixel.FooterBar、SoulUIDecor.DrawFooterRule", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Emblem.png", "PNG 贴图", "UI 旧候选资产", "保留的剑徽候选，当前生产绘制路径未使用（标题栏读取 SoulCrestV2）", "SoulUIPixel.Emblem", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Backdrop.png", "PNG 贴图", "UI 面板主体资产", "32×32 可平铺深色像素颗粒；大面板内芯与整页底层均由 TileFill 平铺", "SoulUIPixel.Backdrop、SoulUIStyle.RoundedBox / DrawPageSurface", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/Corner.png", "PNG 透明贴图",
     "UI 装饰资产", "单个 L 形角饰硬边像素元件（生图模型产出、有限色板、最近邻缩放），用于标题栏左右两端（右端镜像）", "SoulUIDecor.DrawHeader", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/Divider.png", "PNG 透明贴图",
     "UI 装饰资产", "横向分隔纹带硬边像素元件（生图模型产出、有限色板、最近邻缩放），用于页脚顶边与魂域分隔线下缘", "SoulUIDecor.DrawFooterRule", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/Constellation.png", "PNG 透明贴图",
     "UI 装饰资产", "星图织纹硬边像素元件（生图模型产出、有限色板、最近邻缩放），用于非首页的页面背景", "SoulUIDecor.DrawPageBackdrop", "人工补写"),
    ("ZenithReborn/Assets/UI/Decor/Blade.png", "PNG 透明贴图",
     "UI 装饰资产", "竖直长剑与圆环硬边像素元件（生图模型产出、有限色板、最近邻缩放），用于武器寄宿首页水印", "SoulUIDecor.DrawPageBackdrop", "人工补写"),
    ("ZenithReborn/SoulUIPixel.cs", "C# 静态类（界面像素风规则）",
     "UI 层 / 像素风", "界面像素风的唯一规则来源（internal static class，非 SoulUI partial）：纯绘制规则，不改布局/命中框/文字。7 类成员 Active（VfxIsolation.PixelUI && !Main.dedServ）、Sampler（PointClamp 最近邻）、Quant（RGB 量化到 8 的倍数台阶、Alpha 保留）、Snap（float/Vector2 整数对齐）、SnapScale（字号量化到 0.5 倍）、SteppedBox（阶梯切角矩形）、SteppedGlow/SteppedVeil（硬边 4 档渐变纹理数据）；依赖 VfxIsolation.PixelUI 总闸（不进 Branches、不参与 SetAll）；服务端不加载图形资产；中文文字未点阵化，绘制时保留原字号并做整数对齐",
     "SoulUIStyle.cs、SoulUIEffects.cs、SoulUI.cs、SoulUIInformation.cs、SoulUIGlyphs.cs、VfxIsolation.cs", "人工补写"),
    # --- 统一风格重制新增贴图（2026-11-09，Pixel/ 资产族扩充；规格单一真源见 docs/剑魂UI贴图制作与替换手册.md） ---
    ("ZenithReborn/Assets/UI/Pixel/Frame.png", "PNG 贴图",
     "UI 像素贴图资产", "48×48 九宫格通用方框贴图，替代中小面板 SteppedBox 逐行矩形", "SoulUIPixel.Frame、SoulUIStyle.RoundedBox、SoulUI.Box / Border", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Plate.png", "PNG 贴图",
     "UI 像素贴图资产", "32×32 无缝深底纹理贴图，替代大块 Box 纯色填充", "SoulUIPixel.Plate、SoulUI.Box、SoulUIStyle.RoundedBox", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Rule.png", "PNG 贴图",
     "UI 像素贴图资产", "16×4 水平细线贴图，替代长 Line / Border 细线", "SoulUIPixel.Rule、SoulUIEffects.Line、SoulUI.Border", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Glow.png", "PNG 贴图",
     "UI 像素贴图资产", "64×64 灰度径向硬台阶光晕贴图（RGB=A），替代运行时 SetData 生成", "SoulUIPixel.GlowSprite、SoulUIEffects.EnsureEffects / Glow", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Veil.png", "PNG 贴图",
     "UI 像素贴图资产", "128×128 灰度圆形遮罩贴图（RGB=A），替代 EnsureVeil 的 SetData", "SoulUIPixel.VeilSprite、SoulUIStyle.EnsureVeil、SoulUIEffects.EnsureEffects", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Shard.png", "PNG 贴图",
     "UI 像素贴图资产", "36×52 碎晶图标贴图，替代运行时多边形填充", "SoulUIPixel.ShardSprite", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Glyphs.png", "PNG 贴图",
     "UI 像素贴图资产", "96×96 的 4×4 图标图集贴图，每格 24×24，按 SoulGlyph 枚举顺序，替代 Glyph 矢量绘制", "SoulUIPixel.GlyphAtlas、SoulUIGlyphs.Glyph", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Progress.png", "PNG 贴图",
     "UI 像素贴图资产", "32×16 九宫格条贴图，替代状态条 / 进度条", "SoulUIPixel.ProgressBar", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Tab.png", "PNG 贴图",
     "UI 像素贴图资产", "64×24 页签底板贴图，替代选中下划线 / 页签底", "SoulUIPixel.TabPlate、SoulUIEffects.DrawNavigation", "人工补写"),
    ("ZenithReborn/Assets/UI/Pixel/Ring.png", "PNG 贴图",
     "UI 像素贴图资产", "256×256 透明环带贴图，替代整圆 Arc 分段折线", "SoulUIPixel.RingSprite、SoulUIEffects.Arc", "人工补写"),
]

# 剑宿宽屏新版的特性名录（G1）、成长／环境／图鉴三页（G234）与它们共用的层：源码、素材和配套检查。
# 二十一境的分层实图每境三张，由下面的境表逐张展开；目录键与境名同 SoulUIJiansuRealmScene.cs 的常量表。
JIANSU_REALM_LAYERS = (("Far", "远景"), ("Mid", "中景"), ("Near", "近景"))
JIANSU_REALMS = (
    ("forest", "月下幽林"), ("underground", "树根之下"), ("caverns", "万古晶窟"), ("underworld", "熔火深渊"),
    ("space", "天穹之外"), ("snow", "永夜极光"), ("ice", "冰封秘境"), ("desert", "金沙落日"),
    ("underground_desert", "沉砂王陵"), ("ocean", "星落潮汐"), ("jungle", "翠雨千林"),
    ("underground_jungle", "翡翠深庭"), ("jungle_temple", "失落神国"), ("glowing_mushroom", "幽蓝梦境"),
    ("corruption", "紫渊"), ("underground_corruption", "深渊之眼"), ("crimson", "绛月荒原"),
    ("underground_crimson", "赤色回廊"), ("hallow", "琉璃天境"), ("underground_hallow", "晶辉圣堂"),
    ("dungeon", "苍白王庭"),
)
SUPPLEMENT_ROWS += [
    ("ZenithReborn/SoulUIJiansuTraits.cs", "剑宿特性名录", "界面 / 剑宿",
     "宽屏特性名录的主文件：页面骨架、状态、每帧快照、玩家短文案、附加内容（诅咒挂封印解锁、剑灵挂名册）、意图的应用与逐层退出；整页只读",
     "SoulUIJiansuTraitIndex、SoulUIJiansuTraitReader、SoulTraits", "G1"),
    ("ZenithReborn/SoulUIJiansuTraitIndex.cs", "剑宿特性索引列", "界面 / 剑宿",
     "特性名录的分类索引列、工具行与空结果：只排布局、绘制，并把点击翻译成意图，不改页面状态",
     "SoulUIJiansuTraits", "G1"),
    ("ZenithReborn/SoulUIJiansuTraitReader.cs", "剑宿特性正文", "界面 / 剑宿",
     "特性名录的阅读区：一列可展开的行，行测量、展开正文、滚动锚点、正文淡入，绘制和命中共用同一份布局",
     "SoulUIJiansuTraits", "G1"),
    ("ZenithReborn/SoulUIJiansuBooks.cs", "剑宿三页公共分发", "界面 / 剑宿",
     "成长、环境、图鉴三页新版的公共层：每帧一份帧数据（内容区、指针、滚轮、按下沿、裁剪矩阵）、五个契约入口的调度、逐层退出与复位、批次与顶栏",
     "SoulUIJiansuGrowth*、SoulUIJiansuEnvironment*、SoulUIJiansuCatalogue*", "G234"),
    ("ZenithReborn/SoulUIJiansuPageMotion.cs", "剑宿切页动效", "界面 / 剑宿",
     "五页共用的切页动效：页签线滑行与回弹、页面入场相位、点当前页的按压、回到剑阵时剑珠图标的亮度恢复与落位",
     "SoulUIJiansu、SoulUIJiansuBooks、SoulUIJiansuTraits", "G234"),
    ("ZenithReborn/SoulUIJiansuRealmBridge.cs", "剑宿观境与画景事件", "界面 / 剑宿",
     "观境与画景的事件层：按住 O 临时观境、每帧一份画景快照（换景时旧境与新境）、新收藏境的初见；只读领域和常驻，不回写查阅焦点",
     "SoulUIJiansuRealmArt、SoulUIJiansuEnvironment", "G234"),
    ("ZenithReborn/SoulUIJiansuGrowth.cs", "剑宿成长页", "界面 / 剑宿",
     "成长页的主文件：五个契约入口、只读快照、局部状态（章节、选中的印、读面开关）、意图派发与外部定向；只组织这枚剑魂自己的进度",
     "SoulUIJiansuGrowthView、SoulUIJiansuGrowthReader、SoulJourney、SoulMemoryStories", "G234"),
    ("ZenithReborn/SoulUIJiansuGrowthView.cs", "剑宿成长舞台", "界面 / 剑宿",
     "成长页的视图：百分比布局、中心剑魂晶体、六枚封印、二级导航与章节条、旅程行、剑位与魂芯选择器、试炼入口和外域留痕；只画与产出悬停区",
     "SoulUIJiansuGrowth", "G234"),
    ("ZenithReborn/SoulUIJiansuGrowthReader.cs", "剑宿成长阅读层", "界面 / 剑宿",
     "成长页读面：右侧可滚阅读区、段落与动作的测量、命中检测，以及封印、旅程、外域、剑位与魂芯的文案；绘制不执行请求",
     "SoulUIJiansuGrowth", "G234"),
    ("ZenithReborn/SoulUIJiansuEnvironment.cs", "剑宿环境页", "界面 / 剑宿",
     "环境页的主文件：五个契约入口、每帧快照、查找与图鉴定向进入的同步，以及全页唯一的写操作（展开领域、恢复自然、常驻开关）",
     "SoulUIJiansuEnvironmentScroll、SoulUIJiansuEnvironmentReader、EnvironmentRules", "G234"),
    ("ZenithReborn/SoulUIJiansuEnvironmentScroll.cs", "剑宿诸境长卷", "界面 / 剑宿",
     "诸境长卷与行首：线描印记、区间与单条选中线，布局和命中共享实画位置",
     "SoulUIJiansuEnvironment", "G234"),
    ("ZenithReborn/SoulUIJiansuEnvironmentReader.cs", "剑宿环境阅读层", "界面 / 剑宿",
     "环境页的题签、摘要、轻操作行与按需读面（详解、收集与常驻规则）；量行与命中不提交绘制",
     "SoulUIJiansuEnvironment", "G234"),
    ("ZenithReborn/SoulUIJiansuEnvironmentScene.cs", "剑宿环境静态备位", "界面 / 剑宿",
     "环境页的程序画景备位：月景、远山、近景、特征物四层静态底景；现行环境页由画景组铺满，本文件平时不参与绘制",
     "SoulUIJiansuEnvironment、SoulUIJiansuRealmArt", "G234"),
    ("ZenithReborn/SoulUIJiansuCatalogue.cs", "剑宿图鉴页", "界面 / 剑宿",
     "图鉴页的主文件：统一状态（快照、意图、导航、排序过滤、阅读位置）与外部定位的消费；旧版字段仍由 SoulUIWeaponCatalogue.cs 管理",
     "SoulUIJiansuCatalogueShelf、SoulUIJiansuCatalogueReader、WeaponCatalogue", "G234"),
    ("ZenithReborn/SoulUIJiansuCatalogueShelf.cs", "剑宿图鉴架", "界面 / 剑宿",
     "图鉴页的工具行、下拉、空结果、架体、物品图标、悬停与滚动条；布局只输出可点矩形与每格圆心，点击交回意图",
     "SoulUIJiansuCatalogue", "G234"),
    ("ZenithReborn/SoulUIJiansuCatalogueReader.cs", "剑宿剑籍", "界面 / 剑宿",
     "图鉴页的剑籍读面：颜色行、按阅读顺序排布、统一测量与绘制、独立滚动与裁剪；动作以意图交回图鉴页应用",
     "SoulUIJiansuCatalogue、WeaponCatalogue", "G234"),
    ("ZenithReborn/SoulUIJiansuRealmArt.cs", "剑宿三层画景", "界面 / 剑宿",
     "环境页画景的总入口：远景、中景、近景共用同一个镜头比率换景，文字与状态行不随景物移位",
     "SoulUIJiansuRealmAsset、SoulUIJiansuRealmScene、SoulUIJiansuRealmMotion", "G234"),
    ("ZenithReborn/SoulUIJiansuRealmAsset.cs", "剑宿画景素材加载", "界面 / 剑宿",
     "按境的目录键加载远、中、近三层插画（可选光罩与单幅），缺的层返回空值交给程序绘制；另管左侧读面与底部墨雾",
     "ModContent.Request、SoulUIJiansuRealmArt", "G234"),
    ("ZenithReborn/SoulUIJiansuRealmScene.cs", "剑宿程序画景", "界面 / 剑宿",
     "二十一境的构图常量表（四色、焦点与构图类别）与程序绘制的天空、主光、远山、中景、近景，是缺层时的兜底",
     "SoulUIJiansuRealmArt", "G234"),
    ("ZenithReborn/SoulUIJiansuRealmMotion.cs", "剑宿画景动效", "界面 / 剑宿",
     "画景的动效层：静置微动粒子（萤火、雪、火星、孢子、水光、尘）与初见分镜；按固定种子采样瞬时位置，不保存逐帧状态",
     "SoulUIJiansuRealmArt、SoulUIJiansuRealmBridge", "G234"),
    ("ZenithReborn/Assets/UI/Ink/RealmTitle.png", "境名字形图集", "界面 / 字体",
     "Noto Serif SC 2.003-H1、字重 500、72px 的 21 境题名字形贴图，独立于标题图集",
     "SoulInkFont、build_ink_font_atlas.js", "G234"),
    ("ZenithReborn/Assets/UI/Ink/RealmTitle.bin", "境名字形度量", "界面 / 字体",
     "RealmTitle 的字号、字位、前进宽度与基线偏移，文件头 INKF1",
     "SoulInkFont、build_ink_font_atlas.js", "G234"),
    ("ZenithReborn/Assets/UI/Jiansu/Growth/Crystal.png", "剑宿成长页剑魂晶体", "界面 / 剑宿",
     "176×496 的剑魂晶体贴图，画在成长页舞台中心，外面随光晕参数提亮",
     "SoulUIJiansuGrowthView", "G234"),
    ("ZenithReborn/Assets/UI/Jiansu/Traits/OpenWash.png", "剑宿特性条目展开底纹", "界面 / 剑宿",
     "128×1 的横向底纹，铺在展开的特性条目正文之下",
     "SoulUIJiansuTraitReader", "G1"),
    ("ZenithReborn/Assets/UI/Jiansu/Realms/Glyphs.png", "剑宿诸境印记图集", "界面 / 剑宿",
     "512×256 的线描印记图集，诸境长卷上每境的印记从这里取",
     "SoulUIJiansuEnvironmentScroll", "G234"),
    ("ZenithReborn/Assets/UI/Jiansu/Realms/ShadeVertical.png", "剑宿画景竖向墨雾", "界面 / 剑宿",
     "1×256 的竖向明暗条，铺满画幅后给左侧读面压暗；纯观境时撤去",
     "SoulUIJiansuRealmAsset", "G234"),
    ("ZenithReborn/Assets/UI/Jiansu/Realms/ShadeHorizontal.png", "剑宿画景横向墨雾", "界面 / 剑宿",
     "256×1 的横向明暗条，铺满画幅后给底部压暗；纯观境时撤去",
     "SoulUIJiansuRealmAsset", "G234"),
    *[(f"ZenithReborn/Assets/UI/Jiansu/Realms/{key}/{layer}.png", f"剑宿画景·{theme}{layer_name}", "界面 / 剑宿",
       f"「{theme}」的{layer_name}实图，1056×696；缺这一层时由程序绘制补上",
       "SoulUIJiansuRealmAsset、SoulUIJiansuRealmArt", "G234")
      for key, theme in JIANSU_REALMS for layer, layer_name in JIANSU_REALM_LAYERS],
    ("checks/ZenithPrototypeCheck/JiansuBooksProbe.cs", "剑宿三页实机探针", "验证体系 / 界面",
     "在隔离图形客户端里触发原版单人自动暂停，按页面自己的布局点进成长、环境、图鉴与特性名录并核对每一步的页面状态；"
     "先核对图鉴登记与寄宿的剑名三套图集都整段收齐，走完后要求没有任何一个字退回游戏字体；截图直接读后备缓冲",
     "SoulUIJiansuBooks、SoulUIJiansuGrowth*、SoulUIJiansuEnvironment*、SoulUIJiansuCatalogue*、SoulUIJiansuTraits、run_jiansu_world_render.ps1", "G234"),
    ("checks/game_names.py", "游戏内中文名读取", "验证体系 / 界面",
     "解析 tModLoader.dll 的内嵌资源，取出游戏自带的简体中文物品名与 NPC 名，供剑宿字集使用；"
     "安装目录依次取环境变量 ZENITH_TML_ROOT、local.props 的 TmlRoot 与默认位置",
     "build_ink_charset.py、tModLoader.dll", "G234"),
]

# 分组索引：同一目录下同类批量文件，逐行列会淹没索引，改为一行 + 成员清单 txt。
# map_audit.py 的 GROUP_MANIFESTS 会把清单展开成成员，覆盖率照样算。
GROUP_ROWS = {
    "checks": [{
        "label": "(分组) checks/archived-oneoff/（20 个 .py）",
        "type": "历史归档脚本",
        "module": "归档·一次性",
        "duty": "20 个扁平存放的一次性取证/生成脚本：14 个 `make_*_evidence.py`/`make_*_preview.py`（截图与取证图）、3 个 `make_*`（mask/colorfields/gif 工具）、1 个 `extract_`（从 Calamity 抄剑弧）、1 个 `localize_`（批量改注释语言）。**无一条断言**，只产 png/json 供人看；无 csproj、无执行入口，`run_*.ps1`/`*.py` 全文检索零命中",
        "rel": "成员清单 `artifacts/codebase-map/archived-oneoff-manifest.txt`；目录成因见 `artifacts/codebase-map/F-checks-fixtures.md` 5.1~5.2",
        "status": "已扫描（分组索引）",
    }],
}

SECTION_TITLES = [
    ("core", "一、`ZenithReborn/` 源码（`*.cs`）",
     "模组主工程的全部 C# 源文件。改这里等于改行为。"),
    ("assets", "二、`ZenithReborn/` 工程与资产 + 仓库根",
     "贴图、着色器、本地化、构建清单与仓库根的说明文件。不写逻辑，但删一个就编译/运行失败。"),
    ("checks", "三、`checks/` 验证体系",
     "全部编排脚本、静态检查、夹具体系与归档材料。不参与模组编译。"),
    ("docs", "四、`docs/` 文档",
     "版本记录、设计定稿、专项结论与归档。`docs/archive/` 为历史归档。"),
    ("tools", "五、`tools/` 工具",
     "反编译参考、材质实验室与第三方工具包。"),
    ("vfx", "六、`VfxLibrary/` 原版素材库",
     "原版 Terraria 素材快照，不逐个进索引，见本节的分组统计与清单指针。"),
]


# ---------------------------------------------------------------------------
# 报告解析
# ---------------------------------------------------------------------------

def split_row(line: str) -> list[str]:
    s = line.strip()
    if s.startswith("|"):
        s = s[1:]
    if s.endswith("|"):
        s = s[:-1]
    return [c.strip() for c in s.split("|")]


def is_separator(cells: list[str]) -> bool:
    return bool(cells) and all(re.fullmatch(r":?-{1,}:?", c) for c in cells if c) and any(c for c in cells)


def clean_path_cell(cell: str) -> str:
    s = cell.strip()
    if s.startswith("`") and s.count("`") >= 2:
        s = s[1:s.index("`", 1)]
    else:
        s = s.strip("`")
    return s.strip()


def default_prefix_for(report_name: str) -> str:
    for key, prefix in DEFAULT_PREFIX.items():
        if report_name.startswith(key):
            return prefix
    return ""


def expand_glob(root: Path, pattern: str) -> list[str]:
    try:
        hits = [p for p in root.glob(pattern) if p.is_file()]
    except (ValueError, OSError):
        return []
    rels = (p.relative_to(root).as_posix() for p in hits)
    return sorted(rel for rel in rels if not is_excluded_rel(rel))


def parse_report(path: Path, root: Path, warn: list[str]) -> tuple[list[dict], dict]:
    """返回 (记录列表, 统计)。记录字段见 STATIC_ROWS。"""
    lines = path.read_text(encoding="utf-8").splitlines()
    records: list[dict] = []
    stats = {"tables": 0, "rows": 0, "elided": 0, "unresolved": 0, "glob_rows": 0, "historical": 0}
    prefix = default_prefix_for(path.name)

    i = 0
    while i < len(lines):
        line = lines[i].strip()
        # 只认首列表头恰好是「文件路径」的表格。报告里另有 `| 路径 | 文件数 |` 这类
        # 分类统计表，首列也是路径但不是逐文件索引，必须排除。
        if not line.startswith("|") or split_row(line)[0].strip().strip("`") != "文件路径":
            i += 1
            continue
        head_cells = split_row(line)
        colmap = {}
        for idx, cell in enumerate(head_cells):
            key = HEADER_ALIASES.get(cell.strip().strip("`"))
            if key:
                colmap[key] = idx
        if "path" not in colmap:
            i += 1
            continue

        stats["tables"] += 1
        i += 1
        last_dir = ""

        while i < len(lines) and lines[i].strip().startswith("|"):
            row_line = lines[i].strip()
            cells = split_row(lines[i])
            i += 1
            if is_separator(cells):
                continue
            if not cells or not cells[0]:
                continue
            raw = clean_path_cell(cells[0])
            if not raw or set(raw) <= set("-: "):
                continue

            def get(key: str) -> str:
                idx = colmap.get(key)
                if idx is None or idx >= len(cells):
                    return ""
                return cells[idx].strip().strip("`") if key == "path" else cells[idx].strip()

            rec = {
                "path": "",
                "type": get("type"),
                "module": get("module"),
                "duty": get("duty"),
                "rel": get("rel"),
                "status": get("status"),
            }
            stats["rows"] += 1

            if "..." in raw:
                stats["elided"] += 1
                if last_dir:
                    rec.update(path=last_dir, type=rec["type"] or "第三方文件", module=rec["module"] or "分组",
                               duty=rec["duty"] or ("省略写法的分组行，同目录成员见上一行所在目录"))
                    records.append(rec)
                continue

            if "*" in raw:
                stats["glob_rows"] += 1
                members = expand_glob(root, raw)
                if members:
                    for m in members:
                        records.append(dict(rec, path=m, duty=rec["duty"] or ("分组展开：" + raw)))
                else:
                    parent = raw.rsplit("/", 1)[0]
                    if (root / parent).is_dir():
                        records.append(dict(rec, path=parent + "/", duty=rec["duty"] or ("分组展开：" + raw)))
                continue

            if raw.startswith(ROOT_PREFIXES):
                full = raw
            elif prefix:
                full = prefix + raw
            else:
                stats["unresolved"] += 1
                warn.append("%s: 无法归属路径 %r（无根前缀、无默认前缀、无通配）" % (path.name, raw))
                continue

            full = full.replace("\\", "/")
            while full.startswith("./"):
                full = full[2:]

            if full.endswith("/") or (root / full).is_dir():
                if full.endswith("/") and (root / full).is_dir():
                    rec.update(path=full, type=rec["type"] or "目录分组", module=rec["module"] or "分组")
                    records.append(rec)
                    last_dir = full
                continue

            if (root / full).is_file():
                rec["path"] = full
                records.append(rec)
                last_dir = full.rsplit("/", 1)[0] + "/" if "/" in full else ""
            else:
                # 归档快照里有已标注「已删除/历史快照」的行：文件本来就不该在磁盘上，
                # 不做存在性校验、不计入失效路径，单列统计。
                if "已删除/历史快照" in row_line or "历史快照标注" in row_line:
                    stats["historical"] += 1
                    continue
                stats["unresolved"] += 1
                warn.append("%s: 报告路径在磁盘上不存在 %r" % (path.name, full))
        continue

    return records, stats


# ---------------------------------------------------------------------------
# 合并 / 分节
# ---------------------------------------------------------------------------

def longest(a: str, b: str) -> str:
    a, b = (a or "").strip(), (b or "").strip()
    if not a:
        return b
    if not b:
        return a
    if a == b:
        return a
    return a if len(a) >= len(b) else b


def merge_records(records: list[dict]) -> tuple[list[dict], int]:
    merged: dict[str, dict] = {}
    dup = 0
    order: list[str] = []
    for rec in records:
        key = rec["path"]
        if key not in merged:
            merged[key] = dict(rec)
            order.append(key)
            continue
        dup += 1
        cur = merged[key]
        cur["type"] = longest(cur["type"], rec["type"])
        cur["module"] = longest(cur["module"], rec["module"])
        cur["duty"] = longest(cur["duty"], rec["duty"])
        cur["rel"] = longest(cur["rel"], rec["rel"])
        statuses = [s for s in (cur["status"], rec["status"]) if s]
        uniq = []
        for s in statuses:
            if s not in uniq:
                uniq.append(s)
        if len(uniq) > 1:
            uniq.append(CROSS_MARK)
        cur["status"] = STATUS_JOIN.join(uniq)
    return [merged[k] for k in order], dup


def section_of(rel: str) -> str:
    if rel.startswith("VfxLibrary/"):
        return "vfx"
    if rel.startswith("ZenithReborn/"):
        rest = rel[len("ZenithReborn/"):]
        if rest.endswith(".cs") and "/" not in rest:
            return "core"
        return "assets"
    if rel.startswith("checks/"):
        return "checks"
    if rel.startswith("docs/"):
        return "docs"
    if rel.startswith("tools/"):
        return "tools"
    return "assets"   # 仓库根文件


def md_cell(text: str) -> str:
    return (text or "").replace("|", "\\|").replace("\n", " ").strip()


def dwidth(text: str) -> int:
    """终端显示宽度：中日韩全角字符按 2 列算。"""
    import unicodedata
    return sum(2 if unicodedata.east_asian_width(ch) in ("W", "F") else 1 for ch in text)


def pad(text: str, width: int) -> str:
    return text + " " * max(0, width - dwidth(text))


# ---------------------------------------------------------------------------
# VfxLibrary 统计
# ---------------------------------------------------------------------------

def vfx_stats(root: Path) -> dict:
    base = root / "VfxLibrary"
    manifest = report_dir(root) / VFX_MANIFEST_NAME
    files = [p for p in base.rglob("*") if p.is_file()] if base.is_dir() else []
    top: dict[str, int] = {}
    ext: dict[str, int] = {}
    for p in files:
        parts = p.relative_to(base).parts
        key = parts[0] if len(parts) > 1 else "(根)"
        top[key] = top.get(key, 0) + 1
        ext[p.suffix.lower() or "(无扩展名)"] = ext.get(p.suffix.lower() or "(无扩展名)", 0) + 1
    m_lines = 0
    if manifest.is_file():
        m_lines = len([ln for ln in manifest.read_text(encoding="utf-8").splitlines() if ln.strip()])
    return {"files": len(files), "top": top, "ext": ext, "manifest_lines": m_lines,
            "manifest_ok": manifest.is_file(),
            "manifest_rel": manifest.relative_to(root).as_posix()}


# ---------------------------------------------------------------------------
# 主流程
# ---------------------------------------------------------------------------

def build(root: Path) -> tuple[str, dict]:
    warn: list[str] = []
    all_records: list[dict] = []
    per_report: list[tuple[str, dict]] = []

    src_dir = report_dir(root)
    reports = sorted(p for p in src_dir.glob("*.md") if p.name not in REPORT_SKIP)
    for rp in reports:
        recs, stats = parse_report(rp, root, warn)
        per_report.append((rp.name, stats))
        all_records.extend(recs)

    merged, dup = merge_records(all_records)
    have = {r["path"] for r in merged}
    added = 0
    supplement = [dict(zip(("path", "type", "module", "duty", "rel", "status"), row)) for row in SUPPLEMENT_ROWS]
    for rec in STATIC_ROWS + SURVEY_ARCHIVE_ROWS + supplement:
        if (root / rec["path"]).exists() and rec["path"] not in have:
            merged.append(dict(rec))
            have.add(rec["path"])
            added += 1

    buckets: dict[str, list[dict]] = {k: [] for k, _, _ in SECTION_TITLES}
    for rec in merged:
        rec["duty"] = CURRENT_DUTY_OVERRIDES.get(rec["path"], rec["duty"])
        buckets[section_of(rec["path"])].append(rec)
    for k in buckets:
        buckets[k].sort(key=lambda r: r["path"])

    vfx = vfx_stats(root)

    out: list[str] = []
    now = datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    total_rows = sum(len(v) for k, v in buckets.items() if k != "vfx")

    out.append("# 文件索引（FILE_INDEX）")
    out.append("")
    out.append("> **本文件由脚本生成，不要手改。**历史调查报告保持只读；职责过时的修订写入 `checks/build_file_index.py` 的 `CURRENT_DUTY_OVERRIDES` 后重跑。")
    out.append("")
    out.append("```text")
    out.append("生成命令 : python checks/build_file_index.py      （配套审计：python checks/map_audit.py）")
    out.append("生成时间 : %s" % now)
    out.append("数据来源 : %s/ 下 %d 份分组调查报告（A~I）的六列索引表" % (src_dir.relative_to(root).as_posix(), len(reports)))
    out.append("索引条目 : %d 条（去重合并 %d 次重复出现；报告未覆盖的人工补写 %d 条）" % (total_rows, dup, added))
    out.append("覆盖口径 : 仓库内全部自有文件，与 checks/map_audit.py 的分母一致")
    out.append("排除目录 : artifacts/  bin/  obj/  */__pycache__/  *.pyc  *-profile/  *-playtest/  .git/")
    out.append("           编辑器与代理本机配置 .idea/  .claude/  .codebuddy/  .workbuddy/  .agent-teams/  workbuddy-proxy/")
    out.append("           工具产物 artifacts-清单.csv  *.miora  *.props")
    out.append("历史回退点 : docs/魂域UI重做方案.md（fd61dcee 保存的 11-27 旧方向，已被用户否定，不进索引）")
    out.append("整体记录 : VfxLibrary/（11756 个原版素材，按第六节单独核对）")
    out.append("           tools/ilspy/  tools/xnbcli/  tools/xnbcli-binary/（第三方，记“第三方-未深入”）")
    out.append("如何更新 : 改完源码或调查报告后跑  python checks/build_file_index.py && python checks/map_audit.py")
    out.append("```")
    out.append("")
    out.append("## 怎么用这张表")
    out.append("")
    out.append("1. **先定位，再读码。**按路径前缀进对应节，看「文件职责」判断要不要打开，看「关键关联」判断改它还会连带什么。")
    out.append("2. **改之前看状态。**`已验证` 表示报告作者读过源码并给出证据；`部分待核实` / `第三方-未深入` 表示结论有缺口，别把它当权威。")
    out.append("3. **`多代理交叉`** 表示同一文件被两份以上报告独立分析过，职责列取了最长的一版，通常也是最可信的一版。")
    out.append("4. **失效路径 = 索引没跟上代码。**索引里的路径在磁盘上消失会被审计判 FAIL，删文件/改名后要顺手重跑生成。")
    out.append("")
    out.append("## 抽取统计")
    out.append("")
    out.append("```text")
    cols = [22, 6, 6, 8, 8, 8, 8]
    heads = ["报告", "索引表", "原始行", "通配展开", "省略合并", "无法解析", "历史快照"]
    out.append("".join(pad(h, w) + "  " for h, w in zip(heads, cols)).rstrip())
    for name, s in per_report:
        vals = [name, str(s["tables"]), str(s["rows"]), str(s["glob_rows"]), str(s["elided"]), str(s["unresolved"]), str(s["historical"])]
        out.append("".join(pad(v, w) + "  " for v, w in zip(vals, cols)).rstrip())
    out.append("```")
    out.append("")

    for key, title, blurb in SECTION_TITLES:
        rows = buckets[key]
        out.append("---")
        out.append("")
        out.append("## " + title)
        out.append("")
        out.append(blurb)
        out.append("")
        if key == "vfx":
            out.append("```text")
            out.append("磁盘文件数   : %d" % vfx["files"])
            out.append("清单指针     : %s（%s，%d 行）" % (
                vfx["manifest_rel"],
                "存在" if vfx["manifest_ok"] else "缺失",
                vfx["manifest_lines"]))
            out.append("审计口径     : 不进主分母，单独核对（见 checks/map_audit.py 第五节）")
            out.append("```")
            out.append("")
            out.append("```text")
            out.append("按顶层目录：")
            for k in sorted(vfx["top"], key=lambda x: (-vfx["top"][x], x)):
                out.append("  " + pad(k, 26) + str(vfx["top"][k]))
            out.append("  " + pad("(合计)", 26) + str(vfx["files"]))
            out.append("")
            out.append("按扩展名：")
            for k in sorted(vfx["ext"], key=lambda x: (-vfx["ext"][x], x)):
                out.append("  " + pad(k, 26) + str(vfx["ext"][k]))
            out.append("```")
            out.append("")
            out.append("逐文件清单不写进本文件（11756 行会淹没其余 650 个文件）。需要查具体素材时直接看清单 txt 或用 `checks/vfx_library.py` 检索。")
            out.append("")
            continue

        out.append("| 文件路径 | 类型 | 所属模块 | 文件职责 | 关键关联 | 分析状态 |")
        out.append("|---|---|---|---|---|---|")
        for r in rows:
            out.append("| `%s` | %s | %s | %s | %s | %s |" % (
                md_cell(r["path"]), md_cell(r["type"]), md_cell(r["module"]),
                md_cell(r["duty"]), md_cell(r["rel"]), md_cell(r["status"])))
        for g in GROUP_ROWS.get(key, []):
            out.append("| %s | %s | %s | %s | %s | %s |" % (
                md_cell(g["label"]), md_cell(g["type"]), md_cell(g["module"]),
                md_cell(g["duty"]), md_cell(g["rel"]), md_cell(g["status"])))
        out.append("| (合计) | %d 条 |  |  |  |  |" % len(rows))
        out.append("")

    return "\n".join(out).rstrip() + "\n", {"rows": total_rows, "dup": dup, "added": added, "warn": warn,
                                            "buckets": {k: len(v) for k, v in buckets.items()},
                                            "reports": per_report}


def normalize_for_check(text: str) -> list[str]:
    """比对用的规范化：丢掉每次都会变的「生成时间」行与行尾空白。

    生成时间是 `datetime.now()`，不丢会让 --check 永远判过期；行尾空白只是
    编辑器/换行策略差异，不影响索引内容。
    """
    lines = [ln.rstrip() for ln in text.splitlines() if not ln.startswith("生成时间 :")]
    while lines and not lines[-1]:
        lines.pop()
    return lines


def diff_lines(old: list[str], new: list[str], limit: int = 20) -> list[str]:
    """极简行级 diff：裁掉公共前后缀，中间那段按「- 磁盘 / + 新生成」整块列出。

    生成物是按固定顺序拼出来的，真正的差异通常只有一两行；不需要 LCS。
    """
    head = 0
    while head < min(len(old), len(new)) and old[head] == new[head]:
        head += 1
    tail = 0
    while tail < min(len(old), len(new)) - head and old[-1 - tail] == new[-1 - tail]:
        tail += 1
    old_mid = old[head:len(old) - tail]
    new_mid = new[head:len(new) - tail]

    out: list[str] = []
    for ln in old_mid:
        out.append("- 磁盘   | " + ln)
    for ln in new_mid:
        out.append("+ 新生成 | " + ln)
    return out[:limit]


def check_index(root: Path) -> tuple[bool, list[str]]:
    """比对「现在重建出来的文本」与磁盘上的 docs/FILE_INDEX.md。

    返回 (是否一致, 差异摘要行)。本函数不写盘、不打印，供 map_freshness.py 复用。
    """
    text, _info = build(root)
    target = root / OUT_REL
    if not target.is_file():
        return False, ["（磁盘上不存在 %s）" % OUT_REL]
    old = normalize_for_check(target.read_text(encoding="utf-8"))
    new = normalize_for_check(text)
    if old == new:
        return True, []
    return False, diff_lines(old, new)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="合并建图调查报告的索引表 → docs/FILE_INDEX.md（优先 docs/archive/codebase-map-survey-2026-11-03/，回退 artifacts/codebase-map/）")
    parser.add_argument("--root", default=str(Path(__file__).resolve().parent.parent), help="仓库根")
    parser.add_argument("--check", action="store_true", help="只比对是否与磁盘上的文件一致，不写文件")
    args = parser.parse_args(argv)

    root = Path(args.root).resolve()
    text, info = build(root)
    target = root / OUT_REL

    for w in info["warn"]:
        print("[警告] " + w, file=sys.stderr)

    if args.check:
        same, diff = check_index(root)
        if same:
            print("[索引检查] 与磁盘一致")
            return 0
        print("[索引检查] 已过期，需要重跑 python checks/build_file_index.py")
        if diff:
            print("  差异摘要（最多 20 行）：")
            for ln in diff:
                print("  " + ln)
        return 1

    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(text, encoding="utf-8")

    print("[索引生成] 写出 %s" % target)
    print("  条目合计 : %d（去重合并 %d 次重复，报告未覆盖的人工补写 %d 条）" % (info["rows"], info["dup"], info["added"]))
    for key, title, _ in SECTION_TITLES:
        print("    %-8s %d 条" % (key, info["buckets"][key]))
    if info["warn"]:
        print("  警告     : %d 条（见 stderr）" % len(info["warn"]))
    return 0


if __name__ == "__main__":
    sys.exit(main())
