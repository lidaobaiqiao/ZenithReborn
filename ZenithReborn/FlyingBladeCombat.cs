using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 飞刃的主攻收益预算：每个根敌人首击派发一次，旋转帧伤仍可叠飞刃印记。
// 矿石积攒按每把飞刃总共一次处理，不能穿过多个敌人重复积攒。
public sealed class FlyingBladeCombat
{
    private readonly HashSet<long> primaryTargets=[];
    private readonly Dictionary<long,int> successfulHits=[];
    private readonly Dictionary<(long Root,long Part),ulong> remoteHits=[];
    private readonly Dictionary<(long Root,long Part),uint> sequencedHits=[];
    private readonly Dictionary<long,uint> sequencedMarks=[];
    private int nextReport,lastRemoteReport;
    private uint firstReportTick,lastReportTick;
    // 第一份成功报告固定协议，防止同一刃交替使用旧时间门和新序号门重复记账。
    private int remoteProtocol;
    private bool oreSpent,hasPrevious,terrainArmed;
    private int flightAge;
    private Vector2 previous;
    private Vector2 specialTarget;
    private bool specialAimReady,specialReleased;
    private int specialAge;
    public void AimAt(Vector2 target)
    {if(float.IsFinite(target.X)&&float.IsFinite(target.Y)){specialTarget=target;specialAimReady=true;}}
    public BladeBlessings Blessings {get;}=new();
    public int SpecialDamage {get;private set;}
    public void Initialize(Projectile p,SoulItem soul,Item host)
    {
        if(p.owner<0||p.owner>=Main.maxPlayers)return;
        SpecialDamage=soul.BladeDamage(Main.player[p.owner],host);
        Blessings.ReturnArmed=Main.player[p.owner].GetModPlayer<BlessingPlayer>().ConsumeReturn(p);
    }
    private static long RootId(NPC target)=>WoodCombat.Root(target).GetGlobalNPC<HardOreTarget>().Id;
    public bool LimitReached(Projectile p,NPC target)
    {
        if(target==null)return false;
        var soul=SoulPrimaryCombat.SourceSoul(p);
        return soul!=null&&successfulHits.GetValueOrDefault(RootId(target))>=SoulCurses.HitLimit(soul);
    }
    // 次数与首击收益分开；所有实际收到正伤害回调的端都记账，不放在拥有端特性早退后面。
    public void RecordHit(NPC target,int damageDone)
    {
        if(damageDone<=0||target==null)return;long root=RootId(target);
        successfulHits[root]=successfulHits.GetValueOrDefault(root)+1;
    }
    public int Hits(NPC target)=>target==null?0:successfulHits.GetValueOrDefault(RootId(target));
    // 服务端不替玩家执行Projectile.Damage；同段8帧拒重放，多节段仍合用同一个根次数上限。
    public bool RecordRemoteHit(Projectile p,NPC target,ulong now)
    {
        if(remoteProtocol==2||target==null||LimitReached(p,target))return false;
        var key=(RootId(target),target.GetGlobalNPC<HardOreTarget>().Id);
        if(remoteHits.TryGetValue(key,out ulong previous)&&(now<previous||now-previous<FlyingBladeShot.RotationTick))return false;
        remoteProtocol=1;remoteHits[key]=now;RecordHit(target,1);return true;
    }
    public int NextReportSequence()=>++nextReport;
    // 新帧以真实命中序号拒绝重复，以拥有端更新计数判断8帧碰撞间隔；收包抖动不等于碰撞加速。
    // 这仍是玩家伤害的上报核对，不把客户端计时宣称为服务器代打或伤害权威。
    public bool RecordSequencedHit(Projectile p,NPC target,int sequence,uint hitTick,out bool markEligible)
    {
        markEligible=false;
        if(remoteProtocol==1||sequence<=lastRemoteReport||sequence<=0||target==null||LimitReached(p,target))return false;
        int lifetime=((FlyingBladeShot)p.ModProjectile).Flight.Lifetime;
        if(lastRemoteReport>0&&(unchecked(hitTick-lastReportTick)>lifetime||unchecked(hitTick-firstReportTick)>lifetime))return false;
        long root=RootId(target);var key=(root,target.GetGlobalNPC<HardOreTarget>().Id);
        if(sequencedHits.TryGetValue(key,out uint previous))
        {
            uint elapsed=unchecked(hitTick-previous);
            if(elapsed<FlyingBladeShot.RotationTick||elapsed>lifetime)return false;
        }
        if(lastRemoteReport==0)firstReportTick=hitTick;
        remoteProtocol=2;lastRemoteReport=sequence;lastReportTick=hitTick;sequencedHits[key]=hitTick;RecordHit(target,1);
        markEligible=!sequencedMarks.TryGetValue(root,out uint lastMark)||
            unchecked(hitTick-lastMark)>=FlyingBladeShot.RotationTick&&unchecked(hitTick-lastMark)<=lifetime;
        if(markEligible)sequencedMarks[root]=hitTick;
        return true;
    }
    private static bool Valid(Projectile p)=>p.owner>=0&&p.owner<Main.maxPlayers&&
        Main.netMode!=Terraria.ID.NetmodeID.Server&&p.owner==Main.myPlayer&&
        Main.player[p.owner].GetModPlayer<BlessingPlayer>().ValidSource(p,out _);
    public bool ConsumeOre(){if(oreSpent)return false;oreSpent=true;return true;}
    public void Modify(Projectile p,NPC target,ref NPC.HitModifiers modifiers)
    {
        if(Valid(p))SoulPrimaryCombat.Modify(p,target,Blessings,ref modifiers,!primaryTargets.Contains(RootId(target)));
    }
    public void Hit(Projectile p,NPC target,int damageDone)
    {
        if(damageDone<=0||!Valid(p)||!primaryTargets.Add(RootId(target)))return;
        SoulPrimaryCombat.Hit(p,target,damageDone,Blessings);
    }
    public void Tick(Projectile p)
    {
        flightAge++;
        // 起飞缓入结束时释放一次，近距离提前旋转也保留该次专属能力；旁观端不重放生成。
        if(specialAimReady&&!specialReleased&&Valid(p)&&++specialAge>=FlyingBladeShot.LaunchEaseFrames)
        {specialReleased=true;SoulWeaponSpecial.Release(p,specialTarget,SpecialDamage);}
        if(Valid(p))
        {
            // 先离开出生墙体且度过原有缓入，下一段移动才允许取得穿界；不能把出生在墙内当作穿墙。
            if(terrainArmed&&hasPrevious)Blessings.CrossedSolid(p,previous,p.Center);
            if(flightAge>=FlyingBladeShot.LaunchEaseFrames&&!SoulTerrain.SolidAt(p.Center))terrainArmed=true;
        }
        previous=p.Center;hasPrevious=true;
    }
    public void CompleteReturn(Projectile p)=>Blessings.CompleteReturn(p);
}
