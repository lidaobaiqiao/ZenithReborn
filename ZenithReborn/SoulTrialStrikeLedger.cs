using Terraria;

namespace ZenithReborn;

// 服务器将拥有端命中报告与近期原版受击、NPC出生令牌和服务器剑体姿态对照。
internal sealed class SoulTrialStrikeLedger
{
    private const uint Window = 30;
    private const int Capacity = 256;
    private readonly Dictionary<long, uint> strikes = [];

    public void Clear() => strikes.Clear();
    public void Consume(long token) => strikes.Remove(token);

    public void Observe(NPC target)
    {
        long token = target.GetGlobalNPC<CavernSwordTarget>().Token;
        if (token <= 0) return;
        uint now = Main.GameUpdateCount;
        if (strikes.Count >= Capacity)
            foreach (long key in strikes.Where(pair => now - pair.Value > Window).Select(pair => pair.Key).ToArray()) strikes.Remove(key);
        if (strikes.Count < Capacity || strikes.ContainsKey(token)) strikes[token] = now;
    }

    public bool TryMatch(Player player, string soulId, int identity, int index, long token,
        out Projectile projectile, out SoulSource source, out NPC target)
    {
        projectile = null;
        source = null;
        target = null;
        if (index < 0 || index >= Main.maxNPCs || token <= 0 || !strikes.TryGetValue(token, out uint tick) || Main.GameUpdateCount - tick > Window) return false;
        target = Main.npc[index];
        if (target.GetGlobalNPC<CavernSwordTarget>().Token != token) return false;
        projectile = Main.projectile.FirstOrDefault(p => p.active && p.owner == player.whoAmI && p.identity == identity && SoulPrimaryCombat.IsPrimary(p));
        if (projectile == null || projectile.damage <= 0 || projectile.ModProjectile.CanDamage() == false) return false;
        source = projectile.GetGlobalProjectile<SoulSource>();
        if (!source.ServerAcceptedPrimary || source.SoulId != soulId || source.SourceWeapon != (int)projectile.ai[0] || SoulPrimaryCombat.IsThinbladeDisabled(projectile) ||
            SoulPrimaryCombat.IsRetired(projectile) || projectile.ModProjectile.CanHitNPC(target) == false) return false;
        var contact = target.Hitbox;
        contact.Inflate(64, 64);
        return projectile.ModProjectile.Colliding(projectile.Hitbox, contact) == true;
    }
}
