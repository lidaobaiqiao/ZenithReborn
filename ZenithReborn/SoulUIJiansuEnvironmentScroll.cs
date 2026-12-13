using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 诸境长卷：原稿的线描印记、区间、单条选中线。布局和命中共享实画位置。
public partial class SoulUI
{
    private readonly record struct JEnvAreas(Rectangle Content, Rectangle Line, Rectangle Scene,
        Rectangle Title, Rectangle Summary, Rectangle Actions, Rectangle StripTitle, Rectangle Strip, Rectangle Reader);
    private readonly record struct JEnvStrip(int Start, int MaxStart, int Columns, int CellWidth, float Offset);

    private static JEnvAreas JEnvLayout(JPageFrame f)
    {
        var c = f.Content;
        Rectangle Cut(float x, float y, float w, float h) => new(
            c.X + (int)(c.Width * x / 100f), c.Y + (int)(c.Height * y / 100f),
            Math.Max(1, (int)(c.Width * w / 100f)), Math.Max(1, (int)(c.Height * h / 100f)));
        return new(c, Cut(0, 0, 100, 5), Cut(0, 7, 100, 62), Cut(3, 18, 47, 18),
            Cut(3, 37, 49, 16), Cut(3, 55, 94, 8), Cut(0, 71, 100, 6), Cut(0, 78, 100, 22),
            Cut(54, 8, 46, 61));
    }

    private static JEnvStrip JEnvStripLayout(JEnvFrame frame, JEnvAreas areas)
    {
        int capacity = areas.Strip.Width / Math.Max(1, (int)Jpx(140));
        int columns = capacity >= 9 ? 9 : capacity >= 7 ? 7 : capacity >= 5 ? 5 : 3;
        int max = Math.Max(0, frame.Hits.Length - columns);
        jEnvStripScroll = Math.Clamp(jEnvStripScroll, 0, max);
        float offset = Math.Clamp(JEnvScrollNow(), 0f, max);
        return new(jEnvStripScroll, max, columns, Math.Max(1, areas.Strip.Width / columns), offset);
    }

    private static Rectangle JEnvItemRect(JEnvStrip strip, int index, JEnvAreas areas)
    {
        var r = areas.Strip;
        return new((int)MathF.Round(r.X + (index - strip.Offset) * strip.CellWidth), r.Y, strip.CellWidth, r.Height);
    }

    private static (Rectangle Prev, Rectangle Next, Rectangle Help) JEnvStripControls(JEnvAreas areas)
    {
        var r = areas.StripTitle;
        int step = Math.Min(r.Width / 8, (int)Jpx(132));
        int helpW = Math.Min(r.Width / 3, (int)Jpx(225));
        return (new(r.Right - 2 * step, r.Y, step, r.Height),
            new(r.Right - step, r.Y, step, r.Height),
            new(r.Right - 2 * step - helpW - (int)Jpx(14), r.Y, helpW, r.Height));
    }

    private static void DrawJEnvStripTitle(JEnvFrame frame, JEnvAreas areas, JEnvStrip strip)
    {
        var r = areas.StripTitle;
        var (prev, next, help) = JEnvStripControls(areas);
        float alpha = JEnterAlpha();
        JLine(r.Left, r.Top, r.Right, r.Top, new Color(159, 193, 211) * (.32f * alpha), 1);
        JText(jKai, "诸境", r.Left + Jpx(12), r.Center.Y, Jpx(30), JJade * alpha);
        string caption = frame.Hits.Length == 0 ? "没有匹配的环境" :
            $"{strip.Start + 1} - {Math.Min(strip.Start + strip.Columns, frame.Hits.Length)} / {frame.Hits.Length}";
        if (help.X - r.Left > Jpx(218))
            JText(jBody, caption, r.Left + Jpx(104), r.Center.Y, Jpx(22), JMuted * alpha);
        DrawJEnvButtonBody(help, jEnvHelpOpen ? "收起规则" : "收集与常驻规则", true, JPaper, alpha, false);
        DrawJEnvButtonBody(prev, "上一段", strip.Start > 0, JPaper, alpha, false);
        DrawJEnvButtonBody(next, "下一段", strip.Start < strip.MaxStart, JPaper, alpha, false);
    }

    private static Color JEnvEmblem(E id) =>
        Color.Lerp(JRealmHex(JRealmDef(id).Haze), JRealmHex(JRealmDef(id).Light), .32f);

    private static void DrawJEnvStrip(JEnvStrip strip, JEnvFrame frame, JEnvAreas areas)
    {
        var atlas = JRealmFetch(JRealmAssetRoot + "Glyphs");
        float alpha = JEnterAlpha();
        var clip = areas.Strip;
        if (frame.Hits.Length == 0)
        {
            DrawJEnvButtonBody(JEnvEmptyRect(areas), "清空查找", true, JJade, alpha, false);
            return;
        }

        int first = Math.Max(0, (int)MathF.Floor(strip.Offset));
        int last = Math.Min(frame.Hits.Length - 1, (int)MathF.Ceiling(strip.Offset) + strip.Columns - 1);
        int selected = Array.FindIndex(frame.Hits, d => d.Id == frame.Reading);
        int from = Array.FindIndex(frame.Hits, d => d.Id == jEnvSelectedFrom);
        float linePos = selected;
        if (from >= 0 && selected >= 0 && Math.Abs(from - selected) < strip.Columns)
            linePos = MathHelper.Lerp(from, selected, JOut(JUiElapsed(jEnvSelectedAt, .19f)));

        JTraitClip(clip, jEnvFit, () =>
        {
            for (int i = first; i <= last; i++)
            {
                var d = frame.Hits[i];
                var r = JEnvItemRect(strip, i, areas);
                E id = d.Id;
                bool known = EnvironmentRules.Has(frame.Collection, id);
                bool here = EnvironmentRules.Has(frame.Natural, id);
                bool domain = frame.Domain == id;
                bool resident = EnvironmentRules.Has(frame.Blessings, id);
                bool active = id == frame.Reading;
                bool over = id == jEnvHoverId && JIdle;
                float land = Math.Min(r.Height * .09f, JLandY(JEnterPhase(.38f, .05f + (i - first) * .013f), 14));
                float lift = (active ? -Jpx(6) : 0) + (over ? -Jpx(4) * JOut(JUiElapsed(jEnvHoverAt, .09f)) : 0);
                var pos = new Vector2(r.Center.X, r.Y + r.Height * .32f + land + lift);
                float h = Math.Min(Math.Min(Jpx(69), r.Height * .44f), r.Width * .72f);
                Color tone = active ? Color.Lerp(JEnvEmblem(id), JJade, .33f) : JEnvEmblem(id);
                if (known || active)
                    JHalo(pos, (int)(h * .83f), tone * (alpha * (active ? .19f : .075f)));
                if (atlas != null)
                {
                    int at = (int)id - 1;
                    Main.spriteBatch.Draw(atlas, pos, new Rectangle(at % 8 * 64, at / 8 * 64, 64, 64),
                        tone * (alpha * jOpacity * (known || active ? 1f : .58f)), 0f, new Vector2(32f), h / 64f,
                        SpriteEffects.None, 0);
                }
                else
                {
                    var tex = JEnvIcon(id);
                    Main.spriteBatch.Draw(tex, pos, null, Color.White * (alpha * jOpacity * (known ? 1f : .58f)),
                        0f, new Vector2(tex.Width, tex.Height) / 2f, h / Math.Max(tex.Width, tex.Height), SpriteEffects.None, 0);
                }
                if (here)
                {
                    float y = pos.Y - h * .52f;
                    JLine(pos.X - Jpx(5), y + Jpx(4), pos.X, y - Jpx(2), JJade * alpha, 2);
                    JLine(pos.X, y - Jpx(2), pos.X + Jpx(5), y + Jpx(4), JJade * alpha, 2);
                }
                if (domain)
                {
                    float phase = JUiElapsed(jEnvRingAt, .29f);
                    float ring = id == jEnvRingId ? MathHelper.Lerp(.82f, 1f, JOut(phase)) + .15f * MathF.Sin(phase * MathF.PI) : 1f;
                    JRing(pos, h * .51f * ring, tone * (.6f * alpha), 36);
                    JRing(pos, h * .58f * ring, tone * (.4f * alpha), 36, dashed: true);
                }
                if (resident)
                {
                    float phase = JUiElapsed(jEnvDiamondAt, .3f);
                    float pop = id == jEnvDiamondId ? MathHelper.Lerp(.65f, 1f, JOut(phase)) + .12f * MathF.Sin(phase * MathF.PI) : 1f;
                    JDiamond(pos + new Vector2(h * .5f, -h * .28f), Jpx(5) * pop, JGold * alpha);
                }
                string name = d.Name.Replace("生物群系", "").Replace("之地", "");
                float font = Math.Min(Jpx(25), r.Height * .17f);
                JText(JEnvNames, JFit(JEnvNames, name, font, r.Width - (int)Jpx(10)), r.Center.X,
                    r.Y + r.Height * .65f + land, font, (active ? JJade : known ? JPaper : JPale) * alpha, .5f);
                string mark = over ? EnvironmentRules.MechanismNames[(int)id] :
                    !known ? "待发现" : $"{(here ? "所在 " : "")}{(domain ? "领域 " : "")}{(resident ? "常驻" : "")}".Trim();
                if (mark.Length > 0)
                {
                    float small = Math.Min(Jpx(18), r.Height * .13f);
                    JText(jBody, JFit(jBody, mark, small, r.Width - (int)Jpx(8)), r.Center.X,
                        r.Y + r.Height * .83f + land, small, (resident && !over ? JGold : JMuted) * alpha, .5f);
                }
            }
            if (linePos >= 0)
            {
                float x = clip.Left + (linePos - strip.Offset + .5f) * strip.CellWidth;
                float y = clip.Y + clip.Height * .91f;
                JLine(x - Jpx(22), y, x + Jpx(22), y, JJade * alpha, 2);
            }
        });
    }

    private static Rectangle JEnvEmptyRect(JEnvAreas areas)
    {
        int w = Math.Min(areas.Strip.Width, (int)Jpx(240));
        return new(areas.Strip.Center.X - w / 2, areas.Strip.Center.Y - (int)Jpx(28), w, (int)Jpx(56));
    }

    private static int JEnvStripIndexAt(JEnvStrip strip, Rectangle area, int count, Point p)
    {
        if (!area.Contains(p)) return -1;
        int i = (int)MathF.Floor((p.X - area.X) / (float)strip.CellWidth + strip.Offset);
        return i >= 0 && i < count ? i : -1;
    }

    private static (JEnvIntent Intent, bool Hit) JEnvStripHit(JEnvStrip strip, JEnvFrame frame, JEnvAreas areas, Point p)
    {
        int i = JEnvStripIndexAt(strip, areas.Strip, frame.Hits.Length, p);
        if (i >= 0) return (new(JEnvKind.Select, frame.Hits[i].Id), true);
        if (frame.Hits.Length == 0 && JEnvEmptyRect(areas).Contains(p)) return (new(JEnvKind.Clear), true);
        var (prev, next, help) = JEnvStripControls(areas);
        int step = Math.Max(1, strip.Columns - 1);
        if (prev.Contains(p)) return (strip.Start > 0 ? new(JEnvKind.Arrow, Value: -step, Limit: strip.MaxStart) : default, true);
        if (next.Contains(p)) return (strip.Start < strip.MaxStart ? new(JEnvKind.Arrow, Value: step, Limit: strip.MaxStart) : default, true);
        if (help.Contains(p)) return (new(JEnvKind.Help), true);
        return (default, false);
    }

    private static void DrawJEnvHeader(JEnvFrame frame, JEnvAreas areas)
    {
        var r = areas.Line;
        var search = JEnvSearchRect(areas);
        float alpha = JEnterAlpha();
        float text = Jpx(24);
        string place = EnvironmentDiscovery.NewNames(0, frame.Natural);
        string title = "所在　" + (place.Length == 0 ? "无对应环境" : place);
        title += "　/　领域　" + (frame.Domain == E.None ? "未展开" : EnvironmentAttributes.Get(frame.Domain).Name);
        string stats = $"已收集 {EnvironmentRules.Count(frame.Collection)}/21　常驻 {EnvironmentRules.Count(frame.Blessings)}/{frame.Slots}";
        float statSize = Jpx(22), statW = JMeasure(jBody, stats, statSize);
        float statX = search.Left - Jpx(22);
        float available = statX - r.X - statW - Jpx(22);
        bool move = available < Jpx(280);
        JText(jBody, JFit(jBody, title, text, (int)(move ? search.Left - r.X - Jpx(18) : available)),
            r.X, r.Center.Y, text, JPaper * alpha);
        float bump = -Jpx(3) * MathF.Sin(JUiElapsed(jEnvCountAt, .28f) * MathF.PI);
        if (move)
            JText(jBody, stats, r.X, r.Bottom + Jpx(13) + bump, statSize, JMuted * alpha);
        else
            JText(jBody, stats, statX, r.Center.Y + bump, statSize, JMuted * alpha, 1f);

        string label = JTyping ? JQuery(SoulUIPages.Environments) + "│" :
            frame.Query.Length == 0 ? "查找环境　Ctrl+F" : frame.Query;
        Color tint = JHover(search) || frame.Query.Length > 0 ? JJade : JPale;
        JLine(search.X, search.Bottom, search.Right, search.Bottom, tint * (.65f * alpha), 1);
        JText(jBody, JFit(jBody, label, Jpx(22), search.Width - (int)Jpx(8)), search.X, search.Center.Y, Jpx(22), tint * alpha);
    }

    private static Rectangle JEnvSearchRect(JEnvAreas areas)
    {
        int w = Math.Min((int)Jpx(270), areas.Line.Width / 3);
        return new(areas.Line.Right - w, areas.Line.Y, w, areas.Line.Height);
    }
}

