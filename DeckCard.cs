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
        string Code);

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
            "PDX-" + card.Id.ToUpperInvariant());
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
        CardFonts fonts)
    {
        scale = Math.Clamp(scale, 0.2f, 1.2f);
        var size = new Vector2(Width, Height) * scale;
        var frame = Frame(card.Rarity);
        draw.AddRectFilled(origin + new Vector2(3f, 5f) * scale, origin + size + new Vector2(3f, 5f) * scale, Color(new Vector4(0f, 0f, 0f, 0.35f)), 8f * scale);
        draw.AddRectFilled(origin, origin + size, Color(frame.Outer), 8f * scale);
        draw.AddRectFilled(origin + new Vector2(8f, 8f) * scale, origin + size - new Vector2(8f, 8f) * scale, Color(frame.Inner), 5f * scale);
        draw.AddRect(origin, origin + size, Color(frame.Edge), 8f * scale, ImDrawFlags.None, Math.Max(1.4f, 2.4f * scale));
        if (card.Rarity == Rarity.Ultra)
            draw.AddRect(origin + new Vector2(4f, 4f) * scale, origin + size - new Vector2(4f, 4f) * scale, Color(Rgb(0xF2, 0xC8, 0x88)), 6f * scale, ImDrawFlags.None, Math.Max(1f, 1.4f * scale));

        var nameMin = origin + new Vector2(16f, 16f) * scale;
        var nameMax = origin + new Vector2(Width - 52f, 48f) * scale;
        draw.AddRectFilled(nameMin, nameMax, Color(frame.Plate), 3f * scale);
        draw.AddRect(nameMin, nameMax, Color(frame.Edge), 3f * scale, ImDrawFlags.None, 1f);
        DrawText(draw, fonts.Name, 20f * scale, card.Name, nameMin + new Vector2(8f, 5f) * scale, frame.NameInk, nameMax.X - nameMin.X - 12f * scale);

        var orb = origin + new Vector2(Width - 34f, 32f) * scale;
        draw.AddCircleFilled(orb, 13f * scale, Color(frame.Orb), 24);
        draw.AddCircle(orb, 13f * scale, Color(frame.Edge), 24, Math.Max(1f, 1.5f * scale));
        DrawCentered(draw, fonts.Name, 14f * scale, Attribute(card.TypeLine), orb, frame.NameInk);

        var starY = origin.Y + 56f * scale;
        var stars = Math.Clamp(card.Level, 1, 8);
        for (var i = 0; i < stars; i++)
        {
            var star = new Vector2(origin.X + (Width - 22f - i * 16f) * scale, starY);
            DrawCentered(draw, fonts.Body, 13f * scale, "★", star, Rgb(0xE2, 0xB1, 0x3C));
        }

        var artMin = origin + new Vector2(28f, 74f) * scale;
        var artMax = origin + new Vector2(Width - 28f, 292f) * scale;
        draw.AddRectFilled(artMin, artMax, Color(Rgb(0x1A, 0x14, 0x20)), 2f * scale);
        if (portrait != null && portraitWidth > 0 && portraitHeight > 0)
        {
            CoverUv(portraitWidth, portraitHeight, artMax.X - artMin.X, artMax.Y - artMin.Y, out var uv0, out var uv1);
            draw.AddImage(portrait.Handle, artMin, artMax, uv0, uv1);
        }
        else
        {
            DrawCentered(draw, fonts.Name, 42f * scale, Initial(card.Name), (artMin + artMax) * 0.5f, Rgb(0xF4, 0xEF, 0xE6));
        }

        draw.AddRect(artMin, artMax, Color(frame.Edge), 2f * scale, ImDrawFlags.None, Math.Max(1.2f, 2f * scale));

        var typeMin = origin + new Vector2(22f, 300f) * scale;
        var typeMax = origin + new Vector2(Width - 22f, 324f) * scale;
        draw.AddRectFilled(typeMin, typeMax, Color(frame.Plate), 2f * scale);
        DrawText(draw, fonts.Body, 14f * scale, "[" + card.TypeLine + "]", typeMin + new Vector2(8f, 4f) * scale, frame.NameInk, typeMax.X - typeMin.X - 12f * scale);

        var textMin = origin + new Vector2(22f, 330f) * scale;
        var textMax = origin + new Vector2(Width - 22f, 478f) * scale;
        draw.AddRectFilled(textMin, textMax, Color(frame.Paper), 2f * scale);
        draw.AddRect(textMin, textMax, Color(frame.Edge), 2f * scale, ImDrawFlags.None, 1f);
        if (scale >= 0.4f)
        {
            DrawWrapped(
                draw,
                fonts.Body,
                13f * scale,
                card.Text,
                textMin + new Vector2(8f, 8f) * scale,
                textMax - new Vector2(8f, 8f) * scale,
                Rgb(0x2A, 0x1C, 0x14));
        }

        var statY = origin.Y + 492f * scale;
        DrawText(draw, fonts.Body, 12f * scale, card.Code, new Vector2(origin.X + 22f * scale, statY), frame.NameInk, 120f * scale);
        var stats = "ATK/" + card.Attack + "  DEF/" + card.Defense;
        DrawText(draw, fonts.Name, 14f * scale, stats, new Vector2(origin.X + 150f * scale, statY - 2f * scale), frame.NameInk, 170f * scale);
        DrawText(draw, fonts.Body, 11f * scale, card.Owner, new Vector2(origin.X + 22f * scale, origin.Y + 512f * scale), frame.SoftInk, 200f * scale);
    }

    public static void DrawBack(
        ImDrawListPtr draw,
        Vector2 origin,
        float scale,
        IDalamudTextureWrap? seal,
        CardFonts fonts)
    {
        scale = Math.Clamp(scale, 0.2f, 1.2f);
        var size = new Vector2(Width, Height) * scale;
        draw.AddRectFilled(origin + new Vector2(3f, 5f) * scale, origin + size + new Vector2(3f, 5f) * scale, Color(new Vector4(0f, 0f, 0f, 0.35f)), 8f * scale);
        draw.AddRectFilled(origin, origin + size, Color(Rgb(0x1B, 0x12, 0x22)), 8f * scale);
        draw.AddRectFilled(origin + new Vector2(10f, 10f) * scale, origin + size - new Vector2(10f, 10f) * scale, Color(Rgb(0x2A, 0x1C, 0x32)), 6f * scale);
        draw.AddRect(origin, origin + size, Color(Rgb(0xC9, 0xA1, 0x5A)), 8f * scale, ImDrawFlags.None, Math.Max(1.6f, 2.6f * scale));
        draw.AddRect(origin + new Vector2(8f, 8f) * scale, origin + size - new Vector2(8f, 8f) * scale, Color(Rgb(0xF2, 0xC8, 0x88, 0xAA)), 6f * scale, ImDrawFlags.None, 1.2f);

        var center = origin + size * 0.5f;
        draw.AddCircleFilled(center, 92f * scale, Color(Rgb(0x12, 0x0E, 0x17)), 48);
        draw.AddCircle(center, 92f * scale, Color(Rgb(0xC9, 0xA1, 0x5A)), 48, Math.Max(1.4f, 2.2f * scale));
        draw.AddCircle(center, 78f * scale, Color(Rgb(0x8D, 0x73, 0x54)), 48, 1.2f);

        if (seal != null)
        {
            var sealSize = 118f * scale;
            var sealMin = center - new Vector2(sealSize * 0.5f);
            draw.AddImage(seal.Handle, sealMin, sealMin + new Vector2(sealSize));
        }
        else
        {
            DrawCentered(draw, fonts.Name, 28f * scale, "PDX", center, Rgb(0xF2, 0xC8, 0x88));
        }

        DrawCentered(draw, fonts.Name, 22f * scale, "PETODEX", center + new Vector2(0f, 118f * scale), Rgb(0xF2, 0xC8, 0x88));
        DrawCentered(draw, fonts.Body, 13f * scale, "COMPANION", center + new Vector2(0f, 142f * scale), Rgb(0xBE, 0xAA, 0xBA));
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
