using System;
using Microsoft.Xna.Framework;
using E = ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// G3 三层画景：用同一个镜头比率、各自的位移与淡化曲线换景，文字与状态行不随景物移位。
public partial class SoulUI
{
    private const float JRealmSceneBlend = .52f;

    private static void DrawJRealm(JRealmShot shot, JPageFrame f)
    {
        var bounds = new Rectangle(0, 0, JWidth, JHeight);
        int direction = shot.Direction < 0 ? -1 : 1;
        jRealmDomainGlow = shot.Domain || shot.Resident ? 1f : 0f;
        var target = JRealmDef(shot.To);
        var from = JRealmDef(shot.From);
        var incoming = JRealmLoadAsset(target.Key);
        float mix = shot.From == E.None ? 1f : shot.Phase(JRealmSceneBlend);
        var outgoing = mix < 1f ? JRealmLoadAsset(from.Key) : default;
        var gaze = shot.Gaze * (.48f + .52f * shot.View);

        if (incoming.Far != null && incoming.Mid != null && incoming.Near != null)
        {
            var tone = JRealmPlateTone(shot.Owned);
            var oldTone = JRealmPlateTone(shot.FromOwned);
            bool oldArt = outgoing.Far != null && outgoing.Mid != null && outgoing.Near != null;
            float far = oldArt ? shot.Phase(JRealmSceneBlend, -.015f) : 1f;
            float mid = oldArt ? shot.Phase(.45f, .025f) : 1f;
            float near = oldArt ? shot.Phase(.34f, .045f) : 1f;
            if (oldArt)
                JRealmDrawPlate(outgoing.Far, bounds, gaze.X * 2f - direction * 7f * far, gaze.Y, shot.View, oldTone);
            JRealmDrawPlate(incoming.Far, bounds, gaze.X * 2f + direction * 7f * (1 - far), gaze.Y, shot.View, tone * far);

            // 先铺满正在交接的天空，再叠中景和前景；不让两座完整风景互相压在文字上。
            if (oldArt && mid < 1f)
                JRealmDrawPlate(outgoing.Mid, bounds, gaze.X * 7f - direction * 19f * mid, gaze.Y * 4f, shot.View, oldTone * (1 - mid));
            JRealmDrawPlate(incoming.Mid, bounds, gaze.X * 7f + direction * 19f * (1 - mid), gaze.Y * 4f, shot.View, tone * mid);

            if (oldArt && near < 1f)
                JRealmDrawPlate(outgoing.Near, bounds, gaze.X * 16f - direction * 41f * near, gaze.Y * 9f, shot.View, oldTone * (1 - near));
            var (_, _, foreground) = JRealmRevealSplit(shot.Reveal);
            JRealmDrawPlate(incoming.Near, bounds, gaze.X * 16f + direction * 41f * (1 - near), gaze.Y * 9f,
                shot.View, tone * (near * MathHelper.Lerp(.58f, 1f, foreground)));
        }
        else if (incoming.Painting != null)
            JRealmDrawPainting(incoming.Painting, bounds, direction * Jpx(8) * (1 - mix), gaze.Y * -6f, 1f);
        else
            JRealmDrawScene(shot.To, bounds, direction * Jpx(24) * (1 - mix), direction * Jpx(8) * (1 - mix),
                shot.Owned ? 0f : .26f, shot.Clock, gaze, shot.View, shot.Owned);

        if (shot.Owned)
        {
            var light = JRealmHex(target.Light);
            var haze = JRealmHex(target.Haze);
            var focus = JRealmPoint(bounds, shot.View, target.FocusX / 100f, target.FocusY / 100f);
            var (_, _, front) = JRealmRevealSplit(shot.Reveal);
            if (shot.Reveal < 1f) JRealmDrawReveal(bounds, focus, shot.Reveal, light, haze);
            float presence = front * mix;
            if (presence > .01f)
            {
                JRealmDrawMotion(shot.To, bounds, shot.Clock, haze, light, gaze, MathHelper.Clamp(1 - presence, 0f, 1f), true);
                JRealmDrawSurfaceLight(shot.To, bounds, shot.View, shot.Clock, light, presence);
            }
        }
        DrawJRealmShade(bounds, JRealmChrome);
    }

    private static Color JRealmPlateTone(bool owned) =>
        owned ? Color.White : Color.Lerp(Color.White, new Color(126, 155, 181), .48f);

    // 和分层纹理共用 1600 × 1000 画框：宽屏裁切时，效果仍落在原画的光源与水面上。
    private static Vector2 JRealmPoint(Rectangle bounds, float view, float x, float y)
    {
        float zoom = Math.Max(bounds.Width / 1600f, bounds.Height / 1000f) * (1.016f + .018f * view);
        return new Vector2(bounds.Center.X, bounds.Center.Y) + new Vector2((x - .5f) * 1600f, (y - .5f) * 1000f) * zoom;
    }
}

