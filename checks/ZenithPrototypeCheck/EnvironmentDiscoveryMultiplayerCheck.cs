using System.Text.Json;
using Microsoft.Xna.Framework;
using MonoMod.RuntimeDetour;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 基准场景预置流血；实战场景等待双方实体剑碰撞产生各自的流血后再观察正常世界帧。
public sealed class EnvironmentDiscoveryMultiplayerCheck : ModSystem
{
    private readonly MultiplayerFixtureSession session = new();
    private bool ready, entering, finished, seeded, positiveRegenDamage, feedback, vanillaFireObserved, directStrike;
    private int slot = -1, natural, ownerMask, observerMask;
    private ulong seededAt, diedAt;
    private ulong lastShot, finishingAt;
    private ulong quietSince;
    private float ownerBleed, observerBleed;
    private int shots, healthBeforeFinish;
    private bool finalStrikeSeen, finalWithoutInteraction, finalFromNetwork;
    private int finalStrikeDamage;
    private readonly HashSet<int> pendingAttackTypes = [];
    private Hook strikeHook;
    private delegate int StrikeOriginal(NPC npc, NPC.HitInfo hit, bool fromNet, bool noPlayerInteraction);
    private delegate int StrikeObserver(StrikeOriginal original, NPC npc, NPC.HitInfo hit, bool fromNet, bool noPlayerInteraction);
    private int segment = -1;
    private Vector2 targetPosition;
    private bool Enabled => Environment.GetEnvironmentVariable("ZENITH_ENVIRONMENT_DISCOVERY_MP") == "1" && session.Enabled;
    private static bool Combat => Environment.GetEnvironmentVariable("ZENITH_ENVIRONMENT_DISCOVERY_COMBAT") == "1";
    private static string Probe => Environment.GetEnvironmentVariable("ZENITH_ENVIRONMENT_DISCOVERY_PROBE") ?? "";
    private static bool Mixed => Probe == "mixed";
    private static bool Direct => Probe == "direct";
    private static bool Reverse => Probe == "segment-reverse";
    private static bool Segmented => Reverse || Environment.GetEnvironmentVariable("ZENITH_ENVIRONMENT_DISCOVERY_SEGMENT") == "1";
    private static int Initial => EnvironmentRules.Bit(SwordEnvironment.Crimson) | (Combat
        ? EnvironmentRules.Bit(SwordEnvironment.Underground) | EnvironmentRules.Bit(SwordEnvironment.Caverns) : 0);
    private static Vector2 Anchor => new(Main.spawnTileX * 16, Main.spawnTileY * 16 - 315);

    public override void Load()
    {
        if (!Main.dedServ) Main.OnPreDraw += Connect;
        else if (Enabled)
            strikeHook = new Hook(typeof(NPC).GetMethod(nameof(NPC.StrikeNPC), [typeof(NPC.HitInfo), typeof(bool), typeof(bool)]),
                (StrikeObserver)ObserveFinalStrike);
    }
    public override void Unload()
    {
        Main.OnPreDraw -= Connect;
        strikeHook?.Dispose();
    }

    private int ObserveFinalStrike(StrikeOriginal original, NPC npc, NPC.HitInfo hit, bool fromNet, bool noPlayerInteraction)
    {
        bool target = npc.active && npc.whoAmI == slot;
        int dealt = original(npc, hit, fromNet, noPlayerInteraction);
        if (target && !npc.active && npc.life <= 0)
        {
            finalStrikeSeen = true;
            finalWithoutInteraction = noPlayerInteraction;
            finalFromNetwork = fromNet;
            finalStrikeDamage = hit.Damage;
        }
        return dealt;
    }

    public override void OnWorldLoad()
    {
        if (!Enabled) return;
        ready = true;
        if (Main.dedServ) { Netplay.UseUPNP = false; Netplay.SaveOnServerExit = false; }
    }

    private void Connect(GameTime time)
    {
        if (!Enabled || entering || !Main.gameMenu || Main.menuMode != 0) return;
        try { entering = true; session.Connect("ED_"); }
        catch (Exception exception) { Fail(exception); }
    }

    public override void PostUpdateEverything()
    {
        if (!Enabled || finished || (Main.dedServ ? !ready : Main.gameMenu)) return;
        try
        {
            if (Main.dedServ) UpdateServer();
            else UpdateClient();
        }
        catch (Exception exception) { Fail(exception); }
    }

    private void UpdateServer()
    {
        Player owner = FindPlayer("owner"), observer = FindPlayer("observer");
        if (owner == null || observer == null || Held(owner, "owner") is not SoulItem ownerSoul ||
            Held(observer, "observer") is not SoulItem observerSoul) return;
        ownerMask = ownerSoul.EnvironmentCollection;
        observerMask = observerSoul.EnvironmentCollection;
        if (!seeded)
        {
            natural = owner.GetModPlayer<EnvironmentPlayer>().NaturalMask & ~Initial;
            if (natural == 0 || ownerMask != Initial || observerMask != Initial)
            {
                if (Main.GameUpdateCount % 30 == 0) Write(false, "awaiting-environment");
                return;
            }
            targetPosition = Combat ? Anchor + new Vector2(154, -18) : owner.Center + new Vector2(128, Segmented ? 144 : -56);
            slot = NPC.NewNPC(new EntitySource_Misc("EnvironmentDiscoveryFixture"), (int)targetPosition.X, (int)targetPosition.Y,
                Combat ? NPCID.Mimic : Segmented && !Reverse ? NPCID.GiantWormHead : NPCID.BlueSlime, Start: Reverse ? 40 : 0);
            if (slot >= Main.maxNPCs) throw new InvalidOperationException("无法生成环境验证目标");
            NPC target = Main.npc[slot];
            if (!Combat && !Segmented)
            {
                if (!Direct) target.life = 1;
                SeedBleed(target, owner, ownerSoul);
                if (Mixed) target.AddBuff(BuffID.OnFire, 240);
            }
            target.netUpdate = true;
            seeded = true;
            seededAt = Main.GameUpdateCount;
            Write(false, "observing");
            return;
        }
        NPC npc = Main.npc[slot];
        if (npc.active)
        {
            if (Segmented) ObserveSegment(npc, owner, ownerSoul);
            else positiveRegenDamage |= npc.lifeRegen < 0;
            if (Mixed) vanillaFireObserved |= npc.onFire && npc.lifeRegen < 0;
            if (Direct && positiveRegenDamage && !directStrike)
            {
                // 等真实世界完成本帧持续伤害更新，随后用另一玩家的直接攻击结束同一 NPC。
                healthBeforeFinish = npc.life;
                directStrike = true;
                finishingAt = Main.GameUpdateCount;
                npc.PlayerInteraction(observer.whoAmI);
                var hit = npc.CalculateHitInfo(npc.life + npc.defense + 100, 0, false, 0f, DamageClass.Melee, false);
                npc.StrikeNPC(hit);
                NetMessage.SendStrikeNPC(npc, hit);
            }
            if (Combat) ObserveCombat(npc, owner, ownerSoul, observer, observerSoul);
            // 矿石飞剑的集结和飞行长于主攻，实战场景给两段及稳态观察留足世界帧。
            if (Main.GameUpdateCount - seededAt > (Combat ? 320ul : 180ul)) Complete(false);
            return;
        }
        if (diedAt != 0) return;
        diedAt = Main.GameUpdateCount;
        Complete(positiveRegenDamage && diedAt > seededAt && npc.life <= 0 &&
            ownerMask == (Direct ? Initial : Initial | natural) && observerMask == (Combat ? Initial | natural : Initial) &&
            (!Combat || finishingAt > 0 && diedAt > finishingAt && ownerBleed > 0 && observerBleed > 0) &&
            (!Segmented || segment >= 0 && diedAt > finishingAt) && (!Mixed || vanillaFireObserved) &&
            (!Direct || directStrike && healthBeforeFinish > 0) && (!Reverse || segment < slot) &&
            finalStrikeSeen && finalWithoutInteraction != Direct);
    }

    private static void SeedBleed(NPC target, Player player, SoulItem soul)
    {
        var mark = target.GetGlobalNPC<EnvironmentTarget>().Get(player.whoAmI, soul.SoulId);
        mark.Bleed = 20;
        mark.Expires = Main.GameUpdateCount + 180;
    }

    private void ObserveSegment(NPC root, Player owner, SoulItem soul)
    {
        if (segment >= 0)
        {
            positiveRegenDamage |= Main.npc[segment].lifeRegen < 0;
            return;
        }
        NPC body;
        if (Reverse)
        {
            // 保证先更新分节再更新生命根；用真实 NPC 共享生命，分节关系由隔离夹具设置。
            int index = NPC.NewNPC(new EntitySource_Misc("EnvironmentDiscoveryReverse"), (int)root.Center.X + 32,
                (int)root.Center.Y, NPCID.BlueSlime);
            if (index >= root.whoAmI) throw new InvalidOperationException("无法建立先分节后根节点的更新顺序");
            body = Main.npc[index];
            body.realLife = root.whoAmI;
            body.aiStyle = -1;
            body.netUpdate = true;
        }
        else body = Main.npc.FirstOrDefault(npc => npc.active && npc.type == NPCID.GiantWormBody && npc.realLife == root.whoAmI);
        if (body == null) return;
        segment = body.whoAmI;
        healthBeforeFinish = root.life;
        root.life = 1;
        root.netUpdate = true;
        SeedBleed(body, owner, soul);
        finishingAt = Main.GameUpdateCount;
        Write(false, "finishing");
    }

    private void ObserveCombat(NPC npc, Player owner, SoulItem ownerSoul, Player observer, SoulItem observerSoul)
    {
        npc.Center = targetPosition;
        npc.velocity = Vector2.Zero;
        var target = npc.GetGlobalNPC<EnvironmentTarget>();
        ownerBleed = target.Find(owner.whoAmI, ownerSoul.SoulId)?.Bleed ?? 0;
        observerBleed = target.Find(observer.whoAmI, observerSoul.SoulId)?.Bleed ?? 0;
        if ((Main.GameUpdateCount - seededAt) % 8 == 0 && finishingAt == 0) Write(false, "observing");
        if (finishingAt != 0 || ownerBleed <= 0 || observerBleed <= 0) return;
        bool pending = false;
        foreach (Projectile projectile in Main.ActiveProjectiles)
        {
            if ((projectile.owner != owner.whoAmI && projectile.owner != observer.whoAmI) ||
                !projectile.friendly || projectile.damage <= 0) continue;
            pending = true;
            pendingAttackTypes.Add(projectile.type);
        }
        if (pending) { quietSince = 0; return; }
        if (quietSince == 0) quietSince = Main.GameUpdateCount;
        if (Main.GameUpdateCount - quietSince < 12) return;
        // 主攻与其附属弹体都已离场，给在途结算留出时间后才缩短剩余生命。
        healthBeforeFinish = npc.life;
        npc.life = 1;
        npc.netUpdate = true;
        finishingAt = Main.GameUpdateCount;
        Write(false, "finishing");
    }

    private void UpdateClient()
    {
        Player player = Main.LocalPlayer;
        if (Combat)
        {
            player.Center = Anchor;
            player.velocity = Vector2.Zero;
            player.immune = true;
            player.immuneTime = 30;
            if (Main.GameUpdateCount % 6 == 0) NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
        }
        if (!seeded)
        {
            var soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
            soul.SoulId = session.SoulId(session.Role);
            soul.Attached = true;
            soul.EnvironmentCollection = Initial;
            soul.SetEnvironmentDomain(SwordEnvironment.Crimson);
            if (Combat)
            {
                soul.Hosts[0] = new Item(ItemID.IronBroadsword);
                soul.Kills = SoulProgress.All;
                soul.Cores = 63;
                soul.Seals = SoulCurses.All;
                soul.RefreshStats();
            }
            player.inventory[0] = soul.Item;
            player.selectedItem = 0;
            NetMessage.SendData(MessageID.SyncEquipment, number: player.whoAmI, number2: 0);
            NetMessage.SendData(MessageID.PlayerControls, number: player.whoAmI);
            seeded = true;
        }
        if (Held(player, session.Role) is not SoulItem held) return;
        feedback |= Main.combatText.Any(combat => combat.active && combat.text.StartsWith("发现：", StringComparison.Ordinal));
        string path = Path.Combine(session.Output, "server.json");
        if (!File.Exists(path)) return;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(input); }
        catch (JsonException) { return; }
        using (doc)
        {
            var report = doc.RootElement;
            string state = report.GetProperty("state").GetString();
            if (state != "completed")
            {
                if (Combat && state == "observing" && report.GetProperty(session.Role == "owner" ? "ownerBleed" : "observerBleed").GetSingle() <= 0)
                    Attack(player, held, report.GetProperty("slot").GetInt32());
                return;
            }
            if (diedAt == 0) diedAt = Main.GameUpdateCount;
            natural = report.GetProperty("natural").GetInt32();
        }
        // 等待物品同步和定向文字都有机会到达，再判定观察者阴性结果。
        if (Main.GameUpdateCount - diedAt < 60) return;
        bool owner = session.Role == "owner";
        ownerMask = owner ? held.EnvironmentCollection : 0;
        observerMask = owner ? 0 : held.EnvironmentCollection;
        if (Direct) Complete((owner ? ownerMask : observerMask) == Initial && !feedback);
        else if (Combat) Complete((owner ? ownerMask : observerMask) == (Initial | natural) && feedback && shots > 0);
        else Complete(owner ? ownerMask == (Initial | natural) && feedback : observerMask == Initial && !feedback);
    }

    private void Attack(Player player, SoulItem soul, int index)
    {
        if (index < 0 || index >= Main.maxNPCs || Main.GameUpdateCount < lastShot + 45 && shots > 0) return;
        NPC npc = Main.npc[index];
        if (!npc.active || npc.type != NPCID.Mimic) return;
        Vector2 adjustment = npc.Center - Main.MouseWorld;
        Main.mouseX += (int)MathF.Round(adjustment.X);
        Main.mouseY += (int)MathF.Round(adjustment.Y);
        if (soul.EmitBlade(player, soul.Hosts[0], 0, 1) < 0) return;
        lastShot = Main.GameUpdateCount;
        shots++;
    }

    private Player FindPlayer(string role) => Main.player.FirstOrDefault(player => player.active && player.name == "ED_" + role);
    private SoulItem Held(Player player, string role) => player.HeldItem.ModItem is SoulItem soul && soul.SoulId == session.SoulId(role) ? soul : null;

    private void Complete(bool passed) { finished = true; Write(passed, "completed"); }

    private void Write(bool passed, string state)
    {
        using var file = new FileStream(Path.Combine(session.Output, session.Role + ".json"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        JsonSerializer.Serialize(file, new { passed, state, role = session.Role, packageSha256 = session.PackageHash,
            natural, ownerMask, observerMask, seededAt, diedAt, positiveRegenDamage, feedback, slot,
            combat = Combat, segmented = Segmented, probe = Probe, segment, ownerBleed, observerBleed, shots, finishingAt, healthBeforeFinish,
            vanillaFireObserved, directStrike, quietSince, pendingAttackTypes, finalStrikeSeen, finalWithoutInteraction, finalFromNetwork,
            finalStrikeDamage });
    }

    private void Fail(Exception exception)
    {
        finished = true;
        session.Fail(exception);
        if (!Main.dedServ) Main.instance.Exit();
    }
}
