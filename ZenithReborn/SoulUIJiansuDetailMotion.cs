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
        bool arriving = jAnimate && jFlight is {Returning:false} flight && pinned?.Id == flight.Slot &&
            ReferenceEquals(flight.Item,pinned.Item) && JFlightAge < JFlightTime+.48f;
        var desired = fallback == null || arriving ? null : new JDetailState(fallback,links,speed,pinned != null);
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
            if (jOutgoing != null && !preview && jAnimate && JNow-jExitAt < .15f)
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
            jDetailAge = jAnimate && pinned != null && !preview ? JNow-jDetailAt : 10;
            if (pinned != null && !preview) DrawJLeader(pinned,JOut(jDetailAge/.28f));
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
        // 右栏段沿留白上行，绕过读数、图标和操作区。
        Vector2 start = center + Vector2.Normalize(node-center) *
            ((ShapeOf(star) == JShape.Grace ? 18 : 34)*jView.IconScale);
        Span<Vector2> route = stackalloc Vector2[] {start,node,new(JRight+9,JTop+21),new(JRight+21,JTop+9),new(JRight+144,JTop+9)};
        float remaining = 0;
        for (int i=1;i<route.Length;i++) remaining += Vector2.Distance(route[i-1],route[i]);
        remaining *= progress;
        for (int i=1;i<route.Length && remaining>0;i++)
        {
            float length = Vector2.Distance(route[i-1],route[i]);
            JLine(route[i-1],Vector2.Lerp(route[i-1],route[i],JUnit(remaining/length)),JGold*.78f,1.2f);
            remaining -= length;
            if (i==1 && remaining>=0) JDiamond(node,5,JGold);
        }
    }

    private static void DrawJName(string name, float x, float y, float size, float step)
    {
        int index = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            float a = JSectionAlpha(.28f + index*.05f);
            JVertical(jTitle,rune.ToString(),x,y+index*step,size,step,JInk*a);
            index++;
        }
    }

    private static void DrawJComparison(Player player, SoulItem soul, Item left, Item right, int x, List<JiansuIcon> icons)
    {
        float[] Values(Item item) => [soul.BladeDamage(player,item),player.GetWeaponCrit(item),player.GetWeaponKnockback(item)];
        float[] a = Values(left), b = Values(right);
        string[] names = ["伤害","暴击","击退"];
        for (int i=0;i<2;i++)
        {
            int origin = x + i*172;
            Item item = i==0 ? left : right;
            icons.Add(new(item,new(origin+13,JTop+675),25,Color.White*jOpacity));
            JText(jKai,JFit(jKai,item.Name,13,130),origin+32,JTop+675,13,JInk);
            for (int k=0;k<3;k++)
            {
                int y=JTop+704+k*23;
                if (i==1 && MathF.Abs(a[k]-b[k])>.001f) JLine(origin,y-6,origin,y+6,JJade,2);
                JText(jKai,names[k],origin+10,y,13,JMuted);
                JText(jBody,(i==0 ? a[k] : b[k]).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)
                    +(k==1 ? "%" : ""),origin+146,y,14,JInk,1);
            }
        }
    }
}
