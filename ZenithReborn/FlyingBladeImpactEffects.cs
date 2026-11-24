using Microsoft.Xna.Framework;
using Terraria;
using static ZenithReborn.FlyingBladePixels;

namespace ZenithReborn;

// 飞刃命中的屏幕反馈。用有节拍的像素碎片表现碰撞，坐标由实际命中事件提供。
internal sealed class FlyingBladeImpactEffects
{
    private static readonly Vector2[] Fragments =
    [new(1f, -.18f), new(.84f, .40f), new(.52f, -.78f), new(.19f, .95f),
        new(-.33f, -.64f), new(-.56f, .44f), new(-.78f, -.21f), new(.59f, .09f)];

    private Vector2 position;
    private Vector2 forward;
    private int age = FlyingBladeImpactState.Life;

    internal void Begin(Vector2 center, Vector2 direction, int elapsed)
    {
        position = center;
        forward = direction.SafeNormalize(Vector2.UnitX);
        age = Math.Clamp(elapsed, 0, FlyingBladeImpactState.Life);
    }

    internal void Advance()
    {
        if (age < FlyingBladeImpactState.Life) age++;
    }

    internal void Draw(Color hostColor, float opacity, bool flash, bool fragments)
    {
        if (age >= FlyingBladeImpactState.Life || opacity <= 0f) return;
        Vector2 center = position - Main.screenPosition;
        Vector2 across = new(-forward.Y, forward.X);
        // 命中第一拍最亮，下一拍把亮面沿惯性方向甩开，最后只留几颗小碎片。
        Color tint = hostColor.R > hostColor.B + 12 ? Warm : Cool;
        if (flash && age < 6)
        {
            float alpha = (age < 2 ? 1f : age < 4 ? .62f : .32f) * opacity;
            for (int index = -2; index <= 5; index++)
            {
                Vector2 at = center + forward * (index * 4f + age * 2f);
                Stamp(at, index is >= -1 and <= 2 ? 4 : 2, tint * alpha);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Stamp(center + across * side * (4f + age * 2f) + forward * 2f, 4, tint * alpha);
                Stamp(center + across * side * (8f + age * 2f) + forward * 4f, 2, White * alpha);
            }
            Stamp(center + forward * (2f + age * 2f), age < 2 ? 6 : 4, White * alpha);
            Stamp(center + forward * (8f + age * 2f), 2, White * alpha);
        }
        if (!fragments) return;

        for (int index = 0; index < Fragments.Length; index++)
        {
            int lifetime = FlyingBladeImpactState.Life - index % 3;
            if (age >= lifetime) continue;
            float distance = 8f + 4.4f * age - .16f * age * age;
            Vector2 vector = Fragments[index];
            Vector2 path = forward * vector.X + across * vector.Y;
            Vector2 tip = center + path * distance;
            float alpha = (age < 3 ? .95f : age < 7 ? .64f : .31f) * opacity;
            if (age < 7) Stamp(tip - path * 4f, 2, tint * (alpha * .68f));
            Stamp(tip, age < 3 && index % 2 == 0 ? 4 : 2, index % 3 == 0 ? White * alpha : tint * alpha);
        }
    }

}
