using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 服务端必须独立拒绝残缺飞刃的伪报；每个通道都有有效飞刃正例，避免无效配阵掩盖错误接受。
internal static class FlyingBirthServerCheck
{
    private readonly record struct Scene(Player Player,SoulItem Soul,NPC Target,Projectile Blade);
    private static int identity;
    private static Scene Setup(bool defective)
    {
        foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var player=new Player{whoAmI=0,active=true,position=new(-1000,-1000)};player.ResetEffects();Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;
        soul.Seals=SoulCurses.All&~(SoulCurses.Bee|SoulCurses.Flower|SoulCurses.Temple);
        int[] mains=[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WhitePhaseblade,
            ItemID.BeeKeeper,ItemID.LightsBane,ItemID.NightsEdge,ItemID.WoodenSword,ItemID.CopperBroadsword];
        for(int i=0;i<mains.Length;i++)soul.Hosts[i]=new Item(mains[i]);
        soul.OreCollectionMask=OreFamily.AllMaterials;soul.ForestHosts[0]=new Item(ItemID.BorealWoodSword);soul.ForestHosts[1]=new Item(ItemID.PearlwoodSword);
        int[] supports=[ItemID.PalmWoodSword,ItemID.RichMahoganySword,ItemID.EbonwoodSword,ItemID.EnchantedSword];
        for(int i=0;i<supports.Length;i++)soul.SupportHosts[i]=new Item(supports[i]);
        soul.EnvironmentCollection|=EnvironmentRules.Bit(SwordEnvironment.Caverns);soul.SetEnvironmentDomain(SwordEnvironment.Caverns);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=20;npc.active=true;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.HideStrikeDamage=true;npc.Center=player.Center+new Vector2(120,0);Main.npc[20]=npc;
        int index=Projectile.NewProjectile(new SoulPrimarySpawn(player,soul,soul.Hosts[6],new(Vector2.Zero,defective)),
            npc.Center,Vector2.Zero,ModContent.ProjectileType<FlyingBladeShot>(),100,0,0,ItemID.LightsBane,1,1);
        var blade=Main.projectile[index];blade.identity=++identity;
        return new(player,soul,npc,blade);
    }
    private static void Packet(Action<BinaryWriter> write,Action<BinaryReader> receive)
    {
        using var bytes=new MemoryStream();using(var writer=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true))write(writer);
        bytes.Position=0;using var reader=new BinaryReader(bytes);receive(reader);
        if(bytes.Position!=bytes.Length)throw new Exception("出生合同服务端帧未完整读取");
    }
    internal static void Run(Action<bool,string> check)
    {
        int mode=Main.netMode,owner=Main.myPlayer;Player player=Main.player[0];
        try
        {
            foreach(bool defective in new[]{false,true})
            {
                var scene=Setup(defective);Main.netMode=NetmodeID.Server;Main.myPlayer=255;
                Packet(w=>{w.Write(scene.Blade.identity);w.Write((short)20);w.Write(scene.Target.netID);w.Write(false);w.Write(1f);},r=>WoodCombat.ReceiveHit(r,0));
                check((WoodCombat.OwnDotBudget(scene.Target,0,scene.Soul.SoulId)>0)==!defective,
                    "服务端木质施加帧按出生有效性接受/拒绝："+defective);

                scene=Setup(defective);WoodCombat.Apply(scene.Target,scene.Player,scene.Soul,100);
                float budget=WoodCombat.OwnDotBudget(scene.Target,0,scene.Soul.SoulId);int life=scene.Target.life;
                Main.netMode=NetmodeID.Server;Main.myPlayer=255;
                var relay=typeof(SoulItem).Assembly.GetType("ZenithReborn.WoodBondRelay",true).GetMethod("Receive",BindingFlags.Public|BindingFlags.Static);
                Packet(w=>{w.Write((byte)1);w.Write((short)20);w.Write(scene.Target.netID);w.Write((int)ItemID.LightsBane);w.Write((short)6);w.Write(scene.Blade.identity);w.Write(scene.Soul.SoulId);},
                    r=>relay.Invoke(null,new object[]{r,0}));
                check(defective?scene.Target.life==life&&WoodCombat.OwnDotBudget(scene.Target,0,scene.Soul.SoulId)==budget:
                    scene.Target.life<life&&WoodCombat.OwnDotBudget(scene.Target,0,scene.Soul.SoulId)<budget,
                    "服务端腐林帧按出生有效性结算或完整保留生命/自有预算："+defective);

                scene=Setup(defective);Main.netMode=NetmodeID.Server;Main.myPlayer=255;
                Packet(w=>{w.Write((short)scene.Blade.identity);w.Write((short)20);w.Write(100);},r=>EnvironmentPlayer.ReceiveHit(r,0));
                check(scene.Blade.GetGlobalProjectile<SoulSource>().EnvironmentServerHit==!defective,
                    "服务端环境帧不能为残缺飞刃消费首击标记："+defective);

                scene=Setup(defective);Main.netMode=NetmodeID.Server;Main.myPlayer=255;
                Packet(w=>{w.Write(scene.Blade.identity);w.Write((short)20);w.Write(scene.Target.netID);},r=>FlyingBladeMarks.Receive(r,0));
                check(scene.Target.GetGlobalNPC<FlyingBladeMarks>().Ledger.Display(Main.GameUpdateCount).Layers==(defective?0:1),
                    "服务端印记帧只允许有效出生飞刃叠印："+defective);
            }
        }
        finally
        {
            foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;
            Main.player[0]=player;Main.netMode=mode;Main.myPlayer=owner;
        }
    }
}
