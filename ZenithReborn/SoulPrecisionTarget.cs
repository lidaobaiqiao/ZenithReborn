using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace ZenithReborn;

public sealed class SoulPrecisionTarget : ModNPC
{
    public const int Size = 48;
    public override string Texture => "Terraria/Images/NPC_" + NPCID.TargetDummy;
    internal int Owner => (int)NPC.ai[0];
    internal int Number => (int)NPC.ai[1] + 1;
    internal long Attempt { get; private set; }
    private SoulPrecisionTrial Trial => Main.player[Owner].GetModPlayer<SoulPrecisionTrial>();
    internal bool IsPresent => NPC.active && ReferenceEquals(Main.npc[NPC.whoAmI].ModNPC, this);

    internal void Assign(long attempt) => Attempt = attempt;
    internal bool AllowsStrike(int player) => player == Owner && Trial.CanFight(this);

    public override void SendExtraAI(BinaryWriter writer) => writer.Write(Attempt);
    public override void ReceiveExtraAI(BinaryReader reader)
    {
        long attempt = reader.ReadInt64();
        if (Main.netMode == NetmodeID.MultiplayerClient && attempt > 0) Attempt = attempt;
    }

    public override void SetStaticDefaults() => NPCID.Sets.ImmuneToAllBuffs[Type] = true;

    public override void SetDefaults()
    {
        NPC.width = NPC.height = Size;
        NPC.lifeMax = 9999;
        NPC.damage = 0;
        NPC.aiStyle = -1;
        NPC.noGravity = true;
        NPC.noTileCollide = true;
        NPC.lavaImmune = true;
        NPC.knockBackResist = 0;
        NPC.SpawnedFromStatue = true;
        NPC.HideStrikeDamage = true;
    }

    public override bool CheckActive() => false;
    public override bool PreKill() => false;
    public override bool CanHitPlayer(Player target, ref int cooldownSlot) => false;
    public override bool CanBeHitByNPC(NPC attacker) => false;
    public override bool? CanBeHitByItem(Player player, Item item) => false;
    public override bool? CanBeHitByProjectile(Projectile projectile) => Trial.Accepts(this, projectile) ? null : false;

    public override void ModifyHitByProjectile(Projectile projectile, ref NPC.HitModifiers modifiers) => modifiers.SetMaxDamage(1);

    public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
    {
        NPC.life = NPC.lifeMax;
        if (damageDone > 0 && Main.netMode != NetmodeID.Server) Trial.Hit(this, projectile);
    }

    public override void HitEffect(NPC.HitInfo hit)
    {
        if (Main.netMode != NetmodeID.Server) return;
        NPC.life = NPC.lifeMax;
        if (hit.Damage == 1 && NPC.lastInteraction == Owner) Trial.ObserveStrike(this);
    }

    internal void Despawn()
    {
        NPC.active = false;
        if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
    }

    public override void AI()
    {
        if (Main.netMode != NetmodeID.MultiplayerClient && !Trial.Contains(this)) Despawn();
    }

    public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
    {
        bool marked = Trial.IsFocused(this);
        var rim = marked ? new Color(255, 206, 113) : new Color(106, 155, 179);
        var body = marked ? new Color(77, 47, 29) : new Color(19, 37, 47);
        var pixel = TextureAssets.MagicPixel.Value;
        Vector2 center = NPC.Center - screenPos;
        var rect = new Rectangle((int)center.X - Size/2, (int)center.Y - Size/2, Size, Size);
        var source = new Rectangle(0, 0, 1, 1);
        spriteBatch.Draw(pixel, rect, source, rim);
        rect.Inflate(-3, -3);
        spriteBatch.Draw(pixel, rect, source, body);
        Utils.DrawBorderString(spriteBatch, Number.ToString(), center, Color.White, 1f, .5f, .5f);
        if (marked) Utils.DrawBorderString(spriteBatch, "▼", center - new Vector2(0, 37), rim, .85f, .5f, .5f);
        return false;
    }
}
