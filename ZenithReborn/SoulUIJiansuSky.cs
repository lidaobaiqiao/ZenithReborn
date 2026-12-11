using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace ZenithReborn;

// 天幕只绘制布局、装饰和来源于可见剑位的星轨，不执行战斗或交互规则。
public partial class SoulUI
{
    private const string JMansions = "角亢氐房心尾箕斗牛女虚危室壁奎娄胃昴毕觜参井鬼柳星张翼轸";
    private static readonly Color JStarlight = new(233, 226, 208);
    private static readonly (Vector2 Position, float Opacity, bool Flare)[] JStars = CreateJiansuStars();

    private static (Vector2, float, bool)[] CreateJiansuStars()
    {
        var random = new Random(11);
        var stars = new (Vector2, float, bool)[150];
        for (int i = 0; i < stars.Length; i++)
            stars[i] = (new(random.Next(JLeft + 12, SoulJiansuPlacement.SkyRight - 12), random.Next(JTop + 12, SoulJiansuPlacement.SkyBottom - 12)),
                .12f + .48f * random.NextSingle(), random.NextSingle() > .9f);
        return stars;
    }

    private static void DrawJiansuBackdrop()
    {
        jSkyTexture ??= MakeJiansuBackdrop(Main.graphics.GraphicsDevice);
        // 墨气的边缘跟随天幕，避免整张纹理拉伸后越过侧栏分隔线。
        ReadOnlySpan<int> sx = [0, JLeft / 4, SoulJiansuPlacement.SkyRight / 4, jSkyTexture.Width];
        ReadOnlySpan<int> sy = [0, JTop / 4, SoulJiansuPlacement.SkyBottom / 4, jSkyTexture.Height];
        ReadOnlySpan<int> dx = [0, JLeft, JRight, JWidth];
        ReadOnlySpan<int> dy = [0, JTop, JBottom, JHeight];
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
                Main.spriteBatch.Draw(jSkyTexture,
                    new Rectangle(dx[col], dy[row], dx[col + 1] - dx[col], dy[row + 1] - dy[row]),
                    new Rectangle(sx[col], sy[row], sx[col + 1] - sx[col], sy[row + 1] - sy[row]), Color.White);
        foreach (var star in JStars)
        {
            Vector2 p = jView.Project(star.Position);
            Color tint = JStarlight * star.Opacity;
            if (star.Flare)
            {
                JLine(p.X - 4, p.Y, p.X + 4, p.Y, tint, .8f);
                JLine(p.X, p.Y - 4, p.X, p.Y + 4, tint, .8f);
            }
            else JDot(p, 1, tint);
        }
        float radiusScale = Math.Min((JRight - JLeft - 80) / 872f, (JBottom - JTop) / 976f);
        JRing(JCenter, 436 * radiusScale, JInk * .10f, 144);
        JRing(JCenter, 360 * radiusScale, JInk * .06f, 120);
        JRing(JCenter, 266 * radiusScale, JInk * .05f, 96);
        for (int i = 0; i < JMansions.Length; i++)
        {
            Vector2 unit = JDirection(-MathHelper.PiOver2 + MathHelper.TwoPi * i / JMansions.Length);
            JLine(JCenter + unit * (436 * radiusScale - 8), JCenter + unit * (436 * radiusScale), JInk * .22f);
            Vector2 mark = JCenter + unit * (436 * radiusScale - 22);
            JText(jKai, JMansions[i].ToString(), mark.X, mark.Y, 13, JInk * .46f, .5f);
        }
        JBox(0, JTop, JLeft, JBottom - JTop, JNight * .55f);
        JBox(JRight, JTop, JWidth - JRight, JBottom - JTop, JNight * .55f);
        foreach (int x in new[] {JLeft, JRight})
        {
            JLine(x, JTop, x, JCenter.Y - 9, JGold * .22f);
            JDiamond(new(x, JCenter.Y), 4, JGold * .6f);
            JLine(x, JCenter.Y + 9, x, JBottom, JGold * .22f);
        }
    }

    private static Texture2D MakeJiansuBackdrop(GraphicsDevice device)
    {
        const int width = 480, height = 270;
        var pixels = new Color[width * height];
        var center = new Color(20, 26, 38);
        var ink = new Color(37, 47, 67);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1), v = y / (float)(height - 1);
                float radius = new Vector2(u - .5f, v - .42f).Length() / .72f;
                Color shade = Color.Lerp(center, JNight, MathHelper.Clamp(radius, 0, 1));
                if (x * 4 >= JLeft && x * 4 < SoulJiansuPlacement.SkyRight && y * 4 >= JTop && y * 4 < SoulJiansuPlacement.SkyBottom)
                {
                    float upper = Math.Clamp((384 - y * 4) / 320f, 0, 1) * .60f;
                    float lower = Math.Clamp((y * 4 - 684) / 356f, 0, 1);
                    float band = Math.Max(upper, lower);
                    float noise = .66f * JNoise(x / 50f, y / 23f) + .24f * JNoise(x / 21f, y / 9f) +
                        .10f * JNoise(x / 7f, y / 4f);
                    shade = Color.Lerp(shade, ink, Math.Clamp((noise - .29f) * band * 1.25f, 0, .65f));
                }
                pixels[y * width + x] = shade;
            }
        }
        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return texture;
    }

    private static float JNoise(float x, float y)
    {
        int px = (int)x, py = (int)y;
        float u = MathHelper.SmoothStep(0, 1, x - px), v = MathHelper.SmoothStep(0, 1, y - py);
        return MathHelper.Lerp(MathHelper.Lerp(JNoisePoint(px, py), JNoisePoint(px + 1, py), u),
            MathHelper.Lerp(JNoisePoint(px, py + 1), JNoisePoint(px + 1, py + 1), u), v);
    }

    private static float JNoisePoint(int x, int y)
    {
        uint seed = unchecked((uint)(x * 19349663 ^ y * 83492791 ^ 7));
        seed = unchecked((seed ^ (seed >> 15)) * 2246822519u);
        return (seed & 65535) / 65535f;
    }

    // 只记录真实剑魂上见过的暂停物品。初次打开、换入新剑、拖动副本均不触发亮起。
    private sealed class JStarState
    {
        public string Soul;
        public int Slot;
        public bool Unlocked;
        public double LitAt = double.NegativeInfinity;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Item, JStarState> jStarStates = new();
    private static double JNewStarAge(Item item) =>
        jStarStates.TryGetValue(item, out var state) ? UiTime - state.LitAt : double.PositiveInfinity;

    private static void UpdateJiansuUnlocks(SoulItem soul, JiansuSlot[] stars)
    {
        foreach (var star in stars)
        {
            var state = jStarStates.GetValue(star.Item, static _ => new JStarState());
            if (state.Soul != soul.SoulId || state.Slot != star.Id || !star.Unlocked)
                state.LitAt = double.NegativeInfinity;
            else if (!state.Unlocked) state.LitAt = UiTime;
            state.Soul = soul.SoulId;
            state.Slot = star.Id;
            state.Unlocked = star.Unlocked;
        }
        if (jiansuLibraryFilter == 3 && stars.All(star => star.Unlocked))
            jiansuLibraryFilter = jiansuLibraryScroll = 0;
    }

    private static void DrawJiansuSky(JiansuSlot[] stars, JiansuLink[] tracks, JiansuSlot focus, JiansuSlot hovered, SoulJiansuPreset preset, List<JiansuIcon> icons)
    {
        foreach (var track in tracks) DrawJiansuTrack(track, hovered ?? focus);
        foreach (var star in stars) DrawJiansuStar(star, focus?.Id == star.Id, hovered?.Id == star.Id, icons);

        if (!jiansuHosting)
        {
            JText(jKai, "阵型", 324, 98, 12, JDim);
            for (int i = 0; i < JiansuPresetNames.Length; i++)
            {
                string label = JiansuPresetNames[i];
                float width = JMeasure(jKai, label, 14.5f);
                float x = JiansuPresetButtons[i].Center.X - width * .5f;
                bool active = i == (int)preset;
                JText(jKai, label, x, 98, 14.5f, JHover(JiansuPresetButtons[i]) ? JJade : active ? JInk : JMuted);
                if (active) JLine(x, 109, x + width, 109, JJade * .9f);
                if (i < JiansuPresetNames.Length - 1) JText(jKai, "·", JiansuPresetButtons[i].Right + 1, 98, 13, JDim);
            }
        }
        else DrawJiansuTarget();
        string[] legend = ["主星 · 主攻位", "辅星 · 支援位", "特星 · 奖励位", "暗星 · 未解锁"];
        for (int i = 0; i < legend.Length; i++)
        {
            int y = 92 + i * 20;
            float marker = JRight - 40 - JMeasure(jKai, legend[i], 12);
            JText(jKai, legend[i], JRight - 24, y, 12, JDim, 1);
            Color color = i == 0 ? JJade : i == 1 ? JMuted : JGold * (i == 2 ? 1 : .5f);
            JRing(new(marker, y), i == 0 ? 5 : i == 1 ? 4 : 5.5f, color, i < 2 ? 16 : 4, i == 3);
        }
        JVertical(jKai, "列剑为宿，聚星成阵", 340, JCenter.Y - 122, 20, 27, JMuted * .92f);
        JSeal(332, (int)JCenter.Y + 127, "宿", 16);
    }

    private static void DrawJiansuStar(JiansuSlot star, bool selectedStar, bool hovered, List<JiansuIcon> icons)
    {
        Vector2 p = jView.Project(star.Position);
        float size = (star.Role == JiansuRole.Main ? 60 : star.Role == JiansuRole.Support ? 44 : 52) * jView.IconScale;
        if (star.Unlocked)
            JHalo(p, 84, JFamilyColor(star.Family) * (star.Role == JiansuRole.Reward ? .90f : .62f));
        icons.Add(new(star.Item, p, size, Color.White * (!star.Unlocked ? .16f : star.Role == JiansuRole.Support ? .95f : 1f)));
        if (!star.Unlocked)
            JRing(p, 18, JGold * .5f, 24, true);
        double age = JNewStarAge(star.Item);
        float light = age < 2.4 ? Math.Clamp((float)(2.4 - age) * 2, 0, 1) : 0;
        if (light > 0)
        {
            float flare = Math.Clamp((float)age / .52f, 0, 1);
            float radius = size * .5f + 9;
            JHalo(p, 94, JPale * (.46f * light));
            JRing(p, radius, JPale * (.95f * light), 64);
            if (flare < 1) JRing(p, radius + 28 * (1 - (1-flare)*(1-flare)), JPale * (1-flare), 64);
        }
        if (hovered && !selectedStar) JRing(p, size * .5f + 5, JJade * .65f, 48, true);
        if (selectedStar)
        {
            float radius = size * .5f + 5;
            JRing(p, radius, JJade * .85f, 64);
            for (int i = 0; i < 4; i++)
            {
                Vector2 unit = JDirection(i * MathHelper.PiOver2);
                if (i != 1) JLine(p + unit * (radius + 4), p + unit * (radius + 12), JJade * .85f);
            }
        }
        string name = star.Unlocked ? star.Item.Name : "未解锁";
        float labelWidth = JMeasure(jBody, star.Number, 11), y = p.Y + size * .5f + 16;
        float textWidth = labelWidth + 8 + JMeasure(jKai, name, 14.5f);
        float x = Math.Clamp(p.X - textWidth * .5f, JLeft + 4, Math.Max(JLeft + 4, JRight - textWidth - 4));
        JText(jBody, star.Number, x, y, 11, star.Tone);
        JLine(x, y + 7, x + labelWidth, y + 7, star.Tone * .5f);
        JText(jKai, name, x + labelWidth + 8, y, 14.5f, hovered ? JJade : star.Unlocked ? JInk : JDim);
        if (light > 0)
            JText(jKai, "新星已亮起", Math.Clamp(p.X, JLeft+52, JRight-52), Math.Min(y+21,JBottom-10), 14, JPale*light, .5f);
    }

    private static void DrawJiansuTrack(JiansuLink track, JiansuSlot focus)
    {
        Vector2 a = jView.Project(track.A.Position), b = jView.Project(track.B.Position);
        float fade = focus == null || focus.Id == track.A.Id || focus.Id == track.B.Id ? 1 : .50f;
        if (!track.Sequence)
        {
            Color tint = JFamilyColor(WeaponFamilyTags.Name(track.Family));
            JLine(a, b, tint * (.5f * fade));
            JRing(a, 2.2f, tint * (.7f * fade), 8);
            JRing(b, 2.2f, tint * (.7f * fade), 8);
            float phase = (float)((UiTime * .56 + (track.A.Id + track.B.Id) * .17) % 1);
            for (int i = 0; i < 2; i++)
            {
                float point = (phase + i * .5f) % 1f;
                float glow = Math.Min(1, Math.Min(point, 1 - point) * 8);
                JDot(Vector2.Lerp(a, b, point), 1.8f, tint * (.9f * fade * glow));
            }
            return;
        }
        Vector2 direction = Vector2.Normalize(b - a);
        float distance = Vector2.Distance(a, b) - 44;
        for (float t = 0; t < distance; t += 6)
            JDot(a + direction * t, .7f, JJade * (.55f * fade));
        Vector2 tip = a + direction * distance, wing = new(-direction.Y, direction.X);
        JLine(tip - direction * 9 + wing * 4.5f, tip, JJade * (.8f * fade));
        JLine(tip - direction * 9 - wing * 4.5f, tip, JJade * (.8f * fade));
    }

    private static Vector2 JDirection(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private static void JRing(Vector2 center, float radius, Color tint, int segments, bool dashed = false)
    {
        Vector2 last = center + new Vector2(radius, 0);
        for (int i = 1; i <= segments; i++)
        {
            Vector2 next = center + JDirection(MathHelper.TwoPi * i / segments) * radius;
            if (!dashed || (i & 1) == 1) JLine(last, next, tint);
            last = next;
        }
    }

    private static void JHalo(Vector2 at, int radius, Color tint)
    {
        if (jGlowTexture == null)
        {
            const int width = 128;
            var pixels = new Color[width * width];
            for (int y = 0; y < width; y++)
                for (int x = 0; x < width; x++)
                {
                    float d = new Vector2(x - 63.5f, y - 63.5f).Length() / 63.5f;
                    float alpha = d < .4f ? MathHelper.Lerp(.36f, .10f, d / .4f) : .10f * Math.Clamp((.7f - d) / .3f, 0, 1);
                    pixels[y * width + x] = Color.White * alpha;
                }
            jGlowTexture = new Texture2D(Main.graphics.GraphicsDevice, width, width);
            jGlowTexture.SetData(pixels);
        }
        Main.spriteBatch.Draw(jGlowTexture, new Rectangle((int)at.X - radius, (int)at.Y - radius, radius * 2, radius * 2), tint);
    }
}
