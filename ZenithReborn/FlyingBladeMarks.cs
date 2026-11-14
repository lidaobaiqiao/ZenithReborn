using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 印记结算归目标根实体所有；客户端只报真实弹幕身份，伤害和阶位在执行侧重算。
public class FlyingBladeMarks : GlobalNPC
{
    public override bool InstancePerEntity=>true;
    public readonly FlyingBladeMarkLedger Ledger=new();
    private int displayLayers,displayFrames;
    public override void OnSpawn(NPC npc,IEntitySource source){Ledger.Clear();displayLayers=displayFrames=0;}
    public override void PostAI(NPC npc){if(displayFrames>0)displayFrames--;}
    public override void SendExtraAI(NPC npc,BitWriter bits,BinaryWriter writer)
    {
        var display=Ledger.Display(Main.GameUpdateCount);
        writer.Write((byte)display.Layers);writer.Write((ushort)display.Frames);
    }
    public override void ReceiveExtraAI(NPC npc,BitReader bits,BinaryReader reader)
    {displayLayers=Math.Clamp((int)reader.ReadByte(),0,4);displayFrames=Math.Clamp((int)reader.ReadUInt16(),0,FlyingBladeMarkLedger.MaxDuration);}
    public override void PostDraw(NPC npc,SpriteBatch spriteBatch,Vector2 screenPos,Color drawColor)
    {
        if(displayFrames<=0||displayLayers<=0)return;
        Vector2 at=npc.Top-screenPos-new Vector2(12,10);
        for(int i=0;i<displayLayers;i++)
            spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle((int)at.X+i*7,(int)at.Y,4,4),new Color(245,205,125));
    }
    // 保留旧调用口；网络身份与逐刃次数现由独立命中中继负责，印记模块只做印记结算。
    public static void OnHit(Projectile projectile,NPC target)=>FlyingBladeHitRelay.Report(projectile,target);
    public static void Receive(BinaryReader reader,int who)=>FlyingBladeHitRelay.Receive(reader,who);
    public static bool Execute(Projectile projectile,NPC target,bool validatedSequence=false)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient||!projectile.active||projectile.ModProjectile is not FlyingBladeShot shot||
            shot.Birth.ThinbladeDisabled||shot.Retired||shot.MarkTier<=0||projectile.damage<=0||!HardOrePlayer.ValidTarget(target)||target.life<=0||
            projectile.owner<0||projectile.owner>=Main.maxPlayers)return false;
        Player player=Main.player[projectile.owner];
        if(!player.active||player.dead)return false;
        SoulItem soul=WoodCombat.FindSoul(player,shot.SoulId);
        if(soul==null||!FlyingBladeFamily.Sigil(soul))return false;
        Item host=soul.Active.FirstOrDefault(i=>i.type==shot.HostType);
        if(host==null||(!FlyingBladeFamily.Pass(soul)&&!FlyingBladeFamily.IsMember(host.type)))return false;
        int tier=Math.Min(shot.MarkTier,FlyingBladeFamily.Crescendo(soul)?2:1);
        NPC root=WoodCombat.Root(target);
        var marks=root.GetGlobalNPC<FlyingBladeMarks>();
        if(!marks.Ledger.Add(player.whoAmI,soul.SoulId,projectile.identity,Main.GameUpdateCount,out bool burst,
            PrehardOreTypes.MarkFrames(soul,FlyingBladeMarkLedger.Duration),validatedSequence))return false;
        var display=marks.Ledger.Display(Main.GameUpdateCount);marks.displayLayers=display.Layers;marks.displayFrames=display.Frames;
        root.netUpdate=true;
        if(!burst)return true;
        int bound=Math.Max(1,(int)(soul.BladeDamage(player,host)*FlyingBladeFamily.DamageBonus(soul)));
        int damage=Math.Max(1,(int)(Math.Min(projectile.damage,bound)*(tier==2?2.5f:2f)));
        float radius=tier==2?120f:96f;
        var struck=new HashSet<int>();
        // 触发目标优先，再处理邻近敌人；多节段最多按一个根实体命中一次。
        void Strike(NPC victim)
        {
            if(!HardOrePlayer.ValidTarget(victim)||!struck.Add(WoodCombat.Root(victim).whoAmI))return;
            var hit=victim.CalculateHitInfo(damage,0,false,0,DamageClass.Melee,false);
            victim.PlayerInteraction(player.whoAmI);
            victim.StrikeNPC(hit);
            if(Main.netMode==NetmodeID.Server)NetMessage.SendStrikeNPC(victim,hit);
        }
        Vector2 center=target.Center;Strike(target);
        foreach(NPC victim in Main.ActiveNPCs)
        {
            if(struck.Count>=8)break;
            Vector2 nearest=Vector2.Clamp(center,victim.Hitbox.TopLeft(),victim.Hitbox.BottomRight());
            if(Vector2.DistanceSquared(nearest,center)<=radius*radius)Strike(victim);
        }
        // 表现弹幕无伤害；爆发直伤不进入任何飞刃命中链，不能递归叠印。
        int effect=Projectile.NewProjectile(projectile.GetSource_FromThis(),center,Vector2.Zero,
            ModContent.ProjectileType<FlyingBladeMarkBurst>(),0,0,projectile.owner,shot.HostType,tier);
        // 此弹幕由服务器代玩家创建，不能依赖拥有端的自动广播分支。
        if(Main.netMode==NetmodeID.Server&&effect>=0&&effect<Main.maxProjectiles)
            NetMessage.SendData(MessageID.SyncProjectile,number:effect);
        return true;
    }
}
