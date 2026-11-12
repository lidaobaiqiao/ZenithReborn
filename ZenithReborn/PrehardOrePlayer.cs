using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 肉前矿石的玩家生命周期与铁护受伤入口；短时账本在 PrehardOreState，规则在 PrehardOreTypes。
public class PrehardOrePlayer : ModPlayer
{
    public readonly PrehardOreState State=new();
    public int LastGuardBlocked {get;private set;}
    private int pendingGuard;
    private bool Owner=>Player.whoAmI==Main.myPlayer&&Main.netMode!=NetmodeID.Server;
    private SoulItem Held=>!Player.dead&&Player.HeldItem.ModItem is SoulItem s&&s.Attached?s:null;
    public override void PostUpdate()
    {
        State.Advance(Main.GameUpdateCount);
        if(Held?.SoulId!=State.GuardSoul||!PrehardOreTypes.Enabled(Held,ItemID.IronBroadsword))State.ClearGuard();
        if(State.GuardAmount<=0)Player.ClearBuff(ModContent.BuffType<PrehardOreGuard>());
    }
    public override void UpdateDead(){State.Clear();LastGuardBlocked=pendingGuard=0;}
    public override void OnEnterWorld(){State.Clear();LastGuardBlocked=pendingGuard=0;}
    public void PrimaryHit(Projectile p,SoulItem soul)
    {
        if(!Owner||!ReferenceEquals(Held,soul)||!PrehardOreTypes.Enabled(soul,ItemID.IronBroadsword))return;
        int basis=Math.Max(1,SoulPrimaryCombat.SpecialDamage(p));
        int amount=Math.Max(1,Math.Min(40,Math.Min((int)(Player.statLifeMax2*.08f),(int)(basis*.4f))));
        if(!State.GrantGuard(soul.SoulId,amount,Main.GameUpdateCount))return;
        Player.AddBuff(ModContent.BuffType<PrehardOreGuard>(),PrehardOreTypes.GuardFrames);
        OreSwordEffects.TraitAccent(Player.Center,OreFamily.Tints[(int)OreMaterial.Iron]);
    }
    public override void ModifyHurt(ref Player.HurtModifiers modifiers)
    {
        pendingGuard=0;
        if(!Owner||modifiers.PvP||State.GuardAmount<=0||Held?.SoulId!=State.GuardSoul)return;
        string soul=Held.SoulId;
        modifiers.ModifyHurtInfo+=(ref Player.HurtInfo info)=>{
            pendingGuard=State.PreviewAbsorb(soul,info.Damage,Main.GameUpdateCount);info.Damage-=pendingGuard;
        };
    }
    public override void OnHurt(Player.HurtInfo info)
    {LastGuardBlocked=pendingGuard;if(pendingGuard>0)State.ClearGuard();pendingGuard=0;}
}
