using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 正式名册覆盖肉前到月后；激活后作用于所有有效出战槽，而非仅作用于本族成员。
public static class LivingArmamentFamily
{
    private static readonly int[] Members=[ItemID.EnchantedSword,ItemID.BeeKeeper,ItemID.FlyingKnife,ItemID.Seedler,
        ItemID.TheHorsemansBlade,ItemID.InfluxWaver,ItemID.TerraBlade,ItemID.Meowmere];
    public static int MemberCount=>Members.Length;
    public static int MemberAt(int index)=>Members[index];
    public static bool IsMember(int type)=>Array.IndexOf(Members,type)>=0;
    public static int Count(SoulItem soul)=>soul.Attached?soul.TraitItems.Where(i=>IsMember(i.type)).Select(i=>i.type).Distinct().Count():0;
    public static bool Enabled(SoulItem soul)=>soul.Attached && soul.TraitMains.Any() && Count(soul)>0;
}
