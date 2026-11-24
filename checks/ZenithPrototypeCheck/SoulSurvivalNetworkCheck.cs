using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

internal static class SoulSurvivalNetworkCheck
{
    private static readonly FieldInfo Clock = typeof(Main).GetField("_gameUpdateCount", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly PropertyInfo Attempt = typeof(SoulSurvivalTrial).GetProperty("Attempt", BindingFlags.Instance | BindingFlags.NonPublic);
    private delegate int TextOriginal(Rectangle area, Color color, string text, bool dramatic, bool dot);
    private static int HeadlessText(TextOriginal original, Rectangle area, Color color, string text, bool dramatic, bool dot) =>
        Main.dedServ ? 100 : original(area, color, text, dramatic, dot);

    internal static void Run(Action<bool, string> check)
    {
        object oldClock = Clock.GetValue(null);
        var oldOwner = Main.player[0];
        var oldOther = Main.player[1];
        var oldView = Main.GameViewMatrix;
        var oldRand = Main.rand;
        var oldScreen = Main.screenPosition;
        int oldMode = Main.netMode, oldLocal = Main.myPlayer, oldX = Main.mouseX, oldY = Main.mouseY;
        float oldSpam = Netplay.Clients[0].SpamProjectile;
        using var text = new MonoMod.RuntimeDetour.Hook(
            typeof(CombatText).GetMethod(nameof(CombatText.NewText), [typeof(Rectangle), typeof(Color), typeof(string), typeof(bool), typeof(bool)]),
            typeof(SoulSurvivalNetworkCheck).GetMethod(nameof(HeadlessText), BindingFlags.NonPublic | BindingFlags.Static));
        try
        {
            var (player, soul) = EarlySwordCheck.Setup(ItemID.IronBroadsword, ItemID.Katana);
            player.position = new Vector2(960, 640);
            var trial = player.GetModPlayer<SoulSurvivalTrial>();
            Main.player[1] = new Player { whoAmI = 1, active = true, position = player.position };
            long Current() => (long)Attempt.GetValue(trial);
            void At(uint tick) => Clock.SetValue(null, tick);
            byte[] id = Guid.ParseExact(soul.SoulId, "N").ToByteArray();
            Main.netMode = NetmodeID.Server;
            Main.myPlayer = 255;
            At(1000);
            Packet(0, 0, w => w.Write(id));
            check(!trial.Active, "服务器拒绝未复生剑魂的生存请求");
            At(1021);
            soul.AwakeningMemory = true;
            Packet(1, 0, w => w.Write(id));
            check(!Main.player[1].GetModPlayer<SoulSurvivalTrial>().Active && !trial.Active, "请求按真实发送者与其持用剑魂验证");
            Packet(0, 0, w => w.Write(id));
            long first = Current();
            check(trial.Active && first > 0 && trial.SecondsLeft == 10 && trial.Round == 1, "服务端创建带独立身份的生存试炼");
            Packet(0, 0, w => w.Write(id));
            check(Current() == first && trial.Active, "重复请求维持原服务器场次");

            var blade = RemoteBlade(player, soul);
            var enemy = SpawnEnemy(player, 80, 600);
            blade.Center = enemy.Center;
            Report(0, first, 1, blade, enemy);
            check(trial.Hits == 0, "仅有接触报告而原版没有打击事件时不计分");
            VanillaStrike(enemy, 1, 20);
            Report(0, first, 1, blade, enemy);
            check(trial.Hits == 0, "旁观者造成的打击不能给本人的剑重复计分");
            int oldLife = enemy.life;
            VanillaStrike(enemy, 0, 20);
            Report(0, first + 1, 1, blade, enemy);
            Report(0, first, 2, blade, enemy);
            check(trial.Hits == 0 && enemy.life < oldLife, "真实受击后的错误尝试或错误段号也不能计分");
            blade.Center += new Vector2(400, 0);
            Report(0, first, 1, blade, enemy);
            check(trial.Hits == 0, "服务端命中复核拒绝远离该敌人的剑体");
            blade.Center = enemy.Center;
            Report(0, first, 1, blade, enemy);
            check(trial.Hits == 1, "合法首包实体剑、原版打击及服务器接触共同确认目标");
            Report(0, first, 1, blade, enemy);
            check(trial.Hits == 1, "同敌人报告重放不增加目标数");

            var expired = SpawnEnemy(player, 105, 600);
            VanillaStrike(expired, 0, 20);
            blade.Center = expired.Center;
            At(1052);
            Report(0, first, 1, blade, expired);
            check(trial.Hits == 1, "旧伤害观察过期后，即使同一出生目标仍不计分");

            var lethal = SpawnEnemy(player, 120, 1);
            blade.Center = lethal.Center;
            VanillaStrike(lethal, 0, 20);
            Report(0, first, 1, blade, lethal);
            check(!lethal.active && trial.Hits == 2, "原版致死打击保留近期出生令牌，异步确认仍能计分");
            player.Hurt(new Player.HurtInfo { Damage = 15, SourceDamage = 15, DamageSource = PlayerDeathReason.ByNPC(enemy.whoAmI) }, quiet: true);
            check(trial.HurtCount == 1 && player.statLife < 400, "服务器原版Hurt重放直接记录受伤");
            At(1621);
            trial.PostUpdate();
            check(trial.Active && trial.Round == 2 && trial.Hits == 0, "服务器独立推进段界并清理打击凭据");

            var flying = RemoteBlade(player, soul, flying: true);
            for (int round = 2; round <= 3; round++)
            {
                for (int target = 0; target < 2; target++)
                {
                    var npc = SpawnEnemy(player, 110 + 40 * target, 600);
                    flying.Center = npc.Center;
                    VanillaStrike(npc, 0, 20);
                    Report(0, first, round, flying, npc);
                }
                check(trial.Hits == 2, $"第{round}段实际飞刃类型通过首包来源与接触核验");
                At((uint)(1021 + round * SoulSurvivalTrial.RoundFrames));
                trial.PostUpdate();
            }
            check(!trial.Active && trial.LastOutcome.Contains("通过") && trial.Clears == 0, "多人由服务端结算并发布结果，专服不持久化客户端角色");

            Packet(0, 0, w => w.Write(id));
            long second = Current();
            Packet(1, 1, w => w.Write(second));
            Packet(0, 1, w => w.Write(first));
            check(second > first && trial.Active, "错玩家或旧场次的退出请求不能终止新场次");
            Packet(0, 1, w => w.Write(second));
            check(!trial.Active && trial.LastOutcome.Contains("退出"), "本人请求退出会清理服务器活动状态");
            At(2842);
            Packet(0, 0, w => w.Write(id));
            long third = Current();
            trial.PlayerDisconnect();
            check(third > second && !trial.Active && Current() == 0, "离线清理场次、临时凭据和请求节流");
            Packet(0, 0, w => w.Write(id));
            check(trial.Active && Current() > third, "同一玩家槽重新连接可开全新场次");
            trial.PlayerDisconnect();

            Main.netMode = NetmodeID.MultiplayerClient;
            Main.myPlayer = 0;
            Snapshot(first, 1, 0, 0, 600, 0);
            check(trial.Active && trial.SecondsLeft == 10 && trial.Clears == 0, "拥有端读取服务端快照用于倒计时与状态展示");
            Snapshot(first, 2, 2, 1, 0, 8);
            check(trial.Clears == 0 && trial.Active, "不完整的通关快照不会落地角色成绩");
            Snapshot(first, 3, 2, 1, 0, 8);
            Snapshot(first, 3, 2, 1, 0, 8);
            Snapshot(first, 1, 0, 0, 600, 0);
            check(!trial.Active && trial.Clears == 1 && trial.BestHurtCount == 1, "通关成绩只应用一次，后到旧状态不会复活场次");
            trial.OnEnterWorld();
            check(!trial.Active && trial.Clears == 1 && trial.HasTitle, "重新进世界保留已确认的个人成绩");
        }
        finally
        {
            foreach (var projectile in Main.projectile) projectile.active = false;
            foreach (var npc in Main.npc) npc.active = false;
            Clock.SetValue(null, oldClock);
            Main.player[0] = oldOwner;
            Main.player[1] = oldOther;
            Main.GameViewMatrix = oldView;
            Main.rand = oldRand;
            Main.netMode = oldMode;
            Main.myPlayer = oldLocal;
            Main.screenPosition = oldScreen;
            Main.mouseX = oldX;
            Main.mouseY = oldY;
            Netplay.Clients[0].SpamProjectile = oldSpam;
        }
    }

    private static Projectile RemoteBlade(Player owner, SoulItem soul, bool flying = false)
    {
        int slot = flying ? 1 : 0;
        Item host = soul.Hosts[slot];
        var projectile = new Projectile();
        projectile.SetDefaults(flying ? ModContent.ProjectileType<FlyingBladeShot>() : ModContent.ProjectileType<SoulBlade>());
        projectile.whoAmI = projectile.identity = 40 + slot;
        projectile.owner = owner.whoAmI;
        projectile.active = true;
        projectile.Center = owner.Center;
        projectile.damage = 30;
        projectile.ai[0] = host.type;
        Main.projectile[projectile.whoAmI] = projectile;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(soul.SoulId);
        writer.Write(0f);
        writer.Write(host.type);
        writer.Write(slot);
        writer.Write(slot);
        stream.Position = 0;
        projectile.GetGlobalProjectile<SoulSource>().ReceiveExtraAI(projectile, default, new BinaryReader(stream));
        if (!flying) projectile.ModProjectile.AI();
        return projectile;
    }

    private static NPC SpawnEnemy(Player owner, int distance, int health)
    {
        int index = NPC.NewNPC(owner.GetSource_Misc("ZenithSurvivalNetworkCheck"), (int)owner.Center.X + distance, (int)owner.Center.Y, NPCID.Zombie);
        var npc = Main.npc[index];
        npc.lifeMax = 600;
        npc.life = health;
        npc.defense = 0;
        npc.HideStrikeDamage = true;
        return npc;
    }

    private static void VanillaStrike(NPC npc, int player, int damage)
    {
        npc.PlayerInteraction(player);
        npc.StrikeNPC(new NPC.HitInfo { Damage = damage, SourceDamage = damage }, fromNet: true);
    }

    private static void Report(int sender, long attempt, int round, Projectile projectile, NPC target) => Packet(sender, 2, writer =>
    {
        writer.Write(attempt);
        writer.Write((byte)round);
        writer.Write(projectile.identity);
        writer.Write((short)target.whoAmI);
        writer.Write(target.GetGlobalNPC<CavernSwordTarget>().Token);
    });

    private static void Snapshot(long attempt, int round, int hits, int hurts, int frames, int outcome) => Packet(256, 3, writer =>
    {
        writer.Write(attempt);
        writer.Write((byte)round);
        writer.Write((byte)hits);
        writer.Write((byte)hurts);
        writer.Write((ushort)frames);
        writer.Write(970f);
        writer.Write(660f);
        writer.Write((byte)outcome);
    });

    private static void Packet(int sender, byte operation, Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)17);
        writer.Write(operation);
        write(writer);
        stream.Position = 0;
        ModContent.GetInstance<ZenithReborn.ZenithReborn>().HandlePacket(new BinaryReader(stream), sender);
    }
}
