using Microsoft.Xna.Framework;
using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 飞刃族夹具：名册边界、名册-普查一致性、激活条件、蓄能节奏、齐射扇形与弹幕三阶段。
// 独立服务端运行，不改玩家存档；实际画面、自然操作与多人不在本轮范围。
internal static class FlyingBladeCheck
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var p in Main.projectile)p.active=false;
        Main.myPlayer=0;Main.netMode=NetmodeID.SinglePlayer;Main.dayTime=true;
        var player=new Player{active=true,whoAmI=0,position=new Vector2(1000,1000)};Main.player[0]=player;player.ResetEffects();
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        // 四把族核心可以放支援槽，因此夹具需解除全部诅咒，否则切换诅咒只放行首把主剑的特性。
        soul.Attached=true;soul.Kills=SoulProgress.All;soul.Cores=63;soul.Seals=SoulCurses.All;
        player.inventory[0]=soul.Item;player.selectedItem=0;

        // 名册边界：抽验正反例——弹幕剑与非常规不入族。
        check(FlyingBladeFamily.IsMember(ItemID.BluePhaseblade)&&FlyingBladeFamily.IsMember(ItemID.OrangePhasesaber)&&
            FlyingBladeFamily.IsMember(ItemID.BloodButcherer)&&FlyingBladeFamily.IsMember(ItemID.FieryGreatsword)&&
            FlyingBladeFamily.IsMember(ItemID.Flymeal)&&FlyingBladeFamily.IsMember(ItemID.AntlionClaw)&&
            FlyingBladeFamily.IsMember(ItemID.Muramasa)&&FlyingBladeFamily.IsMember(ItemID.Keybrand),
            "可合成与掉落两组名册成员就位");
        check(!FlyingBladeFamily.IsMember(ItemID.LightsBane)&&!FlyingBladeFamily.IsMember(ItemID.EnchantedSword)&&
            !FlyingBladeFamily.IsMember(ItemID.Meowmere)&&!FlyingBladeFamily.IsMember(ItemID.IceSickle)&&
            !FlyingBladeFamily.IsMember(ItemID.Umbrella)&&!FlyingBladeFamily.IsMember(ItemID.FlyingKnife)&&
            FlyingBladeFamily.Weapons.Length==31,"弹幕剑与非常规不入族，名册31把");

        // 名册-普查一致性：名册每把在引擎中无弹幕且可寄宿，防手滑加错。
        var survey=new Item();bool clean=true;string bad="";
        foreach(int type in FlyingBladeFamily.Weapons)
        {
            survey.SetDefaults(type);
            if(survey.shoot!=ProjectileID.None){clean=false;bad=$"{type} shoot={survey.shoot}";break;}
        }
        check(clean,$"名册全部无引擎弹幕{bad}");

        // 激活条件：族内有效武器数量达到 1 把即激活，不绑定任何特定武器，也不依赖任何按键。
        soul.Hosts[0]=new Item(ItemID.WoodenSword);soul.RefreshStats();
        check(FlyingBladeFamily.Stage(soul)==0&&!FlyingBladeFamily.Enabled(soul),"族内没有武器时不激活");
        soul.Hosts[0]=new Item(ItemID.BloodButcherer);soul.RefreshStats();
        check(FlyingBladeFamily.Count(soul)==1&&FlyingBladeFamily.Stage(soul)==1&&FlyingBladeFamily.Enabled(soul),
            "族内一把武器即激活");

        // 蓄能节奏：0.3秒（18帧）一把，弹容量=独行祝福上限10。虚拟时钟注入，不伪造全局状态。
        var hand=player.GetModPlayer<FlyingBladeHand>();
        uint tick=100;hand.Clock=()=>tick;
        hand.PostUpdate();
        check(hand.Loaded==1&&FlyingBladeHand.StackInterval==18,"首个蓄能周期叠出第一把");
        hand.PostUpdate();check(hand.Loaded==1,"同一周期内不重复叠层");
        tick=118;hand.PostUpdate();check(hand.Loaded==2,"间隔18帧后叠出第二把");
        for(tick=119;tick<=400;tick++)hand.PostUpdate();
        check(hand.Loaded==SoulCurses.Blades(soul),"蓄能至独行上限后待命");

        // 齐射：掷出手中全部飞刃，相邻间隔5°，速度一致，掷后清空。
        hand.Loaded=5;hand.AimOverride=player.Center+Vector2.UnitX*200;
        hand.Launch(soul);
        var shots=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).ToArray();
        check(shots.Length==5,"齐射掷出手中全部飞刃");
        check(hand.Loaded==0&&hand.NextStack==0,"掷出后清空重新蓄能");
        bool fan=true;
        for(int i=1;i<shots.Length;i++)
        {
            float a0=(float)Math.Atan2(shots[i-1].velocity.Y,shots[i-1].velocity.X);
            float a1=(float)Math.Atan2(shots[i].velocity.Y,shots[i].velocity.X);
            if(Math.Abs(MathHelper.ToDegrees(a1-a0)-FlyingBladeHand.SpreadDegrees)>0.01f)fan=false;
        }
        check(fan&&shots.All(p=>p.velocity.Length()==FlyingBladeShot.LaunchSpeed),"相邻飞刃相隔5°且速度一致");

        // 三阶段：直飞满射程转旋转，45帧后转入无伤害收回。
        // 手动调用 AI() 只跑行为逻辑，位置积分由真实 Update() 完成；夹具中手动补积分模拟位移。
        var shot=(FlyingBladeShot)shots[0].ModProjectile;
        for(int i=0;i<60;i++){shot.AI();shots[0].position+=shots[0].velocity;}
        check(shots[0].velocity==Vector2.Zero,"直飞600像素后进入旋转");
        for(int i=0;i<FlyingBladeShot.RotationFrames;i++){shot.AI();shots[0].position+=shots[0].velocity;}
        check(shots[0].ModProjectile is FlyingBladeShot,"旋转45帧后弹幕存活");
        bool returning=false;
        for(int i=0;i<3;i++){shot.AI();shots[0].position+=shots[0].velocity;returning|=shots[0].velocity.Length()>0;}
        check(returning,$"旋转结束转入收回阶段[{shot.DebugState}]");
        check(shot.CanHitNPC(null)==false,"收回途中不再造成伤害");
        check(FlyingBladeShot.MaxRange==600f&&FlyingBladeShot.RotationFrames==45&&
            FlyingBladeShot.RotationDamage==.5f&&FlyingBladeShot.LaunchSpeed==12f,"射程、旋转周期、持续伤害与速度为暂定初值");

        // 阶级：1/2/4/6 四个门槛依次解锁增伤、跨族、特殊效果。Hosts[0] 已有 1 把。
        // 第2阶（2 把）：族内每多一把放大飞刃伤害，且有上限。
        soul.Hosts[1]=new Item(ItemID.FieryGreatsword);soul.RefreshStats();
        int tallyCount=FlyingBladeFamily.Count(soul);
        float expected=1+FlyingBladeFamily.StepPercent/100f*Math.Min(tallyCount-1,FlyingBladeFamily.StepCap-1);
        check(FlyingBladeFamily.Stage(soul)==2&&FlyingBladeFamily.Tally(soul)&&
            Math.Abs(FlyingBladeFamily.DamageBonus(soul)-expected)<0.0001f,
            $"两把进入第2阶并按数量放大飞刃伤害（{tallyCount}把→×{expected:F2}）");

        // 第3阶（4 把）：非本族主剑也能作为飞刃载体。
        soul.Hosts[2]=new Item(ItemID.Flymeal);soul.Hosts[3]=new Item(ItemID.BluePhaseblade);
        soul.Hosts[6]=new Item(ItemID.WoodenSword);soul.RefreshStats();
        check(FlyingBladeFamily.Stage(soul)==3&&FlyingBladeFamily.Pass(soul),"四把进入第3阶");
        foreach(var p in Main.projectile)p.active=false;
        hand.Loaded=8;hand.Launch(soul);
        var hosts=Main.projectile.Where(p=>p.active&&p.ModProjectile is FlyingBladeShot).Select(p=>(int)p.ai[0]).ToArray();
        check(hosts.Contains(ItemID.WoodenSword),"第3阶让非本族主剑也能掷出飞刃");

        // 第4阶（6 把）：族特殊效果生效，收回期保留伤害并可命中。
        soul.Hosts[4]=new Item(ItemID.RedPhaseblade);soul.Hosts[5]=new Item(ItemID.GreenPhaseblade);soul.RefreshStats();
        check(FlyingBladeFamily.Stage(soul)==4&&FlyingBladeFamily.Sigil(soul),"六把进入第4阶");
        foreach(var p in Main.projectile)p.active=false;
        hand.Loaded=1;hand.Launch(soul);
        var sigilShot=Main.projectile.First(p=>p.active&&p.ModProjectile is FlyingBladeShot);
        var sigilMod=(FlyingBladeShot)sigilShot.ModProjectile;
        check(sigilShot.ai[1]==1f,"第4阶把收回期伤害开关写进弹幕");
        for(int i=0;i<60+FlyingBladeShot.RotationFrames+3;i++){sigilMod.AI();sigilShot.position+=sigilShot.velocity;}
        check(sigilShot.damage>0&&sigilMod.CanHitNPC(null)!=false,"第4阶让收回期保留伤害并可命中");

        // 未解除切换诅咒时，族内数量仍按实际把数统计——诅咒限制的是单把武器特性，不是配备数量。
        soul.Seals=0;soul.RefreshStats();
        check(FlyingBladeFamily.Count(soul)>=6&&FlyingBladeFamily.Stage(soul)>=4,"未解咒时族内数量照常统计");
        soul.Seals=SoulCurses.All;soul.RefreshStats();

        // 取代断言：族激活后挥臂走完整发射路径（Begin→FireHost→PostItemCheck），只掷飞刃，
        // 本体飞剑（SoulBlade）完全不发射——两者互斥，不是叠加。
        foreach(var p in Main.projectile)p.active=false;
        for(int i=1;i<7;i++)soul.Hosts[i]=new Item();
        soul.Hosts[0]=new Item(ItemID.BloodButcherer);soul.RefreshStats();
        hand.Loaded=3;hand.AimOverride=player.Center+Vector2.UnitX*200;
        var swing=player.GetModPlayer<SoulSwingPlayer>();
        player.itemAnimation=player.itemAnimationMax=30;
        swing.Begin(soul);swing.FireHost();swing.PostItemCheck();
        check(!Main.projectile.Any(p=>p.active&&p.ModProjectile is SoulBlade),"族激活时本体飞剑完全不发射");
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is FlyingBladeShot)==3,
            "族激活时挥臂只掷飞刃，场上没有任何本体飞剑");

        // 取代断言（回归红线）：族未激活（0 把族武器）时挥臂照常发射本体飞剑，行为与取代前完全一致，
        // 即使手中蓄有飞刃也不会掷出。
        foreach(var p in Main.projectile)p.active=false;
        soul.Hosts[0]=new Item(ItemID.WoodenSword);soul.RefreshStats();
        check(!FlyingBladeFamily.Enabled(soul),"族内没有武器时不激活，取代不生效");
        hand.Loaded=2;
        swing.Begin(soul);swing.FireHost();swing.PostItemCheck();
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is SoulBlade)==1,"族未激活时挥臂照常发射本体飞剑");
        check(!Main.projectile.Any(p=>p.active&&p.ModProjectile is FlyingBladeShot),"族未激活时挥臂不出飞刃");

        // 取代边界：族激活但手中没有蓄能飞刃时，本次挥臂无可掷出的飞刃，不取代，本体飞剑照常发射。
        // 蓄能下一帧即恢复，正常挥速下只出现在装备剑魂后的首 0.3 秒；此断言同时钉住回归套件的兼容契约。
        foreach(var p in Main.projectile)p.active=false;
        soul.Hosts[0]=new Item(ItemID.BloodButcherer);soul.RefreshStats();
        hand.Loaded=0;
        swing.Begin(soul);swing.FireHost();swing.PostItemCheck();
        check(Main.projectile.Count(p=>p.active&&p.ModProjectile is SoulBlade)==1&&
            !Main.projectile.Any(p=>p.active&&p.ModProjectile is FlyingBladeShot),
            "族激活但无蓄能飞刃时本次挥臂不取代，本体飞剑照常");

        // 同一玩家换魂时不携带旧魂的蓄刃；死亡及容量下降也必须收敛。
        hand.Loaded=10;soul.Seals=0;soul.LegacyReleased=0;hand.PostUpdate();
        check(hand.Loaded==2,"独行容量下降后已有蓄刃立即收敛到两把");
        string previousId=soul.SoulId;soul.SoulId=Guid.NewGuid().ToString("N");hand.PostUpdate();
        check(hand.Loaded==1,"更换剑魂身份后重新蓄第一把，不继承满仓");
        soul.SoulId=previousId;player.dead=true;hand.PostUpdate();
        check(hand.Loaded==0&&hand.NextStack==0,"死亡清空蓄刃和计时");player.dead=false;

        FlyingBladeShot Fresh()
        {
            var p=new Projectile();p.SetDefaults(ModContent.ProjectileType<FlyingBladeShot>());
            p.active=true;p.owner=0;p.Center=player.Center+new Vector2(300,0);p.velocity=new Vector2(12,0);p.damage=100;
            return (FlyingBladeShot)p.ModProjectile;
        }
        byte[] Packet(FlyingBladeShot blade)
        {
            using var stream=new MemoryStream();using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))blade.SendExtraAI(writer);
            return stream.ToArray();
        }
        var original=Fresh();original.Projectile.netUpdate=false;
        // 新的逐根账本需要实际引擎初始化的NPC；裸new NPC没有GlobalNPC实例。
        var impactTarget=new NPC();impactTarget.SetDefaults(NPCID.Zombie);impactTarget.active=true;impactTarget.whoAmI=35;Main.npc[35]=impactTarget;
        original.OnHitNPC(impactTarget,default,1);
        check(original.Projectile.netUpdate&&original.DebugState.Contains("phase=Rotate"),"命中转旋转并请求同步");
        for(int i=0;i<7;i++)original.AI();
        var replica=Fresh();byte[] packet=Packet(original);
        using(var stream=new MemoryStream(packet))using(var reader=new BinaryReader(stream))
        {replica.ReceiveExtraAI(reader);check(stream.Position==stream.Length,"同步包精确消费阶段、计时、行程、缓入与角度");}
        check(Packet(replica).SequenceEqual(packet),"中途加入的旋转状态精确往返");
        for(int i=0;i<38;i++){original.AI();replica.AI();}
        check(original.DebugState.Contains("phase=Return")&&replica.DebugState.Contains("phase=Return"),"拥有端与副本在同一帧进入收回");
        check(replica.Projectile.damage==0&&replica.CanHitNPC(null)==false,"同步后无收回祝福的飞刃不恢复伤害");
        Main.netMode=NetmodeID.MultiplayerClient;Main.myPlayer=1;var remote=Fresh();remote.OnHitNPC(impactTarget,default,1);
        check(remote.DebugState.Contains("phase=Fly"),"非拥有端的本地碰撞不能抢先改写阶段");
        Main.netMode=NetmodeID.SinglePlayer;Main.myPlayer=0;var orphan=Fresh();player.active=false;orphan.AI();
        check(!orphan.Projectile.active,"玩家离线后飞刃结束生命周期");player.active=true;
        Terraria.Localization.LanguageManager.Instance.SetLanguage(Terraria.Localization.GameCulture.FromName("zh-Hans"));
        check(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Projectiles.FlyingBladeShot.DisplayName")=="寄宿飞刃","中文弹幕名由真实本地化加载");
    }
}
