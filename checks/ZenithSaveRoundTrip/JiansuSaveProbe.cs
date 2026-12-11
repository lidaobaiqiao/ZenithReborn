using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithSaveRoundTrip;

public sealed partial class SaveRoundTripProbe
{
    private const string PositionsKey = "jiansuPositions";
    private sealed record SavedPosition(int Slot, float X, float Y);

    private object ReadJiansuProgress(Player player)
    {
        if (Environment.GetEnvironmentVariable("ZENITH_SAVE_ROUNDTRIP_JIANSU") != "1") return null;

        // 探针编译于阶段 B 包，阶段 C 才存在坐标设置入口。
        var setter = typeof(SoulItem).GetMethod("TrySetJiansuPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        var souls = Enumerable.Range(0, 2).Select(index => (SoulItem)player.inventory[index].ModItem).ToArray();
        SavedPosition[][] before = souls.Select(ReadPositions).ToArray();
        string[] originalSoulTags = souls.Select(OriginalSoulTagHash).ToArray();
        if (Phase == "upgrade")
        {
            if (setter == null || before.Any(positions => positions.Length > 0))
                throw new InvalidOperationException("升级阶段没有从无坐标的原生角色档开始");
            int[] allSlots = [.. Enumerable.Range(0, 17), .. Enumerable.Range(5, 6).Select(SoulItem.SupportSlotId), 34, 35, 36];
            for (int i = 0; i < allSlots.Length; i++)
                Place(souls[0], allSlots[i], new(i / 25f, (25 - i) / 25f));
            Place(souls[1], 0, new(.25f, .625f));
            Place(souls[1], 34, new(.8125f, .5f));
        }
        return new { supported = setter != null, before, positions = souls.Select(ReadPositions).ToArray(), originalSoulTags };

        void Place(SoulItem soul, int slot, Vector2 point)
        {
            if (setter.Invoke(soul, [slot, point]) is not true)
                throw new InvalidOperationException("无法写入剑位坐标：" + slot);
        }
    }

    private static SavedPosition[] ReadPositions(SoulItem soul)
    {
        var tag = new TagCompound();
        soul.SaveData(tag);
        return tag.GetList<TagCompound>(PositionsKey)
            .Select(row => new SavedPosition(row.GetInt("slot"), row.GetFloat("x"), row.GetFloat("y"))).ToArray();
    }

    private static string OriginalSoulTagHash(SoulItem soul)
    {
        var tag = new TagCompound();
        soul.SaveData(tag);
        tag.Remove(PositionsKey);
        using var stream = new MemoryStream();
        TagIO.ToStream(tag, stream, false);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
}
