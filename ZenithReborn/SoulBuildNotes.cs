using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ZenithReborn;

public readonly record struct SoulBuildSlot(int Slot, string Weapon, string Name);

public enum SoulBuildAvailability
{
    InPlace, Paused, OtherSlot, Backpack, OtherSoul, Missing
}

// 配阵笔记归角色保存，按剑魂身份分开。条目是剑位与武器名称，不持有物品。
public sealed class SoulBuildNotes : ModPlayer
{
    public const int PlansPerSoul = 3;
    private const int MaxSlots = 64;
    private readonly Dictionary<(string Soul, int Plan), IReadOnlyList<SoulBuildSlot>> plans = [];

    public IReadOnlyList<SoulBuildSlot> Read(SoulItem soul, int plan) =>
        plans.GetValueOrDefault((soul.SoulId, plan)) ?? [];

    public bool Record(SoulItem soul, int plan)
    {
        if (!soul.Attached || !ValidPlan(plan)) return false;
        var active = new HashSet<Item>(soul.Active.Concat(soul.Supports), ReferenceEqualityComparer.Instance);
        var slots = new List<SoulBuildSlot>();
        foreach (int slot in soul.VisibleSlotIds)
        {
            var item = soul.ItemAt(slot);
            if (!active.Contains(item) || !SoulItem.CanHost(item)) continue;
            string key = WeaponKey(item);
            if (key.Length > 0) slots.Add(new(slot, key, item.Name));
        }
        if (slots.Count == 0 || slots.Count > MaxSlots) return false;
        plans[(soul.SoulId, plan)] = slots.AsReadOnly();
        return true;
    }

    public static IReadOnlyList<SoulBuildAvailability> Compare(SoulItem soul, Player player, IReadOnlyList<SoulBuildSlot> slots)
    {
        var visible = soul.VisibleSlotIds.ToHashSet();
        var active = new HashSet<Item>(soul.Active.Concat(soul.Supports), ReferenceEqualityComparer.Instance);
        var stored = soul.Stored.Select(WeaponKey).ToHashSet();
        var backpack = player.inventory.Take(50).ToArray();
        var carried = backpack.Select(WeaponKey).ToHashSet();
        var inOtherSouls = backpack.Select(item => item.ModItem).OfType<SoulItem>()
            .Where(other => other.SoulId != soul.SoulId).SelectMany(other => other.Stored).Select(WeaponKey).ToHashSet();

        SoulBuildAvailability Locate(SoulBuildSlot slot)
        {
            // 同一槽位可能因门槛失效而暂停，保留武器但不标为已就位。
            if (visible.Contains(slot.Slot))
            {
                var item = soul.ItemAt(slot.Slot);
                if (WeaponKey(item) == slot.Weapon)
                    return soul.Attached && active.Contains(item) ? SoulBuildAvailability.InPlace : SoulBuildAvailability.Paused;
            }
            if (stored.Contains(slot.Weapon)) return SoulBuildAvailability.OtherSlot;
            if (carried.Contains(slot.Weapon)) return SoulBuildAvailability.Backpack;
            if (inOtherSouls.Contains(slot.Weapon)) return SoulBuildAvailability.OtherSoul;
            return SoulBuildAvailability.Missing;
        }

        return slots.Select(Locate).ToArray();
    }

    internal static int BackpackSlot(Player player, SoulBuildSlot slot) =>
        Enumerable.Range(0, 50).FirstOrDefault(i => WeaponKey(player.inventory[i]) == slot.Weapon && SoulItem.CanHost(player.inventory[i]), -1);

    internal static int HostedSlot(SoulItem soul, SoulBuildSlot slot) =>
        soul.VisibleSlotIds.FirstOrDefault(i => WeaponKey(soul.ItemAt(i)) == slot.Weapon, -1);

    internal static int CatalogueType(SoulBuildSlot slot) =>
        WeaponCatalogue.All.SelectMany(row => row.Types).FirstOrDefault(type => ItemID.Search.GetName(type) == slot.Weapon);

    private static string WeaponKey(Item item) => item.IsAir ? "" :
        item.ModItem?.FullName ?? (item.type < ItemID.Count ? ItemID.Search.GetName(item.type) ?? "" : "");

    private static bool ValidPlan(int plan) => plan is >= 0 and < PlansPerSoul;

    public override void SaveData(TagCompound tag)
    {
        if (plans.Count == 0) return;
        tag["plans"] = plans.Select(pair => new TagCompound {
            ["soul"] = pair.Key.Soul, ["plan"] = pair.Key.Plan,
            ["slots"] = pair.Value.Select(slot => new TagCompound {
                ["slot"] = slot.Slot, ["weapon"] = slot.Weapon, ["label"] = slot.Name
            }).ToList()
        }).ToList();
    }

    public override void LoadData(TagCompound tag)
    {
        plans.Clear();
        foreach (var row in tag.GetList<TagCompound>("plans"))
        {
            string soul = row.GetString("soul");
            int plan = row.GetInt("plan");
            if (soul.Length == 0 || !ValidPlan(plan)) continue;
            var slots = row.GetList<TagCompound>("slots").Take(MaxSlots)
                .Select(slot => new SoulBuildSlot(slot.GetInt("slot"), slot.GetString("weapon"), slot.GetString("label")))
                .Where(slot => slot.Slot >= 0 && slot.Slot is not (>= 17 and < 25) && slot.Weapon.Length > 0)
                .DistinctBy(slot => slot.Slot).ToList();
            if (slots.Count > 0) plans[(soul, plan)] = slots.AsReadOnly();
        }
    }
}
