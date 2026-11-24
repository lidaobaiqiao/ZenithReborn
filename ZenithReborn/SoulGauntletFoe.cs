using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

// 追击型保持压力，突进型先闪亮蓄势，再沿锁定方向冲出。
public sealed class SoulGauntletFoe : ModNPC
{
    internal const int Width = 34;
    internal const int Height = 48;
    private const int GraceFrames = 42;
    private const int WindupStart = 73;
    private const int DashStart = 100;
    private const int DashEnd = 122;
    private const int Cycle = 150;

    private int age;
    private bool Charger => NPC.ai[1] == 1;
    private int Motion => (age + 23 * (int)NPC.ai[3]) % Cycle;
    private int Owner => (int)NPC.ai[0];
    private SoulGauntletTrial Trial => Main.player[Owner].GetModPlayer<SoulGauntletTrial>();

    internal long Attempt { get; private set; }
    internal int Wave => (int)NPC.ai[2];
    internal bool Defeated { get; private set; }
    internal bool IsPresent => NPC.active && ReferenceEquals(Main.npc[NPC.whoAmI].ModNPC, this);
    public override string Texture => "Terraria/Images/NPC_" + NPCID.Wraith;

    public override void SetStaticDefaults()
    {
        Main.npcFrameCount[Type] = Main.npcFrameCount[NPCID.Wraith];
        NPCID.Sets.DontDoHardmodeScaling[Type] = true;
    }

    public override void SetDefaults()
    {
        NPC.width = Width;
        NPC.height = Height;
        NPC.lifeMax = 1800;
        NPC.damage = 52;
        NPC.defense = 14;
        NPC.knockBackResist = 0.18f;
        NPC.aiStyle = -1;
        NPC.noGravity = true;
        NPC.noTileCollide = true;
        NPC.lavaImmune = true;
        NPC.SpawnedFromStatue = true;
        NPC.HitSound = SoundID.NPCHit1;
        NPC.DeathSound = SoundID.NPCDeath6;
    }

    internal void Configure(long attempt, int wave, bool charger)
    {
        Attempt = attempt;
        ApplyStats(wave, charger);
        NPC.life = NPC.lifeMax;
        NPC.alpha = 140;
    }

    private void ApplyStats(int wave, bool charger)
    {
        NPC.SpawnedFromStatue = true;
        NPC.lifeMax = 1800 + (wave - 1) * 800 + (charger ? 0 : 550);
        NPC.defDamage = NPC.damage = 52 + (wave - 1) * 18 + (charger ? 12 : 0);
        NPC.defDefense = NPC.defense = 12 + wave * 3;
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(Attempt);
        writer.Write(age);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        long attempt = reader.ReadInt64();
        int authoritativeAge = reader.ReadInt32();
        if (Main.netMode != NetmodeID.MultiplayerClient || attempt <= 0 || Wave is < 1 or > SoulGauntletTrial.Waves) return;
        Attempt = attempt;
        age = Math.Clamp(authoritativeAge, 0, SoulGauntletTrial.WaveFrames);
        ApplyStats(Wave, Charger);
    }

    public override bool CheckActive() => false;
    internal bool AllowsStrike(int player) => player == Owner && Trial.CanFight(this);
    public override bool? CanBeHitByItem(Player player, Item item) => false;
    public override bool CanBeHitByNPC(NPC attacker) => false;
    public override bool? CanBeHitByProjectile(Projectile projectile) => Trial.CanFight(this) && Trial.Accepts(projectile) ? null : false;
    public override bool CanHitPlayer(Player player, ref int cooldownSlot) => player.whoAmI == Owner && age >= GraceFrames && Trial.CanFight(this) &&
        Collision.CanHitLine(NPC.position, NPC.width, NPC.height, player.position, player.width, player.height);

    public override bool PreKill()
    {
        Defeated = Trial.CanFight(this) && (Main.netMode == NetmodeID.SinglePlayer || NPC.lastInteraction == Owner);
        return false;
    }

    internal void Despawn()
    {
        NPC.active = false;
        if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
    }

    public override void AI()
    {
        if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            age++;
            NPC.alpha = Math.Max(0, 140 - age * 5);
            return;
        }
        if (!Trial.Owns(this))
        {
            Despawn();
            return;
        }
        Player target = Main.player[Owner];
        age++;
        NPC.alpha = Math.Max(0, 140 - age * 5);
        // 服务器发送实体位置与突进节拍，旁观端保留实体并使用收到的速度呈现动作。
        if (Main.netMode == NetmodeID.Server && (age % 15 == 0 || Charger && Motion == DashStart)) NPC.netUpdate = true;
        Vector2 delta = target.Center - NPC.Center;
        NPC.spriteDirection = delta.X >= 0 ? 1 : -1;
        if (age < GraceFrames)
        {
            NPC.velocity *= .86f;
            return;
        }
        if (Charger && Motion >= WindupStart && Motion < DashEnd)
        {
            if (Motion < DashStart) NPC.velocity *= .86f;
            else if (Motion == DashStart) NPC.velocity = delta.SafeNormalize(Vector2.UnitX) * 12f;
            return;
        }

        float wave = NPC.ai[2];
        Vector2 destination = target.Center + new Vector2(0, MathF.Sin(age * .055f + NPC.ai[3]) * 46);
        float speed = (Charger ? 3.8f : 4.6f) + wave * .4f;
        NPC.velocity = Vector2.Lerp(NPC.velocity, (destination - NPC.Center).SafeNormalize(Vector2.Zero) * speed, .09f);
    }

    public override Color? GetAlpha(Color drawColor)
    {
        if (Charger && Motion >= WindupStart && Motion < DashStart) return new Color(250, 203, 133) * NPC.Opacity;
        return (Charger ? new Color(190, 166, 242) : new Color(147, 225, 229)) * NPC.Opacity;
    }

    public override void FindFrame(int frameHeight) => NPC.frame.Y = age / 8 % Main.npcFrameCount[Type] * frameHeight;
}
