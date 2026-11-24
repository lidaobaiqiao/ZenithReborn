using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;

namespace ZenithReborn;

internal readonly record struct SoulBattleHudEntry(string Title, string Detail, bool Warning = false);

// 同一区域的战斗提示由这里排版，试炼在上，实战记录在下。
public sealed class SoulBattleHud : ModSystem
{
    private const int Margin = 12, Top = 84, PanelHeight = 51, Gap = 7, TextPadding = 10;
    private const float TextScale = .72f;

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if (!Main.gameMenu && !Main.mapFullscreen && Main.mapEnabled && Main.mapStyle == 1 && SoulTrialHud.SuppressMinimap)
        {
            int minimap = layers.FindIndex(layer => layer.Name == "Vanilla: Map / Minimap");
            if (minimap >= 0) layers.RemoveAt(minimap);
        }
        int at = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
        layers.Insert(at < 0 ? layers.Count : at, new LegacyGameInterfaceLayer("ZenithReborn: 战斗提示", Draw, InterfaceScaleType.UI));
    }

    private static bool Draw()
    {
        if (Main.gameMenu || Main.hideUI || Main.mapFullscreen || Main.playerInventory) return true;
        var trial = SoulTrialHud.Entry();
        var review = SoulCombatReviewHud.Entry();
        if (!trial.HasValue && !review.HasValue) return true;

        int width = Math.Max(Measure(trial), Measure(review));
        bool reserveMinimap = Main.mapEnabled && Main.mapStyle == 1 && !SoulTrialHud.SuppressMinimap;
        var area = Place(width, trial.HasValue && review.HasValue ? 2 : 1, reserveMinimap);
        if (area.Width <= TextPadding * 2) return true;
        if (trial is { } trialEntry)
        {
            DrawPanel(area, trialEntry.Title, trialEntry.Detail, trialEntry.Warning);
            area.Y += PanelHeight + Gap;
        }
        if (review is { } reviewEntry) DrawPanel(area, reviewEntry.Title, reviewEntry.Detail, reviewEntry.Warning);
        return true;
    }

    private static float LongestLine(string title, string detail)
    {
        var font = FontAssets.MouseText.Value;
        return Math.Max(font.MeasureString(title).X, font.MeasureString(detail).X);
    }

    private static int Measure(SoulBattleHudEntry? entry) => entry is { } line
        ? (int)MathF.Ceiling(LongestLine(line.Title, line.Detail) * TextScale) + TextPadding * 2 : 0;

    private static Rectangle Place(int width, int count, bool reserveMinimap)
    {
        int right = Main.screenWidth - Margin;
        int y = Top;
        if (reserveMinimap)
        {
            // 小地图锚点与原版界面的逻辑坐标一致，右侧额外为边框留出间距。
            int mapSize = (int)(240 * Main.MapScale);
            int mapLeft = Main.screenWidth - 72 - mapSize;
            int belowMap = 106 + mapSize;
            int height = count * PanelHeight + (count - 1) * Gap;
            if (mapLeft - Margin >= width || belowMap + height > Main.screenHeight - 140) right = mapLeft;
            else y = belowMap;
        }
        width = Math.Min(width, right - Margin);
        return new((Margin + right - width) / 2, y, width, PanelHeight);
    }

    private static void DrawPanel(Rectangle panel, string title, string detail, bool warning)
    {
        float scale = Math.Min(TextScale, (panel.Width - TextPadding * 2) / LongestLine(title, detail));
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, panel, new Rectangle(0,0,1,1), new Color(12,20,30)*.9f);
        var tint = warning ? new Color(255,167,140) : new Color(242,214,149);
        Vector2 left = new(panel.X + TextPadding, panel.Y);
        Utils.DrawBorderString(Main.spriteBatch, title, left + new Vector2(0,5), tint, scale);
        Utils.DrawBorderString(Main.spriteBatch, detail, left + new Vector2(0,27), Color.White, scale);
    }
}
