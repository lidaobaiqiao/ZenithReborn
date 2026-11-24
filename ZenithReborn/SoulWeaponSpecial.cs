using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 十把天顶材料的专属射弹派发；释放时机和每把主攻的一次性预算由调用者持有。
// 这里只复用原有剑魂/武器冷却，不保存另一套时钟或释放标记。
public static class SoulWeaponSpecial
{
    public static void Release(Projectile projectile,Vector2 targetWorld,int specialDamage)
    {
        // 保留独立实体剑的无魂路径，也允许玩家数组中的独立夹具位置；不新增持魂校验。
        if(projectile.owner<0||projectile.owner>=Main.player.Length)return;
        Player player=Main.player[projectile.owner];
        EarlySwordSpecial.Release(projectile,targetWorld);
        MainlineSwordSpecial.Release(projectile,targetWorld);
        ReleaseWeaponSpecial(projectile,player,(int)projectile.ai[0],targetWorld,specialDamage);
        var soul=WoodCombat.FindSoul(player,projectile.GetGlobalProjectile<SoulSource>().SoulId);
        if(soul==null)return;
        var woodPlayer=player.GetModPlayer<WoodPlayer>();
        foreach(var support in soul.TraitSupports)
            if(!WoodTypes.IsWood(support.type)&&SoulProgress.ZenithWeapons.Contains(support.type)&&
                woodPlayer.Ready(soul.SoulId+":special:"+support.type,PrehardOreTypes.Cooldown(soul,45)))
                ReleaseWeaponSpecial(projectile,player,support.type,targetWorld,specialDamage);
    }

    private static void ReleaseWeaponSpecial(Projectile projectile,Player player,int type,Vector2 targetWorld,int specialDamage)
    {
        var soul=SoulPrimaryCombat.SourceSoul(projectile);
        // 有真实剑魂来源的泰拉改由主线模块唯一派发；包含旧支援循环，避免新旧两份核心剑气。
        if(type==ItemID.TerraBlade&&soul!=null)return;
        if(soul!=null&&!soul.TraitEnabled(type))return;
        bool arcane=WeaponFamilies.Of(type)==BladeFamily.Arcane;
        if(arcane)
        {
            string soulId=projectile.GetGlobalProjectile<SoulSource>().SoulId;
            if(!player.GetModPlayer<SoulPlayer>().TryArcane(soulId,type))return;
        }
        if(!SoulProgress.ZenithWeapons.Contains(type)||type==ItemID.CopperShortsword)return;
        Item template=new(type);
        int shot=template.shoot;
        Vector2 targetOffset=targetWorld-player.Center;
        Vector2 toward=targetOffset.SafeNormalize(Vector2.UnitX*player.direction);
        Vector2 origin=projectile.Center;
        Vector2 velocity=toward*Math.Max(8,template.shootSpeed);
        int count=1;
        float power=.5f;
        if(type is ItemID.Starfury or ItemID.StarWrath)
        {
            origin=targetWorld+new Vector2(Main.rand.Next(-100,101),-400);
            velocity=(targetWorld-origin).SafeNormalize(Vector2.UnitY)*16;
            count=type==ItemID.StarWrath?3:1;
            power=.4f;
        }
        if(type==ItemID.BeeKeeper){shot=ProjectileID.Bee;count=3;power=.2f;}
        if(type==ItemID.Seedler){shot=ProjectileID.SeedlerNut;velocity=toward*10;}
        if(type==ItemID.TheHorsemansBlade){shot=ProjectileID.FlamingJack;velocity=toward*10;}
        if(arcane)
        {
            power=.3f;
            // 出生点改为目标上方后同步修正方向，不能沿用旧随机出生点的速度。
            if(type==ItemID.Starfury){origin=targetWorld+new Vector2(0,-220);velocity=(targetWorld-origin).SafeNormalize(Vector2.UnitY)*16;}
        }
        // 先处理显式能力：养蜂人在当前引擎的原版shoot为0，不能在指定蜜蜂之前早退。
        if(shot<=0)return;
        for(int i=0;i<count;i++)
        {
            int index=Projectile.NewProjectile(projectile.GetSource_FromThis(),origin,
                velocity.RotatedBy((i-(count-1)*.5f)*.12f),shot,
                Math.Max(1,(int)((specialDamage>0?specialDamage:projectile.damage)*power)),projectile.knockBack*.5f,projectile.owner);
            if(index>=Main.maxProjectiles)continue;
            Main.projectile[index].DamageType=DamageClass.Melee;
            Main.projectile[index].CritChance=projectile.CritChance;
            if(arcane)
            {
                Main.projectile[index].timeLeft=Math.Min(Main.projectile[index].timeLeft,30);
                Main.projectile[index].GetGlobalProjectile<SoulSource>().LeashRadius=400;
            }
            Main.projectile[index].netUpdate=true;
        }
    }
}
