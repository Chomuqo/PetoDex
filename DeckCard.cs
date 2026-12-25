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
        bool Fusion = false,
        bool Land = false,
        bool Magic = false,
        string Cost = "",
        bool Creature = false);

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
            card.Fusion,
            card.Land || card.TypeLine.StartsWith("Land", StringComparison.OrdinalIgnoreCase),
            card.Magic,
            card.Cost,
            card.Creature);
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
        try
        {
            var open = mockOpen;
            if (!ImGui.Begin("PetoDex deck mock", ref open, ImGuiWindowFlags.NoCollapse))
            {
                mockOpen = open;
                ImGui.End();
                return;
            }

            try
            {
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
            }
            finally
            {
                ImGui.End();
            }
        }
        finally
        {
            ImGui.PopStyleColor(2);
        }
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
        if (card.Land)
        {
            DrawLand(draw, plane, scale, scaleY, faceScale, card, portrait, portraitWidth, portraitHeight, fonts);
            return;
        }

        if (card.Magic)
        {
            DrawMagic(draw, plane, scale, scaleY, faceScale, card, portrait, portraitWidth, portraitHeight, fonts);
            return;
        }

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
            DrawCardText(draw, plane, fonts, 12f * faceScale, card.Text, new Vector2(30f * scale, 286f * scaleY), new Vector2((Width - 30f) * scale, 472f * scaleY));

        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 12f * faceScale, card.Code, new Vector2(22f * scale, 492f * scaleY), frame.NameInk);
        var stats = card.Trap ? "TRAP" : card.Spell ? "SPELL" : "ATK/" + card.Attack + "  DEF/" + card.Defense;
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Name, 14f * faceScale, stats, new Vector2(150f * scale, 490f * scaleY), frame.NameInk);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 11f * faceScale, card.Owner, new Vector2(22f * scale, 512f * scaleY), frame.SoftInk);
    }

    private static void DrawLand(
        ImDrawListPtr draw,
        CardFace.Plane plane,
        float scale,
        float scaleY,
        float faceScale,
        Face card,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        CardFonts fonts)
    {
        var frame = LandFrame(card.Name);
        CardFace.FillRoundPlane(draw, plane, 0f, 8f * faceScale, Color(frame.Outer));
        CardFace.FillRoundPlane(draw, plane, 8f * faceScale, 5f * faceScale, Color(frame.Inner));
        CardFace.StrokeRoundPlane(draw, plane, 0f, 8f * faceScale, Color(frame.Edge), Math.Max(1.4f, 2.4f * faceScale));

        FillLocal(draw, plane, 16f * scale, 16f * scaleY, (Width - 32f) * scale, 34f * scaleY, Color(frame.Plate));
        StrokeLocal(draw, plane, 16f * scale, 16f * scaleY, (Width - 32f) * scale, 34f * scaleY, Color(frame.Edge), 1f);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Name, 20f * faceScale, Clip(fonts.Name, 20f * faceScale, card.Name, (Width - 78f) * scale), new Vector2(24f * scale, 22f * scaleY), frame.NameInk);

        DrawEssencePip(draw, plane, scale, scaleY, faceScale, fonts, Width - 34f, 33f, 13f, LandPip(card));

        var artLocal = new Vector2(18f * scale, 60f * scaleY);
        var artSize = new Vector2((Width - 36f) * scale, 286f * scaleY);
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

        FillLocal(draw, plane, 18f * scale, 356f * scaleY, (Width - 36f) * scale, 26f * scaleY, Color(frame.Plate));
        StrokeLocal(draw, plane, 18f * scale, 356f * scaleY, (Width - 36f) * scale, 26f * scaleY, Color(frame.Edge), 1f);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 14f * faceScale, card.TypeLine, new Vector2(26f * scale, 361f * scaleY), frame.NameInk);

        FillLocal(draw, plane, 18f * scale, 392f * scaleY, (Width - 36f) * scale, 100f * scaleY, Color(frame.Paper));
        StrokeLocal(draw, plane, 18f * scale, 392f * scaleY, (Width - 36f) * scale, 100f * scaleY, Color(frame.Edge), 1f);
        if (faceScale >= 0.4f)
            DrawCardText(draw, plane, fonts, 13f * faceScale, card.Text, new Vector2(26f * scale, 400f * scaleY), new Vector2((Width - 26f) * scale, 484f * scaleY));

        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 12f * faceScale, card.Code, new Vector2(20f * scale, 504f * scaleY), frame.NameInk);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 11f * faceScale, card.Owner, new Vector2(20f * scale, 520f * scaleY), frame.SoftInk);
    }

    private static void DrawMagic(
        ImDrawListPtr draw,
        CardFace.Plane plane,
        float scale,
        float scaleY,
        float faceScale,
        Face card,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        CardFonts fonts)
    {
        var frame = MagicFrame(card);
        CardFace.FillRoundPlane(draw, plane, 0f, 8f * faceScale, Color(frame.Outer));
        CardFace.FillRoundPlane(draw, plane, 8f * faceScale, 5f * faceScale, Color(frame.Inner));
        CardFace.StrokeRoundPlane(draw, plane, 0f, 8f * faceScale, Color(frame.Edge), Math.Max(1.4f, 2.4f * faceScale));

        var pips = CostPips(card.Cost);
        var costWidth = pips.Count == 0 ? 0f : 4f + pips.Count * 26f;
        FillLocal(draw, plane, 16f * scale, 16f * scaleY, (Width - 32f) * scale, 34f * scaleY, Color(frame.Plate));
        StrokeLocal(draw, plane, 16f * scale, 16f * scaleY, (Width - 32f) * scale, 34f * scaleY, Color(frame.Edge), 1f);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Name, 20f * faceScale, Clip(fonts.Name, 20f * faceScale, card.Name, (Width - 48f - costWidth) * scale), new Vector2(24f * scale, 22f * scaleY), frame.NameInk);
        if (pips.Count > 0)
            DrawCost(draw, plane, scale, scaleY, faceScale, fonts, pips);

        var artLocal = new Vector2(18f * scale, 58f * scaleY);
        var artSize = new Vector2((Width - 36f) * scale, 248f * scaleY);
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

        FillLocal(draw, plane, 18f * scale, 314f * scaleY, (Width - 36f) * scale, 26f * scaleY, Color(frame.Plate));
        StrokeLocal(draw, plane, 18f * scale, 314f * scaleY, (Width - 36f) * scale, 26f * scaleY, Color(frame.Edge), 1f);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 14f * faceScale, Clip(fonts.Body, 14f * faceScale, card.TypeLine, (Width - 52f) * scale), new Vector2(26f * scale, 319f * scaleY), frame.NameInk);

        var textBottom = card.Creature ? 468f : 492f;
        FillLocal(draw, plane, 18f * scale, 348f * scaleY, (Width - 36f) * scale, (textBottom - 348f) * scaleY, Color(frame.Paper));
        StrokeLocal(draw, plane, 18f * scale, 348f * scaleY, (Width - 36f) * scale, (textBottom - 348f) * scaleY, Color(frame.Edge), 1f);
        if (faceScale >= 0.4f)
            DrawCardText(draw, plane, fonts, 13f * faceScale, card.Text, new Vector2(26f * scale, 356f * scaleY), new Vector2((Width - 26f) * scale, (textBottom - 8f) * scaleY));

        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 12f * faceScale, card.Code, new Vector2(20f * scale, 504f * scaleY), frame.NameInk);
        CardFace.DrawOnPlaneLeft(draw, plane, fonts.Body, 11f * faceScale, card.Owner, new Vector2(20f * scale, 520f * scaleY), frame.SoftInk);
        if (card.Creature)
        {
            FillLocal(draw, plane, (Width - 78f) * scale, 496f * scaleY, 58f * scale, 26f * scaleY, Color(frame.Plate));
            StrokeLocal(draw, plane, (Width - 78f) * scale, 496f * scaleY, 58f * scale, 26f * scaleY, Color(frame.Edge), 1f);
            CardFace.DrawOnPlane(draw, plane, fonts.Name, 16f * faceScale, card.Attack + "/" + card.Defense, new Vector2((Width - 49f) * scale, 501f * scaleY), frame.NameInk);
        }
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

    private static void DrawCardText(
        ImDrawListPtr draw,
        CardFace.Plane plane,
        CardFonts fonts,
        float size,
        string text,
        Vector2 min,
        Vector2 max)
    {
        SplitFlavor(text, out var rules, out var flavor);
        var rulesBottom = max.Y;
        if (flavor.Length > 0)
        {
            var flavorSize = size * 0.92f;
            var flavorLines = Wrap(fonts.Flavor, flavorSize, flavor, Math.Max(8f, max.X - min.X));
            var flavorStep = flavorSize + 3f * (flavorSize / Math.Max(size, 0.01f));
            var flavorHeight = flavorLines.Count * flavorStep;
            var flavorTop = max.Y - flavorHeight;
            rulesBottom = flavorTop - 8f * (size / 13f);
            var y = flavorTop;
            foreach (var line in flavorLines)
            {
                CardFace.DrawOnPlaneLeft(draw, plane, fonts.Flavor, flavorSize, line, new Vector2(min.X, y), Rgb(0x8A, 0x7C, 0x6E));
                y += flavorStep;
            }
        }

        if (rules.Length > 0 && rulesBottom > min.Y)
            DrawWrappedOnPlane(draw, plane, fonts.Body, size, rules, min, new Vector2(max.X, rulesBottom), Rgb(0x2A, 0x1C, 0x14));
    }

    private static void SplitFlavor(string text, out string rules, out string flavor)
    {
        rules = text;
        flavor = "";
        var split = text.LastIndexOf("\n\"", StringComparison.Ordinal);
        if (split < 0)
            return;

        var tail = text[(split + 1)..].Trim();
        if (tail.Length < 2 || tail[0] != '"' || tail[^1] != '"')
            return;

        rules = text[..split].TrimEnd();
        flavor = tail;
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

    private static Palette LandFrame(string name)
    {
        return name switch
        {
            "Crossroads" => new Palette(
                Rgb(0x1C, 0x3A, 0x62),
                Rgb(0x6A, 0x9A, 0xC8),
                Rgb(0xD0, 0xE4, 0xF6),
                Rgb(0xD7, 0xE6, 0xF4),
                Rgb(0xE8, 0xF1, 0xF8),
                Rgb(0x14, 0x24, 0x38),
                Rgb(0x2E, 0x4A, 0x66),
                Rgb(0x4A, 0x86, 0xC4)),
            "Bonfire" => new Palette(
                Rgb(0x6A, 0x24, 0x16),
                Rgb(0xC4, 0x5A, 0x32),
                Rgb(0xF2, 0xC0, 0x96),
                Rgb(0xF0, 0xC8, 0xA4),
                Rgb(0xF6, 0xE4, 0xD2),
                Rgb(0x3A, 0x14, 0x0C),
                Rgb(0x6A, 0x32, 0x1C),
                Rgb(0xD0, 0x5A, 0x28)),
            "Homestead" => new Palette(
                Rgb(0x1E, 0x4E, 0x2C),
                Rgb(0x62, 0xA0, 0x58),
                Rgb(0xC8, 0xE4, 0xB4),
                Rgb(0xD6, 0xEA, 0xC4),
                Rgb(0xE8, 0xF2, 0xDC),
                Rgb(0x14, 0x2C, 0x18),
                Rgb(0x2E, 0x52, 0x30),
                Rgb(0x4A, 0x8A, 0x42)),
            "Estate" => new Palette(
                Rgb(0x2A, 0x18, 0x38),
                Rgb(0x6A, 0x4A, 0x82),
                Rgb(0xD4, 0xBE, 0xE4),
                Rgb(0xE0, 0xD0, 0xEA),
                Rgb(0xEE, 0xE4, 0xF2),
                Rgb(0x24, 0x14, 0x30),
                Rgb(0x4A, 0x34, 0x5A),
                Rgb(0x6A, 0x48, 0x86)),
            _ => new Palette(
                Rgb(0x8A, 0x72, 0x38),
                Rgb(0xE0, 0xC8, 0x78),
                Rgb(0xF6, 0xE8, 0xB4),
                Rgb(0xF3, 0xE6, 0xC0),
                Rgb(0xF8, 0xF1, 0xDC),
                Rgb(0x3A, 0x2A, 0x10),
                Rgb(0x6A, 0x52, 0x24),
                Rgb(0xD0, 0xB0, 0x58)),
        };
    }

    private static Palette MagicFrame(Face card)
    {
        var devotion = card.Cost.Contains('D');
        var independence = card.Cost.Contains('I');
        var impulse = card.Cost.Contains('P');
        var authority = card.Cost.Contains('A');
        var kinship = card.Cost.Contains('K');
        if (card.Creature && string.IsNullOrWhiteSpace(card.Cost))
            return LandFrame("Homestead");
        if (devotion && impulse)
        {
            return new Palette(
                Rgb(0x5A, 0x32, 0x22),
                Rgb(0xC4, 0x7A, 0x3A),
                Rgb(0xF0, 0xD2, 0xA4),
                Rgb(0xF3, 0xE2, 0xC4),
                Rgb(0xF8, 0xF0, 0xDC),
                Rgb(0x3A, 0x1C, 0x10),
                Rgb(0x6A, 0x3E, 0x24),
                Rgb(0xD0, 0x6A, 0x32));
        }

        if (devotion && kinship)
        {
            return new Palette(
                Rgb(0x2C, 0x3A, 0x28),
                Rgb(0xC4, 0xB0, 0x6A),
                Rgb(0xE4, 0xDC, 0xC4),
                Rgb(0xE8, 0xE6, 0xD4),
                Rgb(0xF4, 0xF0, 0xE4),
                Rgb(0x1C, 0x24, 0x18),
                Rgb(0x3E, 0x4A, 0x34),
                Rgb(0x8A, 0xA0, 0x62));
        }

        if (devotion && independence)
        {
            return new Palette(
                Rgb(0x2A, 0x3A, 0x58),
                Rgb(0xC4, 0xB0, 0x6A),
                Rgb(0xE4, 0xDC, 0xC8),
                Rgb(0xE8, 0xE4, 0xF0),
                Rgb(0xF2, 0xEE, 0xF6),
                Rgb(0x1A, 0x22, 0x34),
                Rgb(0x3A, 0x46, 0x5C),
                Rgb(0x6A, 0x8A, 0xC4));
        }

        if (devotion)
            return LandFrame("Sanctuary");
        if (independence)
            return LandFrame("Crossroads");
        if (impulse)
            return LandFrame("Bonfire");
        if (authority && kinship)
        {
            return new Palette(
                Rgb(0x24, 0x1C, 0x28),
                Rgb(0x6A, 0x78, 0x52),
                Rgb(0xD8, 0xD0, 0xC4),
                Rgb(0xE4, 0xDC, 0xD0),
                Rgb(0xF0, 0xEA, 0xE0),
                Rgb(0x1C, 0x16, 0x20),
                Rgb(0x3E, 0x3A, 0x34),
                Rgb(0x6A, 0x5A, 0x78));
        }

        if (authority)
            return LandFrame("Estate");
        if (kinship)
            return LandFrame("Homestead");
        return LandFrame("");
    }

    private static void DrawCost(ImDrawListPtr draw, CardFace.Plane plane, float scale, float scaleY, float faceScale, CardFonts fonts, List<string> pips)
    {
        var radius = 12f;
        var step = 25f;
        var x = Width - 30f - (pips.Count - 1) * step;
        foreach (var pip in pips)
        {
            DrawEssencePip(draw, plane, scale, scaleY, faceScale, fonts, x, 33f, radius, pip);
            x += step;
        }
    }

    private static List<string> CostPips(string cost)
    {
        var pips = new List<string>();
        var generic = 0;
        var digits = false;
        foreach (var mark in cost)
        {
            if (char.IsDigit(mark))
            {
                generic = generic * 10 + (mark - '0');
                digits = true;
                continue;
            }

            if (digits)
            {
                pips.Add(generic.ToString());
                generic = 0;
                digits = false;
            }

            if (mark is 'D' or 'I' or 'P' or 'A' or 'K')
                pips.Add(mark.ToString());
        }

        if (digits)
            pips.Add(generic.ToString());
        return pips;
    }

    private static string LandPip(Face card)
    {
        var line = card.TypeLine;
        if (line.Contains("Independence", StringComparison.OrdinalIgnoreCase))
            return "I";
        if (line.Contains("Impulse", StringComparison.OrdinalIgnoreCase))
            return "P";
        if (line.Contains("Authority", StringComparison.OrdinalIgnoreCase))
            return "A";
        if (line.Contains("Kinship", StringComparison.OrdinalIgnoreCase))
            return "K";
        if (line.Contains("Devotion", StringComparison.OrdinalIgnoreCase))
            return "D";
        return "";
    }

    private static void DrawEssencePip(ImDrawListPtr draw, CardFace.Plane plane, float scale, float scaleY, float faceScale, CardFonts fonts, float x, float y, float radius, string pip)
    {
        var key = pip switch
        {
            "D" => "essence-devotion",
            "I" => "essence-independence",
            "P" => "essence-impulse",
            "K" => "essence-kinship",
            "A" => "essence-authority",
            _ => "",
        };
        if (key.Length > 0 && DeckArt.TryGet(key, out var icon, out _, out _) && icon != null)
        {
            var size = radius * 2f;
            CardFace.DrawWarpedImage(
                draw,
                plane,
                icon.Handle,
                new Vector2((x - radius) * scale, (y - radius) * scaleY),
                new Vector2(size * scale, size * scaleY),
                Vector2.Zero,
                Vector2.One,
                0xFFFFFFFF);
            return;
        }

        var center = plane.Project(x * scale, y * scaleY);
        var pipScale = plane.Scale(x * scale, y * scaleY) * faceScale;
        var fill = pip.Length > 0 && char.IsDigit(pip[0]) ? Rgb(0xC8, 0xC0, 0xB0) : Rgb(0xE8, 0xE0, 0xD0);
        draw.AddCircleFilled(center, radius * pipScale, Color(fill), 24);
        draw.AddCircle(center, radius * pipScale, Color(Rgb(0x2A, 0x22, 0x18)), 24, Math.Max(1f, 1.4f * pipScale));
        if (pip.Length > 0)
            CardFace.DrawOnPlane(draw, plane, fonts.Name, 13f * faceScale, pip, new Vector2(x * scale, (y - 8f) * scaleY), Rgb(0x1C, 0x16, 0x20));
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
