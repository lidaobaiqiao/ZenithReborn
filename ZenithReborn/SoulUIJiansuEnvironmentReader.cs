using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 环境页的题签、摘要、轻操作行与按需读面。量行与命中不提交绘制。
public partial class SoulUI
{
    private static SoulInkFont jEnvNames;
    private static SoulInkFont JEnvNames => jEnvNames ??= SoulInkFont.Load("RealmTitle");

    private static Color JEnvWarm => new(241, 213, 160);

    private static void DrawJEnvTitle(JEnvFrame frame, JEnvAreas areas)
    {
        var d = EnvironmentAttributes.Get(frame.Reading);
        var r = areas.Title;
        float phase = JOut(JUiElapsed(jEnvSelectedAt, .14f));
        float alpha = JEnterAlpha() * MathHelper.Lerp(.28f, 1f, phase);
        // 初见时先亮景，再浮现题签，然后恢复摘要与操作。
        float title = JRealmTitleAlpha(d.Id);
        if (title <= .001f) return;
        alpha *= title;
        float y = r.Y + Jpx(12) * (1 - phase) + Jpx(10) * (1 - title);
        string place = frame.Domain == d.Id ? "主动领域" :
            EnvironmentRules.Has(frame.Natural, d.Id) ? "当前所在" : "查阅";
        string pre = $"{place}　·　{(int)d.Id:00}";
        var jade = JEnvWarm * alpha;
        float small = Math.Min(Jpx(24), r.Height * .19f);
        float width = JMeasure(jKai, pre, small);
        JText(jKai, pre, r.X, y, small, jade);
        JLine(r.X + width + Jpx(16), y, r.X + width + Jpx(82), y, jade * .42f);
        float size = Math.Min(Jpx(86), r.Height * .48f);
        size *= Math.Min(1f, r.Width / Math.Max(1, JMeasure(JEnvNames, d.Name, size)));
        JText(JEnvNames, d.Name, r.X, y + r.Height * .46f, size, JInk * alpha);
        float power = Math.Min(Jpx(33), r.Height * .2f);
        JText(jKai, EnvironmentRules.MechanismNames[(int)d.Id], r.X, y + r.Height * .87f, power, JEnvWarm * alpha);
    }

    private static string JEnvSource(JEnvFrame frame, E id)
    {
        if (!EnvironmentRules.Has(frame.Collection, id)) return "尚未发现";
        if (!frame.Held) return "配置预览 · 持此剑魂时生效";
        var inside = EnvironmentRules.MechanismSource(frame.Soul, id, frame.Natural);
        var outside = EnvironmentRules.MechanismSource(frame.Soul, id, frame.Natural, insideDomain: false);
        return inside switch
        {
            EnvironmentMechanismSource.Natural => "自然环境 · 机制生效",
            EnvironmentMechanismSource.Domain => outside == EnvironmentMechanismSource.Natural
                ? "域内由领域生效 · 域外自然生效"
                : "主动领域 · 仅域内生效",
            EnvironmentMechanismSource.Resident => "祝福常驻 · 机制生效",
            _ => outside == EnvironmentMechanismSource.Natural ? "域内休眠 · 域外自然生效" : "机制休眠",
        };
    }

    private static void DrawJEnvSummary(JEnvFrame frame, JEnvAreas areas)
    {
        E id = frame.Reading;
        float phase = JOut(JUiElapsed(jEnvSelectedAt, .14f));
        float alpha = JEnterAlpha() * MathHelper.Lerp(.28f, 1f, phase);
        alpha *= JRealmSummaryAlpha(id);
        if (alpha <= .001f) return;
        var r = areas.Summary;
        float y = r.Y + Jpx(9) * (1 - phase);
        bool collected = EnvironmentRules.Has(frame.Collection, id);
        var strength = EnvironmentRules.Strength(frame.Soul, id, frame.Natural);
        float size = Math.Min(Jpx(26), r.Height * .17f);
        float step = size * 1.56f;
        string stats = EnvironmentRules.StatsText(id, collected ? strength.Total : 1);
        string label = frame.Held ? "实际强度" : "预览强度";
        string tag = collected ? $"{label} ×{strength.Total:0.##}" : "基础预览";
        JText(jBody, $"{JEnvSource(frame, id)}　·　{tag}", r.X, y, size, JPale * alpha);
        y = JEnvText(stats, r.X, y + step, r.Width, size, JInk * alpha, step);
        if (collected && strength.WeakeningTerrain != 0)
        {
            string reason = $"{EnvironmentDiscovery.NewNames(0, strength.WeakeningTerrain)} 削弱 · 适应性 ×{strength.Adaptation:0.##}";
            JEnvText(reason, r.X, y + size * .25f, r.Width, size * .9f, new Color(255, 206, 162) * alpha, step);
        }
        else if (!collected)
            JEnvText("何处寻找：" + EnvironmentDiscovery.Hint(id), r.X, y, r.Width, size * .9f, JPale * alpha, step);
    }

    private static float JEnvText(string text, float x, float y, float width, float size, Color color, float step, bool draw = true)
    {
        foreach (string line in JTWrap(text, size, width))
        {
            if (draw) JText(jBody, line, x, y, size, color);
            y += step;
        }
        return y;
    }

    private readonly record struct JEnvButton(Rectangle Rect, string Label, JEnvIntent Intent, bool Enabled, Color Color);

    // 宽度不足时等分现有行而非挤叠；按钮与标题动效只影响显示，不移动内容命中域。
    private static JEnvButton[] JEnvButtons(JEnvFrame frame, Rectangle r, bool reader)
    {
        E id = frame.Reading;
        bool owned = EnvironmentRules.Has(frame.Collection, id);
        string domain = frame.Domain == id ? "当前领域" : "展开领域";
        string blessing = EnvironmentRules.Has(frame.Blessings, id) ? "取消常驻" : "选择常驻";
        int gap = (int)Jpx(18);
        int slots = reader ? 3 : 6;
        int cell = Math.Max(1, (r.Width - gap * (slots - 1)) / slots);
        int height = Math.Max(1, Math.Min(r.Height, (int)Jpx(55)));
        int y = r.Bottom - height;
        JEnvButton At(int index, string label, JEnvKind kind, bool enabled, Color color, bool right = false)
        {
            int w = Math.Min(cell, (int)JMeasure(jBody, label, Jpx(25)) + (int)Jpx(29));
            int x = right ? r.Right - w : r.X + index * (cell + gap);
            return new(new(x, y, w, height), label, new(kind, id), enabled, color);
        }

        if (reader)
            return [At(0, domain, JEnvKind.Domain, owned && frame.Domain != id, JEnvWarm),
                At(1, blessing, JEnvKind.Blessing, owned, JEnvWarm),
                At(2, "恢复自然", JEnvKind.Restore, frame.Domain != E.None, JPaper)];

        // 左侧组按文字宽排在一起，而不是把五个短动作平均散到全屏。
        var list = new[] { At(0, "详解 ＋", JEnvKind.Reader, true, JEnvWarm),
            At(1, domain, JEnvKind.Domain, owned && frame.Domain != id, JEnvWarm),
            At(2, blessing, JEnvKind.Blessing, owned, JEnvWarm),
            At(3, "恢复自然", JEnvKind.Restore, frame.Domain != E.None, JPaper),
            At(4, "回到所在", JEnvKind.Home, true, JPaper),
            At(5, "观境 · O", JEnvKind.View, EnvironmentRules.Has(frame.Collection, JEnvViewTarget(frame)), JPale, true) };
        int x = r.X;
        for (int i = 0; i < 5; i++)
        {
            var b = list[i];
            list[i] = b with { Rect = new(x, y, b.Rect.Width, height) };
            x += b.Rect.Width + gap;
        }
        return list;
    }

    private static void DrawJEnvButtonBody(Rectangle r, string label, bool enabled, Color tint, float alpha, bool underline)
    {
        bool over = enabled && JHover(r);
        float a = alpha * (enabled ? 1f : .45f);
        Color ink = over ? JJade : tint;
        float size = Math.Min(r.Height * .58f, Jpx(25));
        string text = JFit(jBody, label, size, (int)Math.Max(1, r.Width - Jpx(6)));
        JText(jBody, text, r.Center.X, r.Center.Y, size, ink * a, .5f);
        if (underline || over)
            JLine(r.Left + Jpx(7), r.Bottom, r.Right - Jpx(7), r.Bottom, ink * (.47f * a));
    }

    private static Rectangle JEnvReaderRect(JEnvAreas areas)
    {
        var r = areas.Reader;
        r.X += (int)(Jpx(34) * (1 - JOut(JUiElapsed(jEnvReaderAt, .235f))));
        return r;
    }

    private static Rectangle JEnvActionZoneInReader(Rectangle r)
    {
        int pad = Math.Min(r.Width / 9, (int)Jpx(42));
        int h = Math.Min(r.Height / 6, (int)Jpx(55));
        return new(r.X + pad, r.Bottom - pad / 2 - h, r.Width - 2 * pad, h);
    }

    private static Rectangle JEnvBodyView(Rectangle r)
    {
        int px = Math.Min(r.Width / 9, (int)Jpx(42));
        int top = Math.Min(r.Height / 5, (int)Jpx(110));
        int foot = Math.Min(r.Height / 3, (int)Jpx(135));
        return new(r.X + px, r.Y + top, r.Width - px * 2, Math.Max(1, r.Height - top - foot));
    }

    private static Rectangle JEnvCloseRect(Rectangle r) =>
        new(r.Right - (int)Jpx(140), r.Top + (int)Jpx(17), (int)Jpx(108), (int)Jpx(48));

    private static Rectangle JEnvCatalogueRect(Rectangle r)
    {
        var body = JEnvBodyView(r);
        return new(body.Left, body.Bottom + (int)Jpx(4), Math.Min(body.Width, (int)Jpx(280)), (int)Jpx(45));
    }

    private static int JEnvCatalogueCount(E id) => WeaponCatalogue.All.Count(e => MatchesRegion(e, id));

    private sealed record JEnvBodyPlan(int Limit);
    private static JEnvBodyPlan JEnvReaderBody(JEnvFrame frame, Rectangle view, bool draw, float alpha = 1f)
    {
        E id = frame.Reading;
        float y = view.Y + Jpx(20) - jEnvReaderScroll;
        float size = Jpx(25), step = Jpx(40);
        void Add(string text, Color color, float after = 0f)
        {
            y = JEnvText(text, view.X, y, view.Width, size, color * alpha, step, draw) + Jpx(after);
        }
        if (jEnvHelpOpen)
            Add(EnvironmentGuide(frame.Soul), JPaper);
        else
        {
            Add(EnvironmentRules.Descriptions[(int)id], JPaper, 15);
            Add("强度因子", JEnvWarm, 4);
            if (EnvironmentRules.Has(frame.Collection, id))
            {
                Add(JEnvSource(frame, id), JPale, 4);
                var st = EnvironmentRules.Strength(frame.Soul, id, frame.Natural);
                Add($"共同 ×{st.Shared:0.##}　森林 ×{st.Forest:0.##}　领域 ×{st.Domain:0.##}", JPale);
                Add($"适应性 ×{st.Adaptation:0.##}　合计 ×{st.Total:0.##}", JInk, 8);
                if (st.WeakeningTerrain != 0)
                    Add("削弱原因：" + EnvironmentDiscovery.NewNames(0, st.WeakeningTerrain), JEnvWarm, 8);
            }
            else Add("基础预览 · 尚未收集", JPale);
            Add("自然发现：" + EnvironmentDiscovery.Hint(id), JPale);
        }
        return new(Math.Max(0, (int)MathF.Ceiling(y - (view.Y - jEnvReaderScroll) - view.Height)));
    }

    private static void DrawJEnvReader(JEnvFrame frame, JEnvAreas areas)
    {
        var r = JEnvReaderRect(areas);
        float alpha = JOut(JUiElapsed(jEnvReaderAt, .235f));
        var ink = new Color(4, 17, 30);
        JBox(r.X, r.Y, r.Width, r.Height, ink * (.94f * alpha));
        JLine(r.Left, r.Top, r.Right, r.Top, JGold * (.39f * alpha));
        var body = JEnvBodyView(r);
        var close = JEnvCloseRect(r);
        string title = jEnvHelpOpen ? "收集与常驻" : EnvironmentRules.MechanismNames[(int)frame.Reading];
        JText(jKai, JFit(jKai, title, Jpx(34), (int)Math.Max(1, close.Left - body.X - Jpx(12))),
            body.Left, r.Top + Jpx(51), Jpx(34), JEnvWarm * alpha);
        // 说明是从详解里打开的时候，这个按钮只收起说明、详解还在，文案要如实写「收起说明」；
        // 直接从摘要打开说明时，收起就连整个阅读层一起收，才写「收起 ×」。
        DrawJEnvButtonBody(close, jEnvHelpOpen && jEnvBeforeHelp >= 0 ? "收起说明" : "收起 ×", true, JJade, alpha, false);
        jEnvReaderScroll = Math.Clamp(jEnvReaderScroll, 0, JEnvReaderBody(frame, body, false).Limit);
        JTraitClip(body, jEnvFit, () => JEnvReaderBody(frame, body, true, alpha));
        if (jEnvHelpOpen) return;
        int weapons = JEnvCatalogueCount(frame.Reading);
        if (weapons > 0)
            DrawJEnvButtonBody(JEnvCatalogueRect(r), $"共鸣武器 · {weapons}  >", true, JJade, alpha, false);
        foreach (var b in JEnvButtons(frame, JEnvActionZoneInReader(r), true))
            DrawJEnvButtonBody(b.Rect, b.Label, b.Enabled, b.Color, alpha, true);
    }

    private static void DrawJEnvActions(JEnvFrame frame, JEnvAreas areas)
    {
        float alpha = JRealmSummaryAlpha(frame.Reading) * JEnterAlpha();
        if (jEnvReaderOpen || alpha <= .001f) return;
        foreach (var b in JEnvButtons(frame, areas.Actions, false))
            DrawJEnvButtonBody(b.Rect, b.Label, b.Enabled, b.Color, alpha, true);
    }

    private static (JEnvIntent Intent, bool Hit) JEnvActionsHit(JEnvFrame frame, JEnvAreas areas, Point p)
    {
        if (jEnvReaderOpen || frame.Hits.Length == 0 || JRealmSummaryAlpha(frame.Reading) < .999f ||
            !areas.Actions.Contains(p)) return (default, false);
        foreach (var b in JEnvButtons(frame, areas.Actions, false))
            if (b.Rect.Contains(p)) return (b.Enabled ? b.Intent : default, true);
        return (default, false);
    }

    private static (JEnvIntent Intent, bool Hit) JEnvReaderHit(JEnvFrame frame, JEnvAreas areas, Point p)
    {
        var r = JEnvReaderRect(areas);
        if (!r.Contains(p)) return (default, false);
        if (JEnvCloseRect(r).Contains(p)) return (new(jEnvHelpOpen ? JEnvKind.Help : JEnvKind.Close), true);
        if (jEnvHelpOpen) return (default, true);
        if (JEnvCatalogueRect(r).Contains(p) && JEnvCatalogueCount(frame.Reading) > 0)
            return (new(JEnvKind.Catalogue, frame.Reading), true);
        var action = JEnvActionZoneInReader(r);
        if (action.Contains(p))
            foreach (var b in JEnvButtons(frame, action, true))
                if (b.Rect.Contains(p)) return (b.Enabled ? b.Intent : default, true);
        return (default, true);
    }
}

