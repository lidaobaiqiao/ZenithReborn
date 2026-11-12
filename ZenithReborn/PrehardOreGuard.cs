using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 铁护只显示剩余额度；不从图标反向授予护盾，不写入存档。
public class PrehardOreGuard : ModBuff
{
    public override string Texture=>"Terraria/Images/Buff_"+BuffID.Ironskin;
    public override void SetStaticDefaults()=>Main.buffNoSave[Type]=true;
    public override void ModifyBuffText(ref string buffName,ref string tip,ref int rare)=>
        tip+=$"\n剩余抵挡额度：{Main.LocalPlayer.GetModPlayer<PrehardOrePlayer>().State.GuardAmount}";
}
