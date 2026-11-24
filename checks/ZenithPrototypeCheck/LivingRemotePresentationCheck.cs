using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 剑灵首包来源和旁观端只读表现；不替代真实双客户端验收。
internal static class LivingRemotePresentationCheck
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var projectile in Main.projectile)projectile.active=false;
        foreach(var npc in Main.npc)npc.active=false;
        int oldPlayer=Main.myPlayer,oldMode=Main.netMode;
        try
        {
            Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;
            var owner=new Player{whoAmI=0,active=true};owner.ResetEffects();owner.Center=new Vector2(1000,800);Main.player[0]=owner;
            var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
            soul.Attached=true;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;soul.Cores=63;soul.LegacyReleased=63;
            for(int i=0;i<LivingArmamentFamily.MemberCount;i++)soul.Hosts[i]=new Item(LivingArmamentFamily.MemberAt(i));
            owner.inventory[0]=soul.Item;owner.selectedItem=0;soul.RefreshStats();
            var projectile=NewLiving(0);var living=(LivingArmament)projectile.ModProjectile;
            check(projectile.friendly&&projectile.netImportant&&projectile.penetrate==-1&&living.CanDamage()==false,
                "召唤体持续同步但不产生接触伤害");
            projectile.GetGlobalProjectile<SoulSource>().OnSpawn(projectile,new LivingArmamentSpawn(owner,soul,soul.ItemAt(0),0));
            var source=projectile.GetGlobalProjectile<SoulSource>();
            check(source.SoulId==soul.SoulId&&source.SourceWeapon==ItemID.EnchantedSword&&source.HostSlot==0&&source.PrimaryOrdinal==0,
                "召唤体首个生成包已绑定魂、真实槽和武器");
            living.AI();projectile.rotation=1.25f;
            byte[] packet;
            using(var stream=new MemoryStream()){using(var writer=new BinaryWriter(stream)){living.SendExtraAI(writer);}packet=stream.ToArray();}
            check(packet.Length==sizeof(byte)+sizeof(float),"剑灵远端表现包只携带档位和旋转");

            owner.inventory[0]=new Item(ItemID.WoodenSword); // 模拟旁观端无法取得远端完整剑魂背包。
            Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=1;Main.player[1]=new Player{whoAmI=1,active=true};
            var remote=NewLiving(0);var remoteLiving=(LivingArmament)remote.ModProjectile;
            remote.GetGlobalProjectile<SoulSource>().SoulId=soul.SoulId;
            remote.GetGlobalProjectile<SoulSource>().SourceWeapon=ItemID.EnchantedSword;
            using(var stream=new MemoryStream(packet))using(var reader=new BinaryReader(stream))remoteLiving.ReceiveExtraAI(reader);
            int before=Main.projectile.Count(p=>p.active);remote.Center=new Vector2(1100,900);remoteLiving.AI();
            check(remote.active&&remote.timeLeft==2&&remote.rotation==1.25f,"旁观端缺少远端背包仍保留同步召唤体和旋转");
            check(remote.oldPos[0]==remote.Center,"满阶远端阵型残影使用同步位置继续记录");
            check(Main.projectile.Count(p=>p.active)==before,"旁观端不创建任何代理攻击弹体");
            Main.myPlayer=0;remoteLiving.AI();
            check(!remote.active,"真正拥有端失去剑魂时召唤体仍必须退休");
        }
        finally
        {
            Main.myPlayer=oldPlayer;Main.netMode=oldMode;
            foreach(var projectile in Main.projectile)projectile.active=false;
            foreach(var npc in Main.npc)npc.active=false;
        }
    }
    private static Projectile NewLiving(int owner)
    {
        var projectile=new Projectile();projectile.SetDefaults(ModContent.ProjectileType<LivingArmament>());
        projectile.active=true;projectile.owner=owner;projectile.ai[0]=0;projectile.Center=new Vector2(1000,800);return projectile;
    }
}
