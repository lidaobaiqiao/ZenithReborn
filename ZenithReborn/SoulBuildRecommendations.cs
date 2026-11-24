using Terraria;
using Terraria.ID;

namespace ZenithReborn;

public enum BuildWeaponStatus { Effective, NeedsMainSlot, WaitingForMain, StoredHere, Backpack, OtherSoul, Missing }

public readonly record struct BuildSuggestion(string Name, string Use, int Lead, int Companion);
public readonly record struct BuildWeapon(int Type, BuildWeaponStatus Status, int BackpackSlot = -1);
public sealed record SoulBuildRecommendations(string Stage, IReadOnlyList<BuildSuggestion> Suggestions, IReadOnlyDictionary<(int Type, bool Lead), BuildWeapon> Weapons);

// 推荐是当前剑魂的进度视图。武器是否就绪以真实寄宿和随身物品为准。
public static class SoulBuildGuide
{
    private static readonly BuildSuggestion Forest = new("森林续航", "木剑给合法命中提供短时自然回复，铁阔剑的铁护可抵挡下一次受伤的一部分。", ItemID.WoodenSword, ItemID.IronBroadsword);
    private static readonly BuildSuggestion Forge = new("护持续航", "钯金剑连续命中提供限额回复，铁阔剑为下次受伤准备铁护。", ItemID.PalladiumSword, ItemID.IronBroadsword);
    private static readonly BuildSuggestion Cactus = new("贯后清线", "仙人掌剑的棘刺穿过首击点打后方目标，武士刀补前方扇形里的其他敌人。", ItemID.CactusSword, ItemID.Katana);
    private static readonly BuildSuggestion Katana = new("前后清线", "武士刀补首击点前方的其他敌人，异域弯刀沿首击点向身后掠回。", ItemID.Katana, ItemID.DyeTradersScimitar);
    private static readonly BuildSuggestion Volcano = new("密集清场", "火山首次命中触发近处爆裂，武士刀补前方的其他敌人。", ItemID.FieryGreatsword, ItemID.Katana);
    private static readonly BuildSuggestion Night = new("护弧清场", "真永夜刃在玩家周围释放护身夜弧与回旋刃，火山补密集目标。", ItemID.TrueNightsEdge, ItemID.FieryGreatsword);
    private static readonly BuildSuggestion Excalibur = new("穿甲清场", "真断钢剑的破晓金弧可穿甲并命中多个主体，火山补密集目标。", ItemID.TrueExcalibur, ItemID.FieryGreatsword);
    private static readonly BuildSuggestion Star = new("落星清场", "狂星之怒提供原有落星派发，火山补近处密集目标。", ItemID.StarWrath, ItemID.FieryGreatsword);
    private static readonly BuildSuggestion Copper = new("贴近追击", "铜短剑在近身提高主攻伤害，糖棒剑在受伤时补少量生命。", ItemID.CopperShortsword, ItemID.CandyCaneSword);
    private static readonly BuildSuggestion Gladius = new("单点追击", "罗马短剑在主攻命中后从目标附近刺出，冰雪刃补直线攻击。", ItemID.Gladius, ItemID.IceBlade);
    private static readonly BuildSuggestion Adamantite = new("硬目标追击", "精金剑对高防目标有条件增伤，罗马短剑补一次近处突刺。", ItemID.AdamantiteSword, ItemID.Gladius);
    private static readonly BuildSuggestion Terra = new("剑气追击", "泰拉刃接入原有剑气，罗马短剑补首击处的近距突刺。", ItemID.TerraBlade, ItemID.Gladius);

    private static (string Stage, BuildSuggestion[] Suggestions) Track(SoulItem soul)
    {
        int kills = soul.Kills;
        bool hardmode = SoulProgress.Has(kills, SoulProgress.Flesh);
        int mechanicalWins = SoulProgress.Mechs(kills);
        bool mechanical = hardmode && mechanicalWins > 0;
        bool terra = hardmode && mechanicalWins == 3 && SoulProgress.Has(kills, SoulProgress.Flower);
        var sustain = hardmode ? Forge : Forest;
        var group = terra ? Excalibur : hardmode && mechanicalWins == 3 ? Night :
            hardmode || SoulProgress.Has(kills, SoulProgress.Skeleton) ? Volcano : kills != 0 ? Katana : Cactus;
        var chase = terra ? Terra : hardmode ? Adamantite : kills != 0 ? Gladius : Copper;
        if (SoulProgress.Has(kills, SoulProgress.Moon)) group = Star;

        string stage = soul.Awakened ? "复生后的配阵" : SoulProgress.Has(kills, SoulProgress.Moon) ? "月亮领主之后" :
            SoulProgress.Has(kills, SoulProgress.Cultist) ? "登月阶段" : terra || hardmode && SoulProgress.Has(kills, SoulProgress.Temple) ? "丛林与神庙" :
            mechanical ? "机械阶段" : hardmode ? "血肉墙之后" : kills != 0 ? "肉前探索" : "启程";
        return (stage, [sustain, group, chase]);
    }

    public static SoulBuildRecommendations Read(SoulItem soul, Player player)
    {
        var (stage, suggestions) = Track(soul);
        var main = soul.TraitMains.Select(item => item.type).ToHashSet();
        var support = soul.TraitSupports.Select(item => item.type).ToHashSet();
        var stored = soul.Stored.Where(SoulItem.CanHost).Select(item => item.type).ToHashSet();
        var backpack = SoulArmoryPreview.BackpackItems(player).GroupBy(i => player.inventory[i].type).ToDictionary(g => g.Key, g => g.First());
        var others = player.inventory.Take(50).Select(i => i.ModItem).OfType<SoulItem>()
            .Where(other => other.SoulId != soul.SoulId).SelectMany(other => other.Stored).Where(SoulItem.CanHost).Select(item => item.type).ToHashSet();

        var weapons = new Dictionary<(int Type, bool Lead), BuildWeapon>();
        foreach (var suggestion in suggestions)
        {
            weapons[(suggestion.Lead, true)] = Classify(suggestion.Lead, true);
            weapons[(suggestion.Companion, false)] = Classify(suggestion.Companion, false);
        }
        return new(stage, suggestions, weapons);

        BuildWeapon Classify(int type, bool asLead)
        {
            if (main.Contains(type) || !asLead && main.Count > 0 && support.Contains(type)) return new(type, BuildWeaponStatus.Effective);
            if (asLead && support.Contains(type)) return new(type, BuildWeaponStatus.NeedsMainSlot);
            if (support.Contains(type)) return new(type, BuildWeaponStatus.WaitingForMain);
            if (stored.Contains(type)) return new(type, BuildWeaponStatus.StoredHere);
            if (backpack.TryGetValue(type, out int index)) return new(type, BuildWeaponStatus.Backpack, index);
            return new(type, others.Contains(type) ? BuildWeaponStatus.OtherSoul : BuildWeaponStatus.Missing);
        }
    }

    // 点击后才运行真实换入预览。补强武器优先用支援位，不挤掉本路线的主攻锚点。
    public static int FindPlacement(SoulItem soul, Item weapon, bool asLead, int leadType)
    {
        if (!soul.Attached || !SoulItem.CanHost(weapon)) return -1;
        if (!asLead && !soul.TraitMains.Any(item => item.type == leadType)) return -1;
        var candidates = soul.VisibleSlotIds.Where(slot =>
            (SoulItem.SupportOrdinal(slot) < 0 || !asLead) && (asLead || soul.ItemAt(slot).type != leadType));
        foreach (int slot in candidates.OrderBy(slot => !soul.ItemAt(slot).IsAir)
            .ThenBy(slot => SoulItem.SupportOrdinal(slot) < 0))
        {
            if (!SoulArmoryPreview.TrySwapCopy(soul, slot, weapon, out var copy, out _)) continue;
            if (asLead && copy.TraitMains.Any(item => item.type == weapon.type)) return slot;
            if (!asLead && copy.TraitMains.Any(item => item.type == leadType) && copy.TraitItems.Any(item => item.type == weapon.type)) return slot;
        }
        return -1;
    }
}
