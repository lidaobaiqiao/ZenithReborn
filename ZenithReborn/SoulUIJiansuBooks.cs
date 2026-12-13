using System;
using Microsoft.Xna.Framework;
using Terraria;
using Microsoft.Xna.Framework.Graphics;
using Terraria.GameContent;
using Terraria.GameInput;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 三页新版宽屏（成长、环境、图鉴）的公共分发：帧数据、五个契约入口的调度、批次与顶栏。
// 参照 02-公共接线参考.cs.txt，按当前工作区核对后落地。各页只实现自己的五入口，不重复这里的批次恢复。
public partial class SoulUI
{
    // 一份帧数据：内容区（画布坐标）、指针、滚轮原始增量、左右按下沿、裁剪矩阵。三组各拿一份，不重复换算。
    private readonly record struct JPageFrame(Rectangle Content, Point Pointer, int Wheel,
        bool Left, bool Right, Matrix Fit);

    // 三页新版宽屏是否在用。旧版、紧凑档仍走 DrawProgress / DrawEnvironments / DrawWeaponCatalogue。
    private static bool JBookPage => JNavigation &&
        page is SoulUIPages.Memories or SoulUIPages.Environments or SoulUIPages.Catalogue;

    // 组一份帧。input 为真时才取输入；输入中或原版屏蔽输入时交给输入法，滚轮与按下沿都不发。
    private static JPageFrame JBookFrame(bool input)
    {
        int x = (int)MathF.Round(JWidth * .06f);
        int y = (int)MathF.Round(JHeight * .13f);
        int bottom = Math.Min(JBottom - (int)Jpx(12), (int)MathF.Round(JHeight * .90f));
        Rectangle bounds = new(x, y, JWidth - 2 * x, Math.Max(1, bottom - y));
        bool take = input && !JTyping && !Main.blockInput;
        return new(bounds, jPointer, take ? PlayerInput.ScrollWheelDelta : 0,
            take && Main.mouseLeft && Main.mouseLeftRelease,
            take && Main.mouseRight && Main.mouseRightRelease,
            Matrix.CreateScale(jView.Scale) * Main.UIScaleMatrix);
    }

    private static void ResetJBooks()
    {
        ResetJRealmView();
        ResetJGrowth();
        ResetJEnvironment();
        ResetJCatalogue();
    }

    // 逐层退回：观境优先，然后本页自己的层，再是查询，最后交公共历史。每次只退一层。
    private static bool ExitJBookLayer()
    {
        if (JTyping || Main.blockInput) return false;
        if (page == SoulUIPages.Environments && EndJRealmView()) return true;
        bool used = page switch
        {
            SoulUIPages.Memories => ExitJGrowth(),
            SoulUIPages.Environments => ExitJEnvironment(),
            SoulUIPages.Catalogue => ExitJCatalogue(),
            _ => false
        };
        if (used) return true;
        if (JCanSearch && JQuery(page).Length > 0)
        {
            ChangeJQuery(page, "");
            return true;
        }
        if (page == JParent) return false;
        SelectPage(JParent);
        return true;
    }

    // 三页的输入入口。页内弹层先拿到外部点击；切页或点击关闭菜单后立即返回 true，不再派发同一点击。
    private static bool InputJBook()
    {
        var f = JBookFrame(true);
        bool used = jSearchDismiss || JTyping || Main.blockInput;
        jSearchDismiss = false;
        if (!used)
        {
            int source = page;
            used = page switch
            {
                SoulUIPages.Memories => InputJGrowth(editing, f),
                SoulUIPages.Environments => InputJEnvironment(editing, f),
                SoulUIPages.Catalogue => InputJCatalogue(editing, f),
                _ => false
            };
            // 页内没吃掉且没有切页：顶栏（页签、返回、关闭）最后再看。
            if (!used && source == page && f.Left) used = HandleJiansuHeader(f.Pointer);
        }
        if (Main.mouseLeft) Main.mouseLeftRelease = false;
        if (Main.mouseRight) Main.mouseRightRelease = false;
        PlayerInput.ScrollWheelDelta = 0;
        return used || f.Left || f.Right || f.Wheel != 0;
    }

    // 三页的绘制入口：整屏打底，按剑宿画布投影，结束时恢复原批次。环境页的景物用全屏，其余页用低亮底图。
    private static bool DrawJBook(SoulItem soul, Rectangle panel)
    {
        if (!JBookPage) return false;
        var previous = jView;
        // UI 绘制层的 panel 已是 UI 逻辑像素。
        jView = SoulJiansuPlacement.Fit(panel.Width, panel.Height);
        if (JCompact || !LoadJiansuFonts()) { jView = previous; return false; }
        ApplyJSkyFrame();
        var f = JBookFrame(false);
        var batch = Main.spriteBatch;
        Matrix old = Main.UIScaleMatrix;
        float previousOpacity = jOpacity;
        jOpacity = 1f;
        // 游戏按整数截断逻辑宽高，覆盖缩放后屏幕末端的不足一个逻辑像素。
        batch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, panel.Width + 1, panel.Height + 1),
            new Rectangle(0, 0, 1, 1), JNight);
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, f.Fit);
        try
        {
            if (page != SoulUIPages.Environments) DrawJiansuBookSky(soul);
            string hint;
            switch (page)
            {
                case SoulUIPages.Memories:
                    DrawJGrowth(soul, f);
                    hint = HintJGrowth();
                    break;
                case SoulUIPages.Environments:
                    // 画景铺满全屏（0,0,JWidth,JHeight）。先刷新本帧快照（只算数据不画；查找可能改了查阅目标），
                    // 按快照的查阅境读一份画景快照并铺底，最后题名、正文与长卷叠在景上。
                    JEnvSyncSearch(JEnvSnapshot(soul));
                    var shot = ReadJRealmShot(soul, JEnvSnapshot(soul).Reading, f);
                    DrawJRealm(shot, f);
                    // 观境展开时页面自己的题名、摘要、按钮与长卷随公共文字一起退去：画景不受影响。
                    jOpacity = JRealmChrome;
                    DrawJEnvironment(soul, f);
                    hint = HintJEnvironment();
                    break;
                default:
                    DrawJCatalogue(soul, f);
                    hint = HintJCatalogue();
                    break;
            }
            // 观境展开时公共文字淡出；完全退去就不再画顶栏与底栏（环境页的页面文字已在分支里乘过同一系数）。
            if (jOpacity <= .001f) return true;
            DrawJiansuHeader(soul);
            JLine(0, JBottom, JWidth, JBottom, JGold * .12f);
            DrawJHint(JTyping ? JFindHelp :
                Main.GameUpdateCount < feedbackUntil && feedback.Length > 0 ? feedback : hint ?? "");
        }
        finally
        {
            jOpacity = previousOpacity;
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, RasterizerState.CullNone, null, old);
        }
        return true;
    }
}
