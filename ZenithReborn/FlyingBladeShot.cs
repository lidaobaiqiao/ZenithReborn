using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 飞刃弹幕三阶段：直线飞出 → 刺中（或飞满射程）原地旋转三圈（持续伤害）→ 收回。
// 旋转期伤害为直击的50%，节奏沿用8帧共享免疫；收回期默认无伤害，族内达到第4阶（6把）后保留50%。
// 印记仅由 FlyingBladeMarks 结算；本弹幕只传递真实命中与来源身份。
// 本类只负责行为与姿态记录，残影、光环、粒子等绘制细节全部在 FlyingBladeVisuals。
public class FlyingBladeShot : ModProjectile
{
    // 绘制完全由 PreDraw 接管（寄宿武器原版贴图逐剑取色）；此占位仅满足资产加载，兜底显示原版飞刀贴图。
    public override string Texture => "Terraria/Images/Item_" + ItemID.FlyingKnife;
    // 外观与伤害来源的寄宿武器类型。存在 ai[0] 而不是自定义字段，才能随弹幕同步给其他玩家。
    public int HostType => (int)Projectile.ai[0];
    // 魂身份只存于共享来源，兼容访问口不再维护第二份真实状态。
    public string SoulId {get=>Projectile.GetGlobalProjectile<SoulSource>().SoulId;set=>Projectile.GetGlobalProjectile<SoulSource>().SoulId=value;}
    public FlyingBladeCombat Combat {get;}=new();
    public FlyingBladeBirth Birth {get;private set;}
    public FlyingBladeFlight Flight {get;private set;}=FlyingBladeFlight.Default;
    public bool Retired=>stage==Stage.Retired;
    public int MarkTier=>Math.Clamp((int)Projectile.ai[2],0,2);

    // 三阶段枚举对外公开，只为让视觉层按阶段分支，不参与伤害与命中判断。
    public enum Stage{Fly,Rotate,Return,Retired}

    private Stage stage;
    private int rotateLeft;   // 旋转剩余帧
    private float travel;     // 直飞行程
    private int easeFrame;    // 起飞缓入已用帧数
    private int retireAge;
    private bool pendingRetireSync;
    // 视觉状态（拖尾、环影、光环）每把飞刃各一份，构造时一次分配。
    private readonly FlyingBladeVisuals visuals=new();
    private readonly FlyingBladeImpactState impact=new();
    public uint ImpactSerial=>impact.Serial;
    private bool pendingImpact;

    // 第4阶开关：由 Launch 写入 ai[1]（>0 表示收回期保留伤害），随弹幕自动同步。
    private bool ReturnHits=>Projectile.ai[1]>0f;
    public const float LaunchSpeed=12f;  // 掷出速度（暂定初值，接近原版飞刀）
    public const float MaxRange=600f;    // 未命中时的射程
    public const int RotationFrames=45;  // 三圈，每圈15帧
    public const int RotationTick=8;     // 旋转持续伤害节奏
    public const float RotationDamage=.5f;
    // 起飞缓入：出生后 6 帧内把速度从 60% 拉到全速，掷出才有"甩"出去的加速感。
    // 只改每帧速度大小，不改方向；行程按真实位移累计，距离由出生快照给出。
    public const int LaunchEaseFrames=6;
    public const float LaunchEaseStart=.6f;

    public override void SetDefaults()
    {
        Projectile.width=16;Projectile.height=16;
        Projectile.friendly=true;Projectile.penetrate=-1;
        Projectile.tileCollide=false;Projectile.DamageType=DamageClass.Melee;
        Projectile.usesLocalNPCImmunity=true;Projectile.localNPCHitCooldown=RotationTick;
        Projectile.timeLeft=600;Birth=default;Flight=FlyingBladeFlight.Default;
    }
    public override void OnSpawn(IEntitySource source)
    {
        // NewProjectile 会在返回前发送首次生成包，来源必须在 OnSpawn 中就绪。
        if(source is EntitySource_ItemUse item&&item.Item.ModItem is SoulItem soul)SoulId=soul.SoulId;
        if(source is SoulPrimarySpawn spawn&&spawn.FlyingBirth is { } birth)Birth=birth;
        if(source is SoulPrimarySpawn context&&context.FlyingFlight is { } flight)Flight=flight;
        Projectile.scale=Flight.Scale;Projectile.timeLeft=Flight.Lifetime;
    }
    // 阶段与计时由拥有者纠正，远端平滑推进同一状态；中途加入也能接上旋转和收回。
    public override void SendExtraAI(System.IO.BinaryWriter writer)
    {
        writer.Write((byte)stage);writer.Write(rotateLeft);writer.Write(travel);writer.Write(easeFrame);
        writer.Write(Projectile.rotation);
        impact.Write(writer);
        writer.Write(SoulId);Birth.Write(writer);
        Flight.WriteExtension(writer,retireAge,Projectile.timeLeft);
    }
    public override void ReceiveExtraAI(System.IO.BinaryReader reader)
    {
        try{ReadExtraState(reader);}
        catch(Exception ex) when(ex is System.IO.IOException or FormatException)
        {
            // 截短或无效帧不能留下半套可伤害状态，也不能让上层继续误读本弹幕的残片。
            stage=Stage.Retired;retireAge=8;Projectile.friendly=false;Projectile.damage=0;Projectile.timeLeft=0;
            if(reader.BaseStream.CanSeek)reader.BaseStream.Position=reader.BaseStream.Length;
        }
    }
    private void ReadExtraState(System.IO.BinaryReader reader)
    {
        bool alreadyRetired=stage==Stage.Retired;
        byte value=reader.ReadByte();stage=alreadyRetired?Stage.Retired:value<=(byte)Stage.Retired?(Stage)value:Stage.Retired;
        rotateLeft=Math.Clamp(reader.ReadInt32(),0,RotationFrames);
        float distance=reader.ReadSingle();
        easeFrame=Math.Clamp(reader.ReadInt32(),0,LaunchEaseFrames);
        float rotation=reader.ReadSingle();Projectile.rotation=float.IsFinite(rotation)?rotation:0f;
        if(stage==Stage.Return&&!ReturnHits)Projectile.damage=0;
        bool fresh=impact.Read(reader);
        if(fresh&&!Main.dedServ&&Projectile.owner!=Main.myPlayer)pendingImpact=true;
        string id=reader.ReadString();SoulId=Guid.TryParseExact(id,"N",out _)?id:"";
        Birth=FlyingBladeBirth.Read(reader);
        bool extended=FlyingBladeFlight.TryReadExtension(reader,out var flight,out int incomingAge,out int life);
        Flight=flight;Projectile.scale=Flight.Scale;
        retireAge=Math.Max(alreadyRetired?retireAge:0,incomingAge);
        if(extended)Projectile.timeLeft=Math.Clamp(life,0,Flight.Lifetime);
        if(retireAge>=8||extended&&Projectile.timeLeft<=0)stage=Stage.Retired;
        travel=float.IsFinite(distance)?Math.Clamp(distance,0,Flight.Distance):Flight.Distance;
        if(stage==Stage.Retired)
        {Projectile.friendly=false;Projectile.damage=0;Projectile.Opacity=1-retireAge/8f;Projectile.timeLeft=Math.Min(Projectile.timeLeft,8-retireAge);}
    }
    private void SyncState()
    {
        if(Main.netMode==NetmodeID.SinglePlayer||Projectile.owner==Main.myPlayer)Projectile.netUpdate=true;
    }
    public override void AI()
    {
        if(Projectile.owner<0||Projectile.owner>=Main.maxPlayers||
            !Main.player[Projectile.owner].active||Main.player[Projectile.owner].dead)
        {Projectile.Kill();return;}
        if(stage==Stage.Retired)
        {
            // 取消不再释放专属、不结算完整归还；短淡出只保留视觉收尾。
            // 引擎在弹幕AI之前清netUpdate；挥臂/帧末请求必须在下一次AI里再提交一次。
            if(pendingRetireSync){pendingRetireSync=false;SyncState();}
            if(++retireAge>=8){Projectile.Kill();return;}
            Projectile.friendly=false;Projectile.damage=0;Projectile.velocity*=.7f;Projectile.Opacity=1-retireAge/8f;
            visuals.Update(Projectile,HostType,stage);return;
        }
        if(pendingImpact)
        {pendingImpact=false;visuals.HitAt(impact.Position,impact.Direction,HostType);}
        impact.Advance();
        Combat.Tick(Projectile);
        switch(stage)
        {
            case Stage.Fly:
                EaseLaunch();
                travel+=Projectile.velocity.Length();
                // 未命中飞满射程同样转入旋转，行为统一。
                if(travel>=Flight.Distance)EnterRotation();
                break;
            case Stage.Rotate:
                // 原地自转：速度清零保留命中判定，绘制持续旋转。
                Projectile.velocity=Vector2.Zero;
                Projectile.rotation+=MathHelper.TwoPi/15f;
                rotateLeft--;
                // 六把阶段保留收回伤害；阶段转换与周期校正只由拥有者发包。
                if(rotateLeft<=0){stage=Stage.Return;if(!ReturnHits)Projectile.damage=0;SyncState();}
                else if(rotateLeft%15==0)SyncState();
                break;
            case Stage.Return:
                var back=Main.player[Projectile.owner].Center-Projectile.Center;
                if(back.Length()<24f)
                {Combat.CompleteReturn(Projectile);KillReason=$"kill: back={back.Length():F0} timeLeft={Projectile.timeLeft}";Projectile.Kill();return;}
                if(Projectile.timeLeft<5){KillReason="kill: return timeout";Projectile.Kill();return;}
                Projectile.velocity=back.SafeNormalize(Vector2.UnitX)*12f;
                break;
        }
        // 旋转外的两段：刀刃长轴对齐速度方向（旋转期由自转接管姿态）。
        if(stage!=Stage.Rotate && HostType!=0)visuals.Orient(Projectile,HostType);
        visuals.Update(Projectile,HostType,stage);
    }
    // 直飞前 6 帧线性加速；速度一律先归一到掷出速度再缩放，避免缓动叠加到别的速度上。
    private void EaseLaunch()
    {
        if(easeFrame>=LaunchEaseFrames)return;
        easeFrame++;
        float k=LaunchEaseStart+(1f-LaunchEaseStart)*easeFrame/LaunchEaseFrames;
        Projectile.velocity=Projectile.velocity.SafeNormalize(Vector2.UnitX)*LaunchSpeed*k;
    }
    private void EnterRotation()
    {
        stage=Stage.Rotate;rotateLeft=RotationFrames;
        Projectile.velocity=Vector2.Zero;
        SyncState();
    }
    public void Retire()
    {
        if(stage==Stage.Retired)return;
        stage=Stage.Retired;retireAge=0;rotateLeft=0;Projectile.friendly=false;Projectile.damage=0;
        pendingRetireSync=true;Projectile.timeLeft=Math.Min(Projectile.timeLeft,8);SyncState();
    }
    public override bool? CanDamage()=>stage==Stage.Retired?false:null;
    public override bool? Colliding(Rectangle projHitbox,Rectangle targetHitbox)
    {
        int size=Math.Max(1,(int)Math.Ceiling(16*Flight.Scale));
        return new Rectangle((int)(Projectile.Center.X-size*.5f),(int)(Projectile.Center.Y-size*.5f),size,size).Intersects(targetHitbox);
    }
    public override bool? CanHitNPC(NPC target)=>Birth.ThinbladeDisabled||stage==Stage.Retired||stage==Stage.Return&&!ReturnHits||Combat.LimitReached(Projectile,target)?false:SoulPrimaryCombat.IndependentHit(Projectile,target);
    public string KillReason=""; // 夹具诊断：记录收回期 Kill 的触发条件
    public string DebugState=>$"phase={stage} rotateLeft={rotateLeft} travel={travel:F0} vel={Projectile.velocity} timeLeft={Projectile.timeLeft} active={Projectile.active} {KillReason}";
    public override void OnHitNPC(NPC target,NPC.HitInfo hit,int damageDone)
    {
        Combat.RecordHit(target,damageDone);
        // 非拥有端不能根据本地碰撞重新触发阶段转换，等待拥有端同步。
        if(Main.netMode!=NetmodeID.SinglePlayer&&Projectile.owner!=Main.myPlayer)return;
        Combat.Hit(Projectile,target,damageDone);
        // 视觉反馈先按命中时的阶段结算（旋转期的持续伤害不重复爆），再决定是否转入旋转。
        visuals.Hit(Projectile,HostType,stage);
        bool changed=stage!=Stage.Rotate;
        if(changed)
        {impact.Publish(Projectile.Center,Projectile.velocity);SyncState();}
        if(stage==Stage.Fly)EnterRotation(); // 刺中后转入旋转
        if(damageDone>0)
        {
            // 首次刺中时远端可能已沿直线预测到目标后方；先送当前接触/旋转态，再沿同一连接报告命中。
            // 仅阶段边缘立即同步，不放宽接触容差，也不为每次旋转帧伤额外发位置包。
            if(changed&&Main.netMode==NetmodeID.MultiplayerClient)
                NetMessage.SendData(MessageID.SyncProjectile,number:Projectile.whoAmI);
            FlyingBladeHitRelay.Report(Projectile,target);
        }
    }
    public override void ModifyHitNPC(NPC target,ref NPC.HitModifiers modifiers)
    {
        // 旋转期与印刃收回期都只结算一半伤害。
        if(stage==Stage.Rotate || stage==Stage.Return)modifiers.FinalDamage*=RotationDamage;
        Combat.Modify(Projectile,target,ref modifiers);
    }
    public override bool PreDraw(ref Color lightColor)
    {
        // ai[0] 来自网络同步，异常值不能直接索引贴图数组；寄宿类型非法时走原版兜底贴图。
        if(!FlyingBladeVisuals.ValidHost(HostType))return true;
        var blade=TextureAssets.Item[HostType].Value;
        // 贴图取不到时返回 true 让原版画占位图，不能返回 false 把弹幕画成彻底隐形。
        if(blade is null)return true;
        visuals.Draw(Projectile,blade,HostType,stage,lightColor);
        return false;
    }
}
