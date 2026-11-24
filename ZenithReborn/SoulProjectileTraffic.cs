using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 单一真实主槽的创建预算。主剑与百炼分别记账，不能靠更换弹幕身份绕过限流。
public sealed class SoulSpawnQuota
{
    private sealed class Bucket { public double Tokens=6; public ulong Last; }
    private readonly Dictionary<(BlessingHost Host,int Channel),Bucket> buckets=[];
    public void Clear()=>buckets.Clear();
    public bool Take(BlessingHost host,bool ore,ulong now)=>Take(host,ore?1:0,now);
    public bool TakeLiving(BlessingHost host,ulong now)=>Take(host,2,now);
    private bool Take(BlessingHost host,int channel,ulong now)
    {
        if(string.IsNullOrEmpty(host.Soul)||host.Slot<0)return false;
        var key=(host,channel);
        if(!buckets.TryGetValue(key,out var bucket))
        {
            foreach(var old in buckets.Where(p=>now>=p.Value.Last&&now-p.Value.Last>600).Select(p=>p.Key).ToArray())buckets.Remove(old);
            if(buckets.Count>=128)return false;
            buckets[key]=bucket=new(){Last=now};
        }
        // 每来源每类允许6把短时突发、每秒24把；余量容纳高速装备和网络成批到达。
        if(now>bucket.Last)bucket.Tokens=Math.Min(6,bucket.Tokens+(now-bucket.Last)*.4);
        bucket.Last=now;
        if(bucket.Tokens<1)return false;
        bucket.Tokens--;return true;
    }
}

// 原版按新实体数量而非包更新次数计洪泛，满编多剑合法创建会超过单武器阈值。
// 只为服务器重判通过的主剑、飞刃、百炼、剑灵召唤体及其原版子弹退回一次计数。
// 各来源执行独立配额；不修改服务器阈值、其他弹幕、非法来源或超额流量，更新包不能再次取得额度。
public class SoulProjectileTraffic : ModPlayer
{
    public readonly SoulSpawnQuota Quota=new();
    public int Accepted {get;private set;}
    public int LivingAccepted {get;private set;}
    public override void OnEnterWorld(){Quota.Clear();Accepted=0;LivingAccepted=0;}
    public override void UpdateDead(){Quota.Clear();Accepted=0;LivingAccepted=0;}
    internal void AcceptSpawn(int owner,bool living=false)
    {
        var client=Netplay.Clients[owner];client.SpamProjectile=Math.Max(0,client.SpamProjectile-1);Accepted++;
        if(living)LivingAccepted++;
    }
    public static bool AcceptIncoming(Projectile p,SoulSource source)
    {
        if(Main.netMode!=NetmodeID.Server||p.owner<0||p.owner>=Main.maxPlayers)return false;
        if(LivingArmamentTraffic.AcceptIncoming(p,source))return true;
        if(!(SoulPrimaryCombat.IsPrimary(p)||p.ModProjectile is OreFlyingSword))return false;
        if(!source.TryResolve(p,out var player,out var soul))return false;
        Item host=soul.ItemAt(source.HostSlot);
        if(SoulPrimaryCombat.IsPrimary(p)&&(int)p.ai[0]!=host.type)return false;
        if(p.ModProjectile is FlyingBladeShot&&(!FlyingBladeFamily.Enabled(soul)||!FlyingBladeFamily.Pass(soul)&&!FlyingBladeFamily.IsMember(host.type)))return false;
        if(p.ModProjectile is OreFlyingSword&&(!OreFamily.TriggerEligible(soul,host.type,source.PrimaryOrdinal)||OreFamily.Count(soul)<=0))return false;
        // 这里只校验流量分类的伤害边界，不授予伤害或代替各命中通道的结算。
        if(p.damage<0||p.damage>(long)Math.Max(1,soul.BladeDamage(player,host))*16)return false;
        var traffic=player.GetModPlayer<SoulProjectileTraffic>();
        if(!traffic.Quota.Take(new(soul.SoulId,source.HostSlot,host.type),p.ModProjectile is OreFlyingSword,Main.GameUpdateCount))return false;
        traffic.AcceptSpawn(p.owner);return true;
    }
}
