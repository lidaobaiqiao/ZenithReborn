using Terraria;
using Terraria.ModLoader;

namespace ZenithReborn;

// 具名单剑共用的同魂/提供武器冷却；不借木质玩家类存放其他武器状态。
public class SoulWeaponProcState : ModPlayer
{
    private readonly Dictionary<(string Soul,int Weapon),ulong> next=[];
    public bool Ready(SoulItem soul,int providerType,int cooldown,ulong now)
    {
        var key=(soul.SoulId,providerType);
        if(next.GetValueOrDefault(key)>now)return false;
        if(next.Count>=256)
        {
            foreach(var expired in next.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())next.Remove(expired);
            if(next.Count>=256&&!next.ContainsKey(key))return false;
        }
        next[key]=now+(ulong)cooldown;return true;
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

// 一把主攻只在首次实际命中派发具名单剑命中效果，后续实体剑影或旋转帧不重复发射。
public class SoulPrimaryHitBudget : GlobalProjectile
{
    public override bool InstancePerEntity=>true;
    private bool used;
    public bool Take(){if(used)return false;used=true;return true;}
}
