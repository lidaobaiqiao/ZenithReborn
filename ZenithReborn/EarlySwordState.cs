using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 四剑共用的同魂/提供武器冷却；只归本模块，不借木质玩家类存放另一套非木质状态。
public class EarlySwordState : ModPlayer
{
    private readonly Dictionary<(string Soul,int Weapon),ulong> next=[];
    public bool Ready(SoulItem soul,EarlySwordProvider provider,ulong now)
    {
        var key=(soul.SoulId,provider.Rule.Type);
        if(next.GetValueOrDefault(key)>now)return false;
        if(next.Count>=256)
        {
            foreach(var expired in next.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())next.Remove(expired);
            if(next.Count>=256&&!next.ContainsKey(key))return false;
        }
        next[key]=now+(ulong)provider.Cooldown;return true;
    }
    private void Clear()=>next.Clear();
    public override void OnEnterWorld()=>Clear();
    public override void UpdateDead()=>Clear();
    public override void PostUpdate()
    {
        // 临时换持物不重置同魂冷却；只回收已经过期的项，不能靠切换绕过预算。
        if(Main.GameUpdateCount%60!=0)return;
        foreach(var expired in next.Where(p=>p.Value<=Main.GameUpdateCount).Select(p=>p.Key).ToArray())next.Remove(expired);
    }
}

// 一把主攻只在首次实际命中尝试仙人掌/火山衍生，后续实体剑影或旋转帧不重复发射。
public class EarlySwordHitBudget : GlobalProjectile
{
    public override bool InstancePerEntity=>true;
    private bool used;
    public bool Take(){if(used)return false;used=true;return true;}
}
