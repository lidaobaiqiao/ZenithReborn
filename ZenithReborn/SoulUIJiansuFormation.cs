using Microsoft.Xna.Framework;

namespace ZenithReborn;

public partial class SoulUI
{
    // 阵眼只占用空白，不新增可点击剑位。暗位及让位中的剑星也参与避让。
    private static void DrawJFormationEye(List<Vector2> seats)
    {
        Vector2 c = JCenter;
        float r = 66;
        foreach (var seat in seats)
        {
            Vector2 offset = jView.Project(seat) - c;
            r = Math.Min(r, offset.Length() - (offset.Y < 0 ? 46 : 34)*jView.IconScale);
        }
        if (r < 15) return;
        float a = JUnit((r-15)/17) * (jLit >= 0 ? .64f : .9f);
        Color jade = JJade*a, gold = JPale*a;
        JHalo(c,(int)(r*2.3f),jade*.47f);
        JRing(c,r,gold*.44f,64);
        JRing(c,r*.84f,jade*.32f,64,true);
        for (int i=0;i<24;i++)
        {
            Vector2 d = JDirection(i*MathHelper.TwoPi/24);
            if (i%6==0) JDiamond(c+d*r,r*.072f,gold);
            else JLine(c+d*r*.92f,c+d*r,gold*.6f);
        }
        Vector2 At(float x,float y) => c + new Vector2(x,y)*r;
        JLine(At(0,.31f),At(0,.68f),gold,r*.084f);
        JDiamond(At(0,.68f),r*.085f,jade);
        for (int side=-1;side<=1;side+=2)
        {
            Color facet = side<0 ? JInk*a : jade*.78f;
            for (int i=0;i<24;i++)
            {
                float y = i/24f;
                float w = .115f*Math.Min(1,y*5)*(.72f+.28f*y);
                JLine(At(0,y-.70f),At(side*w,y-.70f),facet,r*.05f);
            }
            JLine(At(0,.32f),At(side*.23f,.24f),gold,r*.065f);
            JLine(At(side*.23f,.24f),At(side*.33f,.13f),gold,r*.043f);
        }
        JDiamond(At(0,.3f),r*.097f,gold);
        JDiamond(At(0,.3f),r*.052f,JCinnabar*a);
    }

    private static void DrawJDropHint(Vector2 at, string action, SoulJiansuTracks current, SoulJiansuTracks preview)
    {
        bool valid = preview != null;
        int before = current.SpeedPercent, after = preview?.SpeedPercent ?? 0;
        int size = JCompact ? 25 : 15;
        int w = JCompact ? 452 : 300, h = (valid ? 3 : 2)*size+12;
        int x = Math.Clamp((int)at.X-w/2,JLeft+6,JRight-w-6);
        int y = (int)at.Y+62;
        if (y+h>JBottom-6) y=(int)at.Y-62-h;
        Color color = !valid || after<before ? new Color(242,151,120) : JJade;
        JBox(x,y,w,h,JNight*.95f);
        JBox(x+w/2-18,y,36,2,color);
        JText(jKai,JFit(jKai,action,size,w-18),x+w/2,y+(valid ? size : h/2),size,valid ? JInk : color,.5f);
        if (!valid) return;
        string result = before != after ? $"剑魂攻速 +{before}% → +{after}%" :
            current.Links.Length != preview.Links.Length ? $"星轨 {current.Links.Length} → {preview.Links.Length} · 攻速 +{after}%" :
            $"成轨 {preview.Links.Length} 条 · 攻速 +{after}%";
        JText(jBody,result,x+w/2,y+h-size,size,color,.5f);
    }
}
