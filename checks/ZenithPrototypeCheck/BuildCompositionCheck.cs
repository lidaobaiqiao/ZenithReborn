using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// O02：以真实物品交换和真实主攻出生包逐把核对普通、奖励、传奇、圣林与共用支援槽。
internal static class BuildCompositionCheck
{
    private static (Player Player,SoulItem Soul) Setup(bool crown=false)
    {
        foreach(var projectile in Main.projectile)projectile.active=false;
        Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;
        Main.GameMode=2;Main.getGoodWorld=true;
        Main.screenPosition=Vector2.Zero;Main.screenWidth=1920;Main.screenHeight=1080;
        Main.mouseX=1240;Main.mouseY=540;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);
        var player=new Player{whoAmI=0,active=true,direction=1,position=new(1000,1000)};
        Main.player[0]=player;player.ResetEffects();
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;soul.Seals=SoulCurses.All;
        soul.OreCollectionMask=OreFamily.AllMaterials;
        if(crown)
        {
            for(int i=0;i<WoodTypes.Types.Length;i++)soul.Hosts[i]=new Item(WoodTypes.Types[i]);
            soul.Hosts[8]=new Item(ItemID.TerraBlade);
        }
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        return(player,soul);
    }

    private static bool SameItemStats(Item item,int damage,int prefix,int crit,float knockback,float scale)
        =>item.damage==damage&&item.prefix==prefix&&item.crit==crit&&
            Math.Abs(item.knockBack-knockback)<.001f&&Math.Abs(item.scale-scale)<.001f;

    internal static void Run(Action<bool,string> check)
    {
        int oldMode=Main.GameMode;bool oldGood=Main.getGoodWorld;
        var rows=new List<object>();int emitted=0,duplicates=0;
        try
        {
            int[] types=WeaponCatalogue.All.SelectMany(entry=>entry.Types)
                .Concat([ItemID.DayBreak,ItemID.SolarEruption]).Distinct().ToArray();
            check(types.Length==105,"O02 matrix covers all 103 catalogue item types plus the two Holy Heaven exceptions");
            int[] primarySlots=[0,15,16,SoulItem.LegendarySlotId,SoulItem.CrownSlotBase,SoulItem.CrownSlotBase+1];
            foreach(int slot in primarySlots)foreach(int type in types)
            {
                bool crown=SoulItem.IsCrownSlot(slot);
                var(player,soul)=Setup(crown);
                bool duplicate=crown&&(WoodTypes.Types.Contains(type)||type==ItemID.TerraBlade);
                Item incoming=new(type);incoming.Prefix(PrefixID.Legendary);Item actual=incoming;
                int damage=actual.damage,prefix=actual.prefix,crit=actual.crit;
                float knockback=actual.knockBack,scale=actual.scale;
                int expectedDamage=soul.BladeDamage(player,actual);
                bool inserted=soul.TrySwapHost(slot,ref incoming,out string error);
                if(duplicate)
                {
                    duplicates++;
                    bool retained=!inserted&&!incoming.IsAir&&soul.ItemAt(slot).IsAir&&
                        SameItemStats(actual,damage,prefix,crit,knockback,scale);
                    check(retained,"Crown duplicate policy preserves the cursor and does not rewrite the host: "+slot+" / "+type+" / "+error);
                    rows.Add(new{slot,type,accepted=false,duplicate=true,source=false});
                    continue;
                }
                bool insertedOk=inserted&&incoming.IsAir&&ReferenceEquals(soul.ItemAt(slot),actual)&&
                    soul.Active.Any(item=>ReferenceEquals(item,actual))&&
                    SameItemStats(actual,damage,prefix,crit,knockback,scale);
                soul.RefreshStats();
                Item[] active=soul.Active.ToArray();
                int ordinal=Array.FindIndex(active,item=>ReferenceEquals(item,actual));
                int index=ordinal<0?Main.maxProjectiles:soul.EmitBlade(player,actual,ordinal,active.Length);
                bool sourceOk=insertedOk&&index>=0&&index<Main.maxProjectiles;
                if(sourceOk)
                {
                    Projectile projectile=Main.projectile[index];
                    var source=projectile.GetGlobalProjectile<SoulSource>();
                    float expectedKnockback=player.GetWeaponKnockback(actual)*
                        (WeaponFamilies.Of(type)==BladeFamily.Solid?1.2f:1f);
                    sourceOk=projectile.ModProjectile is SoulBlade blade&&
                        source.SoulId==soul.SoulId&&source.SourceWeapon==type&&source.HostSlot==slot&&
                        source.PrimaryOrdinal==ordinal&&blade.SpecialDamage==expectedDamage&&
                        projectile.damage==Math.Max(1,(int)(expectedDamage*(1+ForestPower.DamageBonus(player))))&&
                        projectile.CritChance==player.GetWeaponCrit(actual)+PrehardOreTypes.CritBonus(soul)&&
                        Math.Abs(projectile.knockBack-expectedKnockback)<.001f&&
                        SameItemStats(actual,damage,prefix,crit,knockback,scale);
                }
                check(sourceOk,"Primary special slot preserves item identity, source slot and independent damage: "+slot+" / "+type);
                if(sourceOk)emitted++;
                rows.Add(new{slot,type,accepted=inserted,duplicate=false,ordinal,damage=expectedDamage,source=sourceOk});
            }
            foreach(int type in types)
            {
                var(player,soul)=Setup();
                int anchor=type==ItemID.WoodenSword?ItemID.CopperBroadsword:ItemID.WoodenSword;
                soul.Hosts[0]=new Item(anchor);
                Item incoming=new(type);incoming.Prefix(PrefixID.Legendary);Item actual=incoming;
                int damage=actual.damage,prefix=actual.prefix,crit=actual.crit;
                float knockback=actual.knockBack,scale=actual.scale;
                int expectedDamage=soul.BladeDamage(player,actual);
                bool inserted=soul.TrySwapHost(10,ref incoming,out _);
                bool supportOk=inserted&&incoming.IsAir&&ReferenceEquals(soul.SupportHosts[0],actual)&&
                    soul.Supports.Any(item=>ReferenceEquals(item,actual))&&
                    !soul.Active.Any(item=>ReferenceEquals(item,actual))&&
                    soul.BladeDamage(player,actual)==expectedDamage&&
                    SameItemStats(actual,damage,prefix,crit,knockback,scale);
                var forged=new Projectile();forged.SetDefaults(ModContent.ProjectileType<SoulBlade>());
                forged.owner=0;forged.ai[0]=type;
                var source=forged.GetGlobalProjectile<SoulSource>();
                source.SoulId=soul.SoulId;source.SourceWeapon=type;source.HostSlot=10;source.PrimaryOrdinal=0;
                supportOk&=!source.TryResolve(forged,out _,out _);
                check(supportOk,"Common support contributes its own item without becoming a forged primary: "+type);
                rows.Add(new{slot=10,type,accepted=inserted,duplicate=false,ordinal=-1,damage=expectedDamage,source=supportOk,supportOnly=true});
            }
            check(rows.Count==735&&emitted==612&&duplicates==18,
                "O02 exact matrix total: 735 cases, 612 legal primary spawns and 18 intentional crown duplicate rejections");
            VerifyCombinedPersistence(check);
            string report=Environment.GetEnvironmentVariable("ZENITH_CHECK_REPORT");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(report),"build-composition.json"),JsonSerializer.Serialize(new{
                itemTypes=types.Length,cases=rows.Count,legalPrimarySpawns=emitted,intentionalDuplicateRejections=duplicates,
                crownSelfBootstrapAllowed=false,supportBecomesPrimary=false,rows
            },new JsonSerializerOptions{WriteIndented=true}));
        }
        finally
        {
            foreach(var projectile in Main.projectile)projectile.active=false;
            Main.GameMode=oldMode;Main.getGoodWorld=oldGood;
        }
    }

    private static void VerifyCombinedPersistence(Action<bool,string> check)
    {
        var(_,soul)=Setup();
        for(int i=0;i<3;i++)soul.Hosts[i]=new Item(WoodTypes.Types[i]);
        for(int i=0;i<3;i++)soul.Hosts[i+7]=new Item(OreFamily.DefaultType[i]);
        for(int i=0;i<5;i++)soul.SupportHosts[i]=new Item(WoodTypes.Types[i+3]);
        soul.AdditionalSupports=OreFamily.DefaultType.Skip(3).Take(6).Select(type=>new Item(type)).ToList();
        soul.ForestHosts[0]=new Item(OreFamily.DefaultType[9]);soul.ForestHosts[1]=new Item(OreFamily.DefaultType[10]);
        soul.LegendaryHost=new Item(ItemID.TerraBlade);
        soul.CrownHosts[0]=new Item(ItemID.Meowmere);soul.CrownHosts[1]=new Item(ItemID.InfluxWaver);
        foreach(int slot in new[]{0,10,15,16,25,30,34,35,36})soul.ItemAt(slot).Prefix(PrefixID.Legendary);
        soul.RefreshStats();
        int[] slots=[0,10,15,16,25,30,34,35,36];
        string expectedSoulId=soul.SoulId;
        var expected=slots.Select(slot=>(slot,type:soul.ItemAt(slot).type,prefix:soul.ItemAt(slot).prefix,damage:soul.ItemAt(slot).damage)).ToArray();
        bool Exact(SoulItem other)=>other.SoulId==expectedSoulId&&other.SupportCapacity==11&&other.BonusCapacity==2&&
            other.CrownCapacity==2&&expected.All(item=>other.ItemAt(item.slot).type==item.type&&
                other.ItemAt(item.slot).prefix==item.prefix&&other.ItemAt(item.slot).damage==item.damage);
        check(soul.SupportCapacity==11&&soul.CrownCapacity==2&&soul.BonusCapacity==2&&soul.Active.Count()==11,
            "Combined wood, ore, reward, legendary and crown build activates every intended real slot");
        var tag=new TagCompound();soul.SaveData(tag);
        var restored=(SoulItem)new Item(soul.Type).ModItem;restored.LoadData(tag);
        check(Exact(restored),"Combined build save/load preserves every special host, prefix, damage and soul identity");
        using(var stream=new MemoryStream())
        {
            soul.NetSend(new BinaryWriter(stream));stream.Position=0;restored.NetReceive(new BinaryReader(stream));
            check(stream.Position==stream.Length&&Exact(restored),"Combined build network packet preserves the same special hosts and reaches its exact end");
        }
        soul.PreReforge();soul.Item.ResetPrefix();soul.PostReforge();
        check(Exact(soul),"Reforge does not rebuild or reroll any special host");
        var compat=typeof(SoulItem).Assembly.GetType("ZenithReborn.HeroPrefixCompat");
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
        compat.GetMethod("Remember",flags).Invoke(null,[soul]);
        var rebuilt=(SoulItem)new Item(soul.Type).ModItem;
        bool restoredHero=(bool)compat.GetMethod("TryRestore",flags).Invoke(null,[rebuilt]);
        check(restoredHero&&Exact(rebuilt),"HERO reconstruction preserves the complete combined build and all special hosts");
        compat.GetMethod("Clear",flags).Invoke(null,null);
    }
}
