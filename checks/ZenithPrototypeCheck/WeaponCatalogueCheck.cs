using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class WeaponCatalogueCheck
{
    internal static void Run(Action<bool,string> check)
    {
        check(WeaponCatalogue.All.Count==91,"正式名册恰为91项，不用兼容准入扩大范围");
        check(WeaponCatalogue.All.Count(e=>!e.Unusual)==71&&WeaponCatalogue.All.Count(e=>e.Unusual)==20,"正式范围为71项常规和20项非常规");
        check(WeaponCatalogue.All.Select(e=>e.Number).Distinct().Count()==91,"历史条目编号唯一且稳定");
        var types=WeaponCatalogue.All.SelectMany(e=>e.Types).ToArray();
        check(types.Length==103&&types.Distinct().Count()==103,"两种七色相位组共有103个唯一物品类型");
        foreach(var entry in WeaponCatalogue.All)
            check(entry.Types.All(t=>t>0&&t<ItemID.Count&&SoulItem.CanHost(new Item(t))),"名册武器实际可寄宿："+entry.Name);
        check(!WeaponCatalogue.TryGet(ItemID.Zenith,out _)&&!WeaponCatalogue.TryGet(ItemID.VampireKnives,out _)&&
            !WeaponCatalogue.TryGet(ItemID.DayBreak,out _)&&!WeaponCatalogue.TryGet(ItemID.SolarEruption,out _),"边界外武器不混入正式名册");
        check(HolyHeavenFamily.IsMember(ItemID.DayBreak)&&HolyHeavenFamily.IsMember(ItemID.SolarEruption),"两把神圣天堂显式例外保持可用");
        check(WeaponCatalogue.TryGet(ItemID.OrangePhasesaber,out var orange)&&orange.Number==51&&orange.Types.Count==7,"颜色变体查到同一资料条目");
        check(WeaponCatalogue.TryGet(ItemID.PaladinsHammer,out var hammer)&&hammer.Unusual,"圣骑士锤保留在正式非常规范围");
        var player=new Player();player.inventory[0]=new Item(ItemID.OrangePhaseblade);
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        player.inventory[1]=soul.Item;soul.Hosts[9]=new Item(ItemID.TerraBlade);
        var owned=WeaponCatalogue.Possessed(player);
        check(WeaponCatalogue.IsPossessed(WeaponCatalogue.All.First(e=>e.Number==34),owned),"拥有任一颜色即显示持有该合组");
        check(owned.Contains(ItemID.TerraBlade)&&!soul.Active.Any(i=>i.type==ItemID.TerraBlade),"暂停槽真实物品计持有但不冒充有效寄宿");
        int count=player.inventory.Count(i=>!i.IsAir),stored=soul.Stored.Count(i=>!i.IsAir);
        WeaponCatalogue.Possessed(player);
        check(player.inventory.Count(i=>!i.IsAir)==count&&soul.Stored.Count(i=>!i.IsAir)==stored,"查询图鉴不生成、吞掉或交换物品");
    }
}
