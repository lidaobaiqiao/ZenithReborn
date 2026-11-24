using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 玩家侧飞刃蓄能：每0.3秒向手中叠加一把飞刃，弹容量与独行役使上限一致（SoulCurses.Blades）。
// 飞刃族激活后取代本体飞剑：挥臂时一次性掷出手中全部飞刃（5°间隔扇形展开），该次挥臂不再
// 掷本体天顶式飞剑；释放后清空重新蓄能。全部为暂定初值。
public class FlyingBladeHand : ModPlayer
{
    public int Loaded;              // 当前手中飞刃数
    public uint NextStack;          // 下一把叠层的更新计数
    public const int StackInterval=18;   // 0.3秒 = 18帧
    public const float SpreadDegrees=5f; // 齐射扇面相邻间隔
    public Func<uint> Clock=null;     // 夹具注入的虚拟时钟；生产路径为 null，读全局更新计数
    public Vector2 AimOverride=Vector2.Zero; // 夹具注入的瞄准点；生产路径为零向量，读真实鼠标世界坐标
    private string chargedSoulId;

    public void ResetConnectionState()
    {
        Loaded=0;NextStack=0;chargedSoulId=null;AimOverride=Vector2.Zero;
    }
    public override void OnEnterWorld()=>FlyingBladeLifecycle.EnterWorld(Player);
    public override void PlayerDisconnect()=>FlyingBladeLifecycle.Disconnect(Player);

    public override void PostUpdate()
    {
        if(!Player.active||Player.dead||Player.HeldItem.ModItem is not SoulItem soul || !soul.Attached || !FlyingBladeFamily.Enabled(soul))
        {Loaded=0;NextStack=0;chargedSoulId=null;return;}
        if(chargedSoulId!=soul.SoulId){Loaded=0;NextStack=0;chargedSoulId=soul.SoulId;}
        int capacity=SoulCurses.Blades(soul);
        Loaded=Math.Clamp(Loaded,0,capacity);
        uint now=Clock!=null?Clock():(uint)Main.GameUpdateCount;
        if(Loaded<capacity && now>=NextStack){Loaded++;NextStack=now+(uint)FlyingBladeFamily.StackFrames(soul);}
    }

    // 挥臂开始时掷出手中全部飞刃（族激活时取代本体飞剑的攻击方式）；掷出至少一把返回 true，
    // SoulSwingPlayer.Begin 据此把本次挥臂的本体飞剑预算归零，实现单次挥臂上的互斥。
    // 仅本地玩家生成弹幕，剑魂身份用于服务端印记校验；不接入主飞剑的递归命中链。
    public bool Launch(SoulItem soul)
    {
        if(!Player.active||Player.dead||Player.whoAmI!=Main.myPlayer || Main.netMode==NetmodeID.Server || Loaded<=0 ||
            !FlyingBladeFamily.Enabled(soul))return false;
        if(chargedSoulId!=null&&chargedSoulId!=soul.SoulId){Loaded=0;NextStack=0;return false;}
        Loaded=Math.Clamp(Loaded,0,SoulCurses.Blades(soul));
        // 第3阶（4 把）起，非本族主剑也能掷飞刃；否则只掷本族成员。
        Item[] members=FlyingBladeFamily.Pass(soul)
            ?soul.Active.ToArray()
            :soul.Active.Where(i=>FlyingBladeFamily.IsMember(i.type)).ToArray();
        if(members.Length==0)return false;
        Vector2 aim=(AimOverride==Vector2.Zero?Main.MouseWorld:AimOverride)-Player.Center;
        aim=FlyingBladeFlight.SelectAim(soul,Player,aim);
        int count=Loaded;
        // 第2阶（2 把）起按族内数量放大飞刃伤害；第4阶（6 把）决定收回期是否留伤。
        float bonus=FlyingBladeFamily.DamageBonus(soul);
        bool sigil=FlyingBladeFamily.Sigil(soul);
        int spawned=0;
        for(int i=0;i<count;i++)
        {
            var host=members[i%members.Length];
            var birth=FlyingBladeBirth.Capture(soul);
            var flight=FlyingBladeFlight.Capture(soul,Player,host,aim);
            Vector2 target=Player.Center+aim+birth.Offset;
            Vector2 shiftedAim=target-Player.Center;
            float baseAngle=(float)Math.Atan2(shiftedAim.Y,shiftedAim.X);
            // 每把先取固定二维偏移后的方向，再叠加原来的5度扇面节点。
            float angle=baseAngle+(i-(count-1)*.5f)*MathHelper.ToRadians(SpreadDegrees);
            int hostDamage=Math.Max(1,(int)(soul.BladeDamage(Player,host)*(1+ForestPower.DamageBonus(Player))));
            int damage=Math.Max(1,(int)(hostDamage*bonus));
            int index=Projectile.NewProjectile(new SoulPrimarySpawn(Player,soul,host,birth,flight),Player.Center,
                new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*FlyingBladeShot.LaunchSpeed,
                ModContent.ProjectileType<FlyingBladeShot>(),damage,
                Player.GetWeaponKnockback(host),Player.whoAmI,host.type,sigil?1f:0f,sigil?(FlyingBladeFamily.Crescendo(soul)?2:1):0);
            if(index<0 || index>=Main.maxProjectiles)break;
            Main.projectile[index].CritChance=Player.GetWeaponCrit(host)+PrehardOreTypes.CritBonus(soul);
            ((FlyingBladeShot)Main.projectile[index].ModProjectile).Combat.AimAt(target);
            Main.projectile[index].netUpdate=true;
            spawned++;
        }
        // 弹幕池耗尽时只扣除成功生成的数量，剩余蓄刃保留。
        Loaded=Math.Max(0,Loaded-spawned);NextStack=0;
        return spawned>0;
    }
}
