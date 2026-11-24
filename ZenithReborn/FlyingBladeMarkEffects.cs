using Microsoft.Xna.Framework;
using Terraria;
using static ZenithReborn.FlyingBladePixels;

namespace ZenithReborn;

// 五枚印记在原位同时炸开。破开的波前向外扩张，外围刻度对应瞬时清算的实际范围。
internal static class FlyingBladeMarkEffects
{
    private static readonly Vector2[] Directions = [
        -Vector2.UnitY, new(.9510565f, -.3090170f), new(.5877853f, .8090170f),
        new(-.5877853f, .8090170f), new(-.9510565f, -.3090170f)
    ];

    internal static void Draw(Vector2 worldCenter, int tier, int age)
    {
        if (age < 0 || age >= FlyingBladeMarkBurst.Lifetime) return;
        Vector2 center = worldCenter - Main.screenPosition;
        float radius = FlyingBladeFamily.MarkBurstRadius(tier);
        float phase = Math.Min(1f, (age + 1) / 11f);
        float reach = radius * (1f - (1f - phase) * (1f - phase));
        Color wave = tier >= 2 ? Cool : Warm;
        float intensity = age < 4 ? .92f : age < 8 ? .72f : age < 13 ? .42f : .18f;

        if (age < 4)
            Stamp(center, age < 2 ? 12 : 8, White * (age < 2 ? 1f : .72f));
        foreach (Vector2 direction in Directions)
        {
            Vector2 tangent = new(-direction.Y, direction.X);
            float spacing = MathHelper.Lerp(2f, tier >= 2 ? 6f : 5f, phase);
            if (age < 4)
            {
                Stamp(center + direction * (14f + age * 4f), 8, wave);
                Stamp(center + direction * (20f + age * 4f), 4, White);
            }
            for (int index = -3; index <= 3; index++)
            {
                float offset = Math.Abs(index);
                Vector2 front = center + direction * (reach - offset * offset * .70f) + tangent * (index * spacing);
                int size = age < 8 && offset <= 1 ? 6 : age < 13 ? 4 : 2;
                Stamp(front, size, (index == 0 && age < 8 ? White : wave) * intensity);
            }
            // 受击范围在结算帧就已存在，外围刻度先于扩张波到达，同一色调逐档熄灭。
            if (age < 11)
            {
                float edgeAlpha = age < 4 ? .58f : .29f;
                Vector2 edge = center + direction * radius;
                Stamp(edge, 4, wave * edgeAlpha);
                Stamp(edge - direction * 3f + tangent * 7f, 2, wave * edgeAlpha);
                Stamp(edge - direction * 3f - tangent * 7f, 2, wave * edgeAlpha);
            }
            if (tier >= 2 && age is >= 3 and < 12)
            {
                Vector2 inner = center + direction * (reach * .76f);
                Stamp(inner, 4, Gold * intensity);
                Stamp(inner - direction * 6f + tangent * 8f, 2, White * intensity);
                Stamp(inner - direction * 6f - tangent * 8f, 2, White * intensity);
            }
        }
    }
}
