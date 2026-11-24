using Microsoft.Xna.Framework;
using Terraria;

namespace ZenithReborn;

// 受地形限制的短斩以此计算可见端点，碰撞和绘制使用同一段可达距离。
internal static class EarlySwordTerrain
{
    internal static float ClearReach(Vector2 origin, Vector2 direction, float range)
    {
        if (Collision.SolidCollision(origin, 1, 1)) return 0;
        if (Collision.CanHitLine(origin, 1, 1, origin + direction * range, 1, 1)) return range;
        float clear = 0, blocked = range;
        for (int i = 0; i < 5; i++)
        {
            float distance = (clear + blocked) * .5f;
            if (Collision.CanHitLine(origin, 1, 1, origin + direction * distance, 1, 1)) clear = distance;
            else blocked = distance;
        }
        return clear;
    }
}
