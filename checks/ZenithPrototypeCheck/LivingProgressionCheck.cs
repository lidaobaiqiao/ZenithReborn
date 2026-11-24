using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 验证正式名册、成长阈值和只读兼容，不把面板文字当作战斗证据。
internal static class LivingProgressionCheck
{
    private static SoulItem Soul(params int[] types)
    {
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;soul.LegacyReleased=63;
        for(int i=0;i<types.Length;i++)soul.Hosts[i]=new Item(types[i]);
        soul.RefreshStats();return soul;
    }
    private static byte[] Snapshot(SoulItem soul)
    {using var stream=new MemoryStream();soul.NetSend(new BinaryWriter(stream));return stream.ToArray();}
    internal static void Run(Action<bool,string> check)
    {
        int[] roster=[ItemID.EnchantedSword,ItemID.BeeKeeper,ItemID.FlyingKnife,ItemID.Seedler,
            ItemID.TheHorsemansBlade,ItemID.InfluxWaver,ItemID.TerraBlade,ItemID.Meowmere];
        check(LivingArmamentFamily.MemberCount==8&&roster.All(LivingArmamentFamily.IsMember),"八把正式名册覆盖肉前到月后");
        check(LivingArmamentFamily.IsMember(ItemID.BeeKeeper)&&FlyingBladeFamily.IsMember(ItemID.BeeKeeper),"养蜂人保留飞刃与剑灵双重身份");
        check(LivingArmamentFamily.IsMember(ItemID.TerraBlade)&&SoulItem.CanHost(new Item(ItemID.TerraBlade)),"泰拉刃扩充名册但不改变可寄宿身份");
        var duplicate=Soul(ItemID.EnchantedSword,ItemID.EnchantedSword);
        check(LivingArmamentFamily.Count(duplicate)==1&&duplicate.TraitMains.Count()==2,"重复物品只计一种但保留各自出战槽");
        int[] expected=[0,1,2,2,3,3,4,4,5];
        bool thresholds=true,parameters=true;var diagnostics=new List<string>();
        for(int count=0;count<=8;count++)
        {
            var stagedSoul=Soul(roster.Take(count).ToArray());var growth=LivingArmamentProgression.For(stagedSoul);
            thresholds&=growth.Tier==expected[count]&&growth.Count==count&&
                SoulTraits.All(stagedSoul).Count(t=>t.Category==TraitCategory.Living&&t.Active)==expected[count];
            parameters&=growth.SearchRange==(count>=2?1100:900)&&growth.AttackSpeed==(count>=8?1.25f:count>=4?1.12f:1f)&&
                growth.SpreadTargets==(count>=6)&&growth.FormationTrail==(count>=8);
            diagnostics.Add($"{count}:T{growth.Tier}/C{growth.Count}/R{growth.SearchRange}/A{growth.AttackSpeed}/S{growth.SpreadTargets}/F{growth.FormationTrail}");
        }
        check(thresholds,"一至八种成员严格对应五档阈值");
        check(parameters,"各档只应用既定索敌攻速分敌与残影参数："+string.Join("；",diagnostics));
        int[] nextCounts=[1,2,4,4,6,6,8,8,0];
        string[] nextText=["每个有效主攻槽","索敌距离","攻击速度倍率提高至1.12","攻击速度倍率提高至1.12",
            "按剑位分配目标","按剑位分配目标","攻击速度倍率提高至1.25","攻击速度倍率提高至1.25","五档均已激活"];
        for(int count=0;count<=8;count++)
        {
            var stagedSoul=Soul(roster.Take(count).ToArray());var growth=LivingArmamentProgression.For(stagedSoul);
            string description=LivingArmamentProgression.NextDescription(stagedSoul);
            check(LivingArmamentProgression.NextThreshold(growth.Tier)==nextCounts[count]&&description.Contains(nextText[count])&&
                (nextCounts[count]==0||description.Contains($"{nextCounts[count]} 种成员")),
                $"{count}种成员时下一档阈值和效果一致：{description}");
        }
        var before=Soul(roster);byte[] saved=Snapshot(before);int damage=before.ItemAt(0).damage;
        var full=LivingArmamentProgression.For(before);var traits=SoulTraits.All(before);
        check(Snapshot(before).SequenceEqual(saved)&&before.ItemAt(0).damage==damage,"成长与图鉴读取不改存档快照或武器伤害");
        var livingTraits=traits.Where(t=>t.Category==TraitCategory.Living).ToArray();
        check(livingTraits.Count(t=>t.Active)==5&&livingTraits.All(t=>!t.Title.Contains("暂名")&&!t.Requirement.Contains("暂定")),
            "满阶图鉴显示五项正式成长且移除暂定口径："+string.Join("；",livingTraits.Select(t=>t.Key+"="+t.Active)));

        foreach(var p in Main.projectile)p.active=false;
        foreach(var n in Main.npc)n.active=false;
        var owner=new Player{whoAmI=0,active=true,position=new Vector2(1000,800)};Main.player[0]=owner;Main.myPlayer=0;
        NPC Target(int slot,float x)
        {
            var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=slot;npc.active=true;npc.life=npc.lifeMax=10000;
            npc.Center=owner.Center+new Vector2(x,0);Main.npc[slot]=npc;return npc;
        }
        var near=Target(20,150);var far=Target(21,240);
        var first=Projectile.NewProjectileDirect(new EntitySource_Parent(owner),owner.Center,Vector2.Zero,
            ModContent.ProjectileType<LivingArmament>(),0,0,0,0);
        var second=Projectile.NewProjectileDirect(new EntitySource_Parent(owner),owner.Center,Vector2.Zero,
            ModContent.ProjectileType<LivingArmament>(),0,0,0,1);
        check(ReferenceEquals(LivingArmamentTargeting.Select(owner,first,900,false),near)&&
            ReferenceEquals(LivingArmamentTargeting.Select(owner,second,900,false),near),"未达到分灵时所有剑灵保持最近目标");
        var a=LivingArmamentTargeting.Select(owner,first,900,true);var b=LivingArmamentTargeting.Select(owner,second,900,true);
        check(!ReferenceEquals(a,b)&&((ReferenceEquals(a,near)&&ReferenceEquals(b,far))||(ReferenceEquals(a,far)&&ReferenceEquals(b,near))),"分灵按真实剑位把两个剑灵分配到不同目标");
        far.active=false;
        check(ReferenceEquals(LivingArmamentTargeting.Select(owner,first,900,true),near)&&
            ReferenceEquals(LivingArmamentTargeting.Select(owner,second,900,true),near),"只有一个目标时仍然协同集火");
        near.Center=owner.Center+new Vector2(1000,0);
        check(LivingArmamentTargeting.Select(owner,first,900,false)==null&&LivingArmamentTargeting.Select(owner,first,1100,false)!=null,"远猎距离直接控制真实目标候选范围");
    }
}
