using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 验证推荐读取个人进度、说明真实位置，并用寄宿规则预览补强剑位。
internal static class SoulBuildGuideCheck
{
    internal static void Run(Action<bool,string> check)
    {
        var player = new Player();
        var soul = NewSoul();
        var other = NewSoul();
        player.inventory[0] = soul.Item;
        player.inventory[1] = other.Item;
        var wood = new Item(ItemID.WoodenSword);
        var iron = new Item(ItemID.IronBroadsword);
        var katana = new Item(ItemID.Katana);
        player.inventory[2] = wood;
        player.inventory[3] = iron;
        other.Hosts[0] = katana;

        var opening = SoulBuildGuide.Read(soul, player);
        check(opening.Stage == "启程" && opening.Suggestions.Count == 3 && opening.Suggestions.Select(s => s.Lead).Distinct().Count() == 3,
            "启程时有三类不同的主攻方向");
        check(opening.Weapons[(ItemID.WoodenSword,true)] == new BuildWeapon(ItemID.WoodenSword, BuildWeaponStatus.Backpack, 2),
            "推荐定位真实剑库中的背包索引");
        check(opening.Weapons[(ItemID.Katana,false)].Status == BuildWeaponStatus.OtherSoul &&
            opening.Weapons[(ItemID.CactusSword,true)].Status == BuildWeaponStatus.Missing,
            "区分另一枚真实剑魂、图鉴已有名目和实际缺项");
        check(SoulBuildGuide.FindPlacement(soul, wood, true, ItemID.WoodenSword) == 0, "首选已开放的空主槽");
        check(SoulBuildGuide.FindPlacement(soul, iron, false, ItemID.WoodenSword) == -1, "补强不能抢占尚未安排的主攻位置");
        check(soul.Hosts[0].IsAir && ReferenceEquals(player.inventory[2], wood), "寻找槽位时不写入真实物品引用");

        soul.Hosts[0] = wood;
        player.inventory[2] = new Item();
        check(SoulBuildGuide.FindPlacement(soul, iron, false, ItemID.WoodenSword) == 10, "木质启动支援位后，补强预览保留现有主剑");
        soul.SupportHosts[0] = iron;
        player.inventory[3] = new Item();
        var equipped = SoulBuildGuide.Read(soul, player);
        check(equipped.Weapons[(ItemID.WoodenSword,true)].Status == BuildWeaponStatus.Effective &&
            equipped.Weapons[(ItemID.IronBroadsword,false)].Status == BuildWeaponStatus.Effective,
            "主攻和真实有效支援各自就绪");

        soul.Hosts[0] = iron;
        soul.SupportHosts[0] = wood;
        check(SoulBuildGuide.Read(soul, player).Weapons[(ItemID.WoodenSword,true)].Status == BuildWeaponStatus.NeedsMainSlot,
            "需要做主攻的武器放在有效支援时仍标出缺主槽");
        soul.Hosts[0] = new Item(ItemID.CactusSword);
        soul.SupportHosts[0] = iron;
        check(SoulBuildGuide.Read(soul, player).Weapons[(ItemID.IronBroadsword,false)].Status == BuildWeaponStatus.StoredHere,
            "未开启的支援位有真实物品也不显示生效");
        check(SoulBuildGuide.FindPlacement(soul, katana, false, ItemID.CactusSword) == -1, "只有主攻锚点且无支援时，不给出破坏现有构筑的换入位");
        soul.SupportHosts[0] = new Item();
        soul.Hosts[10] = wood;
        check(SoulBuildGuide.Read(soul, player).Weapons[(ItemID.WoodenSword,true)].Status == BuildWeaponStatus.StoredHere &&
            SoulBuildGuide.FindPlacement(soul, new Item(ItemID.WoodenSword), true, ItemID.WoodenSword) == -1,
            "旧物取回位提示物品位置，但实际同种校验仍拒绝直接放入另一把");

        const int mechs = SoulProgress.Destroyer | SoulProgress.Retinazer | SoulProgress.Spazmatism | SoulProgress.Prime;
        foreach (var (kills, awoke, stage) in new[] {
            (0,false,"启程"),(SoulProgress.Eye,false,"肉前探索"),(SoulProgress.Flesh,false,"血肉墙之后"),
            (SoulProgress.Flesh|SoulProgress.Destroyer,false,"机械阶段"),(SoulProgress.Flesh|mechs|SoulProgress.Flower,false,"丛林与神庙"),
            (SoulProgress.Flesh|mechs|SoulProgress.Flower|SoulProgress.Cultist,false,"登月阶段"),(SoulProgress.All,false,"月亮领主之后"),
            (SoulProgress.All,true,"复生后的配阵") })
        {
            soul.Kills = kills;
            soul.AwakeningMemory = awoke;
            var guide = SoulBuildGuide.Read(soul, player);
            check(guide.Stage == stage && guide.Suggestions.Select(s => s.Lead).Distinct().Count() == 3 &&
                guide.Weapons.Keys.All(key => WeaponCatalogue.TryGet(key.Type, out _)), "各个人阶段都有三个已列入图鉴的构筑方向 · " + stage);
            check((kills & SoulProgress.Moon) != 0 || guide.Suggestions.All(s => s.Lead != ItemID.StarWrath),
                "个人进度未到月亮领主时不提前推荐狂星之怒");
        }
        soul.Kills = SoulProgress.Flesh | SoulProgress.Destroyer;
        check(SoulBuildGuide.Read(soul, player).Suggestions.All(s => s.Lead != ItemID.TrueNightsEdge), "机械阶段未完成三组时不提前推荐真永夜刃");
        check(SoulUIPages.Resolve(SoulUIPages.BuildGuide,false) == SoulUIPages.BuildGuide && !SoulUIPages.Navigation.Contains(SoulUIPages.BuildGuide),
            "构筑推荐可从配阵笔记进入，主导航沿用现有布局");
    }

    private static SoulItem NewSoul()
    {
        var soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached = true;
        return soul;
    }
}
