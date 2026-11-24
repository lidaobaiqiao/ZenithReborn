using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

// 首包绑定出生步骤与选靶，更新包只读取。弧线擦过旁靶不等同于瞄错。
public sealed class SoulPrecisionShot : GlobalProjectile
{
    public override bool InstancePerEntity => true;
    public override bool AppliesToEntity(Projectile entity, bool lateInstantiation) => lateInstantiation && SoulPrimaryCombat.IsPrimary(entity);
    private long attempt;
    private int step, slot;
    private Vector2 aim;
    private bool received, consumed;

    internal bool Matches(long id, int number, int target) => !consumed && attempt > 0 && attempt == id && step == number && slot == target;
    internal void Consume() => consumed = true;

    public override void OnSpawn(Projectile projectile, IEntitySource source)
    {
        if (Main.netMode == NetmodeID.Server || projectile.owner != Main.myPlayer) return;
        var trial = Main.LocalPlayer.GetModPlayer<SoulPrecisionTrial>();
        if (!trial.Active) return;
        aim = Main.MouseWorld;
        var target = trial.TargetAt(aim);
        if (target == null || Main.netMode == NetmodeID.MultiplayerClient && target.NPC.GetGlobalNPC<CavernSwordTarget>().Token <= 0) return;
        attempt = trial.Attempt;
        step = trial.Step;
        slot = target.NPC.whoAmI;
    }

    public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter writer)
    {
        writer.Write(attempt > 0);
        if (attempt <= 0) return;
        writer.Write(attempt);
        writer.Write((byte)step);
        writer.Write((short)slot);
        writer.Write(aim.X);
        writer.Write(aim.Y);
    }

    public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader reader)
    {
        bool first = !received;
        received = true;
        if (!reader.ReadBoolean()) return;
        long id = reader.ReadInt64();
        int number = reader.ReadByte();
        int index = reader.ReadInt16();
        var point = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        if (!first || Main.netMode != NetmodeID.Server || projectile.owner < 0 || projectile.owner >= Main.maxPlayers ||
            !float.IsFinite(point.X) || !float.IsFinite(point.Y)) return;
        if (!Main.player[projectile.owner].GetModPlayer<SoulPrecisionTrial>().CanBind(id, number, index, point)) return;
        attempt = id;
        step = number;
        slot = index;
        aim = point;
    }
}
