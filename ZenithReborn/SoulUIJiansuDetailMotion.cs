using Microsoft.Xna.Framework;
using System.Text;
using Terraria;

namespace ZenithReborn;

public partial class SoulUI
{
    private sealed record JDetailState(JiansuSlot Star, JiansuLink[] Tracks, int Speed, bool Pinned);
    private static JDetailState jDetail, jOutgoing;
    private static float jDetailAt, jExitAt, jExitLine, jExitAge, jDetailAge, jOpacity = 1;
    private static float JSectionAlpha(float start) => JOut((jDetailAge-start)/.17f);

    private static void DrawJDetailSequence(SoulItem soul, Player player, JiansuSlot fallback, JiansuSlot pinned,
        JiansuLink[] links, int speed, List<JiansuIcon> icons)
    {
        if (jCompare != null && (JNow >= jCompare.Until || !ReferenceEquals(pinned?.Item,jCompare.After)))
            jCompare = null;
        if (JPreviewMove && jiansuDrag.Swap >= 0)
            jCompare = new(soul.ItemAt(jiansuDrag.Swap),jiansuDrag.Item,JNow+2);
        else if (jiansuDrag != null) jCompare = null;
        bool preview = jiansuHostDrag?.Drop?.Preview != null;
        // 排布时旧详情的退场快照会把上一帧的成轨数留在右栏。
        bool live = preview || JPreviewMove;
        bool arriving = jAnimate && jFlight is {Returning:false} flight && pinned?.Id == flight.Slot &&
            ReferenceEquals(flight.Item,pinned.Item) && JFlightAge < JFlightTime+.48f;
        JiansuSlot shown = SoulJiansuPlacement.WideSky ? JCodexStar(soul, player) : fallback;
        bool tucked = SoulJiansuPlacement.WideSky && (jiansuHostDrag != null || jiansuDrag is { Moving: true });
        if (tucked) return;
        var desired = shown == null || arriving ? null : new JDetailState(shown, links, speed, SoulJiansuPlacement.WideSky || pinned != null);
        if (jDetail?.Star.Id != desired?.Star.Id || !ReferenceEquals(jDetail?.Star.Item,desired?.Star.Item) ||
            jDetail?.Pinned != desired?.Pinned)
        {
            float age = JNow - jDetailAt;
            if (jDetail != null && age >= 0)
            {
                jOutgoing = jDetail;
                jExitAt = JNow;
                jExitLine = jDetail.Pinned ? JOut(age/.28f) : 0;
                jExitAge = jDetail.Pinned ? age : 10;
            }
            jDetailAt = JNow + (jOutgoing != null ? .15f : 0);
        }
        jDetail = desired;
        try
        {
            if (jOutgoing != null && !live && jAnimate && JNow-jExitAt < .15f)
            {
                var old = jOutgoing;
                float p = JElapsed(jExitAt,.15f);
                float opacity = 1 - p*p;
                DrawJLeader(old.Star,jExitLine*(1-p*p));
                jDetailAge = jExitAge;
                DrawJiansuDetail(soul,player,old.Star,old.Tracks,old.Speed,icons,opacity);
                return;
            }
            jOutgoing = null;
            if (desired == null && !preview) return;
            if (live) jDetailAt = JNow - 10;
            jDetailAge = jAnimate && pinned != null && !live ? JNow-jDetailAt : 10;
            if (!SoulJiansuPlacement.WideSky && pinned != null && !preview) DrawJLeader(pinned,JOut(jDetailAge/.28f));
            if (jDetailAge >= .28f)
                DrawJiansuDetail(soul,player,fallback,links,speed,icons,1);
        }
        finally
        {
            jOpacity = 1;
            if (!preview && jCompare != null)
                DrawJComparison(player,soul,jCompare.Before,jCompare.After,JRight+22,icons);
        }
    }

    private static void DrawJLeader(JiansuSlot star, float progress)
    {
        if (progress <= 0) return;
        Vector2 center = jView.Project(star.Position), node = new(JRight,JCenter.Y);
        // 与规格一样按设计像素计算水平距离，先投影到当前天幕，再由 UI 批次缩放。
        Vector2 title = new(JRight+150,JTop+11);
        bool near = JRight-center.X <= 260;
        Vector2 direction = Vector2.Normalize((near ? node : title)-center);
        float edge = ShapeOf(star) switch
        {
            JShape.Grace => 17,
            JShape.Fortune => 30,
            JShape.Strike => 34 / (Math.Max(Math.Abs(direction.X), Math.Abs(direction.Y)) +
                2.35f * Math.Min(Math.Abs(direction.X), Math.Abs(direction.Y))),
            _ => 33
        };
        Vector2 start = center + direction*((edge+3)*jView.IconScale);
        float head = JUnit(progress/.38f);
        float width = Math.Max(1.25f, .96f/JPixelScale);
        if (near) JLine(start,Vector2.Lerp(start,node,head),JGold*.8f,width);
        else
        {
            for (int i=0;i<16 && i<16*head;i++)
            {
                float t = i/16f;
                JLine(start+direction*(32*t), start+direction*Math.Min(32*head,(i+1)*2),
                    JGold*(1-t*t),width*1.35f);
            }
        }
        // 只在有选中项时绘制这段弧线，沿标题留白转入，不穿过图标和读数。
        float tail = JUnit((progress-.38f)/.62f);
        Vector2 corner = new(JRight+2,JTop+44);
        Vector2 mid = Vector2.Lerp(node,corner,.5f) - new Vector2(44,0);
        Vector2 last = node;
        for (int i=1;i<=40 && tail>0;i++)
        {
            float t = Math.Min(i/40f,tail);
            float u = Math.Min(1,t/.75f);
            Vector2 next = Vector2.Lerp(Vector2.Lerp(node,mid,u),Vector2.Lerp(mid,corner,u),u);
            if (t>.75f)
            {
                // 绕过图标上沿，再指向首字。
                u = (t-.75f)*4;
                Vector2 control = new(JRight+12,JTop-5);
                next = Vector2.Lerp(Vector2.Lerp(corner,control,u),Vector2.Lerp(control,title,u),u);
            }
            JLine(last,next,JGold*.68f,width);
            last=next;
            if (t>=tail) break;
        }
    }

    private const int JNameRows = 5, JNameLimit = 4 * JNameRows;

    private static void DrawJName(string name, float x, float y, float size, float step)
    {
        int index = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            float a = JSectionAlpha(.28f + index*.05f);
            if (index >= JNameLimit) break;
            string glyph = index==JNameLimit-1 && name.EnumerateRunes().Count()>JNameLimit ? "…" : rune.ToString();
            JVertical(jTitle,glyph,x+index/JNameRows*step,y+index%JNameRows*step,size,step,JInk*a);
            index++;
        }
    }

    private static void DrawJComparison(Player player, SoulItem soul, Item left, Item right, int x, List<JiansuIcon> icons, int top = -1, int width = 336)
    {
        float[] Values(Item item) => [soul.BladeDamage(player, item), player.GetWeaponCrit(item), player.GetWeaponKnockback(item)];
        float[] a = Values(left), b = Values(right);
        string[] names = ["伤害", "暴击", "击退"];
        if (top >= 0 && !JCompact)
        {
            icons.Add(new(left, new(x + 14, top), 28, Color.White * jOpacity));
            JText(jBody, JFit(jBody, left.Name, JRead, 120), x + 32, top, JRead, JInk);
            string rightName = JFit(jBody, right.Name, JRead, 120);
            icons.Add(new(right, new(x + width - JMeasure(jBody, rightName, JRead) - 20, top), 28, Color.White * jOpacity));
            JText(jBody, rightName, x + width, top, JRead, JInk, 1);
            string[] formats = ["0", "0.#", "0.##"];
            for (int k = 0; k < 3; k++)
            {
                int y = top + 32 + k * 26;
                bool changed = MathF.Abs(a[k] - b[k]) > .001f;
                int sign = b[k] > a[k] ? 1 : -1;
                Color delta = !changed ? JInk : sign > 0 ? JJade : new Color(242, 151, 120);
                string suffix = k == 1 ? "%" : "";
                string leftText = a[k].ToString(formats[k], System.Globalization.CultureInfo.InvariantCulture) + suffix;
                string rightText = b[k].ToString(formats[k], System.Globalization.CultureInfo.InvariantCulture) + suffix;
                JText(jBody, names[k], x, y, JRead, JPaper);
                JText(jBody, leftText, x + width * .48f, y, JMain, JInk, 1);
                if (changed)
                {
                    float arrow = x + width - JMeasure(jBody, rightText, JMain) - 16;
                    JLine(arrow - 5, y + 3 * sign, arrow, y - 3 * sign, delta, 2);
                    JLine(arrow, y - 3 * sign, arrow + 5, y + 3 * sign, delta, 2);
                }
                JText(jBody, rightText, x + width, y, JMain, delta, 1);
            }
            return;
        }
        float nameSize = JTallDetail ? 26 : 13;
        float rowSize = JTallDetail ? 25 : 13;
        float valueSize = JTallDetail ? 25 : 14;
        int rowStep = JTallDetail ? 48 : 23;
        for (int i = 0; i < 2; i++)
        {
            int origin = x + i * 172;
            Item item = i == 0 ? left : right;
            int rowTop = top >= 0 ? top : JTop + (JTallDetail ? 1056 : 675);
            icons.Add(new(item, new(origin + 16, rowTop), JTallDetail ? 36 : 25, Color.White * jOpacity));
            JText(jBody, JFit(jBody, item.Name, nameSize, 148), origin + 36, rowTop, nameSize, JInk);
            for (int k = 0; k < 3; k++)
            {
                int y = rowTop + (JTallDetail ? 52 + k * 48 : 29 + k * rowStep);
                Color valueColor = JInk;
                if (i == 1 && MathF.Abs(a[k] - b[k]) > .001f)
                {
                    int sign = b[k] > a[k] ? 1 : -1;
                    valueColor = sign > 0 ? JJade : new Color(242, 151, 120);
                    JLine(origin - 5, y + 3 * sign, origin, y - 3 * sign, valueColor, 2);
                    JLine(origin, y - 3 * sign, origin + 5, y + 3 * sign, valueColor, 2);
                }
                JText(jBody, names[k], origin + 10, y, rowSize, JPaper);
                JText(jBody, (i == 0 ? a[k] : b[k]).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + (k == 1 ? "%" : ""), origin + 156, y, valueSize, valueColor, 1);
            }
        }
    }

    // 剑籍只跟随左侧点选。背包剑没有剑位，用同一套详情结构画出待寄宿身份。
    private static JiansuSlot JCodexStar(SoulItem soul, Player player)
    {
        if (jCodex == null || jCodex.Item == null || jCodex.Item.IsAir) return null;
        if (jCodex.Slot >= 0)
            return JiansuSlots(soul).FirstOrDefault(star => star.Id == jCodex.Slot && ReferenceEquals(star.Item, jCodex.Item));
        if (jCodex.Bag < 0 || jCodex.Bag >= player.inventory.Length) return null;
        Item item = player.inventory[jCodex.Bag];
        if (!ReferenceEquals(item, jCodex.Item) || item.IsAir) return null;
        return new(-1, item, true, JiansuRole.Main, 0, default, JiansuFamily(item.type));
    }
}
