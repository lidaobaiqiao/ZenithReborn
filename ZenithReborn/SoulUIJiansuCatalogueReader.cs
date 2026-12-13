using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace ZenithReborn;

// 剑籍（图鉴详情读面）：颜色行、按任务书 03 节五条的阅读顺序、统一测量与绘制、独立滚动与裁剪。
// 只按当前 displayed 取数；动作以带 type、条目号和动作类型的意图交回，由 Catalogue 统一应用。
// 正文的高度与命中出自同一段排布（JCatReaderBody），不会出现测量阶段跳过按钮导致文字互压。
public partial class SoulUI
{
    // 剑籍内的动作类型。
    private enum JCatActionKind { None, Colour, LocateStar, LocateBag, Trait, FamilyTrait, Environment, Full, Close }
    private readonly record struct JCatAction(JCatActionKind Kind, int Type = 0, SwordFamily Family = SwordFamily.None,
        int Env = 0, string Key = null);

    // 剑籍面板宽约视口 31%–36%，贴内容区右缘。
    private static Rectangle JCatReaderBounds(Rectangle content)
    {
        var board = JCatBoard(content);
        int width = JCatReaderWidth(content);
        int top = board.Y + (int)(content.Height * .225f);
        return new(board.Right - width, top, width, Math.Max(1, board.Y + (int)(content.Height * .96f) - top));
    }

    private static Rectangle JCatReaderInner(Rectangle frame)
    {
        int left = Math.Min(frame.Width / 8, (int)Jpx(50));
        int right = Math.Min(frame.Width / 12, (int)Jpx(28));
        return new(frame.X + left, frame.Y, Math.Max(1, frame.Width - left - right), frame.Height);
    }

    private static Rectangle JCatReaderClose(Rectangle viewport)
    {
        int size = (int)Jpx(44);
        return new(viewport.X, viewport.Y + (int)Jpx(18), size, size);
    }

    // 当前焦点条目的展示颜色（displayed）。
    private static int JCatFocusDisplayed(JCatFrame frame, WeaponCatalogueEntry entry) => JCatDisplayed(frame, entry);

    // 本组是否精确到颜色：存在外部指定色、玩家选色或查询精确命中色时为真。
    private static bool JCatExactColour(JCatFrame frame, WeaponCatalogueEntry entry)
    {
        if (catalogueType > 0 && entry.Contains(catalogueType)) return true;
        if (jCatColour > 0 && entry.Contains(jCatColour)) return true;
        return frame.Query.Length > 0 && !HasText(entry.Name, frame.Query) &&
            entry.Types.Any(t => HasText(CatalogueName(t), frame.Query));
    }

    // ---------- 测量与绘制（同一份列表产生高度、绘制与命中） ----------

    // 剑籍正文。render 为 false 只算高度；可点矩形与动作在两条路径下都写进 rects（命中与绘制同一来源），
    // 绘制调用本身只在 render 为真时发生。返回内容底部纵坐标（画布单位）。
    private static float JCatReaderBody(JCatFrame frame, WeaponCatalogueEntry entry, int displayed,
        Rectangle viewport, float fixedBottom, float scroll, bool render, List<(Rectangle, JCatAction)> rects)
    {
        int x = viewport.X, w = viewport.Width;
        float top = fixedBottom + Jpx(20) - scroll;
        float end = top;
        // 矩形与动作在测量、命中与绘制三条路径下都收集；绘制本身只在 render 为真时发生。
        var sink = rects;

        // 阅读顺序第 1 条的补充行：阶段、常规/非常规、合组说明。
        string sub = (entry.Unusual ? "非常规武器" : "常规刀剑") + " · " + WeaponCatalogue.EraName(entry.Era) +
            (entry.Types.Count > 1 ? $" · {entry.Types.Count} 种颜色合组" : "");
        end = JCatLines(sub, x, end, w, JMuted, .68f, render) + Jpx(16);

        // 颜色行：合组只列一条，展示每个真实小图标，选中色有底线与文本名。
        if (entry.Types.Count > 1) end = JCatColourRow(entry, displayed, x, end, w, render, rects) + Jpx(14);

        // 阅读顺序第 2 条：第一屏优先给当前状态与可用操作。
        var hosted = frame.Soul != null
            ? JiansuSlots(frame.Soul).FirstOrDefault(s => !s.Item.IsAir && s.Item.type == displayed) : null;
        int bagSlot = frame.Soul != null && Main.LocalPlayer != null
            ? LibraryItems(Main.LocalPlayer).FirstOrDefault(i => Main.LocalPlayer.inventory[i].type == displayed, -1) : -1;
        string stateText =
            hosted != null ? $"当前剑魂 · {hosted.RoleName}" + (frame.Paused.Contains(displayed) ? " · 暂停" : "")
            : bagSlot >= 0 ? "在背包"
            : frame.Possessed.Contains(displayed) ? "已持有" : "尚未持有";
        // 搜索的颜色与组内持有色不一致时明确写出来，不为另一个颜色显示定位键。
        if (JCatExactColour(frame, entry) && !frame.Possessed.Contains(displayed) && entry.Types.Any(frame.Possessed.Contains))
            stateText = "本组已持有 · 此色尚未持有";
        end = JCatLines(stateText, x, end, w, hosted != null ? JJade : JPaper, .78f, render) + Jpx(8);

        // 定位动作：两个都有时并列；暂停可定位，不显示绿色有效由状态文字负责。
        float buttonW = Math.Min(Jpx(246), hosted != null && bagSlot >= 0 ? (w - Jpx(20)) * .5f : w - Jpx(12));
        if (hosted != null)
        {
            var rect = new Rectangle(x, (int)end, (int)buttonW, (int)Jpx(34));
            JCatButton(rect, "定位阵中剑星", render, sink, new(JCatActionKind.LocateStar, Type: displayed));
        }
        if (bagSlot >= 0)
        {
            var rect = new Rectangle(hosted != null ? x + (int)buttonW + (int)Jpx(16) : x, (int)end, (int)buttonW, (int)Jpx(34));
            JCatButton(rect, "定位随身剑库", render, sink, new(JCatActionKind.LocateBag, Type: displayed));
        }
        if (hosted != null || bagSlot >= 0) end += Jpx(42);

        // 阅读顺序第 3 条：获取途径、所属族与特性 / 环境链接。
        end = JCatSection("获取途径", entry.Acquisition + " 合成材料与站点请将对应材料交给指南查询当前配方。", x, end, w, render) + Jpx(10);
        string families = WeaponFamilyTags.Of(displayed);
        end = JCatSection("所属体系", families.Length == 0
            ? "当前没有族级加成；可作为独立主剑寄宿。"
            : families + "。族级效果与激活条件可在「剑魂特性」中查看。", x, end, w, render) + Jpx(6);
        if (frame.Soul != null)
        {
            string traitKey = JTraitKeyFor(displayed);
            if (traitKey.Length > 0)
            {
                var rect = new Rectangle(x, (int)end, (int)Math.Min(w - Jpx(12), Jpx(274)), (int)Jpx(34));
                JCatButton(rect, "查看特性", render, sink, new(JCatActionKind.Trait, Key: traitKey));
                end += Jpx(44);
            }
            else
            {
                // 只确定所属族时按每个实际成员给分类入口；多条逐剑来源不伪造唯一 Key。
                SwordFamily tags = WeaponFamilyTags.Membership(displayed);
                foreach (SwordFamily member in jCatFamilies)
                {
                    if ((tags & member) == 0) continue;
                    var rect = new Rectangle(x, (int)end, (int)Math.Min(w - Jpx(12), Jpx(274)), (int)Jpx(34));
                    JCatButton(rect, "查看特性 · " + WeaponFamilyTags.Name(member), render, sink,
                        new(JCatActionKind.FamilyTrait, Family: member));
                    end += Jpx(44);
                }
            }
        }

        // 阅读顺序第 4 条：攻击与能力。族描述首段 + 按真实来源列专属能力；无额外内容时省略该节。
        string attack = WeaponFamilies.Description(entry.Type) + "。保留本剑的独立伤害；族与环境效果按当前有效寄宿组合结算。";
        var details = new List<string>();
        var ore = PrehardOreTypes.All.FirstOrDefault(t => t.Type == displayed);
        if (ore.Type > 0) details.Add("矿石特性 · " + ore.Title + "：" + ore.Description + " 需有效寄宿，可放主攻或支援槽。");
        var early = EarlySwordRules.ForItem(displayed);
        if (early.Type > 0) details.Add("专属能力 · " + early.Name + "：" + early.Description + " 需有效寄宿；残缺刃不触发。");
        var cavern = CavernSwordRules.All.FirstOrDefault(t => t.Type == displayed);
        if (cavern.Type > 0) details.Add("专属能力 · " + cavern.Item2 + "：" + cavern.Item3 + " 需有效寄宿；残缺刃不触发。");
        var mainline = MainlineSwordRules.All.FirstOrDefault(t => t.Type == displayed);
        if (mainline.Type > 0) details.Add("专属能力 · " + mainline.Name + "：" + mainline.FullDescription + " 需有效寄宿；残缺刃不触发。");
        string attackFull = details.Count == 0 ? attack : attack + "\n" + string.Join("\n", details);
        end = JCatSectionFull("攻击与能力", attackFull, details.Count > 0, x, end, w, render, sink) + Jpx(10);

        // 环境共鸣与每个真实绑定的入口；无固定绑定保留自然发现解释，不伪造环境。
        var environments = WeaponEnvironmentAttributes.ForType(displayed);
        end = JCatSection("环境共鸣", environments.Count == 0
            ? "本剑没有固定环境绑定，可通过实际环境战斗发现与收集共鸣。"
            : string.Join("、", environments.Select(e => e.Name)) + "。强度、收集与领域操作见「环境之力」。", x, end, w, render) + Jpx(6);
        foreach (var region in environments)
        {
            var rect = new Rectangle(x, (int)end, (int)Math.Min(w - Jpx(12), Jpx(292)), (int)Jpx(32));
            JCatButton(rect, "查看环境 · " + region.Name, render, sink,
                new(JCatActionKind.Environment, Env: (int)region.Id));
            end += Jpx(42);
        }
        return end;
    }

    // 一个可点按钮：render 为真时画底衬、底线与文字；矩形与动作总是记下（命中与绘制同一来源）。
    private static void JCatButton(Rectangle rect, string label, bool render,
        List<(Rectangle, JCatAction)> sink, JCatAction act)
    {
        if (render)
        {
            bool over = rect.Contains(jPointer);
            if (over) JLine(rect.X, rect.Bottom, rect.Right, rect.Bottom, JJade * (.6f * jCatSwapAlpha), 1f);
            JText(jBody, JFit(jBody, label, Jpx(24), Math.Max(1, rect.Width - (int)Jpx(14))),
                rect.X + Jpx(3), rect.Center.Y, Jpx(24), (over ? JInk : JJade) * jCatSwapAlpha);
        }
        sink?.Add((rect, act));
    }

    // 「标题 + 正文」小节。返回内容底部。
    private static float JCatSection(string title, string body, int x, float y, int w, bool render)
    {
        if (render) JText(jBody, title, x, y, Jpx(27), JGold * (.94f * jCatSwapAlpha));
        return JCatLines(body, x, y + Jpx(34), w, JInk, .75f, render) + Jpx(14);
    }

    // 复杂规则可展开的小节：收起只取前两行摘要，展开给全文；可展开才给入口。
    private static float JCatSectionFull(string title, string body, bool expandable, int x, float y, int w,
        bool render, List<(Rectangle, JCatAction)> sink)
    {
        if (render) JText(jBody, title, x, y, Jpx(27), JGold * .94f);
        float top = y + Jpx(34);
        bool open = expandable && jCatFullKey == title;
        var lines = JTWrap(body, Jpx(27), w);
        var shown = open ? lines : lines.Take(2).ToList();
        float end = top;
        if (render)
            foreach (string line in shown)
            {
                JText(jBody, line, x, end, Jpx(27), JInk * jCatSwapAlpha);
                end += Jpx(43);
            }
        else end += Jpx(43) * shown.Count;
        if (expandable && lines.Count > 2)
        {
            string label = open ? "收起完整规则" : $"展开完整规则（{lines.Count} 行）";
            var rect = new Rectangle(x, (int)end, (int)Math.Min(w - Jpx(12), Jpx(280)), (int)Jpx(30));
            if (render)
            {
                bool over = rect.Contains(jPointer);
                JText(jBody, label, rect.X + Jpx(8), rect.Center.Y, Jpx(26), over ? JJade : JPale);
            }
            sink?.Add((rect, new(JCatActionKind.Full, Key: title)));
            end += Jpx(36);
        }
        return end + Jpx(14);
    }

    // 折行文字：正文 26px、行距 43px。返回底部。颜色统一乘换剑换入进度。
    private static float JCatLines(string text, int x, float y, int w, Color color, float tone, bool render)
    {
        float size = Jpx(26);
        float step = Jpx(43);
        var lines = JTWrap(text, size, w);
        if (render)
            foreach (string line in lines)
            {
                JText(jBody, line, x, y, size, color * (tone * jCatSwapAlpha));
                y += step;
            }
        else y += step * lines.Count;
        return y;
    }

    // 颜色行：合组只占一条，即全部真实小图标横排（窄面板自动换行）；选中色有底线与文本名，不能只凭色相判断。
    private static float JCatColourRow(WeaponCatalogueEntry entry, int shown, int x, float y, int w, bool render,
        List<(Rectangle, JCatAction)> sink)
    {
        int size = Math.Max(1, (int)Jpx(44));
        int gap = (int)Jpx(8);
        int perRow = Math.Max(1, w / Math.Max(1, size + gap));
        Color[] swatches = [new(104, 185, 243), new(233, 109, 120), new(138, 207, 147),
            new(194, 149, 238), new(239, 243, 235), new(243, 209, 103), new(245, 159, 90)];
        float glow = JOut(JUiElapsed(jCatColourAt, .22f));
        for (int i = 0; i < entry.Types.Count; i++)
        {
            int type = entry.Types[i];
            var rect = new Rectangle(x + i % perRow * (size + gap), (int)y + i / perRow * (size + gap), size, size);
            if (render)
            {
                int hue = type switch
                {
                    ItemID.RedPhaseblade or ItemID.RedPhasesaber => 1,
                    ItemID.GreenPhaseblade or ItemID.GreenPhasesaber => 2,
                    ItemID.PurplePhaseblade or ItemID.PurplePhasesaber => 3,
                    ItemID.WhitePhaseblade or ItemID.WhitePhasesaber => 4,
                    ItemID.YellowPhaseblade or ItemID.YellowPhasesaber => 5,
                    ItemID.OrangePhaseblade or ItemID.OrangePhasesaber => 6,
                    _ => 0
                };

                var center = rect.Center.ToVector2();
                bool selected = type == shown;
                float alpha = (selected || rect.Contains(jPointer) ? 1f : .68f) * JEnterAlpha() * jCatSwapAlpha;
                JSolid(center, Jpx(12), swatches[hue] * alpha);
                JRing(center, Jpx(17), (selected ? JJade * (.55f + .45f * glow) : JMuted * .33f) * alpha, 28);
            }
            sink?.Add((rect, new(JCatActionKind.Colour, Type: type)));
        }
        return y + ((entry.Types.Count + perRow - 1) / perRow) * (size + gap) + Jpx(8);
    }

    // ---------- 剑籍头部（固定不滚动） ----------

    // 顶部固定：名称、编号、真实物品图标、收起箭头。返回固定区底部（画布坐标）。
    private static float JCatReaderHead(WeaponCatalogueEntry entry, int displayed, Rectangle viewport, bool render)
    {
        float y = viewport.Y + Jpx(14);
        // 收起箭头（左缘始终可见；点它或同一图标都收剑籍）。
        if (render)
        {
            var close = JCatReaderClose(viewport);
            bool over = close.Contains(jPointer);
            var tip = close.Center.ToVector2();
            JLine(tip.X + Jpx(6), tip.Y - Jpx(7), tip.X - Jpx(3), tip.Y, over ? JJade : JPaper, 1.6f);
            JLine(tip.X - Jpx(3), tip.Y, tip.X + Jpx(6), tip.Y + Jpx(7), over ? JJade : JPaper, 1.6f);
        }
        // 实物图标：切色 140ms 交叉淡化（旧图淡出、新图淡入），换图围绕同一中心。
        float size = Jpx(76);
        var iconAt = new Vector2(viewport.X + Jpx(91), y + size * .56f);
        if (render)
        {
            int shown = displayed;
            float swap = JUiElapsed(jCatColourAt, .14f);
            if (jCatColourFrom > 0 && jCatColourFrom != shown && swap < 1f && jCatFrame != null)
                JCatIcon(jCatColourFrom, iconAt, size, jCatFrame.Possessed.Contains(jCatColourFrom), JEnterAlpha() * (1f - swap));
            JCatIcon(shown, iconAt, size, true, JEnterAlpha() * (jCatColourFrom == shown ? 1f : (.35f + .65f * swap)));
        }
        // 标题：36px 水平排版，整名优先可覆盖字体，超长折行并推开其余内容。
        string name = CatalogueName(displayed);
        float textX = viewport.X + Jpx(151);
        float textW = Math.Max(Jpx(60), viewport.Right - textX - Jpx(12));
        float nameSize = Jpx(36);
        var nameLines = JTWrap(name, nameSize, textW);
        if (render)
        {
            foreach (string line in nameLines)
            {
                JText(jTitle, line, textX, y + Jpx(10), nameSize, JInk * JEnterAlpha());
                y += Jpx(46);
            }
            JText(jBody, "编号 " + entry.Number, textX, y + Jpx(2), Jpx(24), JMuted * .85f * JEnterAlpha());
        }
        else y += Jpx(46) * nameLines.Count;
        float bottom = Math.Max(y + Jpx(30), iconAt.Y + size * .6f) + Jpx(10);
        if (render) JLine(viewport.X + Jpx(12), bottom, viewport.Right - Jpx(12), bottom, JGold * .18f, 1.2f);
        return bottom + Jpx(10);
    }

    // ---------- 动作出口 ----------

    // 剑籍动作的统一出口。切色留在本页；跨页动作写成意图，由输入口当帧应用。
    private static void JCatDispatchReader(JCatAction act, WeaponCatalogueEntry entry, int displayed)
    {
        switch (act.Kind)
        {
            case JCatActionKind.Colour:
                if (act.Type > 0 && entry.Contains(act.Type))
                {
                    jCatColourFrom = displayed;
                    catalogueType = 0;
                    jCatColour = act.Type;
                    jCatColourAt = JUiNow;
                }
                break;
            case JCatActionKind.LocateStar:
                jCatQueued = new(JCatIntentKind.LocateStar, Number: entry.Number, Type: displayed);
                break;
            case JCatActionKind.LocateBag:
                jCatQueued = new(JCatIntentKind.LocateBag, Number: entry.Number, Type: displayed);
                break;
            case JCatActionKind.Trait:
                jCatQueued = new(JCatIntentKind.Trait, Key: act.Key);
                break;
            case JCatActionKind.FamilyTrait:
                jCatQueued = new(JCatIntentKind.FamilyTrait, Family: act.Family);
                break;
            case JCatActionKind.Environment:
                jCatQueued = new(JCatIntentKind.Environment, Env: (SwordEnvironment)act.Env);
                break;
            case JCatActionKind.Full:
                jCatFullKey = jCatFullKey == act.Key ? "" : act.Key;
                break;
            case JCatActionKind.Close:
                JCatCloseReader();
                break;
        }
    }

    // 剑籍内产生的跨页意图，由 Catalogue 的输入口当帧应用。
    private static JCatIntent jCatQueued;

    // 换剑换入进度的当帧采样（1 = 完全显示）。绘制端用它压低新内容。
    private static float jCatSwapAlpha = 1f;

    // ---------- 独立滚动 ----------

    // 剑籍正文总高：走一遍测量。
    private static float JCatReaderHeight(JCatFrame frame, WeaponCatalogueEntry entry, int displayed,
        Rectangle viewport, float fixedBottom)
    {
        var sink = new List<(Rectangle, JCatAction)>();
        return JCatReaderBody(frame, entry, displayed, viewport, fixedBottom, 0f, false, sink) - fixedBottom;
    }

    // 剑籍的滚轮：指针停在详情上时只动详情，触底也不把武器架滚走。
    private static bool JCatReaderWheel(JCatFrame frame, WeaponCatalogueEntry entry, int displayed,
        Rectangle viewport, float fixedBottom, int wheel)
    {
        if (wheel == 0 || !viewport.Contains(jPointer)) return false;
        int limit = Math.Max(0, (int)MathF.Ceiling(JCatReaderHeight(frame, entry, displayed, viewport, fixedBottom) - (viewport.Bottom - fixedBottom)));
        jCatReaderScroll = Math.Clamp(jCatReaderScroll - wheel / 120 * (int)Jpx(88), 0, limit);
        return true;
    }

    // ---------- 剑籍输入 ----------

    // 剑籍的一次滚轮与点击。返回 true 表示消费。
    private static bool JCatReaderInput(JCatFrame frame, JPageFrame f, WeaponCatalogueEntry entry)
    {
        int displayed = JCatFocusDisplayed(frame, entry);
        var viewport = JCatReaderBounds(f.Content);
        float slide = JCatReaderProgress();
        viewport.X += (int)(Jpx(34) * (1f - slide)); // 与绘制同一位置。
        if (!viewport.Contains(f.Pointer)) return false;
        if (slide < .5f) return true;
        viewport = JCatReaderInner(viewport);
        if (!viewport.Contains(f.Pointer)) return true;
        float fixedBottom = JCatReaderHead(entry, displayed, viewport, false);

        if (JCatReaderWheel(frame, entry, displayed, viewport, fixedBottom, f.Wheel)) return true;
        if (!f.Left) return true;

        var close = JCatReaderClose(viewport);
        if (close.Contains(f.Pointer)) { JCatCloseReader(); return true; }
        // 输入阶段只做布局；被裁掉的按钮不能命中。
        if (f.Pointer.Y >= (int)fixedBottom)
        {
            var rects = new List<(Rectangle, JCatAction)>();
            JCatReaderBody(frame, entry, displayed, viewport, fixedBottom, jCatReaderScroll, false, rects);
            foreach (var (rect, act) in rects)
                if (rect.Contains(f.Pointer)) { JCatDispatchReader(act, entry, displayed); return true; }
        }
        return true;
    }

    // ---------- 剑籍绘制 ----------

    // 剑籍整面：右衬墨蓝渐隐（内侧无金线），头部固定，正文独立滚动与裁剪；从右 34px 滑入。
    private static void JCatDrawReader(JCatFrame frame, JCatLayout layout, JPageFrame f, Matrix fit)
    {
        var entry = JCatFocusEntry(frame);
        if (entry == null) return;
        int displayed = JCatFocusDisplayed(frame, entry);
        var viewport = JCatReaderBounds(f.Content);
        float slide = JCatReaderProgress();
        if (slide <= .001f) return;
        var shifted = viewport with { X = viewport.X + (int)(Jpx(34) * (1f - slide)) };

        // 纸衬只在阅读时出现，内侧缓慢渐隐，不能成为压住全页的大框。
        Color paper = new(7, 18, 33);
        int fade = Math.Max(1, shifted.Width / 6);
        JBox(shifted.X + fade, shifted.Y, shifted.Width - fade, shifted.Height, paper * (.90f * slide));
        for (int i = 0; i < 12; i++)
        {
            int a = i * fade / 12, b = (i + 1) * fade / 12;
            if (b > a) JBox(shifted.X + a, shifted.Y, b - a, shifted.Height, paper * ((i + .5f) / 12f * .90f * slide));
        }
        shifted = JCatReaderInner(shifted);

        float fixedBottom = JCatReaderHead(entry, displayed, shifted, true);
        // 换剑 150ms：标题、实物图与短文按同一 type 同步换入；旧长文滚动量已在切换时清零。
        jCatSwapAlpha = jCatSwapAt > 0 && JUiNow - jCatSwapAt < .15f ? JOut(JUiElapsed(jCatSwapAt, .15f)) : 1f;
        // 正文独立滚动与裁剪；图标与收起箭头固定在头部。上下文变化重排时滚动量钳到有效范围。
        int limit = Math.Max(0, (int)MathF.Ceiling(JCatReaderHeight(frame, entry, displayed, shifted, fixedBottom) - (shifted.Bottom - fixedBottom)));
        jCatReaderScroll = Math.Clamp(jCatReaderScroll, 0, limit);
        JTraitClip(new(shifted.X, (int)fixedBottom, shifted.Width, Math.Max(1, shifted.Bottom - (int)fixedBottom)), fit, () =>
        {
            var sink = new List<(Rectangle, JCatAction)>();
            JCatReaderBody(frame, entry, displayed, shifted, fixedBottom, jCatReaderScroll, true, sink);
            // 正文滚动标记。
            if (limit > 0) JCatScrollMark(new(shifted.X, (int)fixedBottom, shifted.Width, shifted.Bottom - (int)fixedBottom),
                jCatReaderScroll, limit + (shifted.Bottom - (int)fixedBottom), JGold * .5f);
        });
    }
}
