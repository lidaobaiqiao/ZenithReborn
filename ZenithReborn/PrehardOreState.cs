namespace ZenithReborn;

// 玩家侧短时预算：显式时钟便于验证到期边界，不保存人物或剑魂成长。
public sealed class PrehardOreState
{
    private readonly Dictionary<string,ulong> guardCooldown=[];
    private readonly Dictionary<BlessingHost,ulong> returnCooldown=[],returns=[];
    public string GuardSoul {get;private set;}="";
    public int GuardAmount {get;private set;}
    public ulong GuardUntil {get;private set;}
    public void Clear(){guardCooldown.Clear();returnCooldown.Clear();returns.Clear();ClearGuard();}
    public void ClearGuard(){GuardSoul="";GuardAmount=0;GuardUntil=0;}
    public void Advance(ulong now)
    {
        if(now>=GuardUntil)ClearGuard();
        foreach(var key in guardCooldown.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())guardCooldown.Remove(key);
        foreach(var key in returnCooldown.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())returnCooldown.Remove(key);
        foreach(var key in returns.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())returns.Remove(key);
    }
    public bool GrantGuard(string soul,int amount,ulong now)
    {
        Advance(now);
        if(string.IsNullOrEmpty(soul)||amount<=0||guardCooldown.GetValueOrDefault(soul)>now||guardCooldown.Count>=128)return false;
        GuardSoul=soul;GuardAmount=amount;GuardUntil=now+PrehardOreTypes.GuardFrames;
        guardCooldown[soul]=now+PrehardOreTypes.GuardCooldown;return true;
    }
    public int Absorb(string soul,int damage,ulong now)
    {
        int absorbed=PreviewAbsorb(soul,damage,now);if(absorbed>0)ClearGuard();return absorbed;
    }
    public int PreviewAbsorb(string soul,int damage,ulong now)
    {Advance(now);return soul==GuardSoul?Math.Min(GuardAmount,Math.Max(0,damage-1)):0;}
    public bool RecordReturn(BlessingHost host,ulong now)
    {
        Advance(now);
        if(host.Slot<0||string.IsNullOrEmpty(host.Soul)||returnCooldown.GetValueOrDefault(host)>now||returns.ContainsKey(host)||returns.Count>=128)return false;
        returnCooldown[host]=now+PrehardOreTypes.ReturnCooldown;returns[host]=now+PrehardOreTypes.ReturnFrames;return true;
    }
    public bool ConsumeReturn(BlessingHost host,ulong now)
    {Advance(now);return returns.Remove(host);}
}
