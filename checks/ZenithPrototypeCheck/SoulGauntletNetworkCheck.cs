using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulGauntletNetworkCheck
{
    private static readonly FieldInfo Clock = typeof(Main).GetField("_gameUpdateCount", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly PropertyInfo Attempt = typeof(SoulGauntletTrial).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    internal static void Run(Action<bool, string> check)
    {
        object oldClock = Clock.GetValue(null);
        var oldOwner = Main.player[0]; var oldGuest = Main.player[1];
        var oldView = Main.GameViewMatrix; var oldRand = Main.rand; var oldScreen = Main.screenPosition;
        int oldMode = Main.netMode, oldLocal = Main.myPlayer, oldX = Main.mouseX, oldY = Main.mouseY;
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
            guestSoul.Cores = 63;
            guestSoul.Kills = SoulProgress.All;
            guestSoul.Seals = SoulCurses.All;
            guestSoul.RefreshStats();
            guest.inventory[0] = guestSoul.Item;
            var trial = player.GetModPlayer<SoulGauntletTrial>();
            var guestTrial = guest.GetModPlayer<SoulGauntletTrial>();
            void At(uint tick) => Clock.SetValue(null, tick);
            long Id(SoulGauntletTrial t) => (long)Attempt.GetValue(t);
            void Start(Player p, SoulItem item) => Packet(p.whoAmI, 4, w => w.Write(Guid.ParseExact(item.SoulId, "N").ToByteArray()));
            void Cancel(Player p, long id) => Packet(p.whoAmI, 5, w => w.Write(id));

            Main.netMode = NetmodeID.Server;
            Main.myPlayer = 255;
            At(2000);
            Start(guest, soul);
            check(!guestTrial.Active && Foes(1).Length == 0, "不能用另一玩家的魂身份开服务器连战");
            Start(player, soul);
            long first = Id(trial);
            check(trial.Active && first > 0 && trial.Wave == 1 && Foes(0).Length == 2, "服务端开场并实际生成两只具名魂影");
            At(2021);
            Start(guest, guestSoul);
            check(guestTrial.Active && Foes(1).Length == 2 && Id(guestTrial) != first, "两个同地点玩家可同时拥有独立场次");
            var target = Foes(0)[0];
            check(BlocksStrike(target.whoAmI, 1) && !BlocksStrike(target.whoAmI, 0), "原版受击入口只放行有效场次的拥有者");
            int oldLife = target.life;
            new WoodBondHit(guest, guestSoul, ItemID.IronBroadsword, 0, 0, target, 20, true).Strike(target, 20);
            check(target.life == oldLife, "其他玩家的木质羁绊直接伤害不会串入连战");
            Cancel(guest, first);
            check(trial.Active && guestTrial.Active, "错场号不能结束另一玩家的连战");
            trial.PlayerDisconnect();
            check(!trial.Active && Foes(0).Length == 0 && guestTrial.Active && Foes(1).Length == 2, "断线只清理离开者的实际波次成员");
            At(2022);
            Start(player, soul);
            check(trial.Active && Id(trial) > first && Foes(0).Length == 2, "重用玩家槽以后生成新场次和新实体");
            Cancel(guest, Id(guestTrial));
            check(!guestTrial.Active && Foes(1).Length == 0 && trial.Active, "旁观玩家退出自己的连战不影响重连者");

            for (int wave = 1; wave <= SoulGauntletTrial.Waves; wave++)
            {
                check(trial.Wave == wave && Foes(0).Length == wave + 1, $"第{wave}波由专服生成正确数量的魂影");
                foreach (var foe in Foes(0))
                {
                    foe.PlayerInteraction(0);
                    foe.StrikeNPC(new NPC.HitInfo { Damage = foe.life, SourceDamage = foe.life }, fromNet: true);
                }
                trial.PostUpdate();
                if (wave == SoulGauntletTrial.Waves) break;
                check(trial.Resting && trial.Remaining == 0, $"第{wave}波的实际原版致死打击之后进入休整");
                At(Main.GameUpdateCount + (uint)SoulGauntletTrial.RestFrames);
                trial.PostUpdate();
            }
            check(!trial.Active && trial.LastOutcome.Contains("通过") && trial.Clears == 0, "专服确认三波完成，角色成绩等待拥有端落地");

            Main.netMode = NetmodeID.MultiplayerClient;
            Main.myPlayer = 0;
            trial.OnEnterWorld();
            Snapshot(40, 2, 0, true, 120, 0, 0);
            check(trial.Active && trial.Resting && trial.Wave == 2 && trial.SecondsLeft == 2, "个人回执恢复第二波休整倒计时");
            Snapshot(40, 2, 0, true, 0, 300, 9);
            check(trial.Active && trial.Clears == 0, "结构不合法的提前通关不能产生角色成绩");
            Snapshot(40, 3, 0, false, 0, 330, 9);
            Snapshot(40, 3, 0, false, 0, 330, 9);
            Snapshot(40, 1, 2, false, 600, 0, 0);
            check(trial.Clears == 1 && trial.BestFrames == 330 && !trial.Active, "同一结算只保存一次并拒绝旧状态复活场次");
            trial.OnEnterWorld();
            check(!trial.Active && trial.Clears == 1 && trial.BestFrames == 330, "进入世界清普通连战运行态但保留既有成绩");
        }
        finally
        {
            foreach (var projectile in Main.projectile) projectile.active = false;
            foreach (var npc in Main.npc) npc.active = false;
            Clock.SetValue(null, oldClock);
            Main.player[0] = oldOwner; Main.player[1] = oldGuest;
            Main.GameViewMatrix = oldView; Main.rand = oldRand; Main.screenPosition = oldScreen;
            Main.netMode = oldMode; Main.myPlayer = oldLocal; Main.mouseX = oldX; Main.mouseY = oldY;
        }
    }

    private static NPC[] Foes(int owner) => Main.npc.Where(n => n.active && n.ModNPC is SoulGauntletFoe && n.ai[0] == owner).ToArray();

    private static bool BlocksStrike(int npc, int player)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((short)npc);
        stream.Position = 0;
        var reader = new BinaryReader(stream);
        byte message = MessageID.DamageNPC;
        bool blocked = ModContent.GetInstance<SoulTrialCombat>().HijackGetData(ref message, ref reader, player);
        return stream.Position == 0 ? blocked : throw new InvalidOperationException("连战过滤改变了原版包的读取位置");
    }

    private static void Snapshot(long id, byte wave, byte remaining, bool resting, ushort frames, ushort score, byte outcome) => Packet(256, 6, w =>
    {
        w.Write(id); w.Write(wave); w.Write(remaining); w.Write(resting); w.Write(frames); w.Write(score);
        w.Write(960f); w.Write(640f); w.Write(outcome);
    });

    private static void Packet(int sender, byte operation, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)17);
        writer.Write(operation);
        payload(writer);
        stream.Position = 0;
        ModContent.GetInstance<global::ZenithReborn.ZenithReborn>().HandlePacket(new BinaryReader(stream), sender);
    }
}
