#nullable enable
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using ReLogic.Content;

namespace ZenithReborn;

/// <summary>
/// 离线烘焙字形的绘制器。字形图集由 checks/build_ink_font_atlas.js 在构建期生成，
/// 运行时逐字贴图，不经过游戏字体，因此没有原生依赖，也不受玩家所用语言包影响。
/// 两个已知边界：只显示图集里烘焙过的字符（未烘焙的字符原样跳过、按字宽留白）；
/// 缩小时依赖线性过滤，调用方必须用线性采样的 SpriteBatch 开批。
/// </summary>
public sealed class SoulInkFont
{
    private readonly struct Glyph
    {
        public readonly Rectangle Bounds;
        public readonly float Advance, OffsetX, Top;

        public Glyph(Rectangle bounds, float advance, float offsetX, float top)
        {
            Bounds = bounds;
            Advance = advance;
            OffsetX = offsetX;
            Top = top;
        }
    }

    private const string Folder = "ZenithReborn/Assets/UI/Ink/";
    private readonly Dictionary<int, Glyph> glyphs = [];
    private readonly Asset<Texture2D>? texture;

    private SoulInkFont(Asset<Texture2D>? texture) => this.texture = texture;

    /// <summary>烘焙时的字号（像素）；实际绘制按 目标字号 / BakeSize 缩放。</summary>
    public float BakeSize { get; private set; }
    /// <summary>图集名（如 "InkBody"）。只用于诊断信息：缺字记录按它区分是哪一套图集缺的。</summary>
    public string Name { get; private set; } = "";
    public int Count => glyphs.Count;
    public bool Valid => texture?.Value != null && glyphs.Count > 0 && BakeSize > 0f;

    /// <summary>按名字加载一套图集（如 "InkTitle"）。图集或度量缺失时返回空壳，绝不抛异常。</summary>
    public static SoulInkFont Load(string name)
    {
        var font = new SoulInkFont(ModContent.Request<Texture2D>(Folder + name, AssetRequestMode.ImmediateLoad)) { Name = name };
        try
        {
            byte[] data = ModContent.GetInstance<ZenithReborn>().GetFileBytes("Assets/UI/Ink/" + name + ".bin");
            if (data == null || data.Length < 11 || Encoding.ASCII.GetString(data, 0, 5) != "INKF1")
                return font;
            font.BakeSize = BitConverter.ToSingle(data, 5);
            int count = BitConverter.ToUInt16(data, 9);
            if (data.Length < 11 + count * 24 || font.texture?.Value == null || font.texture.Value.Width > ushort.MaxValue)
                return font.withGlyphsCleared();
            for (int i = 0; i < count; i++)
            {
                int o = 11 + i * 24;
                int x = BitConverter.ToUInt16(data, o + 4), y = BitConverter.ToUInt16(data, o + 6);
                int w = BitConverter.ToUInt16(data, o + 8), h = BitConverter.ToUInt16(data, o + 10);
                font.glyphs[BitConverter.ToInt32(data, o)] = new Glyph(new Rectangle(x, y, w, h),
                    BitConverter.ToSingle(data, o + 12), BitConverter.ToSingle(data, o + 16), BitConverter.ToSingle(data, o + 20));
            }
        }
        catch {
            return font.withGlyphsCleared();
        }
        return font;
    }

    private SoulInkFont withGlyphsCleared() {
        glyphs.Clear();
        BakeSize = 0f;
        return this;
    }

    public bool Has(char value) => glyphs.ContainsKey(value);
    public bool Covers(string text) => CodePoints(text).All(cp => cp <= char.MaxValue && char.IsWhiteSpace((char)cp) || glyphs.ContainsKey(cp));

    /// <summary>文本在指定字号下的排版宽度；未烘焙的字符按 0.5 字宽估算。</summary>
    public float Measure(string text, float em)
    {
        float k = em / Math.Max(BakeSize, 1f), width = 0f;
        foreach (int cp in CodePoints(text))
            width += (glyphs.TryGetValue(cp, out var g) ? g.Advance : cp == 0x3000 ? BakeSize : BakeSize * 0.5f) * k;
        return width;
    }

    /// <summary>
    /// 一段文字在指定字号下实际占的竖直范围：above 是基线以上（字面最高处到基线），below 是基线以下。
    /// 按字面像素量，不含行距；没有烘焙的字符不参与，由调用方另行估算。空文本两者都是 0。
    /// </summary>
    public void Extent(string text, float em, out float above, out float below)
    {
        float k = em / Math.Max(BakeSize, 1f);
        above = below = 0f;
        foreach (int cp in CodePoints(text))
        {
            if (!glyphs.TryGetValue(cp, out var g) || g.Bounds.Width <= 0 || g.Bounds.Height <= 0) continue;
            above = MathF.Max(above, g.Top * k);
            below = MathF.Max(below, (g.Bounds.Height - g.Top) * k);
        }
    }

    /// <summary>
    /// 横排绘制。origin 是首个字形基线的左端；em 是目标字号，tracking 是额外字距（目标字号单位）。
    /// 返回实际画出的字形数。
    /// </summary>
    public int Draw(SpriteBatch batch, string text, Vector2 origin, Color color, float em, float tracking = 0f)
    {
        if (!Valid)
            return 0;
        float k = em / BakeSize, x = origin.X;
        int drawn = 0;
        foreach (int cp in CodePoints(text))
        {
            // 全角空格按一个字宽留白；未烘焙的字符按半个字宽留白后跳过
            float advance = cp == 0x3000 ? BakeSize : BakeSize * 0.5f;
            if (glyphs.TryGetValue(cp, out Glyph g))
            {
                advance = g.Advance;
                if (g.Bounds.Width > 0 && g.Bounds.Height > 0)
                    batch.Draw(texture!.Value, new Vector2(x + g.OffsetX * k, origin.Y - g.Top * k), g.Bounds, color, 0f, Vector2.Zero, k, SpriteEffects.None, 0f);
                drawn++;
            }
            x += advance * k + tracking * em;
        }
        return drawn;
    }

    /// <summary>
    /// 竖排绘制：逐字向下排，center 是首字水平中心，top 是首字顶部所在的位置（像素）。
    /// step 是行距（目标字号单位，1.15 左右接近稿子里的疏朗效果）。
    /// </summary>
    public int DrawVertical(SpriteBatch batch, string text, Vector2 center, float top, Color color, float em, float step = 1.15f)
    {
        if (!Valid)
            return 0;
        float k = em / BakeSize, y = top;
        int drawn = 0;
        foreach (int cp in CodePoints(text))
        {
            if (glyphs.TryGetValue(cp, out var g))
            {
                if (g.Bounds.Width > 0 && g.Bounds.Height > 0)
                    batch.Draw(texture!.Value, new Vector2(center.X - g.Advance * k * 0.5f + g.OffsetX * k, y + (BakeSize * 0.88f - g.Top) * k), g.Bounds, color, 0f, Vector2.Zero, k, SpriteEffects.None, 0f);
                drawn++;
            }
            y += em * step;
        }
        return drawn;
    }

    private static IEnumerable<int> CodePoints(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                yield return char.ConvertToUtf32(text[i], text[i + 1]);
                i++;
            }
            else
                yield return text[i];
        }
    }
}
