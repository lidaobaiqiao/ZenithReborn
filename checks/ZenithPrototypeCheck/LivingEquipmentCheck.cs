using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.Utilities;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 用真实 ItemCheck、命中和弹幕验证装备效果，不以字段复制代替行为证据。
internal static class LivingEquipmentCheck
{
    private sealed record Result(NPC Target,Player Owner,Player Ghost,Item Source,List<int> BeeDamage,HashSet<int> BeeTypes,bool Restored);
    private static Result Trial(int weaponType,int prefix,Action<Player> equip)
    {
        foreach(var p in Main.projectile)p.active=false;
        foreach(var n in Main.npc)n.active=false;
        Main.rand=new UnifiedRandom(991);Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;Main.gameMenu=false;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);Main.screenPosition=Vector2.Zero;
        Main.screenWidth=1920;Main.screenHeight=1080;Main.mouseX=713;Main.mouseY=517;
        var owner=new Player{whoAmI=0,active=true,direction=1,position=new Vector2(1000,800)};Main.player[0]=owner;
        owner.ResetEffects();owner.GetCritChance(DamageClass.Melee)=-100;equip(owner);
        var source=new Item(weaponType);if(prefix>0)source.Prefix(prefix);
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;soul.LegacyReleased=63;
        soul.Hosts[0]=source;soul.Hosts[1]=new Item(ItemID.EnchantedSword);
        owner.inventory[0]=soul.Item;owner.selectedItem=0;soul.RefreshStats();
        var target=new NPC();target.SetDefaults(NPCID.Zombie);target.whoAmI=20;target.active=true;
        target.life=target.lifeMax=1000000;target.HideStrikeDamage=true;target.defense=0;target.noTileCollide=true;target.knockBackResist=0;
        target.Center=owner.Center+new Vector2(180,0);Main.npc[20]=target;
        owner.GetModPlayer<LivingArmamentPlayer>().PostUpdate();
        Projectile summon=Main.projectile.First(p=>p.active&&p.ModProjectile is LivingArmament&&(int)p.ai[0]==0);
        summon.Center=target.Center-new Vector2(48,0);
        var field=typeof(LivingArmament).GetField("proxy",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        Player ghost=null;var beeDamage=new List<int>();var beeTypes=new HashSet<int>();
        for(int tick=0;tick<150;tick++)
        {
            object instance=field.GetValue(summon.ModProjectile);
            if(instance!=null)
            {
                ghost=(Player)instance.GetType().GetProperty("Player").GetValue(instance);
                Main.dedServ=false;
                try{ghost.ItemCheck_ApplyUseStyle(0,ghost.HeldItem,new Rectangle(0,0,32,32));}
                finally{Main.dedServ=true;}
            }
            target.immune[0]=0;summon.ModProjectile.AI();
            foreach(var projectile in Main.projectile)
                if(projectile.active&&(projectile.type==ProjectileID.Bee||projectile.type==ProjectileID.GiantBee))
                {beeDamage.Add(projectile.damage);beeTypes.Add(projectile.type);}
        }
        return new Result(target,owner,ghost,source,beeDamage,beeTypes,ReferenceEquals(Main.player[0],owner)&&Main.mouseX==713&&Main.mouseY==517);
    }
    internal static void Run(Action<bool,string> check)
    {
        var oldText=Main.combatText;var oldTiles=Main.tile;int oldMaxX=Main.maxTilesX,oldMaxY=Main.maxTilesY;
        Main.combatText=Enumerable.Range(0,100).Select(_=>new CombatText{active=true}).ToArray();
        try
        {
            Main.maxTilesX=200;Main.maxTilesY=200;Main.tile=(Tilemap)Activator.CreateInstance(typeof(Tilemap),System.Reflection.BindingFlags.Instance|
                System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic,null,new object[]{(ushort)200,(ushort)200},null);
            var gear=Trial(ItemID.CopperBroadsword,PrefixID.Legendary,owner=>
            {owner.meleeScaleGlove=true;owner.autoReuseGlove=true;owner.kbGlove=true;owner.magmaStone=true;owner.frostBurn=true;owner.meleeEnchant=1;});
            check(gear.Ghost!=null&&gear.Ghost.HeldItem.type==gear.Source.type&&gear.Ghost.HeldItem.prefix==gear.Source.prefix,"代理保留真实物品与传奇前缀");
            check(gear.Ghost.GetWeaponDamage(gear.Ghost.HeldItem)==gear.Owner.GetWeaponDamage(gear.Source),"装备与前缀下代理和真人的武器伤害一致");
            check(gear.Ghost.GetAdjustedItemScale(gear.Ghost.HeldItem)==gear.Owner.GetAdjustedItemScale(gear.Source)&&
                gear.Ghost.GetAdjustedItemScale(gear.Ghost.HeldItem)>gear.Source.scale,"近战手套实际进入代理武器尺寸计算");
            check(gear.Target.life<1000000,"装备试验通过代理发生真实近战命中");
            check(gear.Target.HasBuff(BuffID.OnFire3),$"熔岩装备施加地狱火减益，当前减益 {string.Join(',',gear.Target.buffType.Where(b=>b>0))}");
            check(gear.Target.HasBuff(BuffID.Frostburn2),$"霜火装备施加NPC霜火减益，当前减益 {string.Join(',',gear.Target.buffType.Where(b=>b>0))}");
            check(gear.Target.buffType.Any(b=>b>0)&&gear.Owner.meleeEnchant==1&&gear.Restored,"近战附魔保留且代理结束恢复真实玩家");
            var ordinary=Trial(ItemID.BeeKeeper,0,_=>{});var strong=Trial(ItemID.BeeKeeper,0,owner=>owner.strongBees=true);
            check(ordinary.BeeDamage.Count>0&&strong.BeeDamage.Count>0,"养蜂人两种装备状态都实际产生蜜蜂弹幕");
            check(strong.BeeDamage.Max()>ordinary.BeeDamage.Max()||strong.BeeTypes.Contains(ProjectileID.GiantBee),"强蜂装备实际提高代理蜂群伤害或产出巨型蜜蜂");
        }
        finally{Main.combatText=oldText;Main.tile=oldTiles;Main.maxTilesX=oldMaxX;Main.maxTilesY=oldMaxY;}
    }
}
