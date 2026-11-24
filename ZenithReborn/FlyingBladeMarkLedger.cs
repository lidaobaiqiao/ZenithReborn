namespace ZenithReborn;

// 单个根敌人的印记账本：同玩家同剑魂共享层数，各飞刃独立节流，不保存到存档。
public sealed class FlyingBladeMarkLedger
{
    public const int Threshold=5,Duration=180,MaxDuration=216,BurstCooldown=30;
    private sealed class Entry
    {
        public int Layers;
        public ulong Expires,Cooldown;
        public readonly Dictionary<int,ulong> Next=[];
    }
    private readonly Dictionary<(int Player,string Soul),Entry> entries=[];
    public void Clear()=>entries.Clear();
    public bool RemovePlayer(int player)
    {
        var keys=entries.Keys.Where(key=>key.Player==player).ToArray();
        foreach(var key in keys)entries.Remove(key);
        return keys.Length>0;
    }
    public (int Layers,int Frames) Display(ulong now)
    {
        int layers=0,frames=0;
        foreach(var entry in entries.Values)
            if(entry.Expires>now&&entry.Layers>0&&entry.Layers>=layers)
            {layers=entry.Layers;frames=(int)Math.Min((ulong)MaxDuration,entry.Expires-now);}
        return (layers,frames);
    }
    public int Layers(int player,string soul,ulong now)=>entries.TryGetValue((player,soul),out var entry)&&entry.Expires>now?entry.Layers:0;
    public bool Add(int player,string soul,int identity,ulong now,out bool burst,int duration=Duration,bool validatedSequence=false)
    {
        burst=false;
        if(player<0||player>=255||string.IsNullOrEmpty(soul)||soul.Length>64)return false;
        var key=(player,soul);
        if(!entries.TryGetValue(key,out var state))
        {
            // 每个敌人最多保留一份完整玩家规模的账本，过期项优先回收。
            if(entries.Count>=256)
            {
                foreach(var old in entries.Where(p=>p.Value.Expires<=now&&p.Value.Cooldown<=now).Select(p=>p.Key).ToArray())entries.Remove(old);
                if(entries.Count>=256)return false;
            }
            entries[key]=state=new();
        }
        // 新协议已由逐刃序号和拥有端根命中间隔去重；不再用可能压缩的收包时间重复节流。
        if(now<state.Cooldown||!validatedSequence&&state.Next.GetValueOrDefault(identity)>now)return false;
        if(now>=state.Expires)state.Layers=0;
        state.Next[identity]=now+FlyingBladeShot.RotationTick;
        if(state.Next.Count>32)
            foreach(int id in state.Next.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())state.Next.Remove(id);
        state.Expires=now+(ulong)Math.Clamp(duration,Duration,MaxDuration);
        state.Layers++;
        if(state.Layers<Threshold)return true;
        state.Layers=0;state.Cooldown=now+BurstCooldown;burst=true;return true;
    }
}
