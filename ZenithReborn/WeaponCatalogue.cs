using Terraria;
using Terraria.ID;

namespace ZenithReborn;

public enum WeaponEra { Beginning, Exploration, Dungeon, Underworld, Hardmode, Mechanical, Jungle, Lunar }
public sealed record WeaponCatalogueEntry(int Number,int Type,string Name,WeaponEra Era,string Acquisition,IReadOnlyList<int> Types)
{
    public bool Unusual=>Number>=72;
    public bool Contains(int type)=>Types.Contains(type);
}

// 正式内容名册固定为91项；相位系列按颜色合组，兼容寄宿的其他物品不改变此范围。
// 名册只提供资料和只读查询，不决定物品准入，不把计划中的特性声明为已经完成。
public static class WeaponCatalogue
{
    private static WeaponCatalogueEntry W(int number,int type,string name,WeaponEra era,string source,params int[] variants)=>
        new(number,type,name,era,source,Array.AsReadOnly(variants.Length==0?[type]:variants));
    public static IReadOnlyList<WeaponCatalogueEntry> All {get;}=Array.AsReadOnly(new[]{
        W(1,ItemID.CopperShortsword,"铜短剑",WeaponEra.Beginning,"初始装备或铜锭制作。"),
        W(2,ItemID.TinShortsword,"锡短剑",WeaponEra.Beginning,"锡锭制作。"),
        W(3,ItemID.IronShortsword,"铁短剑",WeaponEra.Beginning,"铁锭制作。"),
        W(4,ItemID.LeadShortsword,"铅短剑",WeaponEra.Beginning,"铅锭制作。"),
        W(5,ItemID.SilverShortsword,"银短剑",WeaponEra.Exploration,"银锭制作。"),
        W(6,ItemID.TungstenShortsword,"钨短剑",WeaponEra.Exploration,"钨锭制作。"),
        W(7,ItemID.GoldShortsword,"金短剑",WeaponEra.Exploration,"金锭制作。"),
        W(8,ItemID.PlatinumShortsword,"铂金短剑",WeaponEra.Exploration,"铂金锭制作。"),
        W(9,ItemID.Gladius,"罗马短剑",WeaponEra.Exploration,"探索地下沙漠，击败装甲步兵。"),
        W(10,ItemID.WoodenSword,"木剑",WeaponEra.Beginning,"木材制作。"),
        W(11,ItemID.BorealWoodSword,"针叶木剑",WeaponEra.Beginning,"雪地针叶木制作。"),
        W(12,ItemID.PalmWoodSword,"棕榈木剑",WeaponEra.Beginning,"海边棕榈木制作。"),
        W(13,ItemID.RichMahoganySword,"红木剑",WeaponEra.Beginning,"丛林红木制作。"),
        W(14,ItemID.CactusSword,"仙人掌剑",WeaponEra.Beginning,"沙漠仙人掌制作。"),
        W(15,ItemID.EbonwoodSword,"乌木剑",WeaponEra.Beginning,"腐化之地乌木制作。"),
        W(16,ItemID.ShadewoodSword,"暗影木剑",WeaponEra.Beginning,"猩红之地暗影木制作。"),
        W(17,ItemID.AshWoodSword,"白蜡木剑",WeaponEra.Exploration,"地狱白蜡木制作。"),
        W(18,ItemID.CopperBroadsword,"铜阔剑",WeaponEra.Beginning,"铜锭制作。"),
        W(19,ItemID.TinBroadsword,"锡宽剑",WeaponEra.Beginning,"锡锭制作。"),
        W(20,ItemID.IronBroadsword,"铁阔剑",WeaponEra.Beginning,"铁锭制作。"),
        W(21,ItemID.LeadBroadsword,"铅宽剑",WeaponEra.Beginning,"铅锭制作。"),
        W(22,ItemID.SilverBroadsword,"银阔剑",WeaponEra.Exploration,"银锭制作。"),
        W(23,ItemID.TungstenBroadsword,"钨宽剑",WeaponEra.Exploration,"钨锭制作。"),
        W(24,ItemID.GoldBroadsword,"金阔剑",WeaponEra.Exploration,"金锭制作。"),
        W(25,ItemID.PlatinumBroadsword,"铂金宽剑",WeaponEra.Exploration,"铂金锭制作。"),
        W(26,ItemID.AntlionClaw,"颌骨剑",WeaponEra.Exploration,"地下沙漠的蚁狮群。"),
        W(27,ItemID.BoneSword,"骨剑",WeaponEra.Exploration,"地下与洞穴的骷髅。"),
        W(28,ItemID.CandyCaneSword,"糖棒剑",WeaponEra.Beginning,"圣诞节礼物。"),
        W(29,ItemID.Katana,"武士刀",WeaponEra.Beginning,"留意旅商的随机商品。"),
        W(30,ItemID.IceBlade,"冰雪刃",WeaponEra.Exploration,"地下冰雪宝箱或冰冻宝匣。"),
        W(31,ItemID.LightsBane,"魔光剑",WeaponEra.Exploration,"魔矿锭制作。"),
        W(32,ItemID.Muramasa,"村正",WeaponEra.Dungeon,"地牢上锁金箱，或地牢钓鱼取得的金锁盒。"),
        W(33,ItemID.DyeTradersScimitar,"异域弯刀",WeaponEra.Beginning,"染料商死亡时可能掉落。"),
        W(34,ItemID.BluePhaseblade,"陨石光剑",WeaponEra.Exploration,"陨石锭与对应颜色宝石制作；七种颜色共享本条资料。",
            ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,ItemID.YellowPhaseblade,ItemID.OrangePhaseblade),
        W(35,ItemID.BloodButcherer,"血腥屠刀",WeaponEra.Exploration,"猩红矿锭制作。"),
        W(36,ItemID.Starfury,"星怒",WeaponEra.Exploration,"天空岛的天域箱，或天空钓鱼宝匣。"),
        W(37,ItemID.EnchantedSword,"附魔剑",WeaponEra.Exploration,"探索附魔剑冢，或钓鱼宝匣。"),
        W(38,ItemID.BeeKeeper,"养蜂人",WeaponEra.Exploration,"击败蜂王。"),
        W(39,ItemID.FalconBlade,"猎鹰刃",WeaponEra.Exploration,"钓鱼铁匣或秘银匣。"),
        W(40,ItemID.BladeofGrass,"草剑",WeaponEra.Exploration,"收集丛林孢子、毒刺与藤蔓制作。"),
        W(41,ItemID.FieryGreatsword,"火山",WeaponEra.Underworld,"狱石锭制作。"),
        W(42,ItemID.NightsEdge,"永夜刃",WeaponEra.Underworld,"在恶魔祭坛或猩红祭坛合成四把肉前名剑。"),
        W(43,ItemID.ChlorophyteSaber,"叶绿军刀",WeaponEra.Jungle,"叶绿锭制作。"),
        W(44,ItemID.CobaltSword,"钴剑",WeaponEra.Hardmode,"钴锭制作。"),
        W(45,ItemID.PalladiumSword,"钯金剑",WeaponEra.Hardmode,"钯金锭制作。"),
        W(46,ItemID.MythrilSword,"秘银剑",WeaponEra.Hardmode,"秘银锭制作。"),
        W(47,ItemID.OrichalcumSword,"山铜剑",WeaponEra.Hardmode,"山铜锭制作。"),
        W(48,ItemID.AdamantiteSword,"精金剑",WeaponEra.Hardmode,"精金锭制作。"),
        W(49,ItemID.TitaniumSword,"钛金剑",WeaponEra.Hardmode,"钛金锭制作。"),
        W(50,ItemID.PearlwoodSword,"珍珠木剑",WeaponEra.Hardmode,"神圣之地珍珠木制作；兼属木质与神圣天堂。"),
        W(51,ItemID.BluePhasesaber,"晶光刃",WeaponEra.Hardmode,"使用对应颜色陨石光剑与水晶碎块升级。",
            ItemID.BluePhasesaber,ItemID.RedPhasesaber,ItemID.GreenPhasesaber,ItemID.PurplePhasesaber,ItemID.WhitePhasesaber,ItemID.YellowPhasesaber,ItemID.OrangePhasesaber),
        W(52,ItemID.DD2SquireDemonSword,"地狱之剑",WeaponEra.Mechanical,"击败撒旦军队中的食人魔。"),
        W(53,ItemID.BreakerBlade,"毁灭刃",WeaponEra.Hardmode,"击败血肉墙。"),
        W(54,ItemID.Cutlass,"短弯刀",WeaponEra.Hardmode,"海盗入侵中的海盗。"),
        W(55,ItemID.PsychoKnife,"变态人的刀",WeaponEra.Jungle,"日食中的变态人。"),
        W(56,ItemID.Keybrand,"钥匙剑",WeaponEra.Jungle,"世纪之花后地牢的装甲骷髅。"),
        W(57,ItemID.Frostbrand,"寒霜剑",WeaponEra.Hardmode,"雪地冰雪宝箱怪。"),
        W(58,ItemID.BeamSword,"光束剑",WeaponEra.Hardmode,"困难模式洞穴的装甲骷髅。"),
        W(59,ItemID.Bladetongue,"舌锋剑",WeaponEra.Hardmode,"在猩红之地钓鱼。"),
        W(60,ItemID.ChlorophyteClaymore,"叶绿双刃刀",WeaponEra.Jungle,"叶绿锭制作。"),
        W(61,ItemID.Seedler,"种子弯刀",WeaponEra.Jungle,"击败世纪之花。"),
        W(62,ItemID.Excalibur,"断钢剑",WeaponEra.Mechanical,"神圣锭制作。"),
        W(63,ItemID.TrueNightsEdge,"真永夜刃",WeaponEra.Mechanical,"永夜刃与三种机械 Boss 的魂制作。"),
        W(64,ItemID.TrueExcalibur,"真断钢剑",WeaponEra.Jungle,"断钢剑与叶绿锭制作。"),
        W(65,ItemID.TerraBlade,"泰拉刃",WeaponEra.Jungle,"两把真剑与断裂英雄剑制作；也参与圣林归冠。"),
        W(66,ItemID.TheHorsemansBlade,"无头骑士剑",WeaponEra.Jungle,"南瓜月的南瓜王。"),
        W(67,ItemID.ChristmasTreeSword,"圣诞树剑",WeaponEra.Jungle,"霜月的常绿尖叫怪。"),
        W(68,ItemID.DD2SquireBetsySword,"飞龙",WeaponEra.Jungle,"击败撒旦军队中的双足翼龙。"),
        W(69,ItemID.InfluxWaver,"波涌之刃",WeaponEra.Jungle,"火星暴乱的火星飞碟。"),
        W(70,ItemID.StarWrath,"狂星之怒",WeaponEra.Lunar,"击败月亮领主。"),
        W(71,ItemID.Meowmere,"彩虹猫之刃",WeaponEra.Lunar,"击败月亮领主。"),
        W(72,ItemID.Ruler,"标尺",WeaponEra.Beginning,"向哥布林工匠购买。"),
        W(73,ItemID.Umbrella,"伞",WeaponEra.Beginning,"地表宝箱或木质钓鱼宝匣。"),
        W(74,ItemID.TragicUmbrella,"悲剧雨伞",WeaponEra.Beginning,"雨天的伞史莱姆。"),
        W(75,ItemID.StylistKilLaKillScissorsIWish,"时尚剪刀",WeaponEra.Exploration,"发型师死亡时可能掉落。"),
        W(76,ItemID.BreathingReed,"芦苇呼吸管",WeaponEra.Beginning,"水中宝箱。"),
        W(77,ItemID.Flymeal,"臭虫剑",WeaponEra.Beginning,"收集臭虫与丝绸制作。"),
        W(78,ItemID.TaxCollectorsStickOfDoom,"精致手杖",WeaponEra.Hardmode,"税收官死亡时可能掉落。"),
        W(79,ItemID.WaffleIron,"华夫饼烘烤模",WeaponEra.Hardmode,"特殊种子世界中击败机械美杜莎。"),
        W(80,ItemID.BladedGlove,"利刃手套",WeaponEra.Beginning,"万圣节期间的弱小敌人可能掉落。"),
        W(81,ItemID.ZombieArm,"僵尸臂",WeaponEra.Beginning,"击败僵尸。"),
        W(82,ItemID.BatBat,"蝙蝠棍",WeaponEra.Exploration,"击败蝙蝠。"),
        W(83,ItemID.TentacleSpike,"触手钉锤",WeaponEra.Exploration,"猩红之地的脸怪、血爬虫与喃喃怪。"),
        W(84,ItemID.PurpleClubberfish,"紫挥棒鱼",WeaponEra.Exploration,"在腐化之地钓鱼。"),
        W(85,ItemID.SlapHand,"拍拍手",WeaponEra.Hardmode,"困难模式血月期间向骷髅商人购买。"),
        W(86,ItemID.FetidBaghnakhs,"臭虎爪",WeaponEra.Hardmode,"猩红宝箱怪。"),
        W(87,ItemID.HamBat,"火腿棍",WeaponEra.Hardmode,"猪龙。"),
        W(88,ItemID.IceSickle,"冰雪镰刀",WeaponEra.Hardmode,"困难模式冰雪地下敌人。"),
        W(89,ItemID.DeathSickle,"死神镰刀",WeaponEra.Mechanical,"日食中的死神。"),
        W(92,ItemID.PiercingStarlight,"星光",WeaponEra.Hardmode,"击败光之女皇。"),
        W(95,ItemID.PaladinsHammer,"圣骑士锤",WeaponEra.Jungle,"世纪之花后的地牢圣骑士。")
    });
    private static readonly IReadOnlyDictionary<int,WeaponCatalogueEntry> byType=All.SelectMany(e=>e.Types.Select(t=>(Type:t,Entry:e))).ToDictionary(p=>p.Type,p=>p.Entry);
    public static bool TryGet(int type,out WeaponCatalogueEntry entry)=>byType.TryGetValue(type,out entry);
    public static string EraName(WeaponEra era)=>era switch {
        WeaponEra.Beginning=>"启程",WeaponEra.Exploration=>"肉前探索",WeaponEra.Dungeon=>"地牢",WeaponEra.Underworld=>"地狱与肉墙",
        WeaponEra.Hardmode=>"困难模式",WeaponEra.Mechanical=>"机械三王",WeaponEra.Jungle=>"叶绿与神庙",_=>"月亮领主"};
    // 只统计背包与剑魂中的真实物品，不把看过图鉴当成拥有，不读取个人存档之外的世界记录。
    public static HashSet<int> Possessed(Player player)=>player.inventory.Where(i=>!i.IsAir).Select(i=>i.type)
        .Concat(player.inventory.Select(i=>i.ModItem).OfType<SoulItem>().SelectMany(s=>s.Stored).Where(i=>!i.IsAir).Select(i=>i.type)).ToHashSet();
    public static bool IsPossessed(WeaponCatalogueEntry entry,ISet<int> items)=>entry.Types.Any(items.Contains);
}
