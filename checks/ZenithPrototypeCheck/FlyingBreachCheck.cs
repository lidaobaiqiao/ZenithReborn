using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 穿界必须经过真实飞刃AI布防与真实Damage命中，不能把直接调用祝福扫描当作出生门限验证。
internal static class FlyingBreachCheck
{
    private static FlyingBladeShot Spawn(Vector2 center)
    {
        foreach(var p in Main.projectile)p.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;
        var player=new Player{whoAmI=0,active=true,position=new(1000,1000)};player.ResetEffects();Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;soul.Seals=SoulCurses.All;
        soul.Hosts[0]=new Item(ItemID.BluePhaseblade);player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=1;hand.AimOverride=player.Center+new Vector2(250,0);
        if(!hand.Launch(soul))throw new Exception("穿界夹具未生成飞刃");
        var shot=(FlyingBladeShot)Main.projectile.Single(p=>p.active&&p.ModProjectile is FlyingBladeShot).ModProjectile;
        shot.Projectile.Center=center;return shot;
    }
    private static NPC Hit(FlyingBladeShot shot)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=20;npc.active=true;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.HideStrikeDamage=true;
        npc.noTileCollide=true;npc.Center=shot.Projectile.Center;Main.npc[20]=npc;
        Array.Clear(shot.Projectile.localNPCImmunity);shot.Projectile.Damage();return npc;
    }
    internal static void Run(Action<bool,string> check)
    {
        int mode=Main.netMode,owner=Main.myPlayer;Player player=Main.player[0];bool menu=Main.gameMenu;
        const int x=100,y=100;var tile=Main.tile[x,y];bool solid=Main.tileSolid[TileID.Stone];
        try
        {
            Main.gameMenu=false;tile.ClearEverything();tile.HasTile=true;tile.TileType=TileID.Stone;Main.tileSolid[TileID.Stone]=true;
            Vector2 inside=new(x*16+8,y*16+8),left=new(x*16-8,y*16+8),right=new(x*16+24,y*16+8);
            var shot=Spawn(inside);
            for(int i=0;i<FlyingBladeShot.LaunchEaseFrames+3;i++)shot.AI();
            var npc=Hit(shot);
            check(npc.life<npc.lifeMax&&!npc.HasBuff(ModContent.BuffType<SoulBreach>()),"墙内出生持续停留仍可正常命中，但不冒领穿界破甲");
            shot.Projectile.Center=left;shot.AI();npc=Hit(shot);
            check(npc.life<npc.lifeMax&&!npc.HasBuff(ModContent.BuffType<SoulBreach>()),"首次离开出生墙体只布防，该出墙段不算再次穿墙");
            shot.Projectile.Center=right;shot.AI();npc=Hit(shot);
            check(npc.life<npc.lifeMax&&npc.HasBuff(ModContent.BuffType<SoulBreach>()),"布防后真实横穿实体地形，实际命中获得穿界破甲");
            shot.Projectile.Center=left;shot.AI();npc=Hit(shot);
            check(!npc.HasBuff(ModContent.BuffType<SoulBreach>()),"同一飞刃穿界预算使用后不因再次过墙重复授予");
            shot=Spawn(left);shot.AI();shot.Projectile.Center=inside;shot.AI();npc=Hit(shot);
            check(npc.life<npc.lifeMax&&!npc.HasBuff(ModContent.BuffType<SoulBreach>()),"原有起飞缓入未结束时不提前布防穿界");
        }
        finally
        {
            tile.ClearEverything();Main.tileSolid[TileID.Stone]=solid;
            foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;
            Main.player[0]=player;Main.netMode=mode;Main.myPlayer=owner;Main.gameMenu=menu;
        }
    }
}
