using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 实体剑和飞刃都由真实命中登记连击，时间边界和目标出生身份用独立反例检查。
internal static class SequenceBladeCheck
{
    private static readonly Vector2 Anchor=new(1112,1032);
    private static readonly int[] Helpers=[ItemID.PsychoKnife,ItemID.Flymeal,ItemID.Bladetongue];
    private static readonly FieldInfo Clock=typeof(Main).GetField("_gameUpdateCount",BindingFlags.NonPublic|BindingFlags.Static);

    internal static void Run(Action<bool,string> check)
    {
        object saved=Clock.GetValue(null);
        try
        {
            foreach(var rule in SequenceBladeRules.All)
                foreach(bool flying in new[]{false,true})
                    foreach(bool support in new[]{false,true})
                        Source(check,rule,flying,support);
            BoardingCourse(check);
            KeyIdentity(check);
        }
        finally{Clock.SetValue(null,saved);}
    }

    private static void At(uint frame)=>Clock.SetValue(null,frame);
    private static Projectile[] Attacks(EarlySwordKind kind)=>Main.projectile.Where(p=>p.active&&p.GetGlobalProjectile<EarlySwordPayload>().Kind==kind).ToArray();

    private static (Player Player,SoulItem Soul) Loadout(int host,bool flying)
    {
        var (player,soul)=EarlySwordCheck.Setup(flying?[host,..Helpers]:[host]);
        player.Center=Anchor-new Vector2(120,0);
        return (player,soul);
    }

    private static void Source(Action<bool,string> check,EarlySwordRule rule,bool flying,bool support)
    {
        int host=support?ItemID.WoodenSword:rule.Type;
        var (player,soul)=Loadout(host,flying);
        if(support){soul.SupportHosts[0]=new Item(rule.Type);soul.RefreshStats();}
        Projectile Fresh()=>flying?EarlySwordCheck.Flying(player,soul,host):EarlySwordCheck.Native(player,soul);
        bool boarding=rule.Kind==EarlySwordKind.Cutlass;
        var a=Target(20,Vector2.Zero,low:!boarding);
        var b=boarding?Target(21,new Vector2(96,0)):a;
        string label=$"{rule.Name}/{(flying?"飞刃":"实体剑")}/{(support?"支援":"自身")}";
        At(2000);
        var first=Fresh();EarlySwordCheck.Hit(first,a);
        At(2001);EarlySwordCheck.Hit(first,b);
        check(Attacks(rule.Kind).Length==0,"同一把主攻击中两次仍无法完成连击："+label);
        first.active=false;
        At(2000+(uint)(boarding?SequenceBladeRules.BoardingWindow:SequenceBladeRules.KeyWindow));
        var second=Fresh();EarlySwordCheck.Hit(second,b);
        int damage=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(second)*(support?rule.SupportPower:rule.OwnPower)));
        var attack=Attacks(rule.Kind).SingleOrDefault();
        check(attack!=null&&attack.damage==damage&&attack.CritChance==37&&attack.Center==(boarding?a.Center:b.Center),
            "时限末帧的第二把真实首击触发并继承伤害："+label);
        if(attack==null)return;
        var source=attack.GetGlobalProjectile<SoulSource>();
        check(source.SourceWeapon==host&&source.HostSlot==0&&source.SoulId==soul.SoulId&&!SoulPrimaryCombat.IsPrimary(attack),
            "第二把主攻身份保留，附属不回流："+label);
        if(!flying)EarlySwordCheck.RoundTrip(check,attack,rule,player);
    }

    private static void BoardingCourse(Action<bool,string> check)
    {
        var (player,soul)=Loadout(ItemID.Cutlass,false);
        var a=Target(20,Vector2.Zero);
        var b=Target(21,new Vector2(96,0));
        void Hit(NPC npc)=>EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),npc);
        At(4000);Hit(a);
        At(4000+SequenceBladeRules.BoardingWindow+1);Hit(b);
        check(Attacks(EarlySwordKind.Cutlass).Length==0,"跳舷连击超过时限需要重新接第一击");
        Hit(b);
        check(Attacks(EarlySwordKind.Cutlass).Length==0,"两把主攻均打同一主体不触发跳舷");
        var wall=Enumerable.Range(60,10).Select(row=>Main.tile[72,row]).ToArray();
        var old=wall.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool solid=Main.tileSolid[TileID.Stone];
        void ErectWall(){foreach(var part in wall){var tile=part;tile.HasTile=true;tile.TileType=TileID.Stone;}}
        void RestoreWall(){for(int index=0;index<wall.Length;index++){var tile=wall[index];tile.HasTile=old[index].HasTile;tile.TileType=old[index].TileType;}}
        try
        {
            Main.tileSolid[TileID.Stone]=true;
            ErectWall();Hit(a);
            check(Attacks(EarlySwordKind.Cutlass).Length==0,"首击落点被实心墙分开时不能连斩");
            RestoreWall();Hit(b);
            var cut=Attacks(EarlySwordKind.Cutlass).Single();
            int aBefore=a.life,bBefore=b.life;
            ErectWall();Advance(cut,12);
            check(a.life<aBefore&&b.life==bBefore,"已派发的实际斩线被随后出现的实心墙截断");
            cut.active=false;
            RestoreWall();
            At(4300);Hit(a);Hit(b);
            var live=Attacks(EarlySwordKind.Cutlass).Last();
            bBefore=b.life;
            Advance(live,12);
            check(b.life<bBefore,"无阻挡时实际扫掠到第二落点");
        }
        finally{RestoreWall();Main.tileSolid[TileID.Stone]=solid;}
    }

    private static void KeyIdentity(Action<bool,string> check)
    {
        var (player,soul)=Loadout(ItemID.Keybrand,false);
        var high=Target(20,Vector2.Zero);
        void Hit(NPC npc)=>EarlySwordCheck.Hit(EarlySwordCheck.Native(player,soul),npc);
        At(5000);Hit(high);Hit(high);
        check(Attacks(EarlySwordKind.Keybrand).Length==0,"高生命目标不会积攒钥印");
        var original=Target(20,Vector2.Zero,low:true);
        Hit(original);
        var replacement=Target(20,Vector2.Zero,low:true);
        Hit(replacement);
        check(Attacks(EarlySwordKind.Keybrand).Length==0,"复用 NPC 槽的新主体不能连上旧钥印");
        Hit(replacement);
        var seal=Attacks(EarlySwordKind.Keybrand).Single();
        var adjacent=Target(21,new Vector2(12,0),low:true);
        int adjacentBefore=adjacent.life;
        var copy=new Projectile();copy.SetDefaults(seal.type);copy.ai[2]=seal.ai[2];copy.owner=seal.owner;
        using var stream=new MemoryStream();
        seal.GetGlobalProjectile<EarlySwordPayload>().SendExtraAI(seal,null,new BinaryWriter(stream));
        stream.Position=0;
        var payload=copy.GetGlobalProjectile<EarlySwordPayload>();
        payload.ReceiveExtraAI(copy,null,new BinaryReader(stream));
        check(stream.Position==stream.Length&&payload.Kind==EarlySwordKind.Keybrand&&payload.CanHitNPC(copy,adjacent)==false,
            "钥印出生身份字段完整往返，接收端拒绝邻近主体");
        int before=replacement.life;
        Advance(seal,SequenceBladeRules.KeyWindup-1);
        check(replacement.life==before,"钥印蓄光阶段没有实际伤害");
        Advance(seal,1);
        check(replacement.life<before&&adjacent.life==adjacentBefore,"钥印只伤及锁定主体，不伤旁边的有效敌人");
        var recycled=Target(20,Vector2.Zero,low:true);
        check(payload.CanHitNPC(copy,recycled)==false,"首包钥印在目标被替换后拒绝同槽新敌人");
    }

    private static void Advance(Projectile shot,int frames)
    {
        for(int index=0;index<frames&&shot.active;index++){shot.ModProjectile.AI();shot.Damage();}
    }

    private static NPC Target(int slot,Vector2 offset,bool low=false)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=slot;npc.active=true;
        npc.lifeMax=1000000;npc.life=low?400000:npc.lifeMax;npc.defense=0;npc.width=npc.height=8;
        npc.knockBackResist=0;npc.HideStrikeDamage=true;npc.Center=Anchor+offset;Main.npc[slot]=npc;
        npc.GetGlobalNPC<CavernSwordTarget>().OnSpawn(npc,new EntitySource_Misc("SequenceBladeCheck"));
        return npc;
    }
}
