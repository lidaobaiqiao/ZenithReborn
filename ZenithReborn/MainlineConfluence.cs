using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 泰拉核心的一次合流尝试；只管出生许可、计时和派发，不接管原生AI或主攻来源。
public sealed class MainlineConfluence
{
    private bool authorizationKnown;
    public int Age { get; private set; }
    public bool Enabled { get; private set; }
    public bool Spent { get; private set; }

    public void Initialize(bool enabled)
    {
        // 出生许可一旦已知只能收紧；重复初始化不能清除年龄/已消费状态或重新授权。
        Enabled = authorizationKnown ? Enabled && enabled : enabled;
        authorizationKnown = true;
    }

    public void PostAI(Projectile projectile, MainlineSwordPayload payload)
    {
        Age = Math.Min(255, Age + 1);
        if (Spent || Age < MainlineSwordRules.EchoDelay) return;
        // 到节点先消费尝试，组合失效、碰墙、弹幕池不足等失败都不在后续补发。
        Spent = true;
        if (projectile == null) return;
        bool owner = Main.netMode != NetmodeID.Server && projectile.owner >= 0 &&
            projectile.owner < Main.maxPlayers && projectile.owner == Main.myPlayer;
        if (owner) projectile.netUpdate = true;
        // 旁观端只推进同一时钟；核心以外的角色和支援射弹永远不能再次合流。
        if (!owner || !Enabled || payload.Role != MainlineSwordRole.TerraCore || payload.Support ||
            payload.Basis <= 0 || !projectile.active || projectile.damage <= 0 || projectile.localAI[1] != 0) return;

        var source = projectile.GetGlobalProjectile<SoulSource>();
        if (source.SourceWeapon != ItemID.TerraBlade || !source.TryResolve(projectile, out var player, out var soul) ||
            player.whoAmI != Main.myPlayer || !MainlineSwordRules.HasConfluence(soul)) return;
        // 基础D只认出生快照；不从当前半伤、玩家面板或两把真剑重算。
        Vector2 velocity = projectile.velocity;
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y)) return;
        Vector2 direction = velocity.SafeNormalize(Vector2.UnitX * (player.direction < 0 ? -1 : 1));
        MainlineSwordSpecial.SpawnEcho(projectile, payload.Basis,
            direction.RotatedBy(-MainlineSwordRules.EchoSpread) * MainlineSwordRules.TerraSpeed);
        MainlineSwordSpecial.SpawnEcho(projectile, payload.Basis,
            direction.RotatedBy(MainlineSwordRules.EchoSpread) * MainlineSwordRules.TerraSpeed);
    }

    public void Write(BinaryWriter writer)
    {
        writer.Write(Enabled);
        writer.Write((byte)Age);
        writer.Write(Spent);
    }

    public void Read(BinaryReader reader)
    {
        bool enabled, spent;
        int age;
        try { enabled = reader.ReadBoolean(); age = reader.ReadByte(); spent = reader.ReadBoolean(); }
        catch (Exception exception) when (exception is IOException or FormatException)
        {
            // 残缺状态只关闭合流，不改变原生弹体伤害、原生AI或其他模块的状态。
            authorizationKnown = true; Enabled = false; Age = 255; Spent = true; return;
        }
        // 网络首次创建可能没有OnSpawn，首个完整状态可建立许可；已知Born=false绝不被晚到true翻转。
        Enabled = authorizationKnown ? Enabled && enabled : enabled;
        authorizationKnown = true;
        Age = Math.Max(Age, age);
        // 节点已经过去的网络状态不在读取后补发，旧包也不能倒退已消费的尝试。
        Spent |= spent || Age >= MainlineSwordRules.EchoDelay;
    }
}
