using Microsoft.Xna.Framework;

namespace ZenithReborn;

// 剑魂界面统一调色板（极简高对比）：单一青金主色 + 近黑底 + 灰阶层次。
// 本类只集中颜色常量，不参与布局与绘制逻辑；各绘制文件从此处取色，便于统一调色。
// 设计口径：可交互/关键 = 主色 Accent；不可交互/次要 = 灰阶；仅传奇位保留暖金点缀。
internal static class SoulPalette
{
    // 底色与面板：近黑底、稍亮面板、再亮一档的卡片/悬停面。
    public static readonly Color Backdrop = new(10, 12, 16);
    public static readonly Color Panel = new(17, 21, 28);
    public static readonly Color Card = new(24, 29, 38);
    public static readonly Color CardHover = new(33, 41, 52);
    public static readonly Color Line = new(34, 42, 52);

    // 单一主强调色：青金。选中、焦点、关键数值统一用它。
    public static readonly Color Accent = new(79, 209, 197);
    // 主强调色的柔和版，用于大面积光晕或低强度底线。
    public static readonly Color AccentSoft = new(48, 120, 116);

    // 文字三档：主要、次要、弱化（禁用/未解锁）。
    public static readonly Color TextMain = new(230, 233, 238);
    public static readonly Color TextSub = new(138, 147, 163);
    public static readonly Color TextDim = new(96, 104, 118);
    // 次要强调色（原香槟金位置）：柔和暖中性，用于标题/强调说明，清晰但次于主文字，也不抢主强调色。
    public static readonly Color TextWarm = new(178, 176, 168);

    // 未解锁 / 禁用：统一灰阶，不再用彩色区分。
    public static readonly Color Disabled = new(72, 80, 94);

    // 唯一的暖色点缀：传奇剑位专用的暖金。
    public static readonly Color Legendary = new(232, 196, 106);

    // 警告 / 阻断：柔和的暖红，只用于报错与阻断提示。
    public static readonly Color Warn = new(226, 138, 120);

    // ===== 以下为有明确类别语义的保留色，统一降饱和并收敛明度，避免与主色抢眼 =====

    // 支援剑位：去彩色化，用偏冷的灰紫区分，但压得很低。
    public static readonly Color Support = new(150, 142, 176);

    // 木质族四羁绊展示色：保留区分度但压低饱和度。
    public static readonly Color Forge = new(182, 152, 104);
    public static readonly Color Rot = new(150, 112, 168);
    public static readonly Color Ember = new(196, 124, 86);
    // 圣林归冠：沿用主色系的青绿，不再单独翠绿。
    public static readonly Color Crown = new(96, 196, 158);

    // Boss 铭刻进度：点亮用主色，金色节点用暖金。
    public static readonly Color BossLit = new(79, 209, 197);
    public static readonly Color BossGold = new(212, 180, 116);
}
