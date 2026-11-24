using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulPrecisionNetworkCheck
{
    private static readonly FieldInfo Clock = typeof(Main).GetField("_gameUpdateCount", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly PropertyInfo Attempt = typeof(SoulPrecisionTrial).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    internal static void Run(Action<bool, string> check)
    {
        object oldClock = Clock.GetValue(null);
        var oldOwner = Main.player[0]; var oldGuest = Main.player[1];
        var oldView = Main.GameViewMatrix; var oldRand = Main.rand; var oldScreen = Main.screenPosition;
        int oldMode = Main.netMode, oldLocal = Main.myPlayer, oldX = Main.mouseX, oldY = Main.mouseY;
        float oldSpam = Netplay.Clients[0].SpamProjectile;
        try
        {
            var (player, soul) = EarlySwordCheck.Setup(ItemID.IronBroadsword);
            player.position = new Vector2(960, 640);
            soul.AwakeningMemory = true;
            var guest = new Player { whoAmI = 1, active = true, position = player.position };
            Main.player[1] = guest;
            var guestSoul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
            guestSoul.Attached = guestSoul.AwakeningMemory = true;
            guestSoul.Hosts[0] = new Item(ItemID.IronBroadsword);
            guestSoul.Kills = SoulProgress.All;
            guestSoul.Cores = 63;
            guestSoul.Seals = SoulCurses.All;
            guestSoul.RefreshStats();
            guest.inventory[0] = guestSoul.Item;
            var trial = player.GetModPlayer<SoulPrecisionTrial>();
            var guestTrial = guest.GetModPlayer<SoulPrecisionTrial>();
            long Id(SoulPrecisionTrial state) => (long)Attempt.GetValue(state);
            NPC Focus() => Targets(0).Single(npc => npc.ai[1] + 1 == trial.TargetNumber);
            NPC Wrong() => Targets(0).First(npc => npc.ai[1] + 1 != trial.TargetNumber);
            void At(uint tick) => Clock.SetValue(null, tick);
            void Start(int who, SoulItem item) => Packet(who, 7, w => w.Write(Guid.ParseExact(item.SoulId, "N").ToByteArray()));

            Main.netMode = NetmodeID.Server;
            Main.myPlayer = 255;
            At(1000);
            Start(1, soul);
            check(!guestTrial.Active && Targets(1).Length == 0, "服务器拒绝借用他人剑魂开启精确御剑");
            Start(0, soul);
            long first = Id(trial);
            check(trial.Active && first > 0 && trial.Step == 1 && Targets(0).Length == 3, "专服开启场次并生成三座实际剑靶");
            At(1021);
            Start(1, guestSoul);
            check(guestTrial.Active && Targets(1).Length == 3, "同地点玩家独立得到自己的剑靶和步骤");

            NPC current = Focus();
            var shot = RemoteBlade(player, soul, 30);
            Stamp(shot, first, 1, current, current.Center);
            Report(0, first, 1, shot, current);
            check(trial.Step == 1, "没有近期原版受击的碰撞报告不能推进靶序");
            float life = current.life;
            Strike(current, 0, 2);
            Report(0, first, 1, shot, current);
            check(trial.Step == 1 && current.life == life, "剑靶恢复生命，非规范限幅伤害不计分");
            Stamp(shot, first, 1, Wrong(), Wrong().Center);
            Strike(Wrong(), 0, 1);
            Report(0, first, 1, shot, Wrong());
            check(trial.Step == 1 && trial.Misses == 0, "后续同步不能把已选靶的首包绑定改到其他靶");
            Strike(current, 0, 1);
            Report(0, first, 1, shot, current);
            check(trial.Step == 2, "原版1点受击、真主槽首包和实际接触共同推进步骤");
            Strike(Focus(), 0, 1);
            Report(0, first, 2, shot, Focus());
            check(trial.Step == 2 && trial.Misses == 0, "上一步出生的剑不能在新步骤消耗或得分");

            var notBound = RemoteBlade(player, soul, 31);
            Stamp(notBound, first, 2, Focus(), Focus().Center + new Vector2(125, 0));
            Strike(Focus(), 0, 1);
            Report(0, first, 2, notBound, Focus());
            check(trial.Step == 2, "服务器拒绝准星落点之外的出剑绑定");
            var wrong = RemoteBlade(player, soul, 32);
            var wrongTarget = Wrong();
            Stamp(wrong, first, 2, wrongTarget, wrongTarget.Center);
            Strike(wrongTarget, 0, 1);
            Report(0, first, 2, wrong, wrongTarget);
            Report(0, first, 2, wrong, wrongTarget);
            check(trial.Step == 2 && trial.Misses == 1, "同一把合法误击只计算一次");

            trial.PlayerDisconnect();
            check(!trial.Active && Targets(0).Length == 0 && guestTrial.Active && Targets(1).Length == 3, "离线只清理离开者的剑靶和临时选择");
            At(1042);
            Start(0, soul);
            long next = Id(trial);
            Packet(0, 8, w => w.Write(first));
            check(next > first && trial.Active, "重连新场次不会被旧退出消息结束");
            for (int step = 1; step <= SoulPrecisionTrial.Steps; step++)
            {
                At((uint)(1100 + 75 * step));
                NPC target = Focus();
                var nextShot = RemoteBlade(player, soul, 40 + step);
                Stamp(nextShot, next, step, target, target.Center);
                Strike(target, 0, 1);
                Report(0, next, step, nextShot, target);
                check(step == SoulPrecisionTrial.Steps ? !trial.Active && Targets(0).Length == 0 : trial.Step == step + 1,
                    $"重连后第{step}步由服务器核验并结算");
            }
            check(trial.LastOutcome.Contains("通过") && trial.Clears == 0 && guestTrial.Active, "专服确认六步及清场，个人成绩等待本玩家落地");
            guestTrial.Cancel();

            Main.netMode = NetmodeID.MultiplayerClient;
            Main.myPlayer = 0;
            trial.OnEnterWorld();
            Snapshot(next, 2, 1, 1, 240, 0, 0);
            check(trial.Active && trial.Step == 2 && trial.TargetNumber == 1 && trial.Misses == 1 && trial.SecondsLeft == 4,
                "拥有端显示服务器提供的步骤、标记和时间");
            Snapshot(next, 2, 1, 1, 0, 500, 10);
            check(trial.Clears == 0 && trial.Active, "不完整的通关回执不能落地角色成绩");
            Snapshot(next, 6, 2, 1, 0, 500, 10);
            Snapshot(next, 6, 2, 1, 0, 500, 10);
            Snapshot(next, 1, 2, 0, 300, 0, 0);
            check(trial.Clears == 1 && trial.BestMisses == 1 && trial.BestFrames == 500 && !trial.Active,
                "拥有端仅记一次通关并拒绝旧回执复活场次");
        }
        finally
        {
            foreach (var projectile in Main.projectile) projectile.active = false;
            foreach (var npc in Main.npc) npc.active = false;
            Clock.SetValue(null, oldClock);
            Main.player[0] = oldOwner; Main.player[1] = oldGuest;
            Main.GameViewMatrix = oldView; Main.rand = oldRand; Main.screenPosition = oldScreen;
            Main.netMode = oldMode; Main.myPlayer = oldLocal; Main.mouseX = oldX; Main.mouseY = oldY;
            Netplay.Clients[0].SpamProjectile = oldSpam;
        }
    }

    private static NPC[] Targets(int owner) => Main.npc.Where(n => n.active && n.ModNPC is SoulPrecisionTarget && n.ai[0] == owner).ToArray();

    private static Projectile RemoteBlade(Player player, SoulItem soul, int index)
    {
        var shot = new Projectile();
        shot.SetDefaults(ModContent.ProjectileType<SoulBlade>());
        shot.owner = player.whoAmI; shot.identity = shot.whoAmI = index; shot.active = true;
        shot.damage = 30; shot.ai[0] = ItemID.IronBroadsword;
        Main.projectile[index] = shot;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(soul.SoulId); writer.Write(0f); writer.Write((int)ItemID.IronBroadsword); writer.Write(0); writer.Write(0);
        stream.Position = 0;
        shot.GetGlobalProjectile<SoulSource>().ReceiveExtraAI(shot, default, new BinaryReader(stream));
        shot.ModProjectile.AI();
        return shot;
    }

    private static void Stamp(Projectile shot, long id, int step, NPC target, Vector2 aim)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(true); writer.Write(id); writer.Write((byte)step); writer.Write((short)target.whoAmI);
        writer.Write(aim.X); writer.Write(aim.Y);
        stream.Position = 0;
        shot.GetGlobalProjectile<SoulPrecisionShot>().ReceiveExtraAI(shot, default, new BinaryReader(stream));
    }

    private static void Strike(NPC target, int player, int damage)
    {
        target.PlayerInteraction(player);
        target.StrikeNPC(new NPC.HitInfo { Damage = damage, SourceDamage = damage }, fromNet: true);
    }

    private static void Report(int sender, long id, int step, Projectile shot, NPC target)
    {
        shot.Center = target.Center;
        Packet(sender, 9, w =>
        {
            w.Write(id); w.Write((byte)step); w.Write(shot.identity); w.Write((short)target.whoAmI);
            w.Write(target.GetGlobalNPC<CavernSwordTarget>().Token);
        });
    }

    private static void Snapshot(long id, byte step, byte target, byte misses, ushort frames, ushort score, byte outcome) => Packet(256, 10, w =>
    {
        w.Write(id); w.Write(step); w.Write(target); w.Write(misses); w.Write(frames); w.Write(score); w.Write(960f); w.Write(640f); w.Write(outcome);
    });

    private static void Packet(int sender, byte operation, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)17); writer.Write(operation); payload(writer);
        stream.Position = 0;
        ModContent.GetInstance<global::ZenithReborn.ZenithReborn>().HandlePacket(new BinaryReader(stream), sender);
    }
}
