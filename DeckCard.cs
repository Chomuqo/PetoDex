using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace PetoDex;

internal static class DeckCard
{
    public const float Width = CardFace.Width;
    public const float Height = CardFace.Height;

    public enum Rarity
    {
        Common,
        Rare,
        Ultra,
    }

    public sealed record Face(
        string Name,
        string Owner,
        string TypeLine,
        string Text,
        Rarity Rarity,
        int Level,
        int Attack,
        int Defense,
        string Code,
        bool Spell = false,
        bool Trap = false,
        bool Fusion = false);

    private static readonly Face[] Mocks =
    [
        new("Trail Ration", "Mock deck", "Ground", "A plain card from the road. It keeps the deck fed and asks for nothing shiny.", Rarity.Common, 2, 800, 1400, "PDX-001"),
        new("Moonlit Vow", "Mock deck", "Bonds", "Once per meeting, this card may call a companion by the name they actually answer to.", Rarity.Rare, 5, 1700, 1500, "PDX-014"),
        new("First Bond", "Mock deck", "Power", "When this card is opened, the whole deck remembers who it belongs to. Ultra cards keep a gold edge.", Rarity.Ultra, 8, 2600, 2100, "PDX-027"),
    ];

    private static readonly bool[] mockBack = new bool[3];
    private static bool mockOpen = true;

    public static Face FromDeck(Deck.Card card, string owner)
    {
        var type = string.IsNullOrWhiteSpace(card.TypeLine) ? card.Title : card.TypeLine;
        return new Face(
            card.Title,
            owner,
            type,
            card.Filled ? card.Body : "This page is still blank.",
            card.Rarity,
            Math.Clamp(card.Level, 1, 8),
            card.Attack,
            card.Defense,
            "PDX-" + card.Id.ToUpperInvariant(),
            card.Spell,
            card.Trap,
            card.Fusion);
    }

    public static void DrawMockWindow(
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight)
    {
        if (!mockOpen)
            return;

        ImGui.SetNextWindowSize(new Vector2(860f, 520f), ImGuiCond.FirstUseEver);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Rgb(0x12, 0x0E, 0x17));
        ImGui.PushStyleColor(ImGuiCol.Border, Rgb(0x8D, 0x73, 0x54));
        var open = mockOpen;
        if (!ImGui.Begin("PetoDex deck mock", ref open, ImGuiWindowFlags.NoCollapse))
        {
            mockOpen = open;
            ImGui.End();
            ImGui.PopStyleColor(2);
            return;
        }

        mockOpen = open;
        using (fonts.Ui.Push())
        {
            ImGui.TextColored(Rgb(0xF2, 0xC8, 0x88), "Mock deck cards");
            ImGui.TextColored(Rgb(0xBE, 0xAA, 0xBA), "Click a card to turn it over. Front is the playing card. Back is the PetoDex art.");
            ImGui.Spacing();

            const float scale = 0.62f;
            var size = new Vector2(Width * scale, Height * scale);
            for (var i = 0; i < Mocks.Length; i++)
            {
                if (i > 0)
                    ImGui.SameLine(0f, 18f);

                ImGui.BeginGroup();
                var pos = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton("##mock-card-" + i, size))
                    mockBack[i] = !mockBack[i];

                var draw = ImGui.GetWindowDrawList();
                if (mockBack[i])
                    DrawBack(draw, pos, scale, seal, fonts);
                else
                    DrawFront(draw, pos, scale, Mocks[i], portrait, portraitWidth, portraitHeight, fonts);

                ImGui.TextColored(Rgb(0xF4, 0xEF, 0xE6), Label(Mocks[i].Rarity));
                ImGui.EndGroup();
            }
        }

        ImGui.End();
        ImGui.PopStyleColor(2);
    }

    public static void ResetMock()
    {
        mockOpen = true;
        Array.Clear(mockBack);
    }

    public static void DrawFront(
        ImDrawListPtr draw,
        Vector2 origin,
        float scale,
        Face card,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        CardFonts fonts,
        float scaleY = -1f,
        Vector2 tilt = default)
    {
        scale = Math.Clamp(scale, 0.04f, 3.2f);
        scaleY = scaleY < 0f ? scale : Math.Clamp(scaleY, 0.04f, 3.2f);
        var faceScale = Math.Min(scale, scaleY);
        var width = Width * scale;
        var height = Height * scaleY;
        var plane = new CardFace.Plane(origin, width, height, tilt);
        var frame = card.Trap ? TrapFrame() : card.Spell ? SpellFrame() : card.Fusion ? FusionFrame() : Frame(card.Rarity);

        CardFace.FillRoundPlane(draw, plane, 0f, 8f * faceScale, Color(frame.Outer));
        CardFace.FillRoundPlane(draw, plane, 8f * faceScale, 5f * faceScale, Color(frame.Inner));
        CardFace.StrokeRoundPlane(draw, plane, 0f, 8f * faceScale, Color(frame.Edge), Math.Max(1.4f, 2.4f * faceScale));
        if (card.Rarity == Rarity.Ultra && !card.Spell && !card.Trap && !card.Fusion)
            CardFace.StrokeRoundPlane(draw, plane, 4f * faceScale, 6f * faceScale, Color(Rgb(0xF2, 0xC8, 0x88)), Math.Max(1f, 1.4f * faceScale));

        FillLocal(draw, plane, 16f * scale, 16f * scaleY, (Width - 68f) * scale, 32f * scaleY, Color(frame.Plate));
        StrokeLocal(draw, plane, 16f * scale, 16f * scaleY, (Width - 68f) * scale, 32f * scaleY, Color(frame.Edge), 1f);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Name, 20f * faceScale, Clip(fonts.Name, 20f * faceScale, card.Name, (Width - 84f) * scale), new Vector2(24f * scale, 21f * scaleY), frame.NameInk);

        var orb = plane.Project((Width - 34f) * scale, 32f * scaleY);
        var orbScale = plane.Scale((Width - 34f) * scale, 32f * scaleY);
        draw.AddCircleFilled(orb, 13f * faceScale * orbScale, Color(frame.Orb), 24);
        draw.AddCircle(orb, 13f * faceScale * orbScale, Color(frame.Edge), 24, Math.Max(1f, 1.5f * faceScale));
        CardFace.DrawOnPlane(draw, plane, fonts.Name, 14f * faceScale, Attribute(card.TypeLine), new Vector2((Width - 34f) * scale, 25f * scaleY), frame.NameInk);

        if (!card.Spell && !card.Trap)
        {
            var stars = Math.Clamp(card.Level, 1, 8);
            for (var i = 0; i < stars; i++)
            {
                var local = new Vector2((Width - 22f - i * 16f) * scale, 56f * scaleY);
                DrawStar(draw, plane.Project(local.X, local.Y), 6.2f * faceScale * plane.Scale(local.X, local.Y), Color(Rgb(0xE2, 0xB1, 0x3C)), true);
            }
        }

        var artLocal = new Vector2(28f * scale, 74f * scaleY);
        var artSize = new Vector2((Width - 56f) * scale, 168f * scaleY);
        FillLocal(draw, plane, artLocal.X, artLocal.Y, artSize.X, artSize.Y, Color(Rgb(0x1A, 0x14, 0x20)));
        if (portrait != null && portraitWidth > 0 && portraitHeight > 0)
        {
            CoverUv(portraitWidth, portraitHeight, artSize.X, artSize.Y, out var uv0, out var uv1);
            CardFace.DrawWarpedImage(draw, plane, portrait.Handle, artLocal, artSize, uv0, uv1, 0xFFFFFFFF);
        }
        else
        {
            CardFace.DrawOnPlane(draw, plane, fonts.Name, 42f * faceScale, Initial(card.Name), artLocal + artSize * 0.5f - new Vector2(0f, 21f * faceScale), Rgb(0xF4, 0xEF, 0xE6));
        }

        StrokeLocal(draw, plane, artLocal.X, artLocal.Y, artSize.X, artSize.Y, Color(frame.Edge), Math.Max(1.2f, 2f * faceScale));

        FillLocal(draw, plane, 22f * scale, 250f * scaleY, (Width - 44f) * scale, 24f * scaleY, Color(frame.Plate));
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 14f * faceScale, "[" + card.TypeLine + "]", new Vector2(30f * scale, 254f * scaleY), frame.NameInk);

        FillLocal(draw, plane, 22f * scale, 280f * scaleY, (Width - 44f) * scale, 198f * scaleY, Color(frame.Paper));
        StrokeLocal(draw, plane, 22f * scale, 280f * scaleY, (Width - 44f) * scale, 198f * scaleY, Color(frame.Edge), 1f);
        if (faceScale >= 0.4f)
            DrawWrappedOnPlane(draw, plane, fonts.Body, 12f * faceScale, card.Text, new Vector2(30f * scale, 286f * scaleY), new Vector2((Width - 30f) * scale, 472f * scaleY), Rgb(0x2A, 0x1C, 0x14));

        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 12f * faceScale, card.Code, new Vector2(22f * scale, 492f * scaleY), frame.NameInk);
        var stats = card.Trap ? "TRAP" : card.Spell ? "SPELL" : "ATK/" + card.Attack + "  DEF/" + card.Defense;
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Name, 14f * faceScale, stats, new Vector2(150f * scale, 490f * scaleY), frame.NameInk);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 11f * faceScale, card.Owner, new Vector2(22f * scale, 512f * scaleY), frame.SoftInk);
    }

    public static void DrawBack(
        ImDrawListPtr draw,
        Vector2 origin,
        float scale,
        IDalamudTextureWrap? seal,
        CardFonts fonts,
        float scaleY = -1f,
        Vector2 tilt = default)
    {
        scale = Math.Clamp(scale, 0.04f, 3.2f);
        scaleY = scaleY < 0f ? scale : Math.Clamp(scaleY, 0.04f, 3.2f);
        var faceScale = Math.Min(scale, scaleY);
        var width = Width * scale;
        var height = Height * scaleY;
        var plane = new CardFace.Plane(origin, width, height, tilt);

        CardFace.FillRoundPlane(draw, plane, 0f, 8f * faceScale, Color(Rgb(0x1B, 0x12, 0x22)));
        CardFace.FillRoundPlane(draw, plane, 10f * faceScale, 6f * faceScale, Color(Rgb(0x2A, 0x1C, 0x32)));
        CardFace.StrokeRoundPlane(draw, plane, 0f, 8f * faceScale, Color(Rgb(0xC9, 0xA1, 0x5A)), Math.Max(1.6f, 2.6f * faceScale));
        CardFace.StrokeRoundPlane(draw, plane, 8f * faceScale, 6f * faceScale, Color(Rgb(0xF2, 0xC8, 0x88, 0xAA)), 1.2f);

        var center = plane.Project(width * 0.5f, height * 0.5f);
        var ring = plane.Scale(width * 0.5f, height * 0.5f);
        draw.AddCircleFilled(center, 92f * faceScale * ring, Color(Rgb(0x12, 0x0E, 0x17)), 48);
        draw.AddCircle(center, 92f * faceScale * ring, Color(Rgb(0xC9, 0xA1, 0x5A)), 48, Math.Max(1.4f, 2.2f * faceScale));
        draw.AddCircle(center, 78f * faceScale * ring, Color(Rgb(0x8D, 0x73, 0x54)), 48, 1.2f);

        if (seal != null)
        {
            var sealSize = 118f * faceScale;
            CardFace.DrawWarpedImage(
                draw,
                plane,
                seal.Handle,
                new Vector2(width * 0.5f - sealSize * 0.5f, height * 0.5f - sealSize * 0.5f),
                new Vector2(sealSize),
                Vector2.Zero,
                Vector2.One,
                0xFFFFFFFF);
        }
        else
        {
            CardFace.DrawOnPlane(draw, plane, fonts.Name, 28f * faceScale, "PDX", new Vector2(width * 0.5f, height * 0.5f - 14f * faceScale), Rgb(0xF2, 0xC8, 0x88));
        }

        CardFace.DrawOnPlane(draw, plane, fonts.Name, 22f * faceScale, "PETODEX", new Vector2(width * 0.5f, height * 0.5f + 107f * faceScale), Rgb(0xF2, 0xC8, 0x88));
        CardFace.DrawOnPlane(draw, plane, fonts.Body, 13f * faceScale, "COMPANION", new Vector2(width * 0.5f, height * 0.5f + 135f * faceScale), Rgb(0xBE, 0xAA, 0xBA));
    }

    private static void FillLocal(ImDrawListPtr draw, CardFace.Plane plane, float x, float y, float width, float height, uint color)
    {
        draw.AddQuadFilled(
            plane.Project(x, y),
            plane.Project(x + width, y),
            plane.Project(x + width, y + height),
            plane.Project(x, y + height),
            color);
    }

    private static void StrokeLocal(ImDrawListPtr draw, CardFace.Plane plane, float x, float y, float width, float height, uint color, float thickness)
    {
        draw.AddQuad(
            plane.Project(x, y),
            plane.Project(x + width, y),
            plane.Project(x + width, y + height),
            plane.Project(x, y + height),
            color,
            thickness);
    }

    private static void DrawWrappedOnPlane(
        ImDrawListPtr draw,
        CardFace.Plane plane,
        Dalamud.Interface.ManagedFontAtlas.IFontHandle font,
        float size,
        string text,
        Vector2 min,
        Vector2 max,
        Vector4 color)
    {
        var width = Math.Max(8f, max.X - min.X);
        var drawSize = size;
        var lines = Wrap(font, drawSize, text, width);
        var minSize = size * 0.75f;
        while (drawSize > minSize && !TextFits(lines.Count, drawSize, size, min.Y, max.Y))
        {
            drawSize -= Math.Max(0.5f, size / 12f);
            lines = Wrap(font, drawSize, text, width);
        }

        var y = min.Y;
        var step = drawSize + 3f * (drawSize / Math.Max(size, 0.01f));
        foreach (var line in lines)
        {
            if (y + drawSize > max.Y)
                break;
            CardFace.DrawOnPlaneLeft(draw, plane, font, drawSize, line, new Vector2(min.X, y), color);
            y += step;
        }
    }

    private static bool TextFits(int lineCount, float drawSize, float baseSize, float minY, float maxY)
    {
        if (lineCount <= 0)
            return true;

        var step = drawSize + 3f * (drawSize / Math.Max(baseSize, 0.01f));
        var last = minY + (lineCount - 1) * step + drawSize;
        return last <= maxY;
    }

    private static string Clip(Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, float maxWidth)
    {
        if (text.Length == 0)
            return text;

        using (font.Push())
        {
            var shown = text;
            var scale = size / Math.Max(1f, ImGui.GetFontSize());
            while (shown.Length > 1 && ImGui.CalcTextSize(shown).X * scale > maxWidth)
                shown = shown[..^1];
            if (shown.Length < text.Length && shown.Length > 1)
                shown = shown[..^1] + "…";
            return shown;
        }
    }

    public static string Label(Rarity rarity)
    {
        return rarity switch
        {
            Rarity.Rare => "Rare",
            Rarity.Ultra => "Ultra",
            _ => "Common",
        };
    }

    private readonly record struct Palette(Vector4 Outer, Vector4 Inner, Vector4 Edge, Vector4 Plate, Vector4 Paper, Vector4 NameInk, Vector4 SoftInk, Vector4 Orb);

    private static Palette FusionFrame()
    {
        return new Palette(
            Rgb(0x4A, 0x2A, 0x6E),
            Rgb(0x8A, 0x5A, 0xB4),
            Rgb(0xE0, 0xC8, 0xF4),
            Rgb(0xE8, 0xD6, 0xF4),
            Rgb(0xF0, 0xE6, 0xF6),
            Rgb(0x2A, 0x14, 0x3C),
            Rgb(0x54, 0x34, 0x6A),
            Rgb(0x9A, 0x62, 0xC4));
    }

    private static Palette TrapFrame()
    {
        return new Palette(
            Rgb(0x6A, 0x24, 0x58),
            Rgb(0xB4, 0x4A, 0x96),
            Rgb(0xF0, 0xC0, 0xE0),
            Rgb(0xF3, 0xD4, 0xE8),
            Rgb(0xF6, 0xE6, 0xF0),
            Rgb(0x3A, 0x12, 0x30),
            Rgb(0x6A, 0x34, 0x58),
            Rgb(0xC4, 0x4A, 0x9A));
    }

    private static Palette SpellFrame()
    {
        return new Palette(
            Rgb(0x1E, 0x5A, 0x48),
            Rgb(0x3E, 0x9A, 0x78),
            Rgb(0xB7, 0xE6, 0xC8),
            Rgb(0xD5, 0xF0, 0xE2),
            Rgb(0xE7, 0xF4, 0xEC),
            Rgb(0x12, 0x2C, 0x24),
            Rgb(0x2E, 0x54, 0x46),
            Rgb(0x2E, 0x8A, 0x68));
    }

    private static Palette Frame(Rarity rarity)
    {
        return rarity switch
        {
            Rarity.Rare => new Palette(
                Rgb(0x6E, 0x7C, 0x8C),
                Rgb(0xC5, 0xD0, 0xDA),
                Rgb(0xE7, 0xEE, 0xF4),
                Rgb(0xD5, 0xDE, 0xE6),
                Rgb(0xE7, 0xE2, 0xD6),
                Rgb(0x1C, 0x24, 0x2C),
                Rgb(0x3E, 0x4A, 0x56),
                Rgb(0x8E, 0xB4, 0xC8)),
            Rarity.Ultra => new Palette(
                Rgb(0x8A, 0x62, 0x24),
                Rgb(0xE0, 0xB8, 0x62),
                Rgb(0xF6, 0xDE, 0x96),
                Rgb(0xF0, 0xD7, 0x8A),
                Rgb(0xF3, 0xE6, 0xC4),
                Rgb(0x3A, 0x24, 0x0C),
                Rgb(0x6A, 0x4A, 0x1C),
                Rgb(0xC9, 0x6A, 0x3A)),
            _ => new Palette(
                Rgb(0x6A, 0x45, 0x24),
                Rgb(0xC4, 0x96, 0x58),
                Rgb(0xE2, 0xC0, 0x8A),
                Rgb(0xD7, 0xB0, 0x7A),
                Rgb(0xE8, 0xD7, 0xB0),
                Rgb(0x2C, 0x1C, 0x10),
                Rgb(0x5A, 0x3E, 0x24),
                Rgb(0xB5, 0x6A, 0x3C)),
        };
    }

    internal static void DrawStar(ImDrawListPtr draw, Vector2 center, float radius, uint color, bool filled)
    {
        var points = new Vector2[10];
        for (var i = 0; i < 10; i++)
        {
            var angle = -MathF.PI * 0.5f + i * MathF.PI / 5f;
            var reach = (i & 1) == 0 ? radius : radius * 0.42f;
            points[i] = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach;
        }

        if (filled)
        {
            for (var i = 0; i < 10; i++)
                draw.AddTriangleFilled(center, points[i], points[(i + 1) % 10], color);
        }

        for (var i = 0; i < 10; i++)
            draw.AddLine(points[i], points[(i + 1) % 10], color, Math.Max(1f, radius * 0.16f));
    }

    private static string Attribute(string typeLine)
    {
        var clean = typeLine.Trim();
        return clean.Length == 0 ? "P" : clean[..1].ToUpperInvariant();
    }

    private static string Initial(string name)
    {
        return string.IsNullOrWhiteSpace(name) ? "?" : name.Trim()[..1].ToUpperInvariant();
    }

    private static void DrawWrapped(ImDrawListPtr draw, Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, Vector2 min, Vector2 max, Vector4 color)
    {
        var width = Math.Max(8f, max.X - min.X);
        var lines = Wrap(font, size, text, width);
        var y = min.Y;
        var step = size + 3f;
        foreach (var line in lines)
        {
            if (y + size > max.Y)
                break;
            DrawText(draw, font, size, line, new Vector2(min.X, y), color, width);
            y += step;
        }
    }

    private static List<string> Wrap(Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, float maxWidth)
    {
        var lines = new List<string>();
        using (font.Push())
        {
            var scale = size / Math.Max(1f, ImGui.GetFontSize());
            foreach (var paragraph in text.Replace("\r", "").Split('\n'))
            {
                if (paragraph.Length == 0)
                {
                    lines.Add("");
                    continue;
                }

                var current = "";
                foreach (var word in paragraph.Split(' '))
                {
                    var trial = current.Length == 0 ? word : current + " " + word;
                    if (current.Length == 0 || ImGui.CalcTextSize(trial).X * scale <= maxWidth)
                        current = trial;
                    else
                    {
                        lines.Add(current);
                        current = word;
                    }
                }

                if (current.Length > 0)
                    lines.Add(current);
            }
        }

        return lines;
    }

    private static void DrawText(ImDrawListPtr draw, Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, Vector2 at, Vector4 color, float maxWidth)
    {
        if (text.Length == 0)
            return;

        using (font.Push())
        {
            var shown = text;
            var scale = size / Math.Max(1f, ImGui.GetFontSize());
            while (shown.Length > 1 && ImGui.CalcTextSize(shown).X * scale > maxWidth)
                shown = shown[..^1];
            if (shown.Length < text.Length && shown.Length > 1)
                shown = shown[..^1] + "…";
            draw.AddText(ImGui.GetFont(), size, at, Color(color), shown);
        }
    }

    private static void DrawCentered(ImDrawListPtr draw, Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, Vector2 center, Vector4 color)
    {
        if (text.Length == 0)
            return;

        using (font.Push())
        {
            var measured = ImGui.CalcTextSize(text);
            var scale = size / Math.Max(1f, ImGui.GetFontSize());
            var at = center - measured * scale * 0.5f;
            draw.AddText(ImGui.GetFont(), size, at, Color(color), text);
        }
    }

    private static void CoverUv(int width, int height, float boxWidth, float boxHeight, out Vector2 uv0, out Vector2 uv1)
    {
        uv0 = Vector2.Zero;
        uv1 = Vector2.One;
        if (width <= 0 || height <= 0 || boxWidth <= 0f || boxHeight <= 0f)
            return;

        var image = width / (float)height;
        var box = boxWidth / boxHeight;
        if (image > box)
        {
            var trim = (1f - box / image) * 0.5f;
            uv0 = new Vector2(trim, 0f);
            uv1 = new Vector2(1f - trim, 1f);
        }
        else if (image < box)
        {
            var trim = (1f - image / box) * 0.5f;
            uv0 = new Vector2(0f, trim);
            uv1 = new Vector2(1f, 1f - trim);
        }
    }

    private static Vector4 Rgb(int r, int g, int b, int a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);
}
