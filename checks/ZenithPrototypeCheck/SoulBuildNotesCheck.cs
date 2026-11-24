using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 用真实剑魂、角色数据和物品引用验证配阵记录，避免把计划变成第二套仓库。
internal static class SoulBuildNotesCheck
{
    internal static void Run(Action<bool, string> check)
    {
        var player = new Player();
        var book = player.GetModPlayer<SoulBuildNotes>();
        var soul = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        var other = (SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        var starter = new Item(ItemID.WoodenSword);
        var support = new Item(ItemID.Gladius);
        var legacy = new Item(ItemID.BoneSword);
        player.inventory[0] = soul.Item;
        player.inventory[1] = other.Item;
        soul.Hosts[0] = starter;
        soul.SupportHosts[0] = support;
        soul.Hosts[10] = legacy;

        check(!book.Record(soul, 0), "未附着剑魂不能记录尚未生效的配阵");
        soul.Attached = true;
        check(!book.Record(soul, -1) && !book.Record(soul, SoulBuildNotes.PlansPerSoul), "超出范围的配阵编号不能写入");
        int damage = starter.damage, prefix = starter.prefix;
        check(book.Record(soul, 0), "有有效寄宿时可记录配阵");
        var plan = book.Read(soul, 0);
        check(plan.Select(slot => slot.Slot).SequenceEqual(new[] { 0, 10 }), "只记有效主攻与支援，不收录取回位物品");
        check(SoulBuildNotes.Compare(soul, player, plan).All(status => status == SoulBuildAvailability.InPlace), "当前有效寄宿都显示已就位");
        check(ReferenceEquals(soul.Hosts[0], starter) && ReferenceEquals(soul.SupportHosts[0], support) &&
            ReferenceEquals(soul.Hosts[10], legacy) && starter.damage == damage && starter.prefix == prefix,
            "记录及对比不修改物品、词缀、伤害或旧档取回位");

        soul.Hosts[0] = new Item();
        player.inventory[2] = starter;
        check(SoulBuildNotes.Compare(soul, player, plan).SequenceEqual(new[] { SoulBuildAvailability.Backpack, SoulBuildAvailability.Paused }),
            "退出族门槛后暂停武器保留，取回的主攻显示在随身剑库");
        soul.SupportHosts[0] = new Item();
        soul.Hosts[10] = support;
        check(SoulBuildNotes.Compare(soul, player, plan)[1] == SoulBuildAvailability.OtherSlot, "旧物取回位可提示位置，但不会显示已就位");
        soul.Hosts[10] = legacy;
        other.Attached = true;
        other.Hosts[0] = support;
        check(SoulBuildNotes.Compare(soul, player, plan)[1] == SoulBuildAvailability.OtherSoul, "可发现寄宿在随身另一枚剑魂的实际武器");
        check(book.Record(other, 0) && book.Read(other, 0)[0].Weapon != plan[0].Weapon, "同编号的笔记按剑魂身份隔离");

        other.Hosts[0] = new Item();
        check(SoulBuildNotes.Compare(soul, player, plan)[1] == SoulBuildAvailability.Missing, "两枚剑魂及随身剑库均缺剑时显示未找到");
        check(!book.Record(soul, 0) && book.Read(soul, 0).SequenceEqual(plan), "清空当前武器不会覆盖已记录方案");
        soul.Hosts[0] = starter;
        player.inventory[2] = new Item();
        check(book.Record(soul, 1) && book.Read(soul, 1).Count == 1 && book.Read(soul, 0).Count == 2, "同一剑魂的另一套方案独立保存");

        var tag = new TagCompound();
        book.SaveData(tag);
        using var stream = new MemoryStream();
        TagIO.ToStream(tag, stream, false);
        stream.Position = 0;
        var loaded = new Player().GetModPlayer<SoulBuildNotes>();
        loaded.LoadData(TagIO.FromStream(stream, false));
        check(loaded.Read(soul, 0).SequenceEqual(plan) && loaded.Read(other, 0).Count == 1 && loaded.Read(soul, 1).Count == 1,
            "角色标签经实际二进制序列化后，保留多魂多方案与真实剑位编号");
        loaded.LoadData(new TagCompound());
        check(loaded.Read(soul, 0).Count == 0, "旧角色没有配阵笔记字段时正常加载");
    }
}
