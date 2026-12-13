# 天顶复苏 · 诅咒残魂 — 代码地图

> 基线版本：`ZenithReborn/build.txt` → `version = 0.3.177`（`displayName = 天顶复苏 · 诅咒残魂`）；正式安装为 0.3.145，完整发布验收继续。
> 本文所有 `文件:行号` 均已对照当前工作区源码抽查核验；与既有调查稿不一致处以源码为准（差异清单见文末）。
> 描述的是 2026-11-04 清理提交 `e59f29bd` 之后的磁盘内容；此后每次提交都会由 pre-commit 钩子核对索引新鲜度、行号越界、版本号与源码计数，**但模块职责的描述准确度仍需改代码的人在同一提交里更新**。

---

## 0. 项目定位与技术栈

**一句话定位**：tModLoader 1.4.4 模组。玩家持有一件"剑魂"物品（`SoulItem`），把原版近战剑寄宿进它的槽位；模组按 **族（木质/矿石/飞刃/神圣天堂/剑灵）**、**六诅咒**、**21 环境属性** 三套正交维度重算伤害、射程、出剑数量与视觉表现。

| 项 | 内容 | 证据 |
|---|---|---|
| 目标框架 | `net8.0`，`LangVersion 12`，`BuildMod=false` | `ZenithReborn/ZenithReborn.csproj` |
| tML 版本 | Terraria 1.4.4，现验证 tModLoader 2026.9.3.1，生产无额外模组依赖 | `tMLMod.targets`、`ZenithReborn/build.txt` |
| 代码规模 | `ZenithReborn/*.cs` = **281** 个，平铺在根目录（无子命名空间分层） | `ls ZenithReborn/*.cs \| wc -l` |
| 着色器 | 4 个 `.fx`（`ZRSwordFlow` / `ZRGlassScreen` / `ZRMaterialSurface` / `ZRJiansuNebula`）+ 4 个同名 `.fxc` 对照产物 | `ZenithReborn/Assets/Effects/` |
| 资产 | 153 张 PNG（矿石剑身图集 21 / 材质贴图 12 / Boss 立绘 19 / 剑宿界面 68 / 像素风 15 / 装饰 14 / 字形图集 4）+ `SwordSpark.png` + `ZoneMask.zrdata` | 见 §15 |
| 本地化 | `zh-Hans.hjson` / `en-US.hjson`，各 141 行，仅覆盖 `Items/Buffs/NPCs/Projectiles/Keybinds` | `ZenithReborn/Localization/` |
| 验证体系 | 隔离夹具 `checks/ZenithPrototypeCheck`（171 个 `.cs`）、旧档探针 `checks/ZenithSaveRoundTrip`、`checks/*.py` 71 个、`checks/*.ps1` 47 个 | §17 |
| 打包排除 | `docs` / `checks` / `VfxLibrary` / `tools` 四目录不进成品包 | `checks/package_install.py:70` |

### 验证等级约定（全文通用）

| 标记 | 含义 |
|---|---|
| **源码** | 直接读代码得出，本次未运行 |
| **已编译** | 有构建/安装记录支撑（`artifacts/install-result.json`），本次未重跑 |
| **夹具** | 服务端夹具断言覆盖（`-server` 无窗口，**不含 GPU/实机画面**） |
| **实机** | 图形客户端人工确认；`install-result.json` 中 `graphics_*_tested` 目前仍为 `false` |

**结论**：各版证据按包哈希独立绑定：142正式版已有五场景真实三端合同，143源码的F02飞刃与L01/L02剑灵均已完成各自真实迟加入、活动中断线和同角色重连验收，144源码的O02/G01完成735用例构筑矩阵、真实ItemCheck单调攻速与10757项全量回归，但143/144均未正式发布。固定输入GPU、固定90帧矩阵、特殊槽出生、隔离世界真实多人、自然游玩与全模组多人是不同范围。

---

## 1. 目录职责表

| 路径 | 规模 | 职责 | 是否进成品包 |
|---|---|---|---|
| `ZenithReborn/` | 281 `.cs` + Assets + Localization | 主模组全部运行时代码；文件平铺，靠文件名前缀表达归属（`Soul*`=剑魂核心/UI，`Wood*`/`Ore*`/`FlyingBlade*`/`HolyHeaven*`/`Living*`/`Environment*`=各族，`Vfx*`/`Sword*`=渲染） | 是 |
| `ZenithReborn/Assets/Effects/` | 4 `.fx` + 4 `.fxc` + 4 `.fxh` + `build-manifest.json` | 着色器与编译对照。4 个 `.fxh` 是**双重孤儿**（无 `#include`，且被 `buildIgnore` 排除） | 是（`.fxh` 被排除） |
| `ZenithReborn/Assets/Vfx/` | `SwordBody/*.png` 21 张、`Materials/SwordFlow/*` 13 个 | 运行时贴图源（`ModContent.Request` 直接读） | 是 |
| `ZenithReborn/Assets/UI/BossPortraits/` | 19 张 PNG + `sources.json` | Boss 动态头像图集 | 是 |
| `checks/ZenithPrototypeCheck/` | 171 `.cs` + `Assets/` + `Localization/` | 独立验收模组，`modReferences = ZenithReborn`，用 **HintPath 引 Release DLL** | 否 |
| `checks/ZenithSaveRoundTrip/` | 2 `.cs` + `build.txt` | 单独按基线包编译的旧档探针，通过原生角色与世界读写核对升级、回退、备份恢复和剑宿坐标 | 否 |
| `checks/*.py` / `checks/*.ps1` | 69 / 45 | 构建期代码生成（`emit_*`）、资产校验、GPU 采集启动、打包安装 | 否 |
| `docs/` | 132 顶层 `.md` + `docs/archive/` 126 `.md` | 版本记录 / 设计定稿 / 参考表 / 索引 | 否 |
| `tools/` | 222 文件 | 制作端：`ZenithMaterialLab`（独立模组）、`ilspy`、`decomp`、`xnbcli` 源码与二进制 | 部分（`tools` 目录被排除，但 `ZenithMaterialLab` 源码入库） |
| `VfxLibrary/` | 11756 文件 | 制作端素材库 + 原版特效浏览器。`library.json` 自报 `runtimeIntegrated: false` | 否 |
| `artifacts/` | 约 16 GB | 构建产物、备份、安装记录、调查产物。**整目录被 `.gitignore` 忽略** | 否 |
| `build-profile/` `check-profile/` `wood-check-profile/` `flying-blade-profile/` 等 | — | 隔离运行档案（各自 `Mods/enabled.json`）。新增隔离目录必须手动加 `.gitignore` 规则 | 否 |

---

## 2. 剑魂数据模型

**职责**：定义剑魂物品本身——5 组槽位数组、槽号映射、容量/效力/射程派生、换入换出校验、存读档与网络；并把"族门槛 → 支援格数"做成不动点求解。

**核心文件**：`SoulItem.cs`（489 行，`partial`）、`SoulSupport.cs`（54 行）、`SoulCombat.cs`（11 行）

| 入口 | 位置 | 说明 |
|---|---|---|
| `Hosts[12]` | `SoulItem.cs:13` | 普通主攻槽（0-9 有效，10-11 为旧扩展） |
| `LegendarySlotId = 34` | `SoulItem.cs:17` | 传奇剑位（仅大师+FTW+已附着） |
| `CrownSlotBase = 35` | `SoulItem.cs:24` | 圣林之冠双剑位（35/36） |
| `SupportSlotId(int)` | `SoulItem.cs:26` | 序号→槽号；≥34 时 +2 跳开传奇与圣林 |
| `SupportOrdinal(int)` | `SoulItem.cs:28` | 槽号→序号；34 与圣林槽返回 `-1` |
| `VisibleSlotIds` | `SoulItem.cs:31` | 17 个基础槽 + 动态支援 + 传奇 + 圣林，UI/渲染唯一取槽列表 |
| `BaseCapacity` / `Capacity` | `SoulItem.cs:47` / `:48` | `Attached ? min(10, SoulProgress.Capacity(Kills,Cores)) : 0` |
| `SupportCapacity` | `SoulItem.cs:51` | → `SoulSupport.Capacity(this)` |
| `BonusCapacity` | `SoulItem.cs:57` | 仅 `OreMastered` 时 +2（森林奖励位 15/16） |
| `CrownCapacity` | `SoulItem.cs:60` | `WoodCrown.Active(this)` 时 +2 |
| `Stored` | `SoulItem.cs:61` | 全部数组串接，含传奇位；用于"去重/取回"判定 |
| `Supports` | `SoulItem.cs:66` | `AllSupportSlots.Take(SupportCapacity)` 且非空 |
| `ItemAt(int)` | `SoulItem.cs:67` | 槽号→`Item` 的唯一反查（覆盖 0-36 全段） |
| `Active` | `SoulItem.cs:82` | **全模组最敏感口径**：主攻 `Take(Capacity)` ∪ 森林奖励 ∪ 圣林 ∪ 传奇 |
| `Potency` | `SoulItem.cs:89` | 未附 0；常态 `.65 + Stage*.04`；觉醒 `1.1` |
| `CanHost(Item)` | `SoulItem.cs:92` | 近战 + 无镐斧锤 + 非剑魂 + 非天顶剑 + 非消耗 + `maxStack==1` |
| `TrySwapHost` | `SoulItem.cs:95` | **全模组唯一寄宿写入入口** |
| `RefreshStats` | `SoulItem.cs:387` | 写物品面板；**不调它则一切派生值陈旧** |
| `Reach(Player)` | `SoulItem.cs:419` | 基础 192 + `Stage*45` + 觉醒 150，再按族 Range 与环境/祝福调整 |
| `EmitBlade` | `SoulItem.cs:449` 区块 | 通过真实寄宿对象生成 `SoulBlade`，来源在 OnSpawn 首包前绑定 |
| `BladeDamage` | `SoulCombat.cs:9` | `GetWeaponDamage(host) * Potency * OreFamily.MainDamageMultiplier` |
| `SoulSupport.Capacity` | `SoulSupport.cs:16` | 不动点迭代，上界 `MaximumGrants=11` |
| `SoulSupport.SetItems` | `SoulSupport.cs:38` | **不含**奖励位/传奇位（防自举） |
| `SoulSupport.FamilyItems` | `SoulSupport.cs:43` | `Active ∪ Supports`，族计数真源 |
| `SoulSupport.UnlockCount` | `SoulSupport.cs:44` | **生产零调用**，仅夹具/历史使用 |

**关联模块**：全部。上游写入方只有 `TrySwapHost`（UI）与 `LoadData`/`NetReceive`（存档/网络）；下游读取方涵盖 UI、战斗、五族、羁绊、图鉴。

**关键数据流**
1. 解锁链：`SoulCore.UseItem` → `SoulProgress.AcceptCore` → `Cores |= 1<<i` → `Capacity` → `Active` → 出剑把数。
2. 支援链：`SupportCapacity` → `SoulSupport.Capacity` 循环 `SetItems` → `WoodTypes.Mask`/`OreFamily.Mask` → 命中门槛 → 回写格数（2–3 轮收敛）。
3. 换装链：UI 点击 → `TrySwapHost` → 容量/封印/`CanHost` 校验 → 同种去重 → `RefreshStats`。

**构筑矩阵归属**：`BuildCompositionCheck.cs` 用真实 `TrySwapHost` 与 `EmitBlade` 覆盖 105 种物品的六个主攻槽及共用支援，核对原物品引用、前缀、槽号、主攻序号和独立伤害；圣林同种拒绝与组合存取/网络/重铸/HERO 分开验证。

**常见问题定位入口**
- "槽位点不动/提示未解锁"：`TrySwapHost`（`:95`）的 `unlocked` 分支 + `SoulProgress.SlotHint`（`SlotProgression.cs:59`）。
- "支援格数不符预期"：`SoulSupport.Capacity`（`:16`）第 32 行的 `g.Id=="wood" ? items : roster` —— **木质只数 `items`，矿石数 `roster`（含奖励位）**。
- "放进去伤害没变"：`RefreshStats` 只改面板，真实伤害在 `SoulCombat.BladeDamage`。

**修改影响提醒**
- 槽号 17-24 是**存档兼容段，不可回收**；改 34/35/36 会同时打破 `ItemAt`/`VisibleSlotIds`/`SoulArmoryLayout.Slot`/UI 命中框/`SoulUIEffects` 绘制。
- 改 `Active` 组成会同时改变：伤害均值、射程、木质/矿石/飞刃/神圣/剑灵/环境六套计数、`BondSnapshot`、`SoulTraits`。
- `AllSupportSlots` 只 `Take(5)` 是刻意的存档兼容，不是 bug。

---

## 3. 诅咒与难度

**职责**：把剑魂个人 Boss 铭刻翻译成六条能力轴上的阶段，再用于出剑把数、每目标命中次数、射程和剑影伤害等规则；偏锋按 Boss 记录数单独计算目标偏移，薄刃按阶段判定主飞剑命中资格，旧穿地深度惩罚已删除。相关模块还实现御剑爆发与祝福运行时。

**核心文件**：`SoulCurses.cs`、`SoulDeviation.cs`、`SoulThinblade.cs`、`SoulCurseDescriptions.cs`、`SoulEchoDamage.cs`、`SoulBlessings.cs`、`SoulDifficulty.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `SoulCurse` / `CurseStage` 枚举 | `SoulCurses.cs:9` / `:10` | 六诅咒 × 四档 |
| 铭刻位 `Eye..Deer`、`All=(1<<18)-1` | `SoulCurses.cs:14-15` | 18 位 |
| `Groups[6][]` | `SoulCurses.cs:22` | 每诅咒的 Boss 组；长度决定四档阈值 |
| `BossSeal(int)` | `SoulCurses.cs:27` | 18 位映射（与 `SoulProgress.BossBit` 12 位是两套） |
| `Count` / `RecordedStage` / `Stage` | `SoulCurses.cs:34` / `:35` / `:41` | `Stage` 会被 `LegacyReleased` 抬到 Released |
| `StageForCount` | `SoulCurses.cs:40` | 三 Boss 组 0/1/2/3 对应诅咒/削弱/解除/祝福；两 Boss 组记录 1 位即显示解除。偏锋偏移按记录数另算 |
| `ScreenEdge` | `SoulCurses.cs:49` | 人物到屏幕左右边界距离，无图形环境退回 960 |
| `Blades` / `BladesAtStage` | `SoulCurses.cs:58` / `:59` | 独行诅咒：2/3/4/…/10 |
| `HitLimit` / `HitLimitAtStage` | `SoulCurses.cs:62` / `:63` | 断锋有效命中次数 3/5/∞；`TerrainAllowance` 已随 0.3.132 薄刃替换删除 |
| `TraitEnabled(type)` | `SoulCurses.cs:83` | 0.3.131 偏锋替换后恒 true，所有武器特性正常触发 |
| `HostedWood` / `CombatWood` | `SoulCurses.cs:90` / `:91` | 数值口径（有效寄宿）与特性口径分开；`TraitEnabled` 恒 true 后数值相同但属性不合并 |
| `SoulEchoDamage.Multiplier` | `SoulEchoDamage.cs:7` | 祝福 1 / 解除 `0.8^unit` / 其余 `0.20` |
| `BlessingTuning` | `SoulBlessings.cs:17` | `ChargeFrames=900, BurstFrames=600, CombatGrace=45` |
| `BlessingPlayer.TryActivate` | `SoulBlessings.cs:51` | 按 O；要求手持剑魂 + 缚身已祝福 + 满充能 |
| `BlessingPlayer.PostUpdate` | `SoulBlessings.cs:85` | 充能/爆发计时；最近 45 帧有战斗才涨 |
| `DistanceMultiplier` | `SoulBlessings.cs:123` | 近身 1 → 远端 +50%，分母用 `ScreenEdge` |
| `SoulDifficulty.Legendary` | `SoulDifficulty.cs:14` | `GameMode==2 && getGoodWorld` |
| `SoulDifficulty.Toggle` | `SoulDifficulty.cs:25` | **真实改写 `Main.GameMode`/`getGoodWorld` 并写世界存档** |

**关键数据流**：`SoulBossCredit.OnKill` → `Seals |= seal` → `Count` → `StageForCount` → `Blades/HitLimit/Reach`（薄刃概率另走 `SoulThinblade.EffectiveChance`）。祝福：`TryActivate` → `BurstLeft=600` → `Reach` 的 `Unbounded` 分支 + `SoulSource.ModifyHitNPC` 的距离/环境乘区。

**常见问题定位入口**
- "诅咒没解除"：先看 `SoulBossCredit.OnKill`（`Progression.cs:136`）是否拿到参与者（`SoulEncounters.Hits`），再看 `Groups` 是否双 Boss 需两个 bit。
- "射程忽长忽短"：`Reach`（`SoulItem.cs:419`）的 `Unbounded=1e6` 分支会吞掉后续 ×2。
- "只出 2 把剑"：`Blades`（`:55`）—— 独行未解除时上限 2。
- "御剑条不涨"：`PostUpdate`（`:85`）四条件（手持剑魂 + 缚身祝福 + 45 帧内战斗 + 魂域关闭）。
- "难度按钮没反应"：`BlockReason`（`:16`）—— 联机/菜单/旅途/Boss 战全部拒绝。

**修改影响提醒**
- 改 `Groups` 长度 = 同时改四档阈值与 UI 奖励行数（`SoulBossUnlocks.Read`）。
- `SoulCurses.All`（18 位）与 `LegacyReleased`（6 位）参与存档与网络，扩位必须同步改存档版本。
- `SoulDifficulty.Toggle` 是高破坏性操作，禁止在非单人环境放开（`DomainCheck` 有断言，但只是单进程语义）。

---

## 4. 出剑与战斗

**职责**：把"挥一次剑魂"翻译成"按诅咒上限轮流发射若干把飞剑"，由 `SoulBlade` 负责弹幕运动学、剑影历史、命中单元判定、伤害乘区整合、特技释放与绘制数据源。

**核心文件**：`SoulBlade.cs`、`SoulSource.cs`、`SoulPrimarySpawn.cs`、`SoulPrimaryCombat.cs`（521）、`SoulSwingPlayer.cs`（70）、`WeaponFamilies.cs`、`SoulCombat.cs`、`SoulCadence.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `SoulSource : GlobalProjectile` | `SoulSource.cs:11` | 跨模块**来源身份总线**：`SoulId/SourceWeapon/PrimaryOrdinal/HostSlot/LeashRadius` |
| `SoulSource.ModifyHitNPC` | `SoulSource.cs:42` | 叠祝福距离倍率 + 环境乘区 |
| `SoulSource.AI` | `SoulSource.cs:78` | `LeashRadius` 超距销毁 |
| `SoulBlade : ModProjectile` | `SoulBlade.cs:14` | 弹幕本体 |
| `TryConsumeOreHit` | `SoulBlade.cs:59` | 矿石首击资格消费 |
| `CanDamage` | `SoulBlade.cs:96` | 本体停伤后由剑影接管 |
| `TryGetEchoPose` | `SoulBlade.cs:105` | 剑影姿态（绘制与碰撞共用），`opacity<=.02` 提前返回 |
| `CanHitNPC` | `SoulBlade.cs:115` | 读 `SoulCurses.HitLimit` |
| `AI` | `SoulBlade.cs:130` | 椭圆轨迹 + `trailCenters` 历史 + 地形穿透 + 24 帧后释放特技 |
| `ResolveHitUnit` | `SoulBlade.cs:225` | 本体优先，其次最近剑影 |
| `OnHitNPC` | `SoulBlade.cs:251` | 调用 SoulPrimaryCombat.Hit |
| `ModifyHitNPC` | `SoulBlade.cs:257` | 剑影倍率 + 木质标记 + 矿石/祝福修改 |
| `SoulWeaponSpecial.Release` | `SoulWeaponSpecial.cs:12` | 十材料与支援共用，原生阶段24、飞刃缓入结束单次调用 |
| `DrawRibbonShader` | `SoulBlade.cs:290` | 带面顶点入口 |
| `PreDraw` | `SoulBlade.cs:317` | 三残影 → 剑体 → 剑尖星芒 |
| `SoulCadence.Multiplier` | `SoulCadence.cs` | 个人机械铭刻使基础攻速由0.65单调恢复至1.00；三组齐后Flow最高1.20，未齐不倒扣；森林、迅捷支援与剑宿成轨使用独立乘区。 |
| `SoulSwingPlayer.Begin` | `SoulSwingPlayer.cs:16` | 选主攻、`budget=min(hosts, Blades(soul))`、归鞘打断、飞刃互斥 |
| `budget` 计算 | `SoulSwingPlayer.cs:35` | 飞刃 `Launch` 成功则置 0 |
| `Valid` | `SoulSwingPlayer.cs:39` | 每帧校验武器未换/魂域未开 |
| `FireHost` / `PostItemCheck` | `SoulSwingPlayer.cs:43` / `:57` | ≤3 把每节点一把；>3 把均匀分布 |
| `WeaponFamilies.Of` | `WeaponFamilies.cs:18` | 木质/矿石**优先短路**返回 `Plain` |

**关键数据流**
```
SoulItem.CanUseItem → SoulSwingPlayer.Begin
  → SoulItem.EmitBlade → NewProjectile(SoulBlade) → SoulSource.OnSpawn（继承身份）
  → SoulBlade.AI（椭圆 + trailCenters + SoulTerrain.Sweep）
  → SoulBlade.ModifyHitNPC → SoulEchoDamage.Multiplier + WoodCombat.ModifyPrimaryHit
  → SoulBlade.OnHitNPC → WoodCombat.FinishPrimaryHit（羁绊 A/B/C）
       → HardOrePlayer.Hit → OreFamily.OnMainHit → HolyHeavenProc.OnMainHit → Blessings.Hit
```

**常见问题定位入口**
- "挥了不出剑"：`CanUseItem`（`SoulItem.cs:371` 区块，`!Attached` 或 `Active` 为空）→ `Valid`（`:35`）。
- "出剑把数不对"：`budget`（`SoulSwingPlayer.cs:35`）→ `SoulCurses.Blades`；>3 把的节奏在 `PostItemCheck`。
- "看得见打不到"：`CanDamage`（`:141`）与 `ResolveHitUnit`（`:268`）—— 服务端必须走同一 `trailCenters` 分支（注释在 `SoulBlade.cs:195` 附近）。
- "族加成不生效"：`WeaponFamilies.Of` 的木质/矿石短路，属设计。

**修改影响提醒**
- `SoulBlade` 同时承担运动学/碰撞/伤害/特技/绘制数据源五件事，`trailCenters/trailRotations/trailPhases/trailDirections` 四个平行数组靠 `trailCount` 手工维护。
- `OnHitNPC`（`:294`）是**隐式优先级链**（木质羁绊 → 矿石 → 神圣 → 祝福），没有事件总线；新增族必须插入此处并确认顺序。
- `SoulSource` 字段语义被 `BlessingPlayer.ValidSource`、`WoodBondHit`、`SoulBossCredit`、`FlyingBladeFamily` 四处依赖。

---

## 5. 进度与解锁

**职责**：12 位 Boss 击杀掩码 + 6 枚魂芯掩码 → 10 个普通槽门槛；同时承担战斗参与记录、魂芯补办、Boss 解锁视图、附着叙事线、跨邪恶召唤、四柱→月总召唤修复。

**核心文件**：`Progression.cs`（205）、`SlotProgression.cs`（109）、`SoulBossUnlocks.cs`、`SoulBossPortraits.cs`、`SoulBossPortraitCatalog.cs`、`SoulBossAnimation.cs`、`AttachmentStory.cs`、`CrossSummon.cs`、`LunarSummonRecovery.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `SoulProgress.All = 4095` | `Progression.cs:11` 附近 | 12 位击杀掩码 |
| `ZenithWeapons[10]` | `Progression.cs:15` | 觉醒所需十把材料剑 |
| `SoulProgress.Capacity(kills,cores)` | `Progression.cs:24` | 逐门槛**连续**通过才 +1（断档后续全不计） |
| `BossBit(int)` | `Progression.cs:34` | 12 位映射 |
| `Next(soul)` | `Progression.cs:44` | 玩家可见的"下一步" |
| `SoulPlayer` | `Progression.cs:52` | 灵能冷却、初始物品、`HeroPrefixCompat.Remember` |
| `SoulEncounters` | `Progression.cs:92` | `Hits[seal] = HashSet<(Player,Soul)>`，Boss 消失即清 |
| `SoulBossCredit.ModifyHitByProjectile` | `Progression.cs:124` | 客户端发 packet 8 |
| `SoulBossCredit.OnKill` | `Progression.cs:136` | 写 `Kills|=bit`、`Seals|=seal`、按需掉魂芯 |
| `SoulCore` + 6 子类 | `Progression.cs:162` / `:200` 区块 | 魂芯物品 |
| `SlotGates[9]` | `SlotProgression.cs:12` | **存档兼容契约**（顺序不可插删） |
| `CanAcceptCore` / `AcceptCore` | `SlotProgression.cs:29` / `:31` | |
| `RecoverableCore` | `SlotProgression.cs:38` | 未满 10 槽 + 门槛满足 + 背包有核 |
| `Missing` / `SlotHint` | `SlotProgression.cs:47` / `:59` | 面向玩家的缺口文案 |
| `AttachmentStory.CanStart` | `AttachmentStory.cs:39` | 白天 + 地表 + （信物 或 600px 内史莱姆） |
| `AttachmentStory.Advance` | `AttachmentStory.cs:71` | 4 句对话后 `Attached=true; KingMemory=true`（`:82`） |
| `CrossSummonDrops` | `CrossSummon.cs:56` | 只由本世界原生邪恶 Boss 掉对侧召唤物 |
| `LunarSummonRecovery.TryRepair` | `LunarSummonRecovery.cs:72` | 四柱已尽但无倒计时则补 60 秒 |
| `UpdateRecovery` | `LunarSummonRecovery.cs:81` | 三个早退分支 |
| `RequestRepair` / `Status` | `LunarSummonRecovery.cs:136` / `:143` | `/zmoon repair` |

**关键数据流**：命中 → `ModifyHitByProjectile` →（客户端）packet 8 → `HandlePacket` → `ReceiveCredit` → `Hits[seal].Add` → `OnKill` → 写掩码 → `SyncEquipment`。

**常见问题定位入口**
- "打了 Boss 槽位没解锁"：`Capacity`（`:24`）连续门槛；再查 `OnKill` 的参与者集合是否为空。
- "和朋友一起打只有一人记录"：`OnKill` 只遍历 `inventory[0..57]` 找同 `SoulId` 的剑魂。
- "魂芯点了没反应"：`RecoverableCore`（`:38`）三条件。
- "四柱打完月总不来"：`UpdateRecovery`（`:81`）早退分支，或 `/zmoon repair`。

**修改影响提醒**
- `SlotGates` 顺序 = 存档语义；中间插删会让老档 `Capacity` 直接变化。
- **三套并行 Boss 位映射**：`SoulCurses.BossSeal`（18 位）、`SoulProgress.BossBit`（12 位）、`SoulBossPortraits` 图集 key。`Queen/Empress/Duke/Deer` 只在诅咒位存在 —— **打它们只解诅咒，不给槽位**，这是设计而非 bug。

---

## 6. 羁绊快照

**职责**：把木质/矿石的"数量 → 阶段 → 进度 → 颜色"统一成只读展示模型，供配阵核心环、木质面板、详情页共用。

**核心文件**：`BondSnapshot.cs`（150）

| 入口 | 位置 | 说明 |
|---|---|---|
| `WoodThresholds=[1,2,4,6,8]` | `BondSnapshot.cs:38` | |
| `OreThresholds=[1,2,4,6,8,10]` | `BondSnapshot.cs:40` | |
| `WoodStageNames` | `BondSnapshot.cs:42` | 萌芽/生根/繁枝/森罗/森林共鸣 |
| `Wood(soul)` | `BondSnapshot.cs:59` | 用 `SoulSupport.FamilyItems`（**不受切换诅咒过滤**） |
| `Ore(soul)` | `BondSnapshot.cs:67` | 分母固定 10（14 材质属"全收集奖励"另一套） |
| `Build` | `BondSnapshot.cs:74` | `Math.Clamp(count,0,max)` 会隐藏超额 |
| `Evaluate` / `Leading` | `BondSnapshot.cs:93` / `:96` | 主导族：先 Tier，再 Count，再 Progress |
| `BondColors` | `BondSnapshot.cs:112` | 阶段色 / 棱彩 |
| `NextThreshold` / `PrevThreshold` | `BondSnapshot.cs:23` / `:25`（历史快照行号，已失效） | 该属性已随死码清理删除（保留历史记录）；原「**全项目零外部引用**（早期设计残留）」为 2026-11-03 调查结论 |

**关键数据流**：`SoulSupport.FamilyItems` → `WoodTypes.Mask` → `PopCount` → `Build` → `BondState` → `SoulUIArmoryBondCore.DrawCoreFlow` / `SoulUIArmoryDetails`。

**修改影响提醒**：改阈值必须同步 `SoulTraits` 的写死文案（`SoulTraits.cs:26-43`）与 `SoulSupport.Grants`。`BondSnapshot.Wood` 用的是**第三套口径**（不过滤诅咒），与 `CombatWood`（过滤）可能同屏不同值 —— 属预期。

---

## 7. 族·木质

**职责**：8 把原版木剑按种类数给环境倍率 `S`（1.10/1.20/1.35/1.50/2.00，归冠 3.00）与生命加成；每把绑一条命中补丁；8 种齐开"森林之力"成长；8 木 + 泰拉刃触发圣林归冠双剑位；三组复合羁绊。

**核心文件**：`WoodTypes.cs`（88）、`WoodPlayer.cs`、`ForestPower.cs`、`WoodCombat.cs`、`WoodBondCore.cs`、`WoodBondForge.cs`、`WoodBondRot.cs`、`WoodBondEmber.cs`、`WoodCrown.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `enum WoodKind` | `WoodTypes.cs:10` | 8 值：Forest/Boreal/Palm/Mahogany/Ebon/Shade/Ash/Pearl |
| `Types` | `WoodTypes.cs:29` | 8 个 `ItemID`；满套判定 `Mask==0xFF` |
| `Strength` / `Life` | `WoodTypes.cs:20` / `:23` | 归冠覆盖 3.00 / 100 |
| `Mask(IEnumerable<Item>)` | `WoodTypes.cs:41` | |
| `Evaluate` | `WoodTypes.cs:51` | 不过滤 `TraitEnabled`，仅 `SoulItem.Wood` 使用 |
| `ForestPower` 常量 | `ForestPower.cs:14-18` | `BaseCap=6`、`CrownCap=12`、`300 帧/层`、脱战 `120 帧 -1` |
| `ForestPower.Layers` | `ForestPower.cs:21` | 读 `WoodPlayer.EffectiveLayers` |
| `WoodCombat.PreparePrimaryHit` | `WoodCombat.cs:59` | 施加八条标记 |
| `WoodCombat.FinishPrimaryHit` | `WoodCombat.cs:71` | 命中后派发 + 森林之力计数 |
| `WoodCombat.ModifyPrimaryHit` | `WoodCombat.cs:164` | 霜寂 +1%×S / 净辉 +1.5%×S / 盐蚀 +2×S 穿甲 |
| `WoodBondCore.ActiveForge/Rot/Ember/Crown` | `WoodBondCore.cs:29` / `:39` / `:49` / `:61` | 四组复合羁绊判定 |
| `WoodBondHit` | `WoodBondCore.cs:71` | 命中上下文 record |
| `WoodCrown.Active` | `WoodCrown.cs:20` | 8 木 + 泰拉刃在**非圣林槽**；`evaluating` 重入护盾（`:18`/`:23`） |

**肉前连接**：`SoulPrimaryCombat`调用主攻修饰与铁护；`SoulSource`调用附属镀锋/回火；`WoodCombat`持有催化与自有强度快照，调用`PrehardOreWood`，同步新增两个NPC字段。铜导流只改三个登记冷却，锡保温由印记续期入口读取。

**关键数据流**
1. 伤害：`SoulBlade.ModifyHitNPC` → `WoodCombat.PreparePrimaryHit`（标记）→ `ModifyPrimaryHit`（倍率）。
2. 命中后：`WoodBlade.OnHitNPC` → `FinishPrimaryHit` → `WoodPlayer.RecordHit` → `ForestPower.RecordHit`（写 `RecentCombat=300`）。
3. 复合羁绊：`OnHitNPC` 内按 `SoulSource.SourceWeapon` 三路短路派发（铜/铁阔剑→A，魔光/永夜→B，火山→C），派生伤害走 `NPC.StrikeNPC` 直伤，不回灌管道。
4. 木质族**不产生弹幕**，全部作用于既有 `SoulBlade` 与 DoT 通道。

**常见问题定位入口**
- "木质不生效"：先检查 `SoulSupport.FamilyItems` 的有效主槽和支援槽，再比较 `HostedWood` / `CombatWood`（`SoulCurses.cs:90` / `:91`）；偏锋替换后 `TraitEnabled` 恒为 true，不应再把特性压成第一把。
- "森林之力不涨"：`WoodPlayer.AdvanceGrowth` 在 `HeldSoul==null` 直接 return；`EffectiveLayers` 还要求 `CurrentSoul==soul.SoulId`。
- "羁绊不触发"：`WoodBondCore` 三条额外条件（棕榈+铜/铁阔剑、红木+乌木+魔光/永夜、红木+灰烬+火山）。
- "归冠不开"：泰拉刃必须在**非 CrownHosts** 的有效槽，圣林槽自举被重入护盾拦掉。

**修改影响提醒**
- 名册从 8 变动要同步 6 处：`WoodTypes.cs:17`（`0xFF`）、`ForestPower.cs:44`（`FullSet`）、`WoodCrown.cs:29`（`0xFF`）、`WoodKind` 枚举、`Names/Effects/Description` 三表、`WoodCombat` 的 8 元数组与 `SendExtraAI/ReceiveExtraAI` 的固定 8 次循环。
- **木质存在三套并行计数口径**（见 §12 的坑表），改一处必须三处同改。

---

## 8. 族·矿石

**职责**：14 种矿石材质（肉前 8 × 短/阔剑 + 肉后 6 × 单剑 = 22 把）按材质种类计数，主剑首击在目标周围集结同材质飞剑环阵，凑齐齐射；肉前十六剑有独立主攻/护盾/DoT/附属连接，6 种肉后材质各有一条连击特性；14 材质集满开 2 个森林奖励位 + 每 300 帧"天空落剑"。

**核心文件**：`OreFamily.cs`（222）、`OreFlyingSword.cs`、`OreFlightMotion.cs`、`OreSkyfall.cs`、`OreStackGrowth.cs`、`OreStackGlow.cs`、`OreSwordEffects.cs`、`OreSwordTraits.cs`、`OreWeaponEnding.cs`、`OrePierceFeedback.cs`、`HardOreTypes.cs`、`HardOrePlayer.cs`、`HardOreShot.cs`、`PrehardOreTypes.cs`、`PrehardOreCombat.cs`、`PrehardOreState.cs`、`PrehardOrePlayer.cs`、`PrehardOreGuard.cs`、`PrehardOreWood.cs`、`PrehardOreTooltips.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `enum OreMaterial` | `OreFamily.cs:8` | 14 项 |
| `MaterialCount=14` / `AllMaterials` | `OreFamily.cs:16` / `:17` | |
| `MaterialSwords` | `OreFamily.cs:43` | 14 行，共 22 个 ItemID |
| `MaterialOf` | `OreFamily.cs:61` | 线性扫描返回 0..13 |
| `Mask` | `OreFamily.cs:70` | 按**材质位**或（不是按把数） |
| `MainDamageMultiplier` | `OreFamily.cs:83` | 2 材质 +5%、4 材质 +10%，走 `BladeDamage` |
| `TriggerEligible` | `OreFamily.cs:85` | `PrimaryOrdinal>=0` 且 `Count>0` |
| `Count` / `OreItems` | `OreFamily.cs:91` / `:93` | `OreItems = OreFlightMains ∪ TraitSupports` |
| `OnMainHit` | `OreFamily.cs:116` | 生成条件链在 `:118-131` |
| `OreSystem` / `Release` / `PostUpdateEverything` | `OreFamily.cs:134` / `:151` / `:203` | 阵列编排 |
| `HardOreTypes.Types` | `HardOreTypes.cs:11` | 仅 6 把肉后剑，**不能**当矿石族名册 |
| `HardOreTypes.Enabled` | `HardOreTypes.cs:23` | 要求 `soul.Active` 含来源武器 |
| `HardOrePlayer.Clock` | `HardOrePlayer.cs:27` | 手工推帧时钟 |
| `HardOrePlayer.ValidTarget` | `HardOrePlayer.cs:48` | |

**肉前连接**：`SoulPrimaryCombat`调用主攻修饰与铁护；`SoulSource`调用附属镀锋/回火；`WoodCombat`持有催化与自有强度快照，调用`PrehardOreWood`，同步新增两个NPC字段。铜导流只改三个登记冷却，锡保温由印记续期入口读取。

**关键数据流**
1. 伤害：`SoulCombat.BladeDamage` = `GetWeaponDamage × Potency × MainDamageMultiplier`。
2. 命中：`OnHitNPC` → `HardOrePlayer.Hit`（连击特性）→ `OreFamily.OnMainHit`。
3. 成阵：`OreSystem.AddSword` → 材质序列变化即释放旧阵 → `NewProjectile(OreFlyingSword)` → 达 `materials.Length` 才 `Release`。

**常见问题定位入口**
- "矿石飞剑不出现"：`TriggerEligible`（`:85`）→ 切换诅咒 `OreFlightMains` 只取前 4 把（`SoulCurses.cs:81`）→ `blade.TryConsumeOreHit`。
- "永远凑不齐"：`AddSword` 发现 `Materials` 序列变化会先释放旧阵（`OreFamily.cs:164` 附近）。
- "肉后特性不触发"：只放支援槽的矿剑走 `TraitSupports` 分支，不走 `Active` 分支。

**修改影响提醒**
- 改 `MaterialCount`/枚举顺序要同步 6 处：`DefaultType/Names/Tints` 三表、`AllMaterials` 位宽、`OreCollectionMask` 存档语义、`OreFlyingSword` 的 `Clamp(...,0,13)`、`HardOreShot` 的 `Tints[8+i]` 偏移。
- `DamageFactor` 是唯一伤害公式入口，改它同时影响成员伤害、`DamageShare` 防御折算、`OreStackGrowth` 上限。

---

## 9. 族·飞刃

**职责**：31 把"纯挥砍无弹幕"剑；装族内剑后按 0.3 秒/把在手蓄能，挥臂时一次性掷出全部（5° 扇面），并**取代**本次本体飞剑。三阶段：直飞 → 命中/达到出生行程后自旋（族基础600，受共享Reach与远点扩展） → 收回。

**核心文件**：`FlyingBladeFamily.cs`、`FlyingBladeHand.cs`、`FlyingBladeLifecycle.cs`、`FlyingBladeShot.cs`、`FlyingBladeVisuals.cs`、`FlyingBladeImpactState.cs`、`FlyingBladeImpactEffects.cs`、`FlyingBladeMarkLedger.cs`、`FlyingBladeMarks.cs`、`FlyingBladeMarkBurst.cs`、`FlyingBladeFlight.cs`、`FlyingBladeHitRelay.cs`

**混编入口**：`FlyingBladeCombat` 以每根敌人首击进入 `SoulPrimaryCombat`；旋转与返回帧伤仍可积印，但不重复主攻收益。矿石资格整把一次，环境首击由共享来源控制。

**可靠性入口**：0.3.133 飞刃阶段与计时由拥有者 extra AI 同步；蓄刃绑定剑魂身份并随容量收敛。0.3.143 `FlyingBladeLifecycle` 统一本机进世界和断线清理，自有飞刃走不可逆 `Retire()`，`FlyingBladeMarks.RemovePlayer` 只清离开玩家印记；真实迟加入、断线、重连证据见《0.3.143 飞刃连接生命周期开发验收》。

`run_flying_multiplayer.ps1 -FullModSet` 通过 `isolated_tml_mod_set.ps1` 只读采样正式配套模组的包和配置，再由 `MultiplayerModSetCheck` 核验服务器、客户端和重连进程确实加载对应模组。每端的实际包摘要和场景结果一起纳入通过条件。完整组合采用每场独立回环端口与专服无存档退出回执。单机隔离档读取同一份工坊包路径。

**视觉入口**：`FlyingBladeVisuals` 的 `PoseAngle/PoseScale` 负责甩刃、周期形变和退场姿态，`DrawImpulse` 画方向尾流及刃尖短弧。`FlyingBladeImpactEffects` 在原弹幕批次绘制 2×2 命中短闪和碎片，远端按 `FlyingBladeImpactState.Age` 接续，收尾乘现有透明度。`FlyingBladeRenderCheck` 用 `ZENITH_FLYING_BLADE_GPU` 输出固定输入回放并比对命中方向、像素格、年龄与透明度。

**印记表现**：服务端按 `FlyingBladeFamily.MarkBurstRadius` 清算，并同步无伤害的 `FlyingBladeMarkBurst`。`FlyingBladeMarkEffects` 以同一半径显示五向波前和外围刻度，和普通命中共同使用 `FlyingBladePixels`。`FlyingBladeMarkRenderCheck` 比较明暗、两档范围和寿命截止，三进程实战可对账爆发中心、弹幕身份与阶位。

| 入口 | 位置 | 说明 |
|---|---|---|
| `Weapons` | `FlyingBladeFamily.cs:19` | 31 把（7 光剑 + 7 晶光刃 + 3 + 14） |
| `Stages=[1,2,4,6,8,10]` | `FlyingBladeFamily.cs:33` | 8把蓄刃12帧，10把提高爆发范围与倍率 |
| `StepPercent=3` / `StepCap=10` | `FlyingBladeFamily.cs:37` / `:38` | +3%/把，最高 +27% |
| `Activated/Tally/Pass/Sigil` | `FlyingBladeFamily.cs:57-60` | 1/2/4/6基础能力，另有 Rapid/Crescendo 对应8/10 |
| `DamageBonus` | `FlyingBladeFamily.cs:63` | |
| `Enabled` | `FlyingBladeFamily.cs:70` | `Attached && TraitMains.Any() && Activated` |
| `FlyingBladeHand.Launch` | `FlyingBladeHand.cs:35` | 本地生成、扇面、写 `ai[0]=host.type` |
| `FlyingBladeShot.AI` | `FlyingBladeShot.cs:116` | 三阶段 |

**关键数据流**：`SoulSwingPlayer.Begin` → `FlyingBladeHand.Launch` → 取宿主列表（`Pass ? Active : Active.Where(IsMember)`）→ 逐把 `BladeDamage × (1+森林伤害) × DamageBonus` → `NewProjectile(FlyingBladeShot)` → 清空 `Loaded`；成功后 `budget=0`（本体飞剑完全不发）。

**常见问题定位入口**
- "飞刃不出"：`Enabled` 三条件；`Loaded<=0`（刚换魂 0.3 秒窗口）；`PostUpdate` 在手持非剑魂时立刻清零。
- "收回期打不动"：`Sigil` 未达 6 把，`Projectile.damage` 被置 0。

**修改影响提醒**：飞刃由 `OnSpawn` 取得 `SoulId`，首包带阶位；命中印记交 `FlyingBladeMarks`，三秒续期/五层爆发/三十帧冷却在 `FlyingBladeMarkLedger`。服务端代玩家创建的无伤害爆发显式广播。祝福、环境与木矿首击已于136起接入共享主攻来源；142补断锋/归鞘/射程与出生尺寸，验收范围按各版记录。改 `Weapons` 会同时影响 `WeaponFamilyTags.Of`、阶位 tooltip、`EnvironmentTooltips` 的族阶位行。

---

## 10. 族·神圣天堂

**职责**：8 把星光/神圣系剑中任意一把进入有效寄宿，主剑每次合法命中（300 帧/剑魂）从目标上方 600px 落一颗 `StarDamage=1000` 的流星，命中或落地生成 120px 冲击波。

**核心文件**：`HolyHeavenFamily.cs`（14）、`HolyHeavenProc.cs`、`HolyHeavenStar.cs`、`HolyHeavenStarVisuals.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `Weapons` | `HolyHeavenFamily.cs:9` | 8 把；珍珠木剑**同时属木质族** |
| `Enabled` | `HolyHeavenFamily.cs:13` | 至少一把在 `TraitItems` |
| `StarDamage=1000` | `HolyHeavenProc.cs:11` | **常量，不吃任何倍率** |
| `CooldownFrames=300` | `HolyHeavenProc.cs:12` | 键 = `player:SoulId`，换魂重置 |
| `OnMainHit` | `HolyHeavenProc.cs:14` | 条件链在 `:22-24` |

**修改影响提醒**：`HolyHeavenImpact` 的 `timeLeft=2` 是"只炸一次"的实现方式，改它会导致重复结算。

---

## 11. 族·剑灵

**职责**：八把正式成员为附魔剑、养蜂人、飞刀、种子弯刀、无头骑士剑、波涌之刃、泰拉刃、彩虹猫之刃。至少一种激活后，为每个有效出战主攻槽生成可见召唤体，由独立玩家代理使用原寄宿武器。1/2/4/6/8 种不同成员对应五档成长，提供索敌、跟随、攻速、分灵目标和阵型残影；不增加伤害倍率，不修改原物品、SoulId、存档或逐剑伤害口径。召唤体本身 `CanDamage()=>false`。

**核心文件**：`LivingArmamentFamily.cs`、`LivingArmamentProgression.cs`、`LivingArmamentTargeting.cs`、`LivingArmamentTraffic.cs`、`LivingArmamentPlayer.cs`、`LivingArmament.cs`、`LivingWeaponProxy.cs`、`LivingProxyOwnerState.cs`、`LivingChannelProjectile.cs`、`SoulUILivingPanel.cs`。

| 入口 | 位置 | 说明 |
|---|---|---|
| `Members` | `LivingArmamentFamily.cs:9` | 八把正式名册；激活后作用于全部有效出战武器，养蜂人同时保留飞刃身份。 |
| `LivingArmamentProgression.For` | `LivingArmamentProgression.cs` | 五档成长的唯一参数来源；阈值、索敌、跟随、攻速、分灵与残影集中管理。 |
| `LivingArmamentTargeting` | `LivingArmamentTargeting.cs` | 按真实距离、NPC 序号和弹体剑位确定性排序；单目标集火，多目标按有效剑位分配。 |
| `LivingArmamentTraffic` | `LivingArmamentTraffic.cs` | `NewProjectile` 首包绑定魂、真实槽、武器和主攻序号；服务端重判并执行每槽独立有界配额，不退回非法创建。 |
| `LivingArmamentPlayer` | `LivingArmamentPlayer.cs:9` | 本地持有剑魂时按有效主槽补齐召唤体。 |
| `LivingArmament` | `LivingArmament.cs` | 索敌、成长、移动、持续网络同步与武器显示；拥有端和服务器校验真实剑魂，旁观端只保留只读表现。 |
| `LivingWeaponProxy.Tick` | `LivingWeaponProxy.cs:30` | 复制真实玩家状态后临时设置鼠标与线程内 `Current`，调用代理 `Player.ItemCheck()`，`finally` 恢复；原版直接近战实际消费招架时再同步清除真人增益。 |
| `LivingProxyOwnerState.Copy` | `LivingProxyOwnerState.cs:10` | 按伤害类别复制伤害/暴击/攻速/破甲/击退，以及部分原版状态和数组值；不等于所有玩家/模组状态。 |
| `LivingProxyHealing` | `LivingProxyOwnerState.cs:52` | 仅在代理用蝙蝠棍的 `ItemCheck` 内，将该代理的 `Player.Heal` 定向转发给真实玩家。 |
| `LivingChannelProjectile.OnSpawn` | `LivingChannelProjectile.cs:17` | 依靠实际物品来源与归属，为持按或依附玩家的弹幕绑定槽位代理；符合条件的子弹幕可沿父源继承。 |
| `LivingChannelSystem.RunWithProxy` | `LivingChannelProjectile.cs:49` | 仅在本地代理弹幕原版 AI 调用期间替换 `Main.player[owner]` 与鼠标，`finally` 恢复。 |
| `LivingChannelSystem.CanHitWithProxy` | `LivingChannelProjectile.cs:67` | 原版近战弹幕检查方块视线时临时读取相同代理，结束后 `finally` 恢复真人。 |
| `SoulUILivingPanel` | `SoulUILivingPanel.cs` | 只读展示八把成员、寄宿状态、五档轨道、实际参数和下一档说明；不写剑魂。 |

**验证归属**：`LivingArmamentCheck.cs` 检查基础召唤；`LivingProgressionCheck.cs` 检查名册、档位、图鉴、存档快照和目标分配；`LivingEquipmentCheck.cs` 检查真实装备、前缀、减益和强蜂；`LivingChildSightCheck.cs` 检查嵌套招架消费与伤害对照；`LivingRemotePresentationCheck.cs` 检查首包来源和旁观端只读表现；`SoulProjectileTrafficCheck.cs` 检查合法创建、伪造来源和洪泛反例；`LivingLifecycleMultiplayerCheck.cs` 负责真实专服双客户端的迟加入、主动退出、旧实例清理和同魂重连。`LivingMeleeMatrix.cs` 是逐物品固定 90 帧首次攻击冒烟对照，不证明每把武器所有后续帧与衍生机制。

**修改影响提醒**：`LivingWeaponProxy.Tick` 自身只临时覆盖鼠标和 `Current`；`Main.player[owner]` 的临时替换属于 `LivingChannelSystem` 的 AI 和视线回调，两个窗口内其他读取同一玩家数组的逻辑也会看到代理，必须保持 `finally` 恢复。玩家状态只复制已声明字段，不代表全部第三方 `ModPlayer` 状态。召唤体首包和代理原版子弹都必须绑定真实来源，不能通过关闭反作弊或提高阈值绕过流量保护。远端数字弹体编号可在重连后复用，生命周期验收必须先证明旧实例已清理，再核对新实例的当前魂、槽位和武器来源。

---
## 12. 族归属标签、特性与武器图鉴

**职责**：`WeaponFamilyTags` 是"这把武器属于哪些族"的**唯一展示出口**；`SoulTraits` 生成"当前生效/未生效的全部特性条目"（图鉴数据源）。

**核心文件**：`WeaponFamilyTags.cs`、`SoulTraits.cs`、`WeaponCatalogue.cs`、`SoulUIWeaponCatalogue.cs`。正式91项名册及103种物品类型由 `WeaponCatalogue.All` 提供；图鉴页面号为 `SoulUIPages.Catalogue`（6），只读查询真实持有和有效寄宿，不能生成或交换物品。

| 入口 | 位置 | 说明 |
|---|---|---|
| `WeaponFamilyTags.Of(type)` | `WeaponFamilyTags.cs:10` | 固定顺序：飞刃→神圣天堂→剑灵→木质→矿石 |
| `IsAny` / `Line` / `ActivationHint` | `WeaponFamilyTags.cs:25` / `:29` / `:37` | 只有飞刃族输出阶位提示 |
| `TraitCategory` | `SoulTraits.cs:7` | 枚举顺序 = UI 筛选按钮顺序，**只能追加** |
| `SoulTrait` | `SoulTraits.cs:8` | record struct |
| `Active(soul)` | `SoulTraits.cs:15` | `All(soul).Where(t => t.Active)` |
| `All(soul)` | `SoulTraits.cs:16` | 一次性构建全部条目（族/阶位/特技/诅咒/复生） |

**常见问题定位入口**
- "族标签缺一行"：`Of` 的五个 `if` 是唯一来源，新增族必须在此追加。
- "图鉴说未激活但战斗有加成"：多数条目的 `Active` 是**手写复算**，与战斗侧是两份代码（例：`ore-tier-2` 用 `oreCount`，战斗侧用 `MainDamageMultiplier`）。

### 12.1 族计数口径对照（维护必读）

| 族/口径 | 计数表达式 | 位置 | 含奖励位/传奇位 |
|---|---|---|---|
| 木质（族内/战斗） | `PopCount(WoodTypes.Mask(FamilyItems))`；战斗仍经 `TraitEnabled`，当前恒为 true | `WoodTypes.cs:56`；`SoulCurses.cs:90` / `:91` | 是 |
| 木质（支援格授予） | `GrantedBy("wood")` 用 `SetItems` | `SoulSupport.cs:45` | **否** |
| 矿石（族内） | `PopCount(OreFamily.Mask(OreItems))`，按**材质**去重 | `OreFamily.cs:91` | 是 |
| 矿石（支援格授予） | `SetItems ∪ 森林奖励 ∪ 圣林` | `SoulSupport.cs:31` | 部分（否传奇） |
| 矿石（圆满） | `OreCollectionMask == AllMaterials`，**只增不减** | `SoulItem.cs:40` | 是 |
| 飞刃 | `Active ∪ Supports` 过 `IsMember` 计**把数** | `FlyingBladeFamily.cs:47` | 是 |
| 神圣/剑灵 | `TraitItems` 按 `type` **去重** | `HolyHeavenFamily.cs:12` | 是 |
| 环境（收集位） | `EnvironmentCollection` 位图 | `EnvironmentRules.cs:126` | 是 |
| 环境（常驻名额） | `Count(collection) / 4` | `EnvironmentRules.cs:15` | 间接 |

**唯一有环的判定**：`SoulItem.CrownCapacity` → `WoodCrown.Active` → `SoulSupport.FamilyItems` → `SoulItem.Active` → `CrownCapacity`，由 `WoodCrown.evaluating`（`WoodCrown.cs:18`/`:23`）打破，并顺带实现"圣林槽不得自举归冠"。

---

## 13. 环境属性

**职责**：21 个生物群系/地层环境构成与 `BladeFamily`/`WoodKind` **完全正交**的第二维度。武器静态绑定 1~N 个环境；剑魂把已寄宿武器的环境登记成位图；每收集一种环境按 `Shared(1+0.2n) × Forest(1.15) × 领域(1.5) × Adaptation(0.5/1)` 提供属性；每 4 种得 1 个"常驻机制"名额。

**核心文件**：`EnvironmentAttributes.cs`（147）、`EnvironmentRules.cs`（147）、`EnvironmentDiscovery.cs`（自然发现提示及新增名称）、`EnvironmentDotResolution.cs`（标识原生持续伤害致死的实际根节点）、`EnvironmentDotDiscovery.cs`（同帧参与者及指定剑魂的发现回执）、`EnvironmentPlayer.cs`（254）、`EnvironmentEffects.cs`、`EnvironmentTooltips.cs`、`EnvironmentUI.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `enum SwordEnvironment` | `EnvironmentAttributes.cs:10` | `None=0` + 1..21 |
| `EnvironmentRules.All=(1<<21)-1` | `EnvironmentRules.cs:18` | |
| `BlessingSlots` / `Shared` / `Forest` | `EnvironmentRules.cs:23` / `:24` / `:25` | 4/8/12/16/20 → 1..5 名额 |
| `MechanismNames[22]` | `EnvironmentRules.cs:26` | 首位空串 |
| `Values(E)` / `StatsText` / `Color` | `EnvironmentRules.cs:38` / `:47` / `:63` | |
| `Natural(Player)` | `EnvironmentRules.cs:69` | 地形掩码，群系优先于深度 |
| `Adaptation(E, terrain)` | `EnvironmentRules.cs:119` | 互斥群系 ×0.5 |
| `EnvironmentCollection` 等字段 | `EnvironmentRules.cs:124` | `SoulItem` 分部存档字段 |
| `RegisterEnvironments` | `EnvironmentRules.cs:126` | 唯一合法化入口之一 |
| `SetEnvironmentDomain` | `EnvironmentRules.cs:131` | 拒绝未收集环境 |
| `ToggleEnvironmentBlessing` | `EnvironmentRules.cs:133` | 名额不足返回 false |
| `WeaponEnvironmentAttributes.RegisterBuiltins` | `EnvironmentAttributes.cs:87` | **武器→环境唯一手工绑定表** |
| `EnvironmentPlayer.Mechanism` | `EnvironmentPlayer.cs:30` | 三级判定：祝福 → 领域 960 → 自然 |
| `EnvironmentPlayer.Hit` | `EnvironmentPlayer.cs:155` | 21 环境机制总表 |

**常见问题定位入口**
- `EnvironmentRules.cs:90` 提供战斗与界面共用的倍率和适应削弱来源，`EnvironmentRules.cs:98` 判定自然、领域、常驻或休眠。
- "环境机制不跑"：`Mechanism`（`:30`）—— **仅"已收集"只给属性，不给机制**。
- "tooltip 显示未归类"：`SetForType` 未绑定 → `tags.Count==0`。
- "点了不生效"：`ToggleEnvironmentBlessing` 名额不足，UI 走 `feedback` 不弹窗。

**修改影响提醒**：新增环境必须同时改 `SwordEnvironment` 枚举（追加在 21 之后并调 `All` 位宽）、`EnvironmentAttributes.All`、`MechanismNames`、`stats`、`Descriptions`、`Color`、`Natural`、`Adaptation`、`EnvironmentIcons`（必须 1:1 对齐 22 项）、`EnvironmentUI` 里 21 的硬编码。**这是全项目耦合点最多的手工同步表。**

---

## 14. UI 层

**职责**：`SoulUI` 一个 `ModSystem` 被拆成 18 个 partial 文件，提供全屏"魂域"界面：配阵（剑库/剑阵/详情/羁绊核心/木质面板）、特性图鉴、成长记忆（剑位路线/魂芯/封印铭刻）、环境之力、旧物取回。配阵笔记的操作固定在列表上方，`SoulUIBuildNotes` 管理独立滚动及切换剑魂后的确认重置。`SoulUIBuildGuide` 负责推荐方向及往返图鉴／预览上下文，实际确认仍走剑阵物品交换。`SoulCombatReview` 按合法弹体记录20个命中秒窗及主槽伤害，`SoulUICombatReview` 管理两场并排比较和独立详情滚动。

`SoulCombatReviewHud` 从同一份记录状态显示等待、首击后倒计时及结束原因；`SoulTrialHud` 提供试炼状态，`SoulBattleHud` 统一排列两者并避开小地图。世界夹具从真实绘制入口观察战斗提示，不读取正式存档。

**核心文件**：`SoulUI.cs`（主控）+ `SoulUIPages` / `SoulUIStyle` / `SoulUIEffects` / `SoulUIGlyphs` / `SoulUIInformation` / `SoulInfoLayout` / `SoulDomainUI` / `SoulUIArmory*` / `SoulArmoryLayout` / `SoulArmoryPreview` / `SoulUIArmoryBondCore` / `SoulUILibrary` / `SoulUIArchive` / `SoulUIMemories` / `SoulUICurseUnlocks` / `SoulUIBossUnlocks` / `EnvironmentUI`

| 入口 | 位置 | 说明 |
|---|---|---|
| `SoulUI : ModSystem` | `SoulUI.cs:14` | |
| `Open` / `SelectPage` / `Toggle` / `Sync` | `SoulUI.cs:33` / `:38` / `:46` / `:56` | `Sync` 只对 `MultiplayerClient` 生效 |
| `PostUpdateInput` | `SoulUI.cs:75` | P 键、自动关闭（`!playerInventory`/死亡/背包无此魂） |
| `ModifyInterfaceLayers` | `SoulUI.cs:102` | 插 Input Shield + Soul 层；域模式删 `Vanilla:*` |
| `SlotBounds` | `SoulUI.cs:211` | 命中框；域模式 page0 委托 `ArmoryLayout.Slot` |
| `Draw()` | `SoulUI.cs:341` | 唯一总绘制入口，页面分发行 `:382` |
| `DrawHosts` | `SoulUI.cs:404` | page0 → 域模式转 `DrawArmory` |
| `SoulUIPages` 页号 | `SoulUIPages.cs:8` | 0 武器寄宿 / 1 特性 / 2 成长 / 4 旧物 / 5 环境；导航只含 `{0,1,2,5}` |
| `SoulDomainUI.DomainMode` | `SoulDomainUI.cs:13` | **默认 `true`，游戏内无写入点**；只有 checks 会置 false |
| `SoulDomainUI.SelectSlot` | `SoulDomainUI.cs:32` | 选槽会 `ClearArmoryCandidate` |
| `EquipFromInventory` / `ReturnSelected` | `SoulDomainUI.cs:44` / `:55` | 取放物品的两个唯一出口 |
| `SoulArmoryLayout.Create` / `Slot` | `SoulArmoryLayout.cs:9` / `:31` | 纯几何；`Compact = w<1180 \|\| h<620` |
| `SoulArmoryPreview.Evaluate` | `SoulArmoryPreview.cs:8` | 克隆整件剑魂跑真实 `TrySwapHost`，**不写回** |
| `DrawArmory` 三块 | `SoulUIArmory.cs:9` | |
| `DrawArmoryScene` | `SoulUIArmoryScene.cs:24` | |
| `DrawArmoryDetails` | `SoulUIArmoryDetails.cs:15` | |
| `DrawBondCore` | `SoulUIArmoryBondCore.cs:9` | |
| `DrawArmoryLibrary` | `SoulUILibrary.cs:27` | 点击只登记候选，不动物品 |
| `DrawTraits` | `SoulUIArchive.cs:39` | **文件名与内容不符**：实为特性页 |
| `DrawProgress` | `SoulUIMemories.cs:11` | **同上**：实为成长页 |
| `DrawSealUnlockList` | `SoulUICurseUnlocks.cs:9` | 卡内行内展开 `DrawBossUnlocks` |
| `DrawBossUnlocks` | `SoulUIBossUnlocks.cs:11` | 两列，宽 <540 改单列 |
| `DrawEnvironments` | `EnvironmentUI.cs:17` | |
| `SoulInput.Capture/MaskBackground/Begin/End/Restore` | `SoulInput.cs:20` / `:41` / `:48` / `:54` / `:61` | 点击隔离时序 |
| `SoulInkFont` 离线烘焙字形 | `SoulInkFont.cs` / `Assets/UI/Ink/`（来源、许可与复烘命令见 `SOURCES.md`；生成器 `checks/build_ink_font_atlas.js` + `build_ink_charset.py`，游戏内中文名取自 `checks/game_names.py`；图形夹具 `InkFontRenderCheck.cs` + `run_ink_font_gpu.ps1`） | 绘制时逐字贴图，字形与武器图标分别使用线性与点采样。四套图集：标题、正文、楷体、境名。字集：正文与楷体收全模组字面量、本地化和游戏内的简体中文名（物品、NPC），标题另收图鉴名、印章、预览标题与游戏物品名，境名只收 21 个境名；`Item.Name` 不带词缀，词缀不收。全量检查核对缺字、度量及四图集合计 24 MiB 预算；只写日志或只供检查读取的文字在行尾注释「诊断文字不上屏」，不进字集，约定见 `SOURCES.md`。图集外的字符由 `SoulUI.JText` 逐字退回游戏字体，并记进 `SoulUI.jMissingGlyphs`（只写不读）；`run_jiansu_world_render.ps1 -Books` 走完四页后要求这份记录为空。2026-12-13 修过两处：光栅化写覆盖率时列号没减字形最左列，左承不为 0 的字整体右移并丢右缘；字集按文件挑来源，漏了数据文案与游戏内的名字 |
| 剑宿查找和界面偏好 | `SoulUIJiansuSearch.cs` / `SoulInput.cs` / `SoulUIJiansu.cs` | 首次进世界默认剑宿，往后读取客户端 `ModConfigs/ZenithReborn.interface` 的选择。剑库、图鉴、特性、环境可以点击查找或按 Ctrl+F，每页独立保留关键词，回车保留、Esc 撤销输入、右键清空。跳转至指定物品时清除会挡住目标的查询。武器匹配认当前语言的真实物品名、族名和图鉴登记时的历史名称（历史名只作搜索别名）。宽屏输入时放大镜右侧展开搜索签（`DrawJSearchTag`），回车收拢，有关键词时悬停放大镜再展开；查找与筛选生效时图标各带一枚小标，剑珠列没有结果时给出可点的复原入口（`JRestoreBounds`）。 |
| 剑宿跨页交互 | `SoulUIJiansuNavigation.cs` / `SoulUIInformation.cs` / `SoulUIBuildGuide.cs` / `SoulUIBuildNotes.cs` | 共用顶栏与返回历史，Ctrl+Tab 切换主页面，Backspace 返回来源页。剑库、列表和详情支持拖动滑块。剑星详情的下一目标进入成长记忆，三种试炼可互切并返回成长记忆。构筑推荐在页内预览、取消或确认背包寄宿。配阵笔记能筛选未就位项，根据武器标识定位背包、实际剑位或获取途径。从工具页定位到剑阵后可返回原页。首页世界难度经独立确认后调用 `SoulDifficulty.Toggle`：非宽屏的入口是顶栏按钮，宽屏收在设置菜单，提示期间的确认与取消都落在排布、寄宿两个按钮上。真实物品从暂停恢复时由 `SoulUIJiansuSky` 显示 B4 金环。族阶位可进入同族图鉴，族筛选与阶段和持有范围可叠加，多族武器分别直达对应特性。环境可反查图鉴，成长可定位个人封印，实战记录可查阅当时的武器。旧物逐件归还，最后一件可寄宿时定位到剑库。`run_jiansu_world_render.ps1 -Hosting` 覆盖跨页输入与交易。问号帮助浮层（`JiansuHelpKeys`、`DrawJHelp`、`OpenJHelp`）只列当前模式用得到的动作，开着时它在最上层：面板内外分别保留或收起、两种按下都消费，右键、滚轮、Ctrl+Z 和底层悬停都被拦下，打开时清掉剑珠待点击状态，切页与关闭时复位。宽屏剑阵页逐层退出 `JiansuExitLayer` 由 `SoulUI.PostUpdateInput` 调用：拖动、展开的菜单、帮助、剑籍、难度确认，退掉一层就拦下这次 Esc（`jEscConsumed`：被用掉的那一帧不再向下派发），按住期间每帧清背包触发键；没有可退的一层时仍由原版关闭界面。剑阵页走 `JWeaponExitLayer`，宽屏特性名录走 `JTraitExitLayer`。以上两处 2026-12-13 编译通过、全量回归 11855 项同包通过并已安装（sha256 7b838cd7…）；图形客户端实机查看未做 |
| 剑宿剑珠、书签与剑籍 | `SoulUIJiansuLibrary.cs` / `SoulUIJiansuDetailMotion.cs` / `SoulUIJiansuPanels.cs` / `SoulUIJiansu.cs` | [交互规格 V2](剑宿设计-交互V2.md)、[决策记录](剑宿设计决策记录.md)。宽屏左缘是单列剑珠，悬停展开书签，珠与展开的书签是同一热区。按下只记住来源，移过约 6 个显示像素才起拖，原地抬起才开关剑籍；Shift＋左键快捷寄宿或取回，右键看图鉴。剑籍只跟随主动点选的剑珠，常态不画右栏与拦截区，拖动时暂藏，取消后恢复。每帧开头由 `UpdateJBookmarkRect` 算一次书签占位，供宿名与流星避让共用。剑籍里的按钮依赖绘制建立的详情，无界面的回归点不到。筛选与排序走筛选菜单，笔记、推荐、记录走「更多」，动效、世界难度、旧界面走设置。紧凑档仍是分组列表，见「剑宿窄屏排版」。2026-12-13 细化（未编译、未验收）：放大镜与筛选图标沿剑珠中心轴，筛选菜单整列排在剑珠带右侧，和搜索、书签互斥，菜单外点击只关菜单并消费这次按下；滚动上限按实际排完的内容底边算，按伤害排序用 `BladeDamage`；剑珠三态是族色细环、悬停微光、剑籍锁定的青玉双环；被查找或筛选藏起来的剑星只提示，单击才清条件（`JHiddenStarHint`、`LocateHiddenJiansuStar`）。宽屏剑籍按内容流式排布（`DrawJiansuOpenDetail` 每帧写入 `jFlow`），没有内容的章节不占高度，遮罩 `JCodexVeil` 只到内容末行，其下的剑星照常可停可点；关闭是剑籍左缘的箭头 `JCodexClose`；没有空位时提示可交换，换不了时给 `TrySwapHost` 的原因（`JSwapBlock`，结果缓存）。同日集成复核（未编译、未验收）：宽屏剑籍改为先排版再绘制，`PlanJFlow` 只排不画，`DrawWideCodex` 在画蒙层前调它并用 `SetJVeilTarget`／`StepJVeil` 每帧存回遮罩实际下缘，换目标从当前值续播；登记给命中和悬停的 `jFlow` 只认新内容，交叉淡化时蒙层取新旧并集。待寄宿剑的主动作走寄宿预览规则（`JHostBlock`，`TrySwapCopy`，按剑位状态缓存），放不进去只写原因、不留可点的按钮。书签两行按实际字面高度居中（`SoulInkFont.Extent`、`PlanJBookmark`），先长签再截字。剑名整名选字体（`JNameFont`），宽屏 30 字号、36 步距，印章压到属性时属性下让 |
| 剑宿特性名录（G1） | `SoulUIJiansuTraits.cs` / `SoulUIJiansuTraitIndex.cs` / `SoulUIJiansuTraitReader.cs` | 设计负责人 2026-12-13 的 `Design-G1`（取代特性星图；星座方案暂停，不预留入口、不建立族映射）。只在宽屏新版（`JTraitPage`：`page == Traits && !JCompact && jiansuPreview`）启用，`SoulUI.Draw` 参照剑阵页提前返回，整页自己画、自己收输入；紧凑档与旧界面仍走 `SoulUIArchive.DrawTraits`。页面状态沿用 `activeTraitsOnly`／`catalogFilter`／`traitSelection`／`traitListScroll`，所以 `SelectTraitScope`、`SelectTraitCategory`、`SelectedTraitKey` 与图鉴的定向入口都保留，条目身份只认 Key。每帧一次 `SoulTraits.All` 快照（`JTraitSnapshot`），查找命中、范围、分类计数都从它推出；`SyncJTraitSearch` 在首个非空查找词出现时记住原分类、展开和阅读位置并回全目，清空时还原。主文件管骨架、玩家短文案（`JTraitBrief`，数值照规则源原文抄写，花括号位才是实时值）、附加内容（`DrawJTraitExtra`：诅咒类挂 `DrawBossUnlocks`、剑灵类挂 `DrawLivingPanel`，放在「完整规则」里）、意图应用（`ApplyJTraitIntent`）和逐层退出（`JTraitExitLayer`）。索引列、工具行与空结果在 `SoulUIJiansuTraitIndex.cs`，只返回意图；行测量、展开正文、玉点与滚动锚点（`JTraitAnchoredScroll`）在 `SoulUIJiansuTraitReader.cs`，绘制和命中共用 `BuildJTraitLayout`。只读，不改战斗、存档、网络和星轨。借用信息页面板期间由 `infoVisibleBounds`（`SoulUIInformation.cs`）把可见范围换成名录视口。2026-12-13 编译通过、全量回归 11855 项同包通过并已安装（sha256 7b838cd7…）；图形客户端实机查看未做；图鉴定向进入改按 Key 直接展开（`RevealTrait`，由 `SoulUIJiansuCatalogue.cs` 的「查看特性」调用），只有确定不了唯一逐剑 Key 时才按族分类进入 |
| 剑宿切页动效与三页公共分发 | `SoulUIJiansuPageMotion.cs` / `SoulUIJiansuBooks.cs` / `SoulUIJiansuRealmBridge.cs` | 设计负责人 2026-12-13 的 `Design-G234`（`01-集成与共享接口`、`03-切页与交互动效`、`07-观境与画景接口`）。`SoulUIJiansuPageMotion.cs` 是五页共用的切页动效：`SelectPage` 得到目的地后、覆盖页之前调 `BeginJTurn`，青玉线从当前位置滑向目标再回弹（`JTurnLine`，约 0.27 秒）；点当前页只按一下（`JPressTab`／`JPressY`）；各页入页采样 `JEnterPhase`／`JEnterX`／`JEnterAlpha`／`JLandY`，按下回弹用 `JPressScale`；从别的主页回到剑阵时剑珠图标有一次亮度恢复和 12 显示像素落位（`JReturnAlpha`／`JReturnY`，只作用于 `JiansuIcon.Star`，一开始拖动就停）。`SoulUIJiansuBooks.cs` 是成长、环境、图鉴三页新版的公共分发：`JPageFrame`（内容区、指针、滚轮、按下沿、裁剪矩阵）、`InputJBook`／`DrawJBook`／`ExitJBookLayer`／`ResetJBooks`，各页只实现自己的五入口（`DrawJX`／`InputJX`／`ExitJX`／`ResetJX`／`HintJX`）。`SoulUIJiansuRealmBridge.cs` 管观境与画景事件：按住 O 临时观境（`HandleJRealmKeys`，方向键翻已收集的境）、`JRealmMix`／`JRealmChrome`、每帧一份画景快照 `ReadJRealmShot`（换景时旧境是 `From`，0.65 秒后清掉）和新收藏的初见（`BeginJRealmReveal`）。五个集成落点：`SoulUI.Draw` 提前返回、`SelectPage` 启动切页动效、`UpdateJiansuInput` 分发输入、`JiansuExitLayer` 逐层退出、`ResetInformation` 复位。2026-12-13 编译通过、全量回归 11855 项同包通过并已安装（sha256 7b838cd7…）；图形客户端实机查看未做 |
| 剑宿共用星空（剑阵／特性／成长／图鉴） | SoulUIJiansuSky.cs / SoulUIJiansuAtmosphere.cs | DrawJiansuSkyLayers 统一动态星云、星点、暗角和静态回退。DrawJiansuBookSky 只画背景，不动剑阵排布，环境页保留独立画景。验收见 artifacts/jiansu-review/dot-1213-shared-sky/。 |
| 剑宿成长、环境、图鉴三页（G234） | `SoulUIJiansuGrowth*.cs` / `SoulUIJiansuEnvironment*.cs` / `SoulUIJiansuCatalogue*.cs` / `SoulUIJiansuRealm*.cs` | 只在宽屏新版（`JBookPage`）启用，紧凑档与旧界面仍走 `DrawProgress`／`DrawEnvironments`／`DrawWeaponCatalogue`。**成长**：`SoulUIJiansuGrowth.cs` 管状态、每帧快照与意图（六类旅程动作、史莱姆王剧情、`pendingSealFocus` 定向），`SoulUIJiansuGrowthView.cs` 管舞台、封印、外环、剑位、剑核与试炼的版面和绘制，`SoulUIJiansuGrowthReader.cs` 管阅读层。**环境**：`SoulUIJiansuEnvironment.cs` 是全页唯一的写操作出口（`ApplyJEnvIntent`：展开领域、恢复自然、常驻开关，失败走 `feedback`），`SoulUIJiansuEnvironmentScroll.cs` 管行首与二十一境长卷，`SoulUIJiansuEnvironmentReader.cs` 管题名、摘要、操作行与阅读层，`SoulUIJiansuEnvironmentScene.cs` 是画景组缺位时的静态备位（平时不画）。画景由 `SoulUIJiansuRealmArt.cs`（总入口）／`RealmScene.cs`（二十一境构图常量表）／`RealmMotion.cs`（粒子与初见）／`RealmAsset.cs`（分层插画按名加载，缺的层继续用程序绘制）在 `DrawJBook` 里铺满全屏，页面的题名、正文与长卷叠在景上；观境展开时页面文字随公共顶栏一起退去。**图鉴**：`SoulUIJiansuCatalogue.cs` 管状态、筛选口径、查找与外部定位（`revealWeapon`、`OpenRegionCatalogue`）的消费，`SoulUIJiansuCatalogueShelf.cs` 管工具行、下拉、架体与图标，`SoulUIJiansuCatalogueReader.cs` 管剑籍。数据都取当前剑魂、真实环境与物品，图鉴不提供取回、交换或寄宿。2026-12-13 编译通过（零错零警）、全量回归 11855 项通过并已打包安装；图形客户端实机查看未做，回执见 `artifacts/jiansu-review/Design-G234/`（不入库） |
| 剑宿动态星空 | `SoulUIJiansuSky.cs` / `SoulUIJiansuAtmosphere.cs` / `SoulUIJiansuNebula.cs` / `SoulUIJiansuMeteors.cs` | [规格 V3](剑宿设计-动态星空V3.md)。宽屏剑阵页在宽天幕上走 `SoulUIJiansuNebula` 的云层着色器，失败时退回静态底图，两者不叠画。`SoulUIJiansuAtmosphere` 每帧读一份只读快照，管视差、星点、近尘与觉醒进度；`SoulUIJiansuMeteors` 只画环境流星。背景不改剑位、投影与命中，不写界面状态。宿名与流星只避让当前实际画出的元素，按住 O 观星时只避让剑星。用 `run_jiansu_world_render.ps1 -Sky` 在隔离客户端采集关键帧与静置帧率 |
| 剑宿窄屏排版 | `SoulUIJiansuCompact.cs` / `SoulUIJiansuLibrary.cs` / `SoulUIJiansuPanels.cs` | 画布缩放乘 UI 缩放低于 0.75 时使用紧凑页签、剑库和底栏，按可用高度重排读数。绘制和输入共用矩形，剑位投影不变 |
| 剑宿动效与联动 | `SoulUIJiansuMotion.cs` / `SoulUIJiansuEvents.cs` / `SoulUIJiansuDetailMotion.cs` | [交互规格](剑宿界面-交互语言.md)。剑阵与天幕沿用游戏时间；宽屏成长、环境、图鉴的局部过渡独立于暂停，关闭动效或失焦直达终态。动效开关只写客户端偏好，宽屏的开关在设置菜单。星轨、寄宿与取回根据真实事件绘制；紧凑档的天幕与名牌共用焦点、右栏分段显示，宽屏由剑珠、书签与剑籍承接。`run_jiansu_world_render.ps1 -Motion -Size Both` 分别采集静置、拖拽和改选帧率并核对取回落点。其中连续帧回放 `JiansuMotionProbe.ReplayMotion` 仍点旧的筛选按钮、顶栏按钮和滚动条，宽屏剑珠界面下没有改写，也没有重跑。2026-12-13 起宽屏每帧由 `FocusJMotion` 算出唯一的主要焦点 `jFocusId`，星体选中态、射线、星轨高亮、星云染色与流星避让都读它：拖动只看落点，观星清空，剑籍打开时固定到它所属的在阵剑，没有剑籍时先悬停、再明确点选；这一条没有编译和验收 |
| 剑宿画面与排布 | `SoulUIJiansu.cs` / `SoulUIJiansuView.cs` / `SoulUIJiansuSky.cs` / `SoulUIJiansuPanels.cs` / `SoulUIJiansuArrangement.cs` / `SoulJiansuPlacement.cs` | 魂域旧版首页可点“进入剑宿”进入，也可按快捷键（未绑定时为 F6）；宽屏剑宿从设置菜单回旧界面，紧凑档点顶栏“旧界面”。顶栏复用已有四个信息页，从武器寄宿返回剑宿。详情栏成轨图标可定位相邻剑星。宽屏左缘留给剑珠列 112 个显示像素，天幕铺满其余宽度；顶栏、底栏与面板按游戏界面缩放贴边。绘制与命中共用投影，存档和成轨仍按基准坐标计算。拖动预览让位后的实际落点与成轨变化，Shift＋拖动可交换两个位置，松手提交，右键或移出天幕取消，Ctrl+Z 撤销最近一次排布。支持同心环、北斗、剑锋及恢复当前预设的归位。按主要焦点（宽屏是 `jFocusId`，其余排版是 `jTrackFocus`）提亮相连星轨，四种职分轮廓仅用于显示；背景与避让见下一行「剑宿动态星空」。2026-12-13 细化（未编译、未验收）：宽屏的宿环与阵型行以 `JSkyCenter`（设计天幕投影后的中点）为心，阵型行的文字、命中、选中短线和宿名避让读同一份 `JPresetRow`（按布局状态缓存）；「星象」入口在阵型行右侧，图例贴着它展开；命星是圆心加光冕，杀星只在四个方向出长尖芒，暂停的剑位画成熄灭的星。`run_jiansu_world_render.ps1 -FirstVisit` 新建隔离角色并在读档首次进入时截图，`-Arrangement` 默认读取本机游戏分辨率和缩放，`-Size Wide/QHD/Laptop` 分别复核 1920×1080、2560×1440、1920×1200，`-Size Narrow` 保留 640×720 边界检查 |
| 剑宿坐标存档和同步 | `SoulItemJiansuPositions.cs` / `SoulItem.cs` / `SoulUIJiansuView.cs` | 按槽号保存归一化位置和当前阵型，旧档回落同心环。克隆、重铸和前缀重建保留不可变快照。布局附在剑魂装备同步中，`run_flying_multiplayer.ps1 -Jiansu` 验证专服与两客户端同包位置 |
| 剑宿星轨与攻速 | `SoulJiansuLayout.cs` / `SoulJiansuTracks.cs` / `WeaponFamilyTags.cs` / `SoulCadence.cs` | 画布上 240 像素内的有效同族剑位自动连接，支援位可以成轨但不计攻速。参与成轨的非支援剑位各加 4% 剑魂攻速，最多 12%，参数与用户确认的原话见[剑宿设计决策记录](剑宿设计决策记录.md)。图形端和专服以已提交的布局推导星轨。用 `run_jiansu_world_render.ps1 -Tracks` 验证拖拽成轨，`run_flying_multiplayer.ps1 -Jiansu` 核对三端星轨与主攻弹体 |
| 剑宿寄宿 | `SoulUIJiansuHosting.cs` / `SoulUIJiansuLibrary.cs` / `SoulUIJiansuFormation.cs` / `SoulDomainUI.cs` | 两种模式共用筛选、按族分组或按剑籍伤害排序、滚动、定位与取回。暂停筛选显示可取回的停用物品，逐件取回后定位到下一件。右键剑库条目查阅图鉴，Shift+左键仅填可用空位或取回原物，寄宿拖动用副本预览目标剑位、面板差值、成轨和支援容量。背包剑在紧凑档按行起拖，在宽屏从剑珠移过阈值起拖，都切入寄宿并绑定真实物品与槽号，空处优先选已解锁支援空位，落在剑星可交换，取回由既有背包事务处理。寄宿和排布的输入互斥。`run_jiansu_world_render.ps1 -Hosting` 验证当前分辨率下的交互和物品归属，夹具 `JiansuHostingProbe` 按排版分流；2026-12-13 按剑珠操作改写后只做了编译，没有执行。同日 V3.1 细化（未编译、未验收）：落点提示卡 `DrawJDropCard` 按文字宽度排版并避开指针与落点；寄宿落点立即显示换下谁、换上谁、族阶与全阵攻速的变化，在同一剑星停稳约 250 毫秒后展开伤害、暴击、击退，支援位只写提供武器特性，无效落点只说原因；宽屏的空位选择按钮在 `JRight - 326`，不与「更多」和来源返回重叠 |
| `SoulUIDecor` 装饰层 | `SoulUIDecor.cs` / `Assets/UI/Decor/*.png`（`Ornate*` 金属角饰边条宝石按钮剑位 + `SoulCrestV2`/`Divider`/`Constellation`/`Blade`/旧 `Crest`/`Corner`） | **纯绘制装饰层，不改布局与命中框**（`internal static class`，非 `SoulUI` partial）：分片平铺/三切片/整图绘制本地生图贴图；2026-11-09 起把剑徽、按钮、槽位、边框提亮到可见强度并接入 `Pixel/Footer` 页脚横条，不再压到接近不可见。归属 §14 UI 层，依赖 `SoulUIStyle.cs`、`SoulUIInformation.cs`、`SoulUIArmoryScene.cs`、`SoulDomainUI.cs` 的调用与 `VfxIsolation.cs`（独立总闸 `UIDecor`，不进 `Branches`）；服务端 `Main.dedServ` 早退、贴图加载失败缓存 null 静默跳过 |
| 本地生成的华丽装饰候选 | `SoulUIDecor.DrawOrnateFrame` / `DrawActionPlate` / `DrawSlotPlate`、`Assets/UI/Decor/Ornate*.png` | 面板边角、平铺边条、动作按钮和主攻剑位底座；候选未经用户美术确认，不改变交互几何 |
| `SoulUIPixel` 像素风层 | `SoulUIPixel.cs`（成员行号随版本漂移，按符号名 grep 定位） | **界面像素风唯一规则来源**（`internal static class`，非 `SoulUI` partial）：纯绘制规则，不改布局/命中框/文字。成员：`Active`(`VfxIsolation.PixelUI && !Main.dedServ`)、`Sampler`(PointClamp)、`Sprite`/`Panel`/`Backdrop`/`HeaderBar`/`FooterBar`/`Emblem`(贴图缓存，dedServ 早退、异常吞 null)、`NinePatch`/`NinePatchScaled`(九宫格；后者分离源/目标边框宽度，源 8px 放大到屏幕 24px 形成粗颗粒硬像素，是大面板贴图主体的关键)、`StretchH`(横向三切片)、`TileFill`(像素织纹平铺)、`Quant`(RGB 8 台阶、Alpha 保留)、`Snap`/`SnapScale`、`SteppedBox`/`CornerFor`、`SteppedGlow`/`SteppedVeil`(硬边档位渐变)；总闸 `VfxIsolation.PixelUI`（独立开关，不进 `Branches`、不参与 `SetAll`）；**中文文字未点阵化**（无点阵字体资源、布局耦合 `MeasureString`），只做整数对齐；服务端不加载图形资产；2026-11-09 统一风格重制后 `Assets/UI/Pixel/` 扩充为面板/织纹/图标/环带共享资产族（新增 `Frame`/`Plate`/`Rule`/`Glow`/`Veil`/`Shard`/`Glyphs`/`Progress`/`Tab`/`Ring`），16 色调色板、2×2 硬像素、二值 alpha 的**单一真源**是 `docs/剑魂UI贴图制作与替换手册.md`「统一风格规格」 |

**关键数据流**：`Toggle` → `ModifyInterfaceLayers` 插层 → `PostUpdateInput` 里 `SoulInput.Capture` 屏蔽世界输入 → `Draw()` → `SoulInput.BeginSoulLayer` → 页面读 `soul.*` 只读数据 → 点击 → `TrySwapHost` → `SyncInventory` + `Sync` → `EndSoulLayer` → `RestoreAfterInterface`。

**常见问题定位入口**
- "点按钮时人物也在挥剑"：`MaskBackground`（`SoulInput.cs:41`）必须同时清 `Main.mouseLeft`、`PlayerInput.Triggers.Current.MouseLeft`、`Player.controlUseItem` 三处。
- "剑位画歪"：`SoulArmoryLayout.Slot`（`:31`）与 `SlotBounds`（`SoulUI.cs:211`）、`SoulItem.SupportOrdinal`（`:28`）三处必须同口径。
- "详情页数字与背包不一致"：`SoulArmoryPreview` 走克隆，不写回真身。

**修改影响提醒**：`SoulArmoryLayout` 是 UI 与点击判定的**唯一共享几何源**；`SoulInput` 时序一旦改动会波及整个游戏输入（不止模组 UI）。`DomainMode` 恒 true 使整套"浮窗 + 剑环"代码成为**仅自检可达的休眠路径**（`DrawChrome`、`DrawSoulRing`、`HandleWindowDrag`、`PanelBounds`/`TabBounds` 非域分支，约 300 行）。

---

## 15. 渲染与特效

**职责**：所有视觉分支的开关（`VfxIsolation`）、状态包装（`VfxRenderState`）、逐项热键调试（`VfxPartDebug`）；飞剑带面、屏幕折射、表面材质、星芒/粒子/飞刃特效。

**核心文件**：`VfxIsolation.cs`（244）、`VfxPartDebug.cs`、`VfxRenderState.cs`、`SoulMaterialTrail.cs`、`SoulTrailUnits.cs`、`SoulTrailMotion.cs`、`SoulTrailEnding.cs`、`SoulVisuals.cs`、`SoulRibbonMesh.cs`、`SwordFlightTrail.cs`、`SwordBodyColorNoise.cs`、`VfxSwordMask.cs`、`VfxMaskData.cs`、`SoulSceneRefraction.cs`、`GlassMaterialPreset.cs`、`SwordSpaceDistortion.cs`、`SwordFlowMaterial.cs`、`SurfaceMaterialDefinition.cs`、`SurfaceMaterialRenderer.cs`、`MaterialInheritance.cs`、`MaterialQuality.cs`、`SwordFlowMeshBasis.cs`、`SwordFlowPalette.cs`、`SoulZenithEffects.cs`、`SwordSpark.cs`、`SoulFlowParticles.cs`、`EvapCircle.cs`、`ViscousSlash.cs`、`FlyingBladeVisuals.cs`、`SwordEnchantmentVisuals.cs`、`BlessingCamera.cs`、`HolyHeavenStarVisuals.cs`

| 入口 | 位置 | 说明 |
|---|---|---|
| `VfxIsolation.PureCodeOnly => false` | `VfxIsolation.cs:12` | **是表达式不是字段**，不可运行时切换；置 true 会一次关掉 12 个外部输入分支 + 全部贴图加载 + 滤镜 |
| `SwordTrail` 等 `Branches` | `VfxIsolation.cs:63` 区块 | 10 项（B1–B10） |
| `Parts[26]` / `PartValues` | `VfxIsolation.cs:107` / `:138` | |
| `PartValue(string)` | `VfxIsolation.cs:141` | **全代码库零调用** |
| `GlassParts[7]` | `VfxIsolation.cs:226` 区块 | |
| `ViscousSlash` 开关 | `VfxIsolation.cs:36` | 默认 false，**不在 61 项清单内** |
| `UIDecor` 开关 | `VfxIsolation.cs:39` | 默认 true，`SoulUIDecor` 界面装饰层独立总闸（三个绘制方法各首行检查）；与 `ViscousSlash` 同类：不进 `Branches` 数组、不参与 `SetAll`、**不在 61 项清单内**，只能改字段关；装饰层职责见 §14 |
| `VfxPartDebug.PostUpdateEverything` | `VfxPartDebug.cs:23` | F7/F8 移动、F9 切换、F10 全关 |
| `VfxRenderState.DrawWithRestoredState` | `VfxRenderState.cs:9` | 保存/还原 Blend/Depth/Raster/Scissor + **0~2 号**纹理槽，进入置 Additive |
| `SoulVisuals.PostDrawTiles` | `SoulVisuals.cs:54` | 世界层主入口；`CompositingReady` 时提前 return |
| `SoulMaterialTrail.Draw` | `SoulMaterialTrail.cs:22` | → `SwordFlowMaterial.Draw` |
| `SoulBlade.DrawRibbonShader` / `PreDraw` | `SoulBlade.cs:290` / `:485` | |
| `SwordFlowMaterial.Draw` / `Load` | `SwordFlowMaterial.cs:223` / `:52` | 有材质走 `SurfaceMaterialRenderer`，否则走常量路径 |
| `SoulSceneRefraction.PrepareNormals` | `SoulSceneRefraction.cs:64` | 在 `On_FilterManager.BeginCapture` 内烤 normal/surface RT |
| `GlassScreenData` | `SoulSceneRefraction.cs:127` | 滤镜合成 |
| `SwordFlowPalette` | `SwordFlowPalette.cs` | 剑色 → 暗/中/亮三阶 |
| `SoulZenithEffects.DrawTip` / `EmitFlying` | `SoulZenithEffects.cs:44` / `:25` | 星芒 / 飞行 dust + 两处光照 |
| `FlyingBladeVisuals.Draw` | `FlyingBladeVisuals.cs:165` | 拖尾、环影仍在 `PreDraw` 切加法批次，武器与命中像素沿原 alpha 混合批次绘制 |
| `BlessingCamera` | `BlessingCamera.cs:33` 区块 | ILHook `Main.InitTargets` 扩离屏留白 |

**渲染管线（一帧顺序）**：`PostUpdateEverything`（滤镜启停/队列推进）→ `OnPreDraw`（`BlessingCamera`、`VfxSwordMask.PrepareFrame`）→ 世界绘制 → `SoulVisuals.PostDrawTiles`（主拖尾 + 消散片）→ 实体 `PreDraw`（残影/剑体/星芒）→ 弹幕 `PreDraw`（飞刃）→ Dust → `On_Main.DrawDust`（`ViscousSlash`）→ `On_FilterManager.BeginCapture`（`PrepareNormals`）→ 滤镜合成。

**⚠ 已知的坑（本次调查最有价值的产出）**

| # | 事实 | 证据 |
|---|---|---|
| 1 | **P01~P26 与 GlassParts 共 33 项是空开关**：按 F9 只改面板文字，画面零变化 | `VfxIsolation.PartValue`（`:141`）零调用；`ZRSwordFlow.fx` 中 `uPart` 出现 0 次；`ZRGlassScreen.fx` 中 `uGlassPart` 出现 0 次；唯一消费方是 `VfxPartDebug.cs:80/85/106/111` 的读写 |
| 2 | `Parts` 数组顺序与 shader 声明顺序一致的注释约束**已失效**（shader 已重写） | `VfxIsolation.cs:101` 注释 vs 实际 uniform 表 |
| 3 | `ViscousSlash` 绕过总闸，**不在 61 项清单里**，只能改字段关 | `VfxIsolation.cs:33-36` 注释记录历史 |
| 4 | `SurfaceMaterial` 管线整体休眠：`bindings.json` 的 `weapons` 为 `{}` | `SwordFlowMaterial.Load`（`:52`）读空 → `surfaceMaterials` 为空 → 永远走常量路径 |
| 5 | 4 个 `.fxh` 是**双重孤儿**：无 `#include`，又被 `buildIgnore` 排除 | `build.txt` 与全库 `grep include` 命中 0 |
| 6 | `SoulSceneRefraction.Capture()` 全库无调用 → `Scene` 恒 `null`，`uSceneUvTransform` 恒 `(0,0,1,1)` | 窗口缩放/视口偏移时折射会有偏差 |
| 7 | `SwordSpaceDistortion` 参数入口无调用者，`ZRSwordSpaceWarp.fxh` 未被 include → 空间扭曲完全无效果 | `SwordSpaceDistortion.cs` 全文 |
| 8 | `VfxRenderState` 只保存 **0~2 号**纹理槽；`SurfaceMaterialRenderer` 用 16 槽 | 混用时有槽位遗漏风险（潜在，非现状缺陷） |

**修改影响提醒**：`PureCodeOnly` 一改影响全模组所有非纯几何特效（贴图加载、蒙版图集登记、粒子降级到 MagicPixel、滤镜激活）。`GlassFilter` 关闭同时省掉每帧 2~4 次全屏 RT 清屏 + 整条带面重绘，是最大的性能开关。

---

## 16. 资产与材质管线

**职责**：把制作端素材（`VfxLibrary`）在**构建期**转成主模组内的贴图与常量类；运行时不读 `VfxLibrary`。

| 环节 | 位置 | 说明 |
|---|---|---|
| 矿石剑身蒙版 → 贴图 | `checks/emit_vfx_mask_data.py:11` | `assert` 恰好 21 把 H4；`:20` 校验 `atlasSha256`；`:22` `shutil.copyfile` 到 `ZenithReborn/Assets/Vfx/SwordBody/` |
| 同上 → 常量表 | `ZenithReborn/VfxMaskData.cs` | 39 行，21 条 `Row`（生成文件，**禁手工改**，见 `:6-8` 注释） |
| 玻璃预设 → 常量类 | `checks/emit_glass_preset.py` | 读 `VfxLibrary/Materials/SwordTrail/Glass/preset.json`，`assert scope=='developer-authoring-only'` |
| 着色器编译 | `checks/compile_effects.py` | `run_wood_checks.ps1:17` 调用；失败即中断回归 |
| 运行时贴图请求 | `VfxSwordMask.cs:32` 区块 | `ModContent.Request<Texture2D>("ZenithReborn/Assets/Vfx/SwordBody/…", ImmediateLoad)` |
| 材质绑定（当前空） | `ZenithReborn/Assets/Vfx/Materials/SwordFlow/bindings.json` | `weapons: {}` |
| 逆向写回（唯一） | `checks/import_material_export.py` | 材质实验室导出 → `--apply` 才写，写前备份到 `artifacts/material-import-backups` |

**运行时代码里的贴图引用**分三类：`Terraria/Images/*`（原版资源）、`ZenithReborn/Assets/Vfx/**`（剑身与材质）、`ZenithReborn/Assets/UI/**`（`BossPortraits/` 动态肖像、`Decor/` 装饰元件由 `SoulUIDecor.cs` 的 `Root` 前缀加载、`Pixel/` 面板主体与平铺织纹由 `SoulUIPixel.cs` 的 `Sprite` 缓存加载）。后者自 2026-11-09 起不再是「旧候选」：`Panel`/`Backdrop`/`Footer` 已进生产绘制路径；`Pixel/` 已按统一风格规格扩充为完整共享资产族，规格与替换约束的**单一真源**见 `docs/剑魂UI贴图制作与替换手册.md`「统一风格规格」（`BossPortraits/` 原版立绘刻意不纳入本次统一）。`SwordSpark.cs:10`、`SoulFlowParticles.cs:77` 还有 `PureCodeOnly → MagicPixel` 降级分支。

---

## 17. 本地化

**职责**：`Items/Buffs/NPCs/Projectiles/Keybinds` 五类的显示名与说明。

| 分类 | 覆盖 | 缺口 |
|---|---|---|
| Items | 10 条（`SoulItem`、`GuardianGel`、4 个召唤物、6 个魂芯） | 原缺口为 `SlashZenithTest` 中文侧两键被注释 → 走类型名；该遗留测试剑及本地化键已随 T5 删除，缺口已消失（已删除，保留历史记录） |
| Buffs | 10 条全覆 | — |
| NPCs | `GuardianSlimeKing.DisplayName` | — |
| Projectiles | 英文 12 / 中文 12 | 0.3.133 补齐原有六项中文缺口；其余界面文字的英文本地化仍待完成 |
| Keybinds | `OpenSoul`、`ActivateYujian` | — |

**重要事实**：
- **界面文字全部硬编码在 `.cs`**（如 `SoulUIPages.Name` 的"武器寄宿/剑魂特性/成长记忆/环境之力"）。**改界面文案改 `.cs`，改物品名/提示改 hjson。**
- `VfxPartDebug` 的 61 项标签与 `VfxIsolation.Label` 全是硬编码中文，**不参与本地化**，英文客户端也会看到中文调试文本。
- 全局只有 1 条本地化断言（`Check.cs` 校验 `DawnCore.DisplayName == "初光魂芯"`）。

---

## 18. 验证体系

**职责**：`checks/ZenithPrototypeCheck` 是**独立 tML 附属模组**，唯一目的是给主模组做可自动化验收。

| 项 | 内容 |
|---|---|
| 文件数 | **162** 个 `.cs` |
| 引用方式 | `HintPath = ../../ZenithReborn/bin/Release/net8.0/ZenithReborn.dll` —— **引的是上次构建产物**，不是源码 |
| 硬编码路径 | `<Import Project="E:/SteamLibrary/.../tMLMod.targets" />` → **不可移植** |
| 调度入口 | `Check.cs:11` `class Check : ModSystem`；`PostAddRecipes`（服务端）/ `PostUpdateEverything`（客户端） |
| 路由机制 | `Check.cs:34` 读 `ZENITH_CHECK_REPORT`，按 `ZENITH_*` 参数选择专项或全量套件 |
| 总回归入口 | `ZENITH_WOOD`（`Check.cs:179`）串联各模块套件 |
| 断言原语 | `Check.cs:15` `Assert(bool,string)` —— 失败即抛异常，**快速失败**；`PASS: N` 是成功数不是总数 |
| 图形和联机入口 | 由各自 `ModSystem` 在客户端或专服钩子中读取专项参数，`checks/run_*.ps1` 准备隔离档并启动 |
| 旧档实际读写 | `checks/run_save_roundtrip.ps1` 用候选与正式归档交替启动隔离专服。独立 `ZenithSaveRoundTrip` 探针绑定包摘要，核对物品、个人进度、世界状态与两组备份 |
| 脚本 | `checks/*.py` 71 个（生成/校验/采集）、`checks/*.ps1` 47 个（构建/启动/上手配置） |
| 可复现发布 | `checks/reproducible_build.py` 固定 SDK 和源码路径、调用原生封装；`checks/tmod_archive.py` 只整理自产未签名包及两项开发路径。`checks/source_archive.py` 固定源码归档顺序、时间和权限，`checks/package_install.py` 绑定实际回归包和归档摘要 |

**⚠ 夹具体系的 6 个陷阱（写新夹具或排查假阴性必读）**

| # | 陷阱 | 证据 |
|---|---|---|
| 1 | **`CurseFixture.NeutralDefaults` 改变新剑魂的诅咒基线**：true 设置 `LegacyReleased=63`，让旧套件按至少已解除处理；false 使用真实默认诅咒。偏锋替换后 `TraitItems` 不再只返回第一把 | `CurseCheck.cs:15`；`Check.cs` 的全量套件前段设 true，诅咒专项前设 false |
| 2 | **HintPath 引 Release DLL**：改主模组不重新 `-build`，夹具会**静默测旧逻辑** | `.csproj:4`；靠 `run_wood_checks.ps1` 的脚本纪律（先重建）绕开 |
| 3 | **服务端 26 个渲染夹具直接 return**：`-server` 的 PASS **完全不能证明画面正确** | 所有 `*RenderCheck` 的 `Enabled` 都带 `!Main.dedServ` |
| 4 | `Main.UIScale` 跨断言污染：循环中途抛异常会停在 2f，后续 UI 断言坐标全错且报错指向别处 | `Check.cs` UI 分支 |
| 5 | `Cores` 与 `Kills` 是两个独立门：只写 `Kills` → 槽位永远是 1 个 | `Check.cs` 明确断言"Boss 旗标单独不能替代魂核" |
| 6 | `RefreshStats()` 不调 = 一切派生值陈旧；`Prefix(-2)` 是"随机重铸"不是"清除" | 夹具模板固定三步 |

**完全无覆盖（8 项）**：真实多人（≥2 客户端）、性能/帧时间（除液态玻璃）、实机画面人工判读、音效、手柄/触屏、本地化完整性、多人权限/RPC 鉴权、跨平台。

---

## 19. 工程工具与素材库

| 子项 | 规模 | 定位 |
|---|---|---|
| `tools/ZenithMaterialLab/` | 44（15 入库） | **独立 tModLoader 模组**（`modReferences = ZenithReborn@0.3.80`），材质调参工作台；单向依赖主模组，复用 `SurfaceMaterialDefinition`/`SurfaceMaterialRenderer`/`ZRMaterialSurface`；导出到 `MaterialLab/Exports/<ts>/` 再由 `import_material_export.py --apply` 落回 |
| `tools/ilspy/` | 68（忽略） | ILSpy 9.1.0.7988，可重新下载 |
| `tools/decomp/` | 8（忽略） | 反编译产物；其中两个 **0 字节空文件**（`Terraria.Graphics.Light.LightingMode`、`Terraria.LightMode`）原因未确认 |
| `tools/xnbcli/` + `-binary/` | 60（入库）+ 36（忽略） | xnbcli 1.0.7，解包原版 XNB |
| `tools/build_vanilla_vfx_catalog.py` | 1 | 重建 `VfxLibrary/Vanilla/` 图鉴；读 `tools/decomp/Terraria.ID.ProjectileID.decompiled.cs` |
| `VfxLibrary/` | 11756 | `Vanilla/` 11185（95.1%，纯参考）、`Masks/` 413、`ColorFields/` 74、`Materials/` 58；索引单位 `entry.json` 156 个 |
| `VfxLibrary/Vanilla/catalog.js` | 617 KB | 3785 条记录（3461 原图 + 324 Dust 切片），98.8% 有数字 ID |
| 已知脏数据 | — | `Thumbnails/其他/` 有 **150 张孤儿缩略图**（原图已删、缩略图残留） |

`git ls-files tools` = 80 / 222：能重新生成或重新下载的一律不入库。

---

## 20. 导航

| 文档 | 内容 |
|---|---|
| [ARCHITECTURE.md](./ARCHITECTURE.md) | 模块职责与边界、核心调用方向（Mermaid）、三条端到端数据流、共享状态与单一管理入口、跨模块依赖矩阵、典型修改的影响半径 |
| [HOTSPOTS.md](./HOTSPOTS.md) | 高频/重要开发入口速查：`功能 → 路径 → 符号 → 场景 → 依赖`，覆盖 15 类改动 |
| [PROBLEM_INDEX.md](./PROBLEM_INDEX.md) | 问题定位反向索引：`现象 → 可能模块 → 优先检查文件(行号) → 关联检查位置`，含 14 类现象与排查顺序 |
| `artifacts/codebase-map/A~I-*.md` | 本次并行调查原始产出（9 份，含逐文件索引表与逐条断言清单） |

**关于 `E-checks-scripts.md`**：本次并行调查的 `.md` 产出实际只有 **8 份**（A/B/C/D/F/G/H/I），`checks/*.py`、`checks/*.ps1` 的系统性建图稿缺失。本文第 18 节中涉及脚本的行号（`package_install.py:70`、`run_wood_checks.ps1:17`、`emit_vfx_mask_data.py:11`）为撰写时**直接读源码补充核实**，非引自该缺失报告。

## 旅程与封印记忆（0.3.137）

`SoulJourney.Read`只读当前剑魂状态组织操作目标，`SoulUIJourney.DrawJourneyObjective`只导航或调用原有魂芯补办。`SoulUIMemories`将它置于剑位路线前，顶部使用同一目标标题；原三个成长分组不增加顶层页。`SoulMemoryStories.Read(SoulBossUnlockView)`按实际个人铭刻计算章节，旧档兼容能力另行说明，不将LegacyReleased当叙事阶段。共享`DrawBossUnlocks`末尾绘制章节，特性页与成长页复用。守望者再访读取同一旅程。

复生后的成长记忆可进入生存、连战和精确御剑。`SoulTrialAccess` 检查持用剑魂、模式与互斥，`SoulTrialHud` 只读显示状态。`SoulTrialNetwork` 处理三类试炼的进退与个人快照。生存和精确御剑用 `SoulTrialStrikeLedger` 对照原版近期打击、出生和接触。`SoulGauntletTrial` 管理单机或服务器的波次、清场与成绩，`SoulGauntletFoe` 同步魂影身份与动作，`SoulTrialCombat` 隔离不同玩家的魂影和剑靶受击。连战与精确御剑共享 `SoulTrialArena` 的落点检查。`SoulPrecisionTrial` 管理目标和成绩，实体与手掷剑通过 `SoulPrecisionShot` 绑定首包出生步骤和准星选靶，`SoulPrecisionTarget` 负责试炼碰撞与显示。

## 138跨族专属与木质来源

`SoulWeaponSpecial`只派发射弹，释放时机和一次性预算仍归`SoulBlade`/`FlyingBladeCombat`。木质action12在`WoodBondRelay`，统一使用`SoulSource.TryResolve`重判真实魂与有效主槽，创建流量同源；`WoodBondHit.Strike`统一三羁绊直伤与服务端广播。魔光/永夜、仙人掌Swift按用户既定规格纠正，旧村正夹具不作为规格真值。

138实际混编免疫合同：`SoulPrimaryCombat.IndependentHit`只绕过附属射弹的拥有者全局门，保留自身局部冷却、敌人可受伤条件以及各主攻先行的残缺/断锋/收回限制；不清写NPC共享免疫。来源与真正首击仍由原模块负责。

139飞刃出生：FlyingBladeBirth.Capture→SoulPrimarySpawn.FlyingBirth→FlyingBladeShot.OnSpawn首包；快照追加ExtraAI，远端不随机。FlyingBladeHand按每把修正目标展开原扇面；残缺CanHitNPC与四类服务端入口同取SoulPrimaryCombat.IsThinbladeDisabled。创建流量仍接纳残缺合法出生。穿界由FlyingBladeCombat在原缓入结束且离开出生实心位置后布防，下一移动段才扫描SoulTerrain。

140肉前四剑归属：EarlySwordRules唯一参数/说明；SoulWeaponSpecial→EarlySwordSpecial（冰箭/草叶），SoulPrimaryCombat.Hit→EarlySwordCombat（棘刺/火山）；SoulWeaponProcState同魂冷却不因换持物重置，SoulPrimaryHitBudget每主攻实例首次命中。EarlySwordSpawn在首包前携提供者/排除主体，EarlySwordPayload继承真实主槽并限制不同主体/免疫，衍生不回流主攻。EarlyCactusNeedle仅运动与硬像素绘制；声音在EarlySwordEffects，提示与图鉴读取同份规则。

170相位武器：`PhaseSwordRules` 从图鉴分组读取两档七色并定义能力，`PhaseSwordCombat` 从实体剑／飞刃共用首击派发，`PhaseSwordCut` 用同一条截墙路径计算像素剑光与实际扫掠。`EarlySwordPayload` 保留共用首包和主体预算；`SoulWeaponProcState` 按同魂同档计时。

171猎鹰刃／毁灭刃：`FalconBreakerCombat` 在共用首击节点选取其他目标或检查首击后生命门槛，`FalconWingCut` 管理弧线与地形停斩，`BreakerFall` 管理定点砸击与左右截墙，`FalconBreakerEffects` 管理像素表现。数值和图鉴说明集中到 `FalconBreakerRules`，两者复用具名武器载荷和冷却。

172短弯刀／钥匙剑：`SequenceBladeCombat` 从首击节点调度，`SequenceBladePlayer` 保留同魂的上一击和服务器目标身份。`CutlassCrosscut` 连接两个不同敌人的落点，`KeybrandSeal` 只在第二个低生命落点蓄光回击；钥印由 `EarlySwordPayload` 校验出生令牌。时窗与说明集中到 `SequenceBladeRules`，具体渲染由 `SequenceBladeEffects` 管理。

175寒霜剑／冰雪镰刀：`ColdSwordCombat` 从共用首击节点按自身或有效支援派发。`FrostbrandFork` 管理两条独立截墙的行进冰锋，`IceSickleField` 管理原落点时隔十二帧的两道霜环。两者由 `EarlySwordPayload` 管理实际来源及主体预算，时相和武器说明在 `ColdSwordRules`，像素表现集中在 `ColdSwordEffects`。

165魔光剑：EarlySwordCombat 在合法首击生成 EarlyLightsBaneAmbush，固定落点的两侧扫掠共用单主体预算，和村正复用 EarlySwordTerrain 的原版视线截断。

164村正：EarlySwordRules 定义交锋留痕，EarlySwordCombat 在合法首次主命中创建，EarlyMuramasaCross 管理两次出锋和地形截断，EarlySwordPayload 跨两道斩线统一主体预算。

149 开发中：罗马短剑首次主命中后从目标附近刺出短锋，修复148飞刃支援远距离过早空刺；`EarlyGladiusThrust` 管理运动和绘制，伤害与来源沿已有载荷；146 颌骨剑复用上述首次命中与载荷通道，`AntlionSandTooth` 只负责砂牙抛射和绘制，参数与提示在 `EarlySwordRules`。具体验收以本版记录为准。

141洞穴双剑：公共SoulPrimaryCombat.TryOwner与SoulPrimaryHitBudget统一合法主攻/实例首击；SoulWeaponProcState管理同魂/提供者冷却，四剑沿用。CavernSwordRules给条件与参数，CavernSwordCombat协调BoneSwordRelay和CavernBloodCut。CavernSwordTarget服务器出生Token同步，控制与抗控权威更新，action14不信客户端伤害/时长。追斩只锁原根且检查Token/死亡/距离/持魂，CavernSwordEffects与SoulWeaponTooltips各自负责表现/提示。

142飞刃合同：FlyingBladeCombat分别记录成功命中次数与首击收益；Shot在实际命中回调记录正伤害；服务器不代owner执行伤害，由FlyingBladeHitRelay对action13身份/接触重判，按段8帧拒重放、按根限次后派发印记。SoulSwingPlayer先退旧同魂再Launch；Retired停伤且8帧淡出，只有真正回到玩家才CompleteReturn。FlyingBladeFlight管理选点/600基础或远点扩展、尺寸和寿命，SoulPrimarySpawn在首包前携快照；Hitbox通过Colliding消费Scale，逻辑宽16不因网络top-left发生偏移。Hand只把森林乘到主攻D，SpecialDamage仍原始值。IsRetired在本机合法上下文与五类服务端上报拒绝取消来源。
