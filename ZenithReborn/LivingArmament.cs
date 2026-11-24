using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using System.IO;

namespace ZenithReborn;

// 召唤体负责寻敌、成长表现和武器绘制；玩家身体保持不可见。
public class LivingArmament : ModProjectile
{
    private LivingWeaponProxy proxy;
    private int remoteTier,syncedTier;
    public override string Texture=>"Terraria/Images/Item_"+ItemID.EnchantedSword;
    public override void SetDefaults()
    {Projectile.width=24;Projectile.height=24;Projectile.friendly=true;Projectile.penetrate=-1;Projectile.netImportant=true;
        Projectile.tileCollide=false;Projectile.ignoreWater=true;Projectile.timeLeft=2;}
    public override bool? CanDamage()=>false;
    public override void AI()
    {
        if(Projectile.owner<0 || Projectile.owner>=Main.maxPlayers){Projectile.Kill();return;}
        Player owner=Main.player[Projectile.owner];
        bool authoritative=Main.netMode==NetmodeID.Server||Projectile.owner==Main.myPlayer;
        if(!authoritative)
        {
            // 旁观端没有完整的远端背包，只保留服务端同步的只读表现，不创建代理攻击。
            if(!owner.active||owner.dead){Projectile.Kill();return;}
            Projectile.timeLeft=2;UpdateTrail(remoteTier>=5);return;
        }
        string id=Projectile.GetGlobalProjectile<SoulSource>().SoulId;
        SoulItem soul=WoodCombat.FindSoul(owner,id);int slot=(int)Projectile.ai[0];
        if(!owner.active || owner.dead || soul==null || !ReferenceEquals(owner.HeldItem.ModItem,soul) || !LivingArmamentFamily.Enabled(soul) ||
            !soul.VisibleSlotIds.Contains(slot)){Projectile.Kill();return;}
        Item item=soul.ItemAt(slot);
        if(item.IsAir || !soul.TraitMains.Any(i=>ReferenceEquals(i,item))){Projectile.Kill();return;}
        Projectile.timeLeft=2;
        var growth=LivingArmamentProgression.For(soul);remoteTier=syncedTier=growth.Tier;
        NPC target=LivingArmamentTargeting.Select(owner,Projectile,growth.SearchRange,growth.SpreadTargets);
        Vector2 idleGoal=growth.FormationTrail?owner.Center+new Vector2(24+(slot%4)*12,-48-(slot/4)*12):
            owner.Center+new Vector2(32+(slot%4)*20,-55-(slot/4)*20);
        Vector2 goal=target==null?idleGoal:target.Center+new Vector2(owner.Center.X<target.Center.X?-48:48,0);
        Projectile.Center=Vector2.Lerp(Projectile.Center,goal,growth.Follow);
        Projectile.rotation=target==null?-.5f:(target.Center-Projectile.Center).ToRotation()+MathHelper.PiOver4;
        UpdateTrail(growth.FormationTrail);
        if(Main.netMode==NetmodeID.Server)
        {
            // 服务端按真实目标驱动位置，并以有界频率同步给旁观端。
            if(Main.GameUpdateCount%3==0)Projectile.netUpdate=true;
            return;
        }
        // 与飞刃相同，拥有端每个 AI 周期重新提交，避免引擎提前清除标记后漏发。
        Projectile.netUpdate=true;
        if(target==null)return;
        if(proxy==null || !proxy.Matches(item))proxy=new LivingWeaponProxy(owner,item,Projectile);
        proxy.Tick(Projectile.Center,target.Center,growth.AttackSpeed);
    }
    private void UpdateTrail(bool formation)
    {
        if(formation)
        {
            for(int i=Projectile.oldPos.Length-1;i>0;i--)Projectile.oldPos[i]=Projectile.oldPos[i-1];
            Projectile.oldPos[0]=Projectile.Center;
        }
        else Array.Clear(Projectile.oldPos);
    }
    public override void SendExtraAI(BinaryWriter writer)
    {writer.Write((byte)syncedTier);writer.Write(Projectile.rotation);}
    public override void ReceiveExtraAI(BinaryReader reader)
    {remoteTier=reader.ReadByte();Projectile.rotation=reader.ReadSingle();}
    public override bool PreDraw(ref Color lightColor)
    {
        var source=Projectile.GetGlobalProjectile<SoulSource>();int itemType=source.SourceWeapon;
        if(itemType<=0||itemType>=ItemID.Count)return false;
        Item item=ContentSamples.ItemsByType[itemType];
        Main.instance.LoadItem(itemType);var texture=TextureAssets.Item[itemType].Value;
        Rectangle frame=Main.itemAnimations[itemType]?.GetFrame(texture)??texture.Frame();
        Player ghost=proxy?.Player;
        float rotation=ghost!=null && ghost.itemAnimation>0?ghost.itemRotation+(ghost.direction<0?MathHelper.PiOver2:0):Projectile.rotation;
        SpriteEffects effects=ghost!=null && ghost.direction<0?SpriteEffects.FlipHorizontally:SpriteEffects.None;
        if(remoteTier>=5)
        {
            for(int i=Projectile.oldPos.Length-1;i>=0;i--)
            {
                if(Projectile.oldPos[i]==Vector2.Zero)continue;
                float alpha=(Projectile.oldPos.Length-i)*.012f;
                Color tint=Color.Lerp(lightColor,BondColors.Prismatic(Main.GlobalTimeWrappedHourly*2+i*.1f),.4f)*alpha;
                Main.EntitySpriteDraw(texture,Projectile.oldPos[i]-Main.screenPosition,frame,tint,rotation,
                    frame.Size()*.5f,item.scale*.9f,effects,0);
            }
        }
        Main.EntitySpriteDraw(texture,Projectile.Center-Main.screenPosition,frame,lightColor,rotation,
            frame.Size()*.5f,item.scale,effects,0);return false;
    }
}
