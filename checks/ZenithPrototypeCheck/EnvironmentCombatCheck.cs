using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;
using E=ZenithReborn.SwordEnvironment;

namespace ZenithPrototypeCheck;

internal static class EnvironmentCombatCheck
{
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal orig,Rectangle area,Color color,string text,bool dramatic,bool dot)=>Main.dedServ?100:orig(area,color,text,dramatic,dot);
    private static (Player,SoulItem,EnvironmentPlayer,NPC) Setup()
    {
        foreach(var q in Main.projectile)q.active=false;foreach(var enemy in Main.npc)enemy.active=false;
        Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;
        var p=new Player{active=true,whoAmI=0,position=new(1000,1000)};Main.player[0]=p;p.ResetEffects();
        var s=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        s.Attached=true;s.Kills=SoulProgress.All;s.Cores=63;s.Seals=SoulCurses.All;s.Hosts[0]=new Item(ItemID.WoodenSword);
        p.inventory[0]=s.Item;s.RefreshStats();p.statLifeMax2=400;p.statLife=200;p.lifeSteal=80;
        var n=new NPC();n.SetDefaults(NPCID.Zombie);n.whoAmI=20;n.active=true;n.life=n.lifeMax=100000;n.defense=0;
        n.Center=p.Center+new Vector2(120,0);n.HideStrikeDamage=true;Main.npc[20]=n;
        return(p,s,p.GetModPlayer<EnvironmentPlayer>(),n);
    }
    private static Projectile Blade(Player p,SoulItem s,int ordinal)
    {
        var q=Main.projectile[s.EmitBlade(p,s.Hosts[0],0,1)];q.damage=100;q.CritChance=0;
        q.GetGlobalProjectile<SoulSource>().HostSlot=ordinal;((SoulBlade)q.ModProjectile).SpecialDamage=100;
        q.ModProjectile.AI();return q;
    }
    // 必须在隔离世界加载完成时显式启用；预期记录当前缺陷，不加入默认回归。
    internal static void RunNaturalDotDeathProbe(string output)
    {
        int oldMode=Main.netMode,oldLocal=Main.myPlayer;
        try
        {
            using var textHook=new MonoMod.RuntimeDetour.Hook(
                typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
                typeof(EnvironmentCombatCheck).GetMethod(nameof(HeadlessText),System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static));
            var(p,s,ep,n)=Setup();
            p.ZoneJungle=true;p.ZoneDirtLayerHeight=false;p.ZoneRockLayerHeight=false;
            s.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);s.SetEnvironmentDomain(E.Crimson);ep.RefreshEnvironmentStats();
            string scenario=Environment.GetEnvironmentVariable("ZENITH_ENV_DOT_SCENARIO");
            if(scenario is "segment" or "segment-reverse")
            {
                // 用普通敌人构造共享生命的两个真实 NPC；人工构造分节关系不代表完整蠕虫 AI。
                bool reverse=scenario=="segment-reverse";
                if(reverse){n.whoAmI=21;Main.npc[21]=n;}
                n.lifeMax=1000;n.life=800;n.Center=p.Center+new Vector2(500,0);
                var segment=new NPC();segment.SetDefaults(NPCID.Zombie);segment.whoAmI=reverse?20:21;segment.active=true;
                segment.lifeMax=1000;segment.life=800;segment.defense=0;segment.realLife=n.whoAmI;
                segment.Center=p.Center+new Vector2(120,0);segment.HideStrikeDamage=true;Main.npc[segment.whoAmI]=segment;
                var blade=Blade(p,s,0);blade.damage=100;blade.Center=segment.Center;
                Array.Clear(segment.immune);Array.Clear(blade.localNPCImmunity);blade.Damage();blade.active=false;
                var segmentMark=segment.GetGlobalNPC<EnvironmentTarget>().Find(p.whoAmI,s.SoulId);
                bool segmentApplied=segmentMark!=null&&segmentMark.Bleed>0&&n.active&&n.life>0;
                if(!segmentApplied)throw new InvalidOperationException("实际主剑未在分节施加有效流血，无法继续死亡探针");
                // 人为设置根生命和回复计数，只调用引擎的持续伤害结算；不代表自然游玩或完整世界更新。
                n.life=1;segment.lifeRegen=0;segment.lifeRegenCount=-120;
                int dotDamage=0;segment.GetGlobalNPC<EnvironmentTarget>().UpdateLifeRegen(segment,ref dotDamage);
                if(segment.lifeRegen>=0)throw new InvalidOperationException("分节没有产生有效持续伤害，无法继续死亡探针");
                var applyDot=typeof(NPC).GetMethod("UpdateNPC_BuffApplyDOTs",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                if(applyDot==null)throw new MissingMethodException("NPC.UpdateNPC_BuffApplyDOTs 不存在，无法执行真实引擎结算");
                int iterations=0;
                for(;iterations<300&&n.active&&n.life>0;iterations++)applyDot.Invoke(segment,null);
                bool rootDied=n.life<=0&&!n.active;
                if(!rootDied)throw new InvalidOperationException("分节持续伤害的引擎结算未令根 NPC 死亡");
                bool segmentCollected=EnvironmentRules.Has(s.EnvironmentCollection,E.Jungle);
                File.WriteAllText(output,System.Text.Json.JsonSerializer.Serialize(new {
                    scenario,applied=segmentApplied,iterations,rootDied,collected=segmentCollected,
                    rootIndex=n.whoAmI,segmentIndex=segment.whoAmI,segmentRealLife=segment.realLife,
                    scenarioComplete=segmentApplied&&rootDied&&segmentCollected,
                    note="隔离世界真实NPC持续伤害结算；分节关系、根生命和回复计数人为设置，反射调用引擎私有方法；不代表完整蠕虫AI、自然游玩或真实多人"
                },new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
                return;
            }
            n.lifeMax=1000;n.life=800;n.aiStyle=-1;n.noGravity=true;n.noTileCollide=true;
            var q=Blade(p,s,0);q.damage=100;q.Center=n.Center;
            Array.Clear(n.immune);Array.Clear(q.localNPCImmunity);q.Damage();
            var mark=n.GetGlobalNPC<EnvironmentTarget>().Find(p.whoAmI,s.SoulId);
            bool applied=mark!=null && mark.Bleed>0 && n.life>0;
            q.active=false;n.life=1;
            var update=typeof(NPC).GetMethod("UpdateNPC",[typeof(int)]);
            if(update==null)throw new MissingMethodException("NPC.UpdateNPC(int) 不存在，未能执行真实引擎更新");
            int frames=0;for(;frames<300 && n.active && n.life>0;frames++)
            { update.Invoke(n,[n.whoAmI]); }
            bool died=n.life<=0 && !n.active;
            bool collected=EnvironmentRules.Has(s.EnvironmentCollection,E.Jungle);
            File.WriteAllText(output,System.Text.Json.JsonSerializer.Serialize(new {
                applied,frames,died,collected,scenarioComplete=applied && died,
                note="隔离世界引擎更新探针；初始生命人为设为1；不代表真实多人"
            },new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception ex)
        {
            File.WriteAllText(output,System.Text.Json.JsonSerializer.Serialize(new {scenarioComplete=false,error=ex.ToString()},
                new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
        }
        finally{Main.netMode=oldMode;Main.myPlayer=oldLocal;}
    }
    // 参与者资格用隔离样本检查；实际致死入口的分类由正反两种真实世界场景核对。
    private static void RunDotDiscoveryEvents(Action<bool,string> check)
    {
        (Player player,SoulItem soul,EnvironmentPlayer ep,NPC npc) Prepare()
        {
            var state=Setup();
            state.Item1.ZoneJungle=true;state.Item1.ZoneDirtLayerHeight=false;state.Item1.ZoneRockLayerHeight=false;
            state.Item2.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);
            state.Item2.SetEnvironmentDomain(E.Crimson);state.Item3.RefreshEnvironmentStats();
            return state;
        }
        void AddBleed(Player player,SoulItem soul,NPC npc,float value)
        {
            var mark=npc.GetGlobalNPC<EnvironmentTarget>().Get(player.whoAmI,soul.SoulId);
            mark.Expires=Main.GameUpdateCount+300;mark.Bleed=value;
        }
        bool Collected(SoulItem soul)=>EnvironmentRules.Has(soul.EnvironmentCollection,E.Jungle);
        void Regen(NPC npc){int damage=0;npc.GetGlobalNPC<EnvironmentTarget>().UpdateLifeRegen(npc,ref damage);}
        var resolve=typeof(EnvironmentDotDiscovery).GetMethod("Resolve",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
            ??throw new InvalidOperationException("未找到环境参与者结算入口");
        void Kill(NPC npc)
        {
            var state=npc.GetGlobalNPC<EnvironmentDotDiscovery>();
            resolve.Invoke(state,[npc]);
            state.OnKill(npc);
        }

        Player savedPlayer0=Main.player[0],savedPlayer1=Main.player[1];
        int savedMode=Main.netMode,savedLocal=Main.myPlayer;
        try
        {
        var(p,s,ep,n)=Prepare();AddBleed(p,s,n,10);Regen(n);Kill(n);
        check(Collected(s),"环境正持续伤害的同帧死亡事件登记自然环境");
        s.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);Kill(n);
        check(!Collected(s),"同一死亡事件重复调用不重复登记参与者");

        (p,s,ep,n)=Prepare();AddBleed(p,s,n,10);Regen(n);
        n.GetGlobalNPC<EnvironmentDotDiscovery>().OnKill(n);
        check(!Collected(s),"发生在原生持续伤害致死入口以外的死亡不领取同帧流血发现");

        (p,s,ep,n)=Prepare();AddBleed(p,s,n,0);Regen(n);Kill(n);
        check(!Collected(s),"零持续伤害不登记环境");

        (p,s,ep,n)=Prepare();EnvironmentDotDiscovery.Capture(n,p.whoAmI,s.SoulId);
        var component=n.GetGlobalNPC<EnvironmentDotDiscovery>();
        var frame=typeof(EnvironmentDotDiscovery).GetField("frame",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        check(frame!=null,"隔离夹具能设置参与者的过期帧");
        frame.SetValue(component,Main.GameUpdateCount==0?ulong.MaxValue:Main.GameUpdateCount-1);
        Kill(n);check(!Collected(s),"前一帧参与者不能用于后续死亡事件");

        (p,s,ep,n)=Prepare();AddBleed(p,s,n,10);Regen(n);
        var replacement=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        replacement.Attached=true;replacement.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);
        p.inventory[0]=replacement.Item;Kill(n);
        check(!Collected(s) && !Collected(replacement),"登记后换魂不会让旧魂或其他魂收集环境");

        (p,s,ep,n)=Prepare();
        var previousOther=Main.player[1];var other=new Player{active=true,whoAmI=1};Main.player[1]=other;other.ZoneJungle=true;
        var otherSoul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        otherSoul.Attached=true;otherSoul.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);other.inventory[0]=otherSoul.Item;
        AddBleed(p,s,n,10);Regen(n);Kill(n);
        check(Collected(s) && !Collected(otherSoul),"未贡献持续伤害的另一玩家和剑魂不能收集环境");
        Main.player[1]=previousOther;

        foreach(int kind in new[]{0,1,2})
        {
            (p,s,ep,n)=Prepare();AddBleed(p,s,n,10);Regen(n);
            if(kind==0)n.friendly=true;else if(kind==1)n.SpawnedFromStatue=true;else n.lifeMax=5;
            Kill(n);check(!Collected(s),"友方、雕像敌人和低生命目标不能登记环境："+kind);
        }

        (p,s,ep,n)=Prepare();var wood=n.GetGlobalNPC<WoodCombat>();var contribution=wood.Entry(p.whoAmI,s.SoulId);
        contribution.Time[3]=120;contribution.Poison=10;int textDamage=0;wood.UpdateLifeRegen(n,ref textDamage);Kill(n);
        check(Collected(s),"木质正持续伤害的同帧死亡事件登记自然环境");
        (p,s,ep,n)=Prepare();wood=n.GetGlobalNPC<WoodCombat>();contribution=wood.Entry(p.whoAmI,s.SoulId);
        contribution.Time[3]=120;contribution.Poison=10;n.buffImmune[BuffID.Poisoned]=true;
        textDamage=0;wood.UpdateLifeRegen(n,ref textDamage);Kill(n);
        check(!Collected(s),"木质毒伤被免疫清除后不能登记为正贡献");

        (p,s,ep,n)=Prepare();wood=n.GetGlobalNPC<WoodCombat>();contribution=wood.Entry(p.whoAmI,s.SoulId);
        contribution.Time[3]=1;contribution.Poison=10;textDamage=0;wood.UpdateLifeRegen(n,ref textDamage);
        check(contribution.Time[3]==0 && n.lifeRegen<0,"最后一帧木质毒伤在到期前实际参与回复结算");
        Kill(n);check(Collected(s),"木质持续伤害最后一帧触发死亡事件时仍登记环境");

        (p,s,ep,n)=Prepare();EnvironmentDotDiscovery.Capture(n,p.whoAmI,s.SoulId);
        component=n.GetGlobalNPC<EnvironmentDotDiscovery>();component.OnSpawn(n,null);Kill(n);
        check(!Collected(s),"NPC 重生时清除原实例持续伤害参与者");

        foreach(bool disconnected in new[]{false,true})
        {
            (p,s,ep,n)=Prepare();AddBleed(p,s,n,10);Regen(n);
            if(disconnected)p.active=false;else p.dead=true;
            Kill(n);check(!Collected(s),disconnected?"断线玩家的旧参与不能登记":"死亡玩家的旧参与不能登记");
        }

        (p,s,ep,n)=Prepare();other=new Player{active=true,whoAmI=1,position=p.position};Main.player[1]=other;other.ResetEffects();
        other.ZoneSnow=true;other.ZoneDirtLayerHeight=false;other.ZoneRockLayerHeight=false;
        otherSoul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;otherSoul.Attached=true;
        otherSoul.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);otherSoul.SetEnvironmentDomain(E.Crimson);
        other.inventory[0]=otherSoul.Item;other.GetModPlayer<EnvironmentPlayer>().RefreshEnvironmentStats();
        AddBleed(p,s,n,10);AddBleed(other,otherSoul,n,10);Regen(n);Kill(n);
        check(Collected(s) && !EnvironmentRules.Has(s.EnvironmentCollection,E.Snow) &&
            EnvironmentRules.Has(otherSoul.EnvironmentCollection,E.Snow) && !Collected(otherSoul),
            "两名实际正贡献者分别按各自位置登记自然环境");
        Main.player[1]=savedPlayer1;

        (p,s,ep,n)=Prepare();replacement=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        replacement.Attached=true;replacement.EnvironmentCollection=EnvironmentRules.Bit(E.Crimson);
        EnvironmentDotDiscovery.Capture(n,p.whoAmI,s.SoulId);EnvironmentDotDiscovery.Capture(n,p.whoAmI,s.SoulId);
        EnvironmentDotDiscovery.Capture(n,p.whoAmI,replacement.SoulId);
        component=n.GetGlobalNPC<EnvironmentDotDiscovery>();
        var entries=typeof(EnvironmentDotDiscovery).GetField("participants",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
            ?.GetValue(component) as HashSet<(int Owner,string Soul)>;
        check(entries!=null && entries.Count==2,"同玩家同魂重复记录只保留一项，不同魂独立保留");
        Kill(n);check(Collected(s) && !Collected(replacement),"多个魂贡献中只登记死亡时真实持有的魂");

        (p,s,ep,n)=Prepare();
        int collectionBeforeReceipt=s.EnvironmentCollection;
        p.inventory[0]=replacement.Item;p.inventory[5]=s.Item;
        void Receipt(string id,int mask)
        {
            using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
            writer.Write(Guid.ParseExact(id,"N").ToByteArray());writer.Write(mask);stream.Position=0;
            EnvironmentDotDiscovery.ReceiveFeedback(new BinaryReader(stream));
        }
        Main.netMode=NetmodeID.Server;
        Receipt(s.SoulId,EnvironmentRules.Bit(E.Jungle));
        check(!Collected(s),"服务端不接受从客户端发来的发现回执");
        Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=p.whoAmI;
        Receipt(Guid.NewGuid().ToString("N"),EnvironmentRules.Bit(E.Jungle));
        check(!Collected(s) && !Collected(replacement),"回执找不到指定剑魂时不更改其他物品");
        Receipt(s.SoulId,EnvironmentRules.Bit(E.Jungle)|(1<<30));
        check(s.EnvironmentCollection==(collectionBeforeReceipt|EnvironmentRules.Bit(E.Jungle)) &&
            s.DomainEnvironment==E.Crimson && !Collected(replacement),"换槽后的同一剑魂合并有效新增位并保留已有收藏和领域");
        }
        finally{Main.player[0]=savedPlayer0;Main.player[1]=savedPlayer1;Main.netMode=savedMode;Main.myPlayer=savedLocal;}
    }
    internal static void Run(Action<bool,string> check)
    {
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(EnvironmentCombatCheck).GetMethod(nameof(HeadlessText),System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static));
        foreach(var definition in EnvironmentAttributes.All)
            check(!string.IsNullOrWhiteSpace(EnvironmentDiscovery.Hint(definition.Id)),"每种环境都有自然发现提示："+definition.Name);
        int previous=EnvironmentRules.Bit(E.Forest);
        check(EnvironmentDiscovery.NewNames(previous,previous|EnvironmentRules.Bit(E.Jungle)|EnvironmentRules.Bit(E.JungleTemple))=="丛林、丛林神庙",
            "发现反馈只列出新增环境，并保留同时发现的名称");
        check(EnvironmentDiscovery.NewNames(previous,previous)=="","没有新增收藏时不生成环境名称");
        check(EnvironmentDiscovery.NewNames(previous|(1<<30),previous)=="","仅清理旧档无效位时不报告发现新环境");
        var (statusPlayer,statusSoul,statusEnvironment,_)=Setup();
        statusSoul.EnvironmentCollection=EnvironmentRules.Bit(E.Forest)|EnvironmentRules.Bit(E.Snow)|
            EnvironmentRules.Bit(E.Desert)|EnvironmentRules.Bit(E.Ocean);
        statusPlayer.ZoneSnow=true;statusPlayer.ZoneOverworldHeight=true;
        int snowyTerrain=statusEnvironment.NaturalMask;
        var snow=EnvironmentRules.Strength(statusSoul,E.Snow,snowyTerrain);
        check(Math.Abs(snow.Shared-1.8f)<.001f && snow.Forest==1.15f && snow.Domain==1 && snow.WeakeningTerrain==0 &&
            Math.Abs(snow.Total-statusEnvironment.Strength(E.Snow))<.001f,"自然环境和战斗读取同一套共同、森林及适应性倍率");
        check(EnvironmentRules.MechanismSource(statusSoul,E.Snow,snowyTerrain)==EnvironmentMechanismSource.Natural,
            "当前自然雪原点亮雪原机制");
        statusSoul.SetEnvironmentDomain(E.Desert);
        snow=EnvironmentRules.Strength(statusSoul,E.Snow,snowyTerrain);
        check(snow.WeakeningTerrain==EnvironmentRules.Bit(E.Desert) && snow.Adaptation==.5f &&
            Math.Abs(snow.Total-statusEnvironment.Strength(E.Snow))<.001f,"沙漠领域削弱雪原，倍率说明使用实际削弱来源");
        check(EnvironmentRules.MechanismSource(statusSoul,E.Desert,snowyTerrain)==EnvironmentMechanismSource.Domain &&
            EnvironmentRules.Strength(statusSoul,E.Desert,snowyTerrain).Domain==1.5f,"主动领域的自身机制及增强可同时读出");
        check(!statusEnvironment.Mechanism(E.Snow,statusPlayer.Center) &&
            statusEnvironment.Mechanism(E.Snow,statusPlayer.Center+new Vector2(EnvironmentRules.DomainRadius+1,0)),
            "领域边界内用领域机制，边界外恢复自然机制");
        check(statusSoul.ToggleEnvironmentBlessing(E.Snow) &&
            EnvironmentRules.MechanismSource(statusSoul,E.Snow,snowyTerrain)==EnvironmentMechanismSource.Resident &&
            EnvironmentRules.Strength(statusSoul,E.Snow,snowyTerrain).Adaptation==.5f,
            "常驻启用机制时仍保留当前环境的适应性削弱");
        check(EnvironmentRules.Strength(statusSoul,E.Dungeon,snowyTerrain).Total==0 &&
            EnvironmentRules.MechanismSource(statusSoul,E.Dungeon,snowyTerrain)==EnvironmentMechanismSource.Inactive,
            "未收集环境只有基础值预览，无实际倍率或机制");
        var(p,s,ep,n)=Setup();s.EnvironmentCollection=EnvironmentRules.All;ep.RefreshEnvironmentStats();
        check(Math.Abs(EnvironmentRules.Shared(s.EnvironmentCollection)-5.2f)<.001,"21 distinct environments supply additive 420% growth");
        foreach(var e in Enum.GetValues<E>().Where(e=>e!=E.None))
            check(EnvironmentRules.Adaptation(E.Forest,EnvironmentRules.Bit(e))==1,"Forest has no weakened environment: "+e);
        check(Math.Abs(ep.Strength(E.Forest)-5.98f)<.001,"Forest's fixed fifteen percent factor applies once without self-recursion");
        check(Math.Abs(ep.Stat("Life")-80*5.98f)<.01 && Math.Abs(ep.Stat("Defense")-10*5.98f)<.01,"Typed passive stats combine before one shared growth/forest factor");
        s.SetEnvironmentDomain(E.Forest);ep.RefreshEnvironmentStats();
        check(Math.Abs(ep.Strength(E.Forest)-8.97f)<.001 && Math.Abs(ep.Strength(E.Hallow)-5.98f)<.001,
            "Active domain adds fifty percent only to its corresponding environment");
        check(ep.Mechanism(E.Forest,n.Center) && !ep.Mechanism(E.Hallow,n.Center),"Collecting all environments does not turn on all mechanisms");
        check(s.ToggleEnvironmentBlessing(E.Hallow) && ep.Mechanism(E.Hallow,n.Center),"Chosen blessing runs outside its original biome");
        var q=Blade(p,s,0);q.CritChance=150;var m=n.GetIncomingStrikeModifiers(DamageClass.Melee,1);ep.ModifyHit(q,n,ref m);
        float critCoefficient=2+ep.Stat("CritDamage")+.25f*5.98f;
        check(Math.Abs(m.CritDamage.ApplyTo(100)-100*critCoefficient)<.01,"Real hit modifier applies overflow crit to the damage coefficient rather than adding flat damage");
        check(m.ToHitInfo(100,true,0,false,0).Damage==(int)(100*critCoefficient),"Engine hit-info calculation actually multiplies a critical hit by the overflow coefficient");
        s.ToggleEnvironmentBlessing(E.Hallow);m=n.GetIncomingStrikeModifiers(DamageClass.Melee,1);ep.ModifyHit(q,n,ref m);
        check(Math.Abs(m.CritDamage.ApplyTo(100)-100*(2+ep.Stat("CritDamage")))<.01,"Dormant Hallow keeps passive stats but cannot convert overflow");
        foreach(var e in new[]{E.Snow,E.Ice,E.Jungle,E.Underworld,E.Caverns})s.ToggleEnvironmentBlessing(e);
        check(EnvironmentRules.Count(s.EnvironmentBlessings)==5 && !s.ToggleEnvironmentBlessing(E.Desert),"Persistent mechanism selection respects five actually unlocked slots");
        var clone=(SoulItem)s.Item.Clone().ModItem;check(clone.EnvironmentCollection==s.EnvironmentCollection && clone.EnvironmentBlessings==s.EnvironmentBlessings && clone.DomainEnvironment==s.DomainEnvironment,"Environment ledger, selection and domain clone together");
        var saved=ItemIO.Save(s.Item);var loaded=(SoulItem)ItemIO.Load(saved).ModItem;
        check(loaded.EnvironmentCollection==s.EnvironmentCollection && loaded.EnvironmentBlessings==s.EnvironmentBlessings && loaded.DomainEnvironment==s.DomainEnvironment,"Actual ItemIO save/load preserves environment choices");
        using(var bytes=new MemoryStream())
        {s.NetSend(new BinaryWriter(bytes));bytes.Position=0;loaded.NetReceive(new BinaryReader(bytes));
            check(loaded.EnvironmentBlessings==s.EnvironmentBlessings && loaded.DomainEnvironment==s.DomainEnvironment && bytes.Position==bytes.Length,"Actual network round-trip consumes the complete v8 environment payload");}
        s.PreReforge();s.EnvironmentCollection=s.EnvironmentBlessings=0;s.DomainEnvironment=E.None;s.PostReforge();
        check(s.EnvironmentCollection==EnvironmentRules.All && s.DomainEnvironment==E.Forest && EnvironmentRules.Count(s.EnvironmentBlessings)==5,"Reforge preserves all environment progress and selections");
        var remember=typeof(SoulItem).Assembly.GetType("ZenithReborn.HeroPrefixCompat");
        remember.GetMethod("Remember",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,[s]);
        var fresh=(SoulItem)new Item(s.Type).ModItem;fresh.ApplyPrefix(PrefixID.Legendary);
        check(fresh.EnvironmentCollection==s.EnvironmentCollection && fresh.EnvironmentBlessings==s.EnvironmentBlessings && fresh.DomainEnvironment==s.DomainEnvironment,"HERO rebuild preserves environment ledger and choices");

        (p,s,ep,n)=Setup();s.EnvironmentCollection=EnvironmentRules.All;s.SetEnvironmentDomain(E.Forest);ep.RefreshEnvironmentStats();
        ep.PostUpdate();for(int i=0;i<210;i++)ep.PostUpdate();
        check(ep.LeafReady && ep.ConsumableDodge(new Player.HurtInfo{Damage=50}) && !ep.LeafReady,"Forest actually matures a leaf and consumes it for one guaranteed dodge");
        check(!ep.ConsumableDodge(new Player.HurtInfo{Damage=50}),"An immature leaf cannot repeatedly ignore incoming damage");
        s.SetEnvironmentDomain(E.Ice);ep.RefreshEnvironmentStats();for(int i=0;i<300;i++)ep.PostUpdate();
        check(ep.IceArmor>0,"Ice mechanism produces a real absorbable armor resource");
        s.SetEnvironmentDomain(E.Underworld);ep.RefreshEnvironmentStats();ep.PostUpdate();int before=p.statLife;
        q=Blade(p,s,0);ep.Hit(q,n,default,5000,true);
        check(p.statLife>before && p.lifeSteal<80,"Underworld damage produces real healing and consumes life-steal budget");
        p.AddBuff(BuffID.MoonLeech,600);before=p.statLife;ep.Hit(q,n,default,5000,false);
        check(p.statLife==before,"Moon Leech blocks environmental life-steal");p.ClearBuff(BuffID.MoonLeech);
        s.SetEnvironmentDomain(E.Jungle);ep.RefreshEnvironmentStats();
        for(int i=0;i<720;i++){if(i%60==0)ep.Hit(q,n,default,1,false);ep.PostUpdate();}
        check(ep.NectarReady,"Twelve seconds of combat produces a ready honey resource");
        ep.OnHurt(new Player.HurtInfo{Damage=40});before=p.statLife;for(int i=0;i<240;i++)ep.PostUpdate();
        check(!ep.NectarReady && p.statLife>before,"Honey actually supplies gradual healing after a hit");

        foreach(var e in new[]{E.Underground,E.Caverns,E.Space,E.Snow,E.Desert,E.UndergroundDesert,E.Ocean,E.UndergroundJungle,E.JungleTemple,E.GlowingMushroom,E.Corruption,E.UndergroundCorruption,E.Crimson,E.UndergroundHallow,E.Dungeon})
        {
            (p,s,ep,n)=Setup();s.EnvironmentCollection=EnvironmentRules.All;s.SetEnvironmentDomain(e);ep.RefreshEnvironmentStats();ep.PostUpdate();
            for(int i=0;i<12;i++){q=Blade(p,s,i%4);ep.Hit(q,n,default,100,true);}
            var mark=n.GetGlobalNPC<EnvironmentTarget>().Find(0,s.SoulId);
            bool passive=e is E.Corruption or E.Crimson;
            check(passive?mark!=null && (mark.Penetration>0 || mark.Bleed>0):Main.projectile.Any(a=>a.active && a.ModProjectile is EnvironmentEffect effect && effect.Environment==e),"Independent environment mechanism executes: "+e);
        }
        (p,s,ep,n)=Setup();s.EnvironmentCollection=EnvironmentRules.All;s.SetEnvironmentDomain(E.UndergroundJungle);ep.RefreshEnvironmentStats();ep.PostUpdate();
        q=Blade(p,s,0);ep.Hit(q,n,default,100,true);int textDamage=0;n.GetGlobalNPC<EnvironmentTarget>().UpdateLifeRegen(n,ref textDamage);
        check(n.lifeRegen<0 && textDamage>0,"Owned poison buds use the engine NPC life-regeneration damage path");
        int children=Main.projectile.Count(a=>a.active && a.ModProjectile is EnvironmentEffect);
        ep.Hit(q,n,default,100,false);ep.Hit(q,n,default,100,false);
        check(Main.projectile.Count(a=>a.active && a.ModProjectile is EnvironmentEffect)==children,"Later frame hits cannot add extra primary proc counts");
        n.life=0;ep.DiscoverNaturalKill(n);check((s.EnvironmentCollection&~EnvironmentRules.All)==0,"Natural discovery cannot insert invalid environment bits");
        p.inventory[0]=new Item();ep.PostUpdateEquips();
        check(ep.Stat("Defense")==0 && !ep.Mechanism(E.Forest),"Changing weapons removes the soul's passives and mechanisms");
        (p,s,ep,n)=Setup();
        int initial=s.EnvironmentCollection;s.Hosts[0].TurnToAir();s.Hosts[10]=new Item(ItemID.AshWoodSword);s.SupportHosts[5]=new Item(ItemID.PearlwoodSword);
        s.RegisterEnvironments();check(s.EnvironmentCollection==initial,"Legacy recovery items cannot manufacture environment collection progress");
        check(!s.SetEnvironmentDomain(E.JungleTemple),"Uncollected environments cannot be selected as an active domain");
        p.ZoneLihzhardTemple=true;p.ZoneRockLayerHeight=true;n.life=0;ep.DiscoverNaturalKill(n);
        check(EnvironmentRules.Has(s.EnvironmentCollection,E.JungleTemple) && !EnvironmentRules.Has(ep.NaturalMask,E.Caverns),"Natural combat collects the temple; a named biome takes precedence over generic cavern depth");
        p.ZoneLihzhardTemple=false;ep.DiscoverNaturalKill(n);
        check(EnvironmentRules.Has(s.EnvironmentCollection,E.Caverns),"Generic caverns can be collected outside named biomes");
        s.SetEnvironmentDomain(E.JungleTemple);p.ZoneLihzhardTemple=false;p.ZoneRockLayerHeight=false;p.ZoneOverworldHeight=true;n.life=0;
        int beforeDiscovery=s.EnvironmentCollection;ep.DiscoverNaturalKill(n);
        check((s.EnvironmentCollection&~beforeDiscovery&EnvironmentRules.Bit(E.JungleTemple))==0,"An artificial domain cannot generate its own natural exploration discoveries");
        s.EnvironmentBlessings=EnvironmentRules.All;s.EnvironmentCollection=EnvironmentRules.Bit(E.Forest);s.DomainEnvironment=(E)255;s.NormalizeEnvironments();
        check(s.EnvironmentBlessings==0 && s.DomainEnvironment==E.None,"Invalid domain and over-cap selections are normalized safely");
        (p,s,ep,n)=Setup();s.EnvironmentCollection=EnvironmentRules.All;s.SetEnvironmentDomain(E.Underground);ep.RefreshEnvironmentStats();ep.PostUpdate();
        for(int i=0;i<6;i++)
        {
            q=Blade(p,s,i%4);q.Center=n.Center;Array.Clear(n.immune);Array.Clear(q.localNPCImmunity);q.Damage();q.Kill();
        }
        var echo=Main.projectile.FirstOrDefault(a=>a.active && a.ModProjectile is EnvironmentEffect effect && effect.Environment==E.Underground);
        check(echo!=null,"Actual engine projectile damage invokes the environment first-hit pipeline");
        if(echo!=null)
        {
            int beforeChild=n.life,beforeCount=Main.projectile.Count(a=>a.active && a.ModProjectile is EnvironmentEffect);
            echo.ModProjectile.AI();echo.Center=n.Center;Array.Clear(n.immune);echo.Damage();
            check(n.life<beforeChild,"Environment child projectile deals actual engine damage");
            check(Main.projectile.Count(a=>a.active && a.ModProjectile is EnvironmentEffect)==beforeCount,"Actual child damage cannot recursively spawn environment attacks");
            int once=n.life;Array.Clear(n.immune);Array.Clear(echo.localNPCImmunity);echo.Damage();
            check(n.life==once,"Burst root immunity remains effective even when ordinary NPC immunity is cleared");
        }
        RunDotDiscoveryEvents(check);
        foreach(var shot in Main.projectile)shot.active=false;foreach(var enemy in Main.npc)enemy.active=false;
    }
}

// 仅供独立隔离世界探针使用；生产修复前不进入常规测试集。
public sealed class EnvironmentDotDeathProbe : ModSystem
{
    private bool ran;
    public override void PostWorldLoad()
    {
        string output=Environment.GetEnvironmentVariable("ZENITH_ENV_DOT_REPORT");
        if(ran || string.IsNullOrWhiteSpace(output))return;
        ran=true;
        try{EnvironmentCombatCheck.RunNaturalDotDeathProbe(output);}
        finally
        {
            if(Main.dedServ && Environment.GetEnvironmentVariable("ZENITH_ENV_DOT_EXIT")=="1")
                Main.OnTickForThirdPartySoftwareOnly+=StopProbe;
        }
    }
    private static void StopProbe()
    {
        Main.OnTickForThirdPartySoftwareOnly-=StopProbe;
        Netplay.SaveOnServerExit=false;Netplay.Disconnect=true;
    }
    public override void Unload()=>Main.OnTickForThirdPartySoftwareOnly-=StopProbe;
}
