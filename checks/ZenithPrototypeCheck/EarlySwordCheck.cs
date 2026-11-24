using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.Utilities;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 四剑候选专项：实际实体剑AI、手蓄飞刃AI与引擎碰撞负责证明派发时机。
internal static class EarlySwordCheck
{
    private delegate int TextOriginal(Rectangle area,Color color,string text,bool dramatic,bool dot);
    private static int HeadlessText(TextOriginal original,Rectangle area,Color color,string text,bool dramatic,bool dot)=>
        Main.dedServ?100:original(area,color,text,dramatic,dot);
    private static void Clear()
    {foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;}
    internal static (Player Player,SoulItem Soul) Setup(params int[] types)
    {
        Clear();Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;
        Main.GameViewMatrix??=new Terraria.Graphics.SpriteViewMatrix(null);
        var player=new Player{whoAmI=0,active=true,position=new Vector2(-1000,-1000),direction=1};
        player.ResetEffects();player.statLifeMax2=player.statLife=400;Main.player[0]=player;
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.Attached=true;soul.Cores=63;soul.Kills=SoulProgress.All;soul.Seals=SoulCurses.All;soul.LegacyReleased=0;
        for(int i=0;i<types.Length;i++)soul.Hosts[i]=new Item(types[i]);
        player.inventory[0]=soul.Item;player.selectedItem=0;soul.RefreshStats();
        Main.screenPosition=Vector2.Zero;Main.mouseX=(int)player.Center.X+300;Main.mouseY=(int)player.Center.Y;
        Main.rand=new UnifiedRandom(20261113);return(player,soul);
    }
    private static NPC Target(Player player,int slot=20,int root=-1)
    {
        var npc=new NPC();npc.SetDefaults(NPCID.Zombie);npc.whoAmI=slot;npc.active=true;npc.realLife=root;
        npc.life=npc.lifeMax=1000000;npc.defense=0;npc.knockBackResist=0;npc.HideStrikeDamage=true;
        npc.width=80;npc.height=120;npc.Center=player.Center+new Vector2(120,0);Main.npc[slot]=npc;return npc;
    }
    internal static Projectile Native(Player player,SoulItem soul,int slot=0)
    {
        var p=Main.projectile[soul.EmitBlade(player,soul.Hosts[slot],slot,soul.Active.Count())];
        p.CritChance=37;p.damage=200;((SoulBlade)p.ModProjectile).SpecialDamage=200;
        ((SoulBlade)p.ModProjectile).AI();return p;
    }
    internal static Projectile Flying(Player player,SoulItem soul,int type)
    {
        var hand=player.GetModPlayer<FlyingBladeHand>();hand.Loaded=soul.Active.Count();hand.AimOverride=player.Center+new Vector2(300,0);
        if(!hand.Launch(soul))throw new Exception("四剑夹具实际Hand.Launch失败");
        var parent=Main.projectile.First(p=>p.active&&p.ModProjectile is FlyingBladeShot&&p.GetGlobalProjectile<SoulSource>().SourceWeapon==type);
        parent.CritChance=37;return parent;
    }
    private static Projectile[] Children(EarlySwordKind kind)=>Main.projectile.Where(p=>p.active&&p.GetGlobalProjectile<EarlySwordPayload>().Kind==kind).ToArray();
    internal static void Hit(Projectile p,NPC npc)
    {
        p.Center=npc.Center;p.localNPCImmunity[npc.whoAmI]=0;npc.immune[p.owner]=0;p.Damage();
    }
    private static void Release(Projectile parent)
    {
        if(parent.ModProjectile is SoulBlade blade)
        {for(int guard=0;blade.MotionPhase<24&&guard<80;guard++)blade.AI();}
        else for(int i=0;i<FlyingBladeShot.LaunchEaseFrames;i++){parent.ModProjectile.AI();parent.position+=parent.velocity;}
    }
    private static void Trigger(Projectile parent,EarlySwordRule rule,Player player)
    {if(rule.Release)Release(parent);else Hit(parent,Target(player));}
    internal static void Run(Action<bool,string> check)
    {
        var oldRand=Main.rand;var oldView=Main.GameViewMatrix;var oldOwner=Main.player[0];
        int oldMode=Main.netMode,oldMy=Main.myPlayer,oldX=Main.mouseX,oldY=Main.mouseY;var oldScreen=Main.screenPosition;
        using var textHook=new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText),[typeof(Rectangle),typeof(Color),typeof(string),typeof(bool),typeof(bool)]),
            typeof(EarlySwordCheck).GetMethod(nameof(HeadlessText),BindingFlags.NonPublic|BindingFlags.Static));
        try
        {
            foreach(var rule in EarlySwordRules.All)
            {
                if(rule.Kind==EarlySwordKind.Candy)continue;
                Own(check,rule,false);if(rule.Kind!=EarlySwordKind.Gladius)Own(check,rule,true);Supports(check,rule);State(check,rule);Disabled(check,rule);
            }
            CactusTargets(check);VolcanoTargets(check);AntlionTeeth(check);GladiusThrust(check);GladiusFlyingSupport(check);KatanaSweep(check);KatanaFlyingSupport(check);
            CandyRecovery(check);ScimitarReturn(check);MuramasaCross(check);LightsBaneAmbush(check);
            PhaseSwordCheck.Run(check);
            FalconBreakerCheck.Run(check);
            SequenceBladeCheck.Run(check);
            ColdSwordCheck.Run(check);
            Terraria.Localization.LanguageManager.Instance.SetLanguage(Terraria.Localization.GameCulture.FromName("zh-Hans"));
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.AntlionSandTooth.DisplayName")=="砂牙", "砂牙中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.EarlyVolcanoFlash.DisplayName")=="火山短闪", "火山短闪中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.EarlyGladiusThrust.DisplayName")=="短锋突刺", "短锋突刺中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.EarlyKatanaSweep.DisplayName")=="掠阵横斩", "武士刀横斩中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.EarlyScimitarReturn.DisplayName")=="牵线回刃", "异域弯刀回刃中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.EarlyMuramasaCross.DisplayName")=="交锋留痕", "村正交锋留痕中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.EarlyLightsBaneAmbush.DisplayName")=="幽影合刃", "魔光剑幽影合刃中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.PhaseSwordCut.DisplayName")=="相位剑光", "相位剑光中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.FalconWingCut.DisplayName")=="回翼追斩", "猎鹰刃中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.BreakerFall.DisplayName")=="镇锋重斩", "毁灭刃中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.CutlassCrosscut.DisplayName")=="跳舷连斩", "短弯刀中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.KeybrandSeal.DisplayName")=="破锁回击", "钥匙剑中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.FrostbrandFork.DisplayName")=="双棱裂锋", "寒霜剑中文弹幕名实际加载");
            check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.IceSickleField.DisplayName")=="驻霜回旋", "冰雪镰刀中文弹幕名实际加载");
        }
        finally
        {Clear();Main.rand=oldRand;Main.GameViewMatrix=oldView;Main.player[0]=oldOwner;Main.netMode=oldMode;Main.myPlayer=oldMy;Main.mouseX=oldX;Main.mouseY=oldY;Main.screenPosition=oldScreen;}
    }
    private static void Own(Action<bool,string> check,EarlySwordRule rule,bool flying)
    {
        int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,rule.Type]:[rule.Type];
        var (player,soul)=Setup(hosts);var parent=flying?Flying(player,soul,rule.Type):Native(player,soul);
        string label=rule.Kind+(flying?"飞刃":"实体剑");
        check(Children(rule.Kind).Length==0,"释放节点或首次碰撞前没有衍生："+label);
        if(rule.Release)
        {
            if(flying)
            {for(int i=0;i<5;i++){parent.ModProjectile.AI();parent.position+=parent.velocity;}check(Children(rule.Kind).Length==0,"五帧内飞刃尚未释放："+label);parent.ModProjectile.AI();}
            else
            {
                var blade=(SoulBlade)parent.ModProjectile;bool beforeRelease=true;
                while(blade.MotionPhase<24)
                {float before=blade.MotionPhase;blade.AI();if(blade.MotionPhase<24)beforeRelease&=Children(rule.Kind).Length==0;if(blade.MotionPhase<=before)throw new Exception("实体剑阶段未前进");}
                check(beforeRelease,"实体剑阶段24之前未释放："+label);
            }
        }
        else {var npc=Target(player);int hp=npc.life;Hit(parent,npc);check(npc.life<hp,"实际主攻Damage命中产生首击："+label);}
        var shots=Children(rule.Kind);check(shots.Length==rule.OwnCount,"实际入口生成自身规定数量："+label);
        int expected=Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*rule.OwnPower));
        check(shots.All(p=>p.damage==expected&&p.CritChance==37&&p.DamageType==DamageClass.Melee),"伤害快照、暴击和近战类别正确："+label);
        var source=parent.GetGlobalProjectile<SoulSource>();
        check(source.HostSlot==(flying?4:0)&&source.PrimaryOrdinal==(flying?4:0),"父体真实槽位没有按发射节点改写："+label);
        check(shots.All(p=>{var s=p.GetGlobalProjectile<SoulSource>();return s.SoulId==soul.SoulId&&s.SourceWeapon==rule.Type&&s.HostSlot==source.HostSlot&&s.PrimaryOrdinal==source.PrimaryOrdinal&&!SoulPrimaryCombat.IsPrimary(p);}),"衍生继承真实主槽且不成为新主攻："+label);
        check(shots.All(p=>p.usesLocalNPCImmunity&&p.localNPCHitCooldown==-1&&!p.usesIDStaticNPCImmunity&&p.timeLeft<=rule.Life),"衍生局部免疫和寿命受规则约束："+label);
        if(rule.Kind==EarlySwordKind.Ice)check(shots.All(p=>p.type==ProjectileID.IceBolt&&Math.Abs(p.velocity.Length()-new Item(ItemID.IceBlade).shootSpeed)<.001f),"实际冰箭使用原版类型与武器速度："+label);
        if(rule.Kind==EarlySwordKind.Grass)check(shots.All(p=>p.type==ProjectileID.BladeOfGrass&&Math.Abs(p.ai[0])==EarlySwordRules.GrassCurve&&p.ai[1]==EarlySwordRules.GrassAiLength&&Math.Abs(p.velocity.Length()-EarlySwordRules.GrassSpeed)<.001f),"实际草叶使用原版类型及弯曲AI参数："+label);
        if(rule.Kind==EarlySwordKind.Cactus)check(shots.All(p=>p.ModProjectile is EarlyCactusNeedle&&p.tileCollide&&Math.Abs(p.velocity.Length()-EarlySwordRules.NeedleSpeed)<.001f),"棘刺使用短距直线实体："+label);
        if(rule.Kind==EarlySwordKind.Volcano)check(shots.All(p=>p.type==ProjectileID.Volcano&&p.ai[0]==0&&p.ai[1]==EarlySwordRules.VolcanoAiScale),"火山使用原版爆裂与尺度AI："+label);
        if(rule.Kind==EarlySwordKind.Gladius)check(shots.All(p=>p.ModProjectile is EarlyGladiusThrust&&Math.Abs(p.velocity.Length()-EarlySwordRules.GladiusSpeed)<.001f&&p.penetrate==1),"罗马短剑按规定速度释放单目标突刺："+label);
        RoundTrip(check,shots[0],rule,player);
        // 清掉提供者冷却，隔离验证同一主攻自身的一次预算，避免仅由共享冷却掩盖重复派发。
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
        if(rule.Release)for(int i=0;i<8;i++)parent.ModProjectile.AI();
        else {foreach(var n in Main.npc)n.active=false;Hit(parent,Target(player,21));}
        check(Children(rule.Kind).Length==shots.Length,"同一弹体后续AI或新主体命中不重复派发："+label);
    }
    private static void Supports(Action<bool,string> check,EarlySwordRule rule)
    {
        var (player,soul)=Setup(ItemID.WoodenSword);soul.SupportHosts[0]=new Item(rule.Type);soul.RefreshStats();
        check(soul.TraitSupports.Any(i=>i.type==rule.Type),"提供武器确为已生效支援："+rule.Kind);
        var parent=Native(player,soul);Trigger(parent,rule,player);var children=Children(rule.Kind);
        check(children.Length==rule.SupportCount&&children.All(p=>p.damage==Math.Max(1,(int)(200*rule.SupportPower))),"支援按较低份额和规定数量生成："+rule.Kind);
        check(children.All(p=>p.GetGlobalProjectile<SoulSource>().SourceWeapon==ItemID.WoodenSword&&p.GetGlobalProjectile<SoulSource>().HostSlot==0),"支援射弹来源保留实际发射主剑而非提供者："+rule.Kind);
        foreach(var n in Main.npc)n.active=false;
        Trigger(Native(player,soul),rule,player);check(Children(rule.Kind).Length==children.Length,"同魂同提供者的不同主攻共享冷却："+rule.Kind);
        soul.Hosts[1]=soul.SupportHosts[0];soul.SupportHosts[0]=new Item();soul.RefreshStats();
        foreach(var n in Main.npc)n.active=false;
        Trigger(Native(player,soul,1),rule,player);check(Children(rule.Kind).Length==children.Length,"支援转为主槽不能绕过已生效90帧提供者门："+rule.Kind);
        (player,soul)=Setup(ItemID.BluePhaseblade);soul.SupportHosts[4]=new Item(rule.Type);soul.RefreshStats();
        check(!soul.TraitSupports.Any(i=>i.type==rule.Type),"暂停支援仍在存储但没有进入有效支援："+rule.Kind);
        Trigger(Native(player,soul),rule,player);check(Children(rule.Kind).Length==0,"暂停支援不提供四剑能力："+rule.Kind);
    }
    private static void State(Action<bool,string> check,EarlySwordRule rule)
    {
        var (player,soul)=Setup(rule.Type);var state=player.GetModPlayer<SoulWeaponProcState>();ulong start=Main.GameUpdateCount+1000;
        var support=new EarlySwordProvider(rule,true);var own=new EarlySwordProvider(rule,false);
        ulong supportFrames=(ulong)support.Cooldown;
        check(support.Cooldown==(rule.Kind==EarlySwordKind.Antlion?120:90)&&support.Power<own.Power,"支援冷却与伤害份额符合该武器规则："+rule.Kind);
        check(state.Ready(soul,support.Rule.Type,support.Cooldown,start),"支援冷却首次可用："+rule.Kind);
        check(!state.Ready(soul,support.Rule.Type,support.Cooldown,start+supportFrames-1),"支援冷却结束前不可再次提供："+rule.Kind);
        check(state.Ready(soul,support.Rule.Type,support.Cooldown,start+supportFrames),"支援冷却精确边界允许再次提供："+rule.Kind);
        check(!state.Ready(soul,own.Rule.Type,own.Cooldown,start+supportFrames),"同提供者的主槽和支援共用键："+rule.Kind);
        player.inventory[1]=new Item(ItemID.IronBroadsword);player.selectedItem=1;state.PostUpdate();player.selectedItem=0;
        check(!state.Ready(soul,own.Rule.Type,own.Cooldown,start+supportFrames+1),"短暂换持物不会清掉原魂未过期门："+rule.Kind);
        var other=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        check(state.Ready(other,own.Rule.Type,own.Cooldown,start+supportFrames+1),"另一真实魂身份不借用前魂冷却："+rule.Kind);
        state.OnEnterWorld();check(state.Ready(soul,own.Rule.Type,own.Cooldown,start)&&!state.Ready(soul,own.Rule.Type,own.Cooldown,start+(ulong)own.Cooldown-1)&&state.Ready(soul,own.Rule.Type,own.Cooldown,start+(ulong)own.Cooldown),"自身冷却也严格遵守规则边界："+rule.Kind);
    }
    private static void Disabled(Action<bool,string> check,EarlySwordRule rule)
    {
        foreach(bool flying in new[]{false,true})
        {
            if(flying&&rule.Kind==EarlySwordKind.Gladius)continue;
            int[] hosts=flying?[ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,rule.Type]:[rule.Type];
            var (player,soul)=Setup(hosts);var p=flying?Flying(player,soul,rule.Type):Native(player,soul);
            if(p.ModProjectile is SoulBlade native)native.ThinbladeDisabled=true;
            else
            {
                var shot=(FlyingBladeShot)p.ModProjectile;using var data=new MemoryStream();shot.SendExtraAI(new BinaryWriter(data));var bytes=FlyingBirthCheck.ReplaceBirth(data.ToArray(),new(shot.Birth.Offset,true));
                using var incoming=new MemoryStream(bytes);shot.ReceiveExtraAI(new BinaryReader(incoming));
            }
            Trigger(p,rule,player);check(Children(rule.Kind).Length==0,"实际AI/碰撞路径中的残缺父体不触发四剑："+rule.Kind+(flying?"飞刃":"实体剑"));
        }
    }
    private static void GladiusThrust(Action<bool,string> check)
    {
        foreach(int distance in new[]{-600,-300,-120,120,300,600})
        {
            var (player,soul)=Setup(ItemID.Gladius);player.position=new Vector2(1000,1000);var parent=Native(player,soul);
            var target=Target(player);target.width=12;target.height=24;target.Center=player.Center+new Vector2(distance,0);
            // 人工将主剑放到目标处并调用引擎伤害，验证命中后的短锋；不代表验证了主剑完整飞行轨迹。
            Hit(parent,target);var shots=Children(EarlySwordKind.Gladius);
            check(shots.Length==1&&shots[0].ModProjectile is EarlyGladiusThrust&&shots[0].timeLeft<=14&&shots[0].penetrate==1,
                "实际命中生成一把限时单穿短锋，距离"+distance);
            if(shots.Length!=1)continue;
            var thrust=shots[0];Vector2 origin=thrust.Center;
            Vector2 direction=(target.Center-player.Center).SafeNormalize(Vector2.UnitX*player.direction);
            check(Vector2.Distance(origin,target.Center-direction*EarlySwordRules.GladiusOffset)<.1f&&
                Vector2.Distance(thrust.velocity,direction*EarlySwordRules.GladiusSpeed)<.01f,
                "短锋从目标前方按攻击方向出生，距离"+distance);
            int before=target.life;bool hit=false;
            for(int i=0;i<EarlySwordRules.For(EarlySwordKind.Gladius).Life&&thrust.active&&thrust.penetrate>0;i++)
            {
                thrust.ModProjectile.AI();thrust.position+=thrust.velocity;target.immune[thrust.owner]=0;
                thrust.Damage();if(target.life<before)hit=true;
            }
            check(hit&&thrust.penetrate==0,"短锋不传送并经实际碰撞伤害目标，距离"+distance);
            int after=target.life;thrust.Damage();check(target.life==after,"短锋同次攻击不可重复伤害，距离"+distance);
            thrust.Update(thrust.whoAmI);check(!thrust.active,"耗尽穿透的短锋退出，距离"+distance);
        }
        var (traveler,sword)=Setup(ItemID.Gladius);traveler.position=new Vector2(1000,1000);var primary=Native(traveler,sword);
        var dummy=Target(traveler);Hit(primary,dummy);dummy.active=false;
        var path=Children(EarlySwordKind.Gladius);
        if(path.Length==1)
        {
            var p=path[0];Vector2 origin=p.Center,axis=p.velocity.SafeNormalize(Vector2.UnitX);float maximum=0;bool reversed=false;
            for(int i=0;i<EarlySwordRules.For(EarlySwordKind.Gladius).Life;i++)
            {
                p.ModProjectile.AI();p.position+=p.velocity;
                maximum=Math.Max(maximum,Vector2.Dot(p.Center-origin,axis));
                reversed|=Vector2.Dot(p.velocity,axis)<0;
            }
            check(maximum>40&&maximum<=EarlySwordRules.For(EarlySwordKind.Gladius).Range&&reversed&&Vector2.Distance(p.Center,origin)<.1f,
                "短锋先刺出再收势，行程不超过规则范围且回到起点");
        }
        else check(false,"短锋行程测试需实际生成短锋");
    }
    private static void GladiusFlyingSupport(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WoodenSword);
        soul.SupportHosts[0]=new Item(ItemID.Gladius);soul.RefreshStats();
        check(soul.TraitSupports.Any(i=>i.type==ItemID.Gladius),"罗马短剑确为有效支援");
        var parent=Flying(player,soul,ItemID.BluePhaseblade);var rule=EarlySwordRules.For(EarlySwordKind.Gladius);
        check(Children(rule.Kind).Length==0,"飞刃命中前没有罗马突刺");
        var target=Target(player);Hit(parent,target);var shots=Children(rule.Kind);var source=parent.GetGlobalProjectile<SoulSource>();
        check(shots.Length==rule.SupportCount&&shots.All(p=>p.ModProjectile is EarlyGladiusThrust&&
            p.damage==Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*rule.SupportPower))&&p.CritChance==parent.CritChance),
            "飞刃实际命中按支援份额生成突刺并继承伤害与暴击");
        check(shots.All(p=>{var s=p.GetGlobalProjectile<SoulSource>();return s.SoulId==soul.SoulId&&s.SourceWeapon==ItemID.BluePhaseblade&&
            s.HostSlot==source.HostSlot&&s.PrimaryOrdinal==source.PrimaryOrdinal&&!SoulPrimaryCombat.IsPrimary(p);}),
            "飞刃支援突刺保留实际主槽来源且不成为主攻");
        if(shots.Length>0)RoundTrip(check,shots[0],rule,player);
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
        foreach(var n in Main.npc)n.active=false;Hit(parent,Target(player,21));
        check(Children(rule.Kind).Length==shots.Length,"飞刃同一实例后续命中不重复释放罗马突刺");
        (player,soul)=Setup(ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WoodenSword);
        soul.SupportHosts[0]=new Item(ItemID.Gladius);soul.RefreshStats();
        parent=Flying(player,soul,ItemID.BluePhaseblade);var disabled=(FlyingBladeShot)parent.ModProjectile;
        using var data=new MemoryStream();disabled.SendExtraAI(new BinaryWriter(data));
        var bytes=FlyingBirthCheck.ReplaceBirth(data.ToArray(),new(disabled.Birth.Offset,true));
        using var incoming=new MemoryStream(bytes);disabled.ReceiveExtraAI(new BinaryReader(incoming));
        Hit(parent,Target(player));check(Children(rule.Kind).Length==0,"残缺飞刃不释放罗马支援突刺");
    }
    internal static void RoundTrip(Action<bool,string> check,Projectile p,EarlySwordRule rule,Player player)
    {
        var copy=new Projectile();copy.SetDefaults(p.type);copy.owner=p.owner;copy.CritChance=0;
        using var bytes=new MemoryStream();var payload=p.GetGlobalProjectile<EarlySwordPayload>();payload.SendExtraAI(p,null,new BinaryWriter(bytes));bytes.Position=0;
        var received=copy.GetGlobalProjectile<EarlySwordPayload>();received.ReceiveExtraAI(copy,null,new BinaryReader(bytes));
        check(bytes.Position==bytes.Length&&received.Kind==rule.Kind&&copy.CritChance==p.CritChance,"Payload种类/暴击精确往返："+rule.Kind);
        check(copy.DamageType==DamageClass.Melee&&copy.usesLocalNPCImmunity&&copy.localNPCHitCooldown==-1&&!copy.usesIDStaticNPCImmunity,"Payload接收端恢复近战与独立免疫："+rule.Kind);
        if(rule.Kind is EarlySwordKind.MeteorPhase or EarlySwordKind.CrystalPhase)
            check(copy.timeLeft==rule.Life,"接收端按真实档位取得剑光寿命："+rule.Kind);
        if(rule.Kind is EarlySwordKind.Cactus or EarlySwordKind.Katana or EarlySwordKind.Scimitar or EarlySwordKind.MeteorPhase or EarlySwordKind.Falcon)
        {var original=Main.npc[20];check(received.CanHitNPC(copy,original)==false,"原主目标主体排除随ExtraAI往返");}
    }
    private static void KatanaSweep(Action<bool,string> check)
    {
        // Tilemap 的底层数据是全局数组，短时更换地图对象也会重建后续检查使用的数组。
        const int wallX=73,wallY=60,wallHeight=4;
        var wall=Enumerable.Range(wallY,wallHeight).Select(y=>Main.tile[wallX,y]).ToArray();
        var previous=wall.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool oldStone=Main.tileSolid[TileID.Stone];
        try
        {
            Main.tileSolid[TileID.Stone]=true;
            var (player,soul)=Setup(ItemID.Katana);
            player.Center=new Vector2(1000,1024);
            var parent=Native(player,soul);
            var original=Target(player);
            original.Center=new Vector2(1120,1024);
            Hit(parent,original);
            var sweep=Children(EarlySwordKind.Katana).Single();
            var origin=sweep.Center;
            NPC At(int slot,float x,float y,int root=-1)
            {
                var npc=Target(player,slot,root);
                npc.width=npc.height=8;
                npc.Center=origin+new Vector2(x,y);
                return npc;
            }
            var formerSegment=At(21,24,-48,original.whoAmI);
            var behindWall=At(22,64,-32);
            var first=At(23,32,-54);
            var repeatedRoot=At(24,39,-40,first.whoAmI);
            var second=At(25,42,20);
            var overBudget=At(26,38,52);
            var behind=At(27,-42,0);
            foreach(var originalTile in wall)
            {
                var tile=originalTile;tile.HasTile=true;tile.TileType=TileID.Stone;
            }
            int originalLife=original.life;
            for(int i=0;i<EarlySwordRules.For(EarlySwordKind.Katana).Life;i++)
            {
                sweep.ModProjectile.AI();
                sweep.Damage();
            }
            check(first.life<first.lifeMax&&second.life<second.lifeMax,
                $"横斩按角度推进，实际伤到斩线两侧两个敌人：首侧{first.life}、次侧{second.life}、墙后{behindWall.life}、第三主体{overBudget.life}，起点{origin}，方向{sweep.ai[0]}");
            check(original.life==originalLife&&formerSegment.life==formerSegment.lifeMax,"首击原目标及同根节段不吃横斩");
            check(repeatedRoot.life==repeatedRoot.lifeMax&&overBudget.life==overBudget.lifeMax,"同根节段不重复受伤，第三个新主体超出预算");
            check(behindWall.life==behindWall.lifeMax&&behind.life==behind.lifeMax,"横斩受实心墙阻挡，后方不受伤");
        }
        finally
        {
            for(int i=0;i<wall.Length;i++)
            {
                var tile=wall[i];tile.HasTile=previous[i].HasTile;tile.TileType=previous[i].TileType;
            }
            Main.tileSolid[TileID.Stone]=oldStone;
        }
    }
    private static void KatanaFlyingSupport(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WoodenSword);
        soul.SupportHosts[0]=new Item(ItemID.Katana);
        soul.RefreshStats();
        var parent=Flying(player,soul,ItemID.BluePhaseblade);
        Hit(parent,Target(player));
        var sweep=Children(EarlySwordKind.Katana).SingleOrDefault();
        var source=sweep?.GetGlobalProjectile<SoulSource>();
        var rule=EarlySwordRules.For(EarlySwordKind.Katana);
        check(sweep!=null&&sweep.damage==Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*rule.SupportPower)),
            "武士刀支援由实际飞刃命中派发，使用支援份额");
        check(source!=null&&source.SoulId==soul.SoulId&&source.SourceWeapon==ItemID.BluePhaseblade&&source.HostSlot==0&&source.PrimaryOrdinal==0,
            "飞刃支援横斩沿用真实主攻武器、槽位和剑魂");
    }

    private static void MuramasaCross(Action<bool,string> check)
    {
        var wall=Enumerable.Range(60,8).Select(y=>Main.tile[72,y]).ToArray();
        var previous=wall.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool oldStone=Main.tileSolid[TileID.Stone];
        try
        {
            var (player,soul)=Setup(ItemID.Muramasa);
            player.Center=new Vector2(1000,1024);
            var parent=Native(player,soul);
            var origin=new Vector2(1120,1024);
            NPC At(int slot,int x,int y,int root=-1)
            {
                var npc=Target(player,slot,root);
                npc.width=npc.height=8;npc.Center=origin+new Vector2(x,y);
                return npc;
            }
            var original=At(20,0,0);
            Hit(parent,original);
            var cross=Children(EarlySwordKind.Muramasa).Single();
            check(cross.ModProjectile is EarlyMuramasaCross && cross.Center==origin && cross.velocity==Vector2.Zero,
                "交锋留痕锁定真实首击落点");
            var sameRoot=At(21,-20,20,20);
            var throughWall=At(22,38,-38);
            var second=At(23,-20,-20);
            var third=At(24,-35,-35);
            Main.tileSolid[TileID.Stone]=true;
            foreach(var segment in wall){var tile=segment;tile.HasTile=true;tile.TileType=TileID.Stone;}

            int originalLife=original.life;
            void AtFrame(int age){cross.ai[1]=age;cross.Damage();}
            AtFrame(EarlySwordRules.MuramasaFirstCut-1);
            check(original.life==originalLife && second.life==second.lifeMax,"交锋留痕预兆阶段无伤害");
            AtFrame(EarlySwordRules.MuramasaFirstCut);
            check(original.life<originalLife && second.life==second.lifeMax,"第一道斩线实际命中首击敌人，第二道尚未生效");
            check(sameRoot.life==sameRoot.lifeMax && throughWall.life==throughWall.lifeMax,"同根节段不重复计算，实心墙挡住斩线");
            originalLife=original.life;
            AtFrame(EarlySwordRules.MuramasaSecondCut-1);
            check(second.life==second.lifeMax,"斩线间的停顿无伤害");
            AtFrame(EarlySwordRules.MuramasaSecondCut);
            check(second.life<second.lifeMax && original.life==originalLife && third.life==third.lifeMax,
                $"第二道伤及不同主体，两道共用两个敌人的一次预算：首敌损失{originalLife-original.life}，次敌损失{second.lifeMax-second.life}，第三主体损失{third.lifeMax-third.life}，次敌几何{cross.ModProjectile.Colliding(cross.Hitbox,second.Hitbox)}");
            check(cross.ModProjectile.CanDamage()==true,"第二道斩线在有效帧可伤敌");
            cross.ai[1]=EarlySwordRules.MuramasaSecondCut+EarlySwordRules.MuramasaCutFrames;
            check(cross.ModProjectile.CanDamage()==false,"余光退场只绘制不伤敌");
        }
        finally
        {
            for(int i=0;i<wall.Length;i++){var tile=wall[i];tile.HasTile=previous[i].HasTile;tile.TileType=previous[i].TileType;}
            Main.tileSolid[TileID.Stone]=oldStone;
        }

        var (supportPlayer,supportSoul)=Setup(ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WoodenSword);
        supportSoul.SupportHosts[0]=new Item(ItemID.Muramasa);supportSoul.RefreshStats();
        var main=Flying(supportPlayer,supportSoul,ItemID.BluePhaseblade);Hit(main,Target(supportPlayer));
        var child=Children(EarlySwordKind.Muramasa).SingleOrDefault();
        var source=child?.GetGlobalProjectile<SoulSource>();
        var rule=EarlySwordRules.For(EarlySwordKind.Muramasa);
        check(child!=null&&child.damage==Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(main)*rule.SupportPower))&&
            source.SoulId==supportSoul.SoulId&&source.SourceWeapon==ItemID.BluePhaseblade&&source.HostSlot==0,
            "有效支援的交叉斩沿用飞刃实际主槽及支援伤害份额");
    }

    private static void LightsBaneAmbush(Action<bool,string> check)
    {
        var wall=Enumerable.Range(66,8).Select(x=>Main.tile[x,66]).ToArray();
        var previous=wall.Select(tile=>(tile.HasTile,tile.TileType)).ToArray();
        bool oldStone=Main.tileSolid[TileID.Stone];
        try
        {
            var (player,soul)=Setup(ItemID.LightsBane);
            player.Center=new Vector2(1000,1024);
            var origin=new Vector2(1120,1024);
            NPC At(int slot,int y,int root=-1)
            {
                var npc=Target(player,slot,root);
                npc.width=npc.height=8;npc.Center=origin+new Vector2(0,y);
                return npc;
            }
            var primary=At(20,0);
            Hit(Native(player,soul),primary);
            var ambush=Children(EarlySwordKind.LightsBane).Single();
            check(ambush.ModProjectile is EarlyLightsBaneAmbush && ambush.Center==origin && soul.Active.Count()==1 && soul.HostedWood.Count==0,
                "魔光剑单独寄宿也在真实首击落点生成幽影合刃");
            var openSide=At(21,-53);
            var blockedSide=At(22,53);
            var segment=At(23,-51,21);
            const int first=EarlySwordRules.LightsBaneWindup;
            const int last=first+EarlySwordRules.LightsBaneCloseFrames-1;
            ambush.ai[1]=first-1;ambush.Damage();
            check(openSide.life==openSide.lifeMax && blockedSide.life==blockedSide.lifeMax,"幽刃预兆碰到敌人也不造成伤害");
            ambush.ai[1]=first;
            check(ambush.ModProjectile.Colliding(ambush.Hitbox,openSide.Hitbox)==true &&
                ambush.ModProjectile.Colliding(ambush.Hitbox,blockedSide.Hitbox)==true &&
                ambush.ModProjectile.Colliding(ambush.Hitbox,primary.Hitbox)==false,
                $"两侧先有效，中心尚未合拢：开阔侧{ambush.ModProjectile.Colliding(ambush.Hitbox,openSide.Hitbox)}，另一侧{ambush.ModProjectile.Colliding(ambush.Hitbox,blockedSide.Hitbox)}，中心{ambush.ModProjectile.Colliding(ambush.Hitbox,primary.Hitbox)}");
            ambush.ai[1]=last;
            check(ambush.ModProjectile.Colliding(ambush.Hitbox,primary.Hitbox)==true,"末端扫掠覆盖原首击点");

            Main.tileSolid[TileID.Stone]=true;
            foreach(var original in wall){var tile=original;tile.HasTile=true;tile.TileType=TileID.Stone;}
            int primaryLife=primary.life;
            for(int age=first;age<=last;age++){ambush.ai[1]=age;ambush.Damage();}
            check(openSide.life<openSide.lifeMax && blockedSide.life==blockedSide.lifeMax,"墙阻隔一侧而另一侧实际命中");
            check(segment.life==segment.lifeMax && primary.life==primaryLife,"两道共用一个主体预算，分节和原首击目标均不额外结算");
            ambush.ai[1]=last+1;
            check(ambush.ModProjectile.CanDamage()==false,"幽刃合拢后的余光只绘制");
        }
        finally
        {
            for(int i=0;i<wall.Length;i++){var tile=wall[i];tile.HasTile=previous[i].HasTile;tile.TileType=previous[i].TileType;}
            Main.tileSolid[TileID.Stone]=oldStone;
        }
        var (supportPlayer,supportSoul)=Setup(ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WoodenSword);
        supportSoul.SupportHosts[0]=new Item(ItemID.LightsBane);supportSoul.RefreshStats();
        var parent=Flying(supportPlayer,supportSoul,ItemID.BluePhaseblade);Hit(parent,Target(supportPlayer));
        var child=Children(EarlySwordKind.LightsBane).SingleOrDefault();
        var source=child?.GetGlobalProjectile<SoulSource>();
        check(child!=null && child.damage==Math.Max(1,(int)(SoulPrimaryCombat.SpecialDamage(parent)*EarlySwordRules.For(EarlySwordKind.LightsBane).SupportPower)) &&
            source.SoulId==supportSoul.SoulId && source.SourceWeapon==ItemID.BluePhaseblade && source.HostSlot==0,
            "魔光剑有效支援生成合刃且使用实际飞刃主槽和伤害");
    }
    private static void CandyRecovery(Action<bool,string> check)
    {
        var rule=EarlySwordRules.For(EarlySwordKind.Candy);
        var (player,soul)=Setup(ItemID.CandyCaneSword);
        Hit(Native(player,soul),Target(player));
        player.statLife=399;
        var statue=Target(player);statue.SpawnedFromStatue=true;
        Hit(Native(player,soul),statue);
        check(player.statLife==399,"糖棒剑面对雕像刷出的敌人不治疗");
        player.AddBuff(BuffID.MoonLeech,60);
        Hit(Native(player,soul),Target(player));
        check(player.statLife==399,"糖棒剑尊重禁疗");
        player.ClearBuff(BuffID.MoonLeech);
        var parent=Native(player,soul);
        Hit(parent,Target(player));
        check(player.statLife==400,"满血、雕像及禁疗未消耗冷却，治疗不超过缺失生命");
        player.statLife=350;
        Hit(Native(player,soul),Target(player));
        check(player.statLife==350,"换一把同魂主攻也无法绕过回甘冷却");
        player.GetModPlayer<SoulWeaponProcState>().OnEnterWorld();
        Hit(parent,Target(player,21));
        check(player.statLife==350,"清空冷却后已触发的主攻也不能再次治疗");
        Hit(Native(player,soul),Target(player));
        check(player.statLife==350+rule.OwnHeal,"实体剑首次命中得到完整自身回复");

        (player,soul)=Setup(ItemID.BluePhaseblade,ItemID.RedPhaseblade,ItemID.GreenPhaseblade,ItemID.PurplePhaseblade,ItemID.WoodenSword);
        soul.SupportHosts[0]=new Item(ItemID.CandyCaneSword);soul.RefreshStats();
        player.statLife=350;
        Hit(Flying(player,soul,ItemID.BluePhaseblade),Target(player));
        check(player.statLife==350+rule.SupportHeal,"有效糖棒支援在合法飞刃的首次命中回复生命");
        (player,soul)=Setup(ItemID.BluePhaseblade);
        soul.SupportHosts[4]=new Item(ItemID.CandyCaneSword);soul.RefreshStats();
        player.statLife=350;
        Hit(Native(player,soul),Target(player));
        check(player.statLife==350,"停用支援位不提供回甘");
    }

    private static void ScimitarReturn(Action<bool,string> check)
    {
        bool oldMenu=Main.gameMenu;
        bool oldSolid=Main.tileSolid[TileID.Stone];
        var wall=Enumerable.Range(61,7).Select(y=>Main.tile[71,y]).ToArray();
        var oldWall=wall.Select(t=>(t.HasTile,t.TileType)).ToArray();
        try
        {
            Main.gameMenu=false;
            var rule=EarlySwordRules.For(EarlySwordKind.Scimitar);
            foreach(bool blocked in new[]{false,true})
            {
                var (player,soul)=Setup(ItemID.DyeTradersScimitar);
                player.Center=new Vector2(1000,1024);
                NPC At(int slot,float x,int root=-1)
                {
                    var npc=Target(player,slot,root);
                    npc.width=npc.height=10;npc.Center=new Vector2(x,1024);
                    return npc;
                }
                var original=At(20,1230);
                Hit(Native(player,soul),original);
                var returning=Children(rule.Kind).Single();
                check(returning.Center==original.Center&&returning.velocity.X<0&&returning.ai[0]==rule.Range,
                    "回刃锁定朝玩家的出生方向和限程");
                var formerSegment=At(21,1208,original.whoAmI);
                var first=At(22,1191);
                var repeated=At(23,1169,first.whoAmI);
                var second=At(24,1096);
                var third=At(25,1065);
                if(blocked)
                {
                    Main.tileSolid[TileID.Stone]=true;
                    foreach(var originTile in wall)
                    {var tile=originTile;tile.HasTile=true;tile.TileType=TileID.Stone;}
                }
                player.Center+=new Vector2(100,120);
                int before=original.life;
                for(int i=0;i<=rule.Life&&returning.active;i++)returning.Update(returning.whoAmI);
                check(first.life<first.lifeMax&&(second.life<second.lifeMax)==!blocked,
                    $"回刃真实飞行和伤害结算遵守墙体阻挡：墙体{blocked}、近侧{first.life}、远侧{second.life}");
                check(original.life==before&&formerSegment.life==formerSegment.lifeMax&&repeated.life==repeated.lifeMax&&third.life==third.lifeMax,
                    "回刃排除原主体、不会重复命中同根，也不超过两主体预算");
                check(!returning.active&&(blocked?returning.Center.X>1100:Math.Abs(returning.Center.X-(1230-rule.Range))<.1f),
                    $"回刃到达射程或碰墙后退场：墙体{blocked}、终点{returning.Center}");
            }
            var (nearPlayer,nearSoul)=Setup(ItemID.DyeTradersScimitar);
            nearPlayer.Center=new Vector2(1000,1024);
            var near=Target(nearPlayer);near.Center=nearPlayer.Center+new Vector2(35,0);
            Hit(Native(nearPlayer,nearSoul),near);
            var shortReturn=Children(rule.Kind).Single();
            for(int i=0;i<=rule.Life&&shortReturn.active;i++)shortReturn.Update(shortReturn.whoAmI);
            check(!shortReturn.active&&Vector2.Distance(shortReturn.Center,nearPlayer.Center)<.1f,
                "近处回刃按不足一步的剩余距离减速，停在玩家出手位置");
        }
        finally
        {
            for(int i=0;i<wall.Length;i++)
            {var tile=wall[i];tile.HasTile=oldWall[i].HasTile;tile.TileType=oldWall[i].TileType;}
            Main.gameMenu=oldMenu;Main.tileSolid[TileID.Stone]=oldSolid;
        }
    }
    private static void AntlionTeeth(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.AntlionClaw);player.position=new Vector2(1000,1000);var parent=Native(player,soul);
        var target=Target(player);Hit(parent,target);
        var shots=Children(EarlySwordKind.Antlion);
        check(shots.Length==3&&shots.All(p=>p.ModProjectile is AntlionSandTooth&&
            Vector2.Distance(p.Center,player.Center)<.1f&&Math.Abs(p.velocity.Length()-EarlySwordRules.AntlionSpeed)<.001f),
            "颌骨剑三枚砂牙从玩家位置以统一速度扇形发出");
        check(shots[0].velocity.Y<shots[1].velocity.Y&&shots[1].velocity.Y<shots[2].velocity.Y,
            "三枚砂牙按不同角度排列");
        var tooth=shots[1];float beforeY=tooth.velocity.Y;tooth.ModProjectile.AI();
        check(Math.Abs(tooth.velocity.Y-beforeY-EarlySwordRules.AntlionGravity)<.0001f&&tooth.tileCollide&&tooth.penetrate==1,
            "砂牙每帧下坠，碰地或命中后退出");
        int life=target.life;Hit(tooth,target);
        check(target.life<life&&tooth.penetrate==0,"砂牙对原主目标实际造成伤害并耗尽一次穿透");
        int after=target.life;Hit(tooth,target);
        check(target.life==after,"同一砂牙不会对已命中的主体再次造成伤害");
        tooth.Update(tooth.whoAmI);
        check(!tooth.active,"耗尽穿透的砂牙在真实弹体更新后退出");
    }
    private static void CactusTargets(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.CactusSword);var parent=Native(player,soul);var original=Target(player);Hit(parent,original);
        var needle=Children(EarlySwordKind.Cactus)[0];int life=original.life;Hit(needle,original);
        check(original.life==life&&needle.active,"棘刺实际Damage跳过原主目标且未花掉单穿透");
        foreach(var n in Main.npc)n.active=false;original.active=true;original.Center+=new Vector2(1000,0);
        var segment=Target(player,21,20);int rootLife=original.life,segmentLife=segment.life;Hit(needle,segment);
        check(original.life==rootLife&&segment.life==segmentLife&&needle.active,"棘刺实际Damage也排除原主目标的蠕虫段");
        segment.active=false;original.active=false;var next=Target(player,22);life=next.life;Hit(needle,next);
        check(next.life<life,"跳过原主体后另一个敌人实际扣血");
        check(!needle.active||needle.penetrate==0,"棘刺合法命中遵守单次穿透");
    }
    private static void VolcanoTargets(Action<bool,string> check)
    {
        var (player,soul)=Setup(ItemID.FieryGreatsword);var parent=Native(player,soul);Hit(parent,Target(player));
        var flash=Main.projectile.Single(p=>p.active&&p.ModProjectile is EarlyVolcanoFlash);
        var flashSource=flash.GetGlobalProjectile<SoulSource>();var parentSource=parent.GetGlobalProjectile<SoulSource>();
        check(!flash.friendly&&!flash.hostile&&flash.damage==0&&flash.ModProjectile.CanDamage()==false&&flash.timeLeft==EarlyVolcanoFlash.Life,
            "火山额外短闪完全无伤且寿命有限");
        check(flashSource.SoulId==parentSource.SoulId&&flashSource.SourceWeapon==parentSource.SourceWeapon&&flashSource.HostSlot==parentSource.HostSlot,
            "火山短闪继承原主槽来源，不冒充另一把剑");
        var eruption=Children(EarlySwordKind.Volcano)[0];foreach(var n in Main.npc)n.active=false;
        var first=Target(player,30);int life=first.life;Hit(eruption,first);check(first.life<life,"火山爆裂实际命中第一个主体");
        first.Center+=new Vector2(1000,0);var segment=Target(player,31,30);int rootLife=first.life,segmentLife=segment.life;Hit(eruption,segment);
        check(first.life==rootLife&&segment.life==segmentLife,"同根蠕虫段不产生第二份火山伤害");segment.active=false;first.active=false;
        var second=Target(player,32);life=second.life;Hit(eruption,second);check(second.life<life,"重复根未多占名额，第二个主体仍实际受伤");second.active=false;
        var third=Target(player,33);life=third.life;Hit(eruption,third);check(third.life<life,"火山第三个不同主体实际受伤");third.active=false;
        var fourth=Target(player,34);life=fourth.life;Hit(eruption,fourth);check(fourth.life==life,"火山第四个不同主体被上限挡住");
    }
}
