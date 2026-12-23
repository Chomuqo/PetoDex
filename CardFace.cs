using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace PetoDex;

internal static class CardFace
{
    public const float Width = 340f;
    public const float Height = 540f;
    public const float LiftRoom = 16f;
    public const float EdgePad = 14f;

    private static readonly Vector4 Ink = Rgb(0xF4, 0xEF, 0xE6);
    private static readonly Vector4 InkSoft = Rgb(0xD8, 0xD0, 0xC6);
    private static readonly Vector4 Top = Rgb(0x2A, 0x24, 0x30);
    private static readonly Vector4 Bottom = Rgb(0x1A, 0x16, 0x20);
    private static readonly Vector4 Border = Rgb(0x8D, 0x73, 0x54);
    private static readonly Vector4 Inner = Rgb(0xF4, 0xEF, 0xE6, 0x14);
    private static readonly Vector4 InnerGold = Rgb(0x8D, 0x73, 0x54, 0x73);
    private static readonly Vector4 Flourish = Rgb(0xC9, 0xA1, 0x5A);
    private static readonly Vector4 Ring = Rgb(0xD7, 0xB4, 0xA4);
    private static readonly Vector4 PortraitBack = Rgb(0x2A, 0x20, 0x30);
    private static readonly Vector4 Gold = Rgb(0xE8, 0xC9, 0x8A);
    private static readonly Vector4 TurnInk = Rgb(0x34, 0x18, 0x2E);
    private static readonly Vector4 Label = Rgb(0xE8, 0xC9, 0x8A);

    public static void Draw(
        JsonElement card,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        IDalamudTextureWrap? seal,
        CardFonts fonts,
        Vector2 tilt)
    {
        DrawFront(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), 1f, 1f, tilt, card, portrait, portraitWidth, portraitHeight, seal, fonts);
        ImGui.Dummy(new Vector2(Width, Height));
    }

    public static void DrawFront(
        ImDrawListPtr draw,
        Vector2 origin,
        float scaleX,
        float scaleY,
        Vector2 tilt,
        JsonElement card,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        IDalamudTextureWrap? seal,
        CardFonts fonts)
    {
        scaleX = Math.Clamp(scaleX, 0.04f, 1.2f);
        scaleY = Math.Clamp(scaleY, 0.04f, 1.2f);
        var width = Width * scaleX;
        var height = Height * scaleY;
        var max = origin + new Vector2(width, height);
        DrawChrome(draw, origin, max, card, tilt, Math.Min(scaleX, scaleY));

        if (scaleX < 0.38f)
            return;

        var portraitShift = new Vector2(tilt.X * 2.6f, tilt.Y * 1.8f) * scaleY;
        var diameter = width * (Kind(card) == "mistress" ? 0.80f : 0.85f);
        var portraitMin = new Vector2(origin.X + (width - diameter) * 0.5f, origin.Y + 22f * scaleY) + portraitShift;
        var portraitMax = portraitMin + new Vector2(diameter, diameter);
        var center = (portraitMin + portraitMax) * 0.5f;
        draw.AddCircleFilled(center, diameter * 0.5f, Color(PortraitBack), 64);

        if (portrait != null && portraitWidth > 0 && portraitHeight > 0)
        {
            CoverUv(portraitWidth, portraitHeight, out var uv0, out var uv1);
            draw.AddImageRounded(portrait.Handle, portraitMin, portraitMax, uv0, uv1, 0xFFFFFFFF, diameter * 0.5f);
        }
        else
        {
            var initial = Initial(FaceName(card));
            DrawCentered(draw, fonts.Name, 42f * scaleY, initial, center.Y - 22f * scaleY, origin.X + portraitShift.X, width, Ink);
        }

        draw.AddCircle(center, diameter * 0.5f, Color(Ring), 64, Math.Max(1f, 4f * scaleY));

        if (Marked(card) && seal != null)
        {
            var sealShift = new Vector2(tilt.X * 1.6f, tilt.Y * 1.1f) * scaleY;
            var sealSize = width * 0.30f;
            var sealMin = new Vector2(max.X - sealSize - 6f * scaleX, origin.Y + 6f * scaleY) + sealShift;
            draw.AddImage(seal.Handle, sealMin, sealMin + new Vector2(sealSize, sealSize));
        }

        var y = portraitMax.Y + 12f * scaleY;
        foreach (var line in Lines(card))
        {
            var lineShift = new Vector2(tilt.X * 1.1f, tilt.Y * 0.7f) * scaleY;
            if (line.Divider)
            {
                DrawDivider(draw, origin.X + lineShift.X, y + lineShift.Y, width, scaleY);
                y += 18f * scaleY;
                continue;
            }

            if (line.Heart)
            {
                DrawHeart(draw, new Vector2(origin.X + width * 0.5f, y + 12f * scaleY) + lineShift, 7f * scaleY);
                y += 22f * scaleY;
                continue;
            }

            var font = line.Kanji ? fonts.Kanji : line.Strong ? fonts.Name : fonts.Body;
            DrawCentered(draw, font, line.Size * scaleY, line.Text, y + lineShift.Y, origin.X + lineShift.X, width, line.Soft ? InkSoft : Ink);
            y += (line.Size + 4f) * scaleY;
        }
    }

    public static void DrawBack(JsonElement card, CardFonts fonts, Vector2 tilt, float scaleX = 1f, bool showRecord = true)
    {
        var origin = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var width = Width * scaleX;
        var max = origin + new Vector2(width, Height);
        DrawChrome(draw, origin, max, card, tilt, Math.Min(scaleX, 1f));

        if (scaleX < 0.38f)
        {
            ImGui.Dummy(new Vector2(width, Height));
            return;
        }

        var labelShift = new Vector2(tilt.X * 0.8f, tilt.Y * 0.5f);
        var nameShift = new Vector2(tilt.X * 1.1f, tilt.Y * 0.7f);
        DrawCentered(draw, fonts.Body, 13f, "✦  Character record  ✦", origin.Y + 22f + labelShift.Y, origin.X + labelShift.X, width, Label);
        DrawCentered(draw, fonts.Name, 26f, FaceName(card), origin.Y + 42f + nameShift.Y, origin.X + nameShift.X, width, Ink);

        if (scaleX < 0.98f || !showRecord)
        {
            ImGui.Dummy(new Vector2(width, Height));
            return;
        }

        ImGui.SetCursorScreenPos(origin + new Vector2(22f, 84f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f));
        ImGui.BeginChild("##record", new Vector2(Width - 44f, Height - 150f), false, ImGuiWindowFlags.NoBackground);
        var any = false;
        foreach (var detail in Details(card))
        {
            any = true;
            if (detail.Label == "Backstory")
            {
                ImGui.Spacing();
                ImGui.PushStyleColor(ImGuiCol.Text, Label);
                ImGui.TextUnformatted("Backstory");
                ImGui.PopStyleColor();
                ImGui.PushStyleColor(ImGuiCol.Text, Ink);
                ImGui.TextWrapped(detail.Value);
                ImGui.PopStyleColor();
                continue;
            }

            ImGui.PushStyleColor(ImGuiCol.Text, Label);
            ImGui.TextUnformatted(detail.Label);
            ImGui.PopStyleColor();
            ImGui.PushStyleColor(ImGuiCol.Text, Ink);
            ImGui.TextWrapped(detail.Value);
            ImGui.PopStyleColor();
            ImGui.Spacing();
        }

        if (!any)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, InkSoft);
            ImGui.TextWrapped("This story is still being written.");
            ImGui.PopStyleColor();
        }

        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(Width, Height));
    }

    public static void DrawEffects(ImDrawListPtr draw, Vector2 origin, float width, float height, Vector2 tilt, float time, bool hover, float burst)
    {
        var max = origin + new Vector2(width, height);
        draw.PushClipRect(origin, max, true);

        var shineCenter = tilt.X * 0.5f + 0.5f;
        var glow = hover ? 1f : 0.55f;
        const int slices = 42;
        for (var slice = 0; slice < slices; slice++)
        {
            var y0 = origin.Y + height * slice / slices;
            var y1 = origin.Y + height * (slice + 1) / slices;
            var v = (slice + 0.5f) / slices;
            var center = shineCenter + (v - 0.5f) * 0.28f;
            const int strips = 18;
            for (var strip = 0; strip < strips; strip++)
            {
                var u0 = strip / (float)strips;
                var u1 = (strip + 1) / (float)strips;
                var u = (u0 + u1) * 0.5f;
                var d = (u - center) / 0.16f;
                var sheen = MathF.Exp(-d * d) * 0.11f * glow;
                if (sheen < 0.004f)
                    continue;

                var warm = 0.55f + 0.45f * MathF.Sin((u - center) * 9f + v * 2f);
                var color = new Vector4(1f, 0.94f - warm * 0.08f, 0.82f + warm * 0.12f, sheen);
                draw.AddRectFilled(
                    new Vector2(origin.X + width * u0, y0),
                    new Vector2(origin.X + width * u1, y1 + 0.5f),
                    Color(color));
            }
        }

        var light = origin + new Vector2(shineCenter * width, (tilt.Y * 0.5f + 0.5f) * height);
        for (var i = 6; i >= 1; i--)
        {
            var radius = (18f + i * 16f) * Math.Max(width / Width, 0.2f);
            draw.AddCircleFilled(light, radius, Color(new Vector4(1f, 0.96f, 0.88f, 0.012f * glow)), 24);
        }

        for (var i = 0; i < 10; i++)
        {
            var px = origin.X + width * (0.1f + Hash(i, 1) * 0.8f);
            var py = origin.Y + height * (0.08f + Hash(i, 2) * 0.84f);
            var twinkle = 0.5f + 0.5f * MathF.Sin(time * (1.4f + Hash(i, 3) * 2.2f) + i);
            var size = (0.7f + Hash(i, 4) * 1.3f) * (0.4f + twinkle);
            var alpha = (hover ? 0.55f : 0.22f) * twinkle * twinkle;
            DrawSpark(draw, new Vector2(px, py) + tilt * 0.8f, size, alpha);
        }

        if (burst > 0f)
        {
            for (var i = 0; i < 12; i++)
            {
                var angle = i * MathF.PI / 6f;
                var dist = (1f - burst) * Math.Min(width, height) * 0.48f;
                var at = origin + new Vector2(width, height) * 0.5f + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * dist;
                DrawSpark(draw, at, 2.4f + burst * 2f, burst);
            }
        }

        draw.PopClipRect();
    }

    public static void DrawShadow(ImDrawListPtr draw, Vector2 origin, Vector2 tilt, float lift)
    {
        var drop = new Vector2(-tilt.X * 6f, 4f + lift * 0.8f);
        for (var i = 4; i >= 1; i--)
        {
            var shift = drop + new Vector2(0.6f * i, 2.2f * i);
            var alpha = 0.045f + i * 0.028f;
            draw.AddRectFilled(
                origin + shift,
                origin + shift + new Vector2(Width, Height),
                Color(new Vector4(0f, 0f, 0f, alpha)),
                10f);
        }
    }

    public static bool DrawTurn(Vector2 origin, float width, bool back)
    {
        var corner = origin + new Vector2(width, Height);
        var draw = ImGui.GetWindowDrawList();
        const float radius = 58f;
        draw.PathClear();
        draw.PathArcTo(corner, radius, MathF.PI, MathF.PI * 1.5f, 18);
        draw.PathLineTo(corner);
        draw.PathFillConvex(Color(Gold));

        var label = back ? "Front" : "Flip";
        var textSize = ImGui.CalcTextSize(label);
        draw.AddText(new Vector2(corner.X - textSize.X - 10f, corner.Y - textSize.Y - 8f), Color(TurnInk), label);

        ImGui.SetCursorScreenPos(new Vector2(corner.X - radius, corner.Y - radius));
        return ImGui.InvisibleButton("##flip", new Vector2(radius, radius));
    }

    public static bool DrawLinks(Vector2 origin, bool open)
    {
        var draw = ImGui.GetWindowDrawList();
        var center = origin + new Vector2(30f, Height - 30f);
        const float radius = 15f;
        ImGui.SetCursorScreenPos(center - new Vector2(radius, radius));
        var clicked = ImGui.InvisibleButton("##links", new Vector2(radius * 2f, radius * 2f));
        var hovered = ImGui.IsItemHovered();
        var fill = open || hovered ? Rgb(0x4A, 0x34, 0x28) : Rgb(0x1A, 0x16, 0x20);
        var ink = open || hovered ? Gold : Flourish;
        draw.AddCircleFilled(center, radius, Color(fill), 24);
        draw.AddCircle(center, radius, Color(ink), 24, 1.4f);
        DrawChain(draw, center, Color(ink));
        return clicked;
    }

    public static bool DrawClose(Vector2 origin)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddText(origin + new Vector2(14f, 12f), Color(InkSoft), "×");
        ImGui.SetCursorScreenPos(origin + new Vector2(8f, 8f));
        return ImGui.InvisibleButton("##close", new Vector2(22f, 22f));
    }

    public static IEnumerable<(string Label, string Value)> Details(JsonElement card)
    {
        foreach (var field in DetailFields)
        {
            var value = Text(card, field.Key);
            if (value.Length > 0)
                yield return (field.Value, value);
        }
    }

    private static readonly (string Key, string Value)[] DetailFields =
    [
        ("birthday", "Birthday"),
        ("rarity", "Rarity"),
        ("height", "Height"),
        ("weight", "Weight"),
        ("age", "Age"),
        ("race", "Race"),
        ("met", "Capture location"),
        ("when", "Capture date"),
        ("by", "Captured by"),
        ("temper", "Temperament"),
        ("habitat", "Natural habitat"),
        ("activity", "Favorite activity"),
        ("traits", "Personality"),
        ("likes", "Likes"),
        ("dislikes", "Dislikes"),
        ("powers", "Special abilities"),
        ("weakness", "Weaknesses"),
        ("note", "Note"),
        ("story", "Backstory"),
    ];

    private static void DrawChrome(ImDrawListPtr draw, Vector2 origin, Vector2 max, JsonElement card, Vector2 tilt, float scale)
    {
        DrawEdge(draw, origin, max, tilt, scale);
        draw.AddRectFilled(origin, max, Color(Bottom), 8f * scale);
        draw.AddRectFilledMultiColor(origin + new Vector2(3, 3) * scale, max - new Vector2(3, 3) * scale, Color(Top), Color(Top), Color(Bottom), Color(Bottom));
        draw.AddRect(origin, max, Color(Border), 8f * scale, ImDrawFlags.None, Math.Max(1f, 3f * scale));
        draw.AddRect(origin + new Vector2(5, 5) * scale, max - new Vector2(5, 5) * scale, Color(Inner), 6f * scale, ImDrawFlags.None, Math.Max(1f, 2f * scale));
        draw.AddRect(origin + new Vector2(8, 8) * scale, max - new Vector2(8, 8) * scale, Color(InnerGold), 5f * scale, ImDrawFlags.None, Math.Max(1f, 2f * scale));

        var kind = Kind(card);
        if (kind is "pet" or "mistress")
            DrawFlourishes(draw, origin, max, scale);
    }

    private static List<Line> Lines(JsonElement card)
    {
        var kind = Kind(card);
        var lines = new List<Line>();
        if (kind == "pet")
        {
            Add(lines, FaceName(card), 28f, strong: true);
            Add(lines, Text(card, "nickname"), 24f);
            var meaning = Text(card, "meaning");
            if (meaning.Length > 0)
                Add(lines, "(" + meaning + ")", 20f, soft: true);
            Add(lines, Text(card, "kanji"), 26f, kanji: true);
            Add(lines, Text(card, "realName"), 20f);
            return lines;
        }

        if (kind == "wife")
        {
            Add(lines, Text(card, "nickname").Length > 0 ? Text(card, "nickname") : FaceName(card), 24f, strong: true);
            lines.Add(new Line("", 0f, false, false, false, Divider: true));
            Add(lines, Text(card, "realName"), 20f);
            return lines;
        }

        if (kind == "mistress")
        {
            Add(lines, FaceName(card), 34f, strong: true);
            Add(lines, Text(card, "title"), 28f);
            lines.Add(new Line("", 0f, false, false, false, Heart: true));
            lines.Add(new Line("", 0f, false, false, false, Divider: true));
            Add(lines, Text(card, "epithet"), 22f);
            return lines;
        }

        Add(lines, FaceName(card), 28f, strong: true);
        Add(lines, Text(card, "title"), 24f);
        return lines;
    }

    private static void Add(List<Line> lines, string text, float size, bool strong = false, bool soft = false, bool kanji = false)
    {
        if (text.Length > 0)
            lines.Add(new Line(text, size, strong, soft, kanji));
    }

    private static string Kind(JsonElement card)
    {
        var kind = Text(card, "kind").Trim().ToLowerInvariant();
        return kind is "person" or "titled" or "wife" or "pet" or "mistress" ? kind : "person";
    }

    private static string FaceName(JsonElement card)
    {
        if (Kind(card) == "pet")
        {
            var petName = Text(card, "petName");
            if (petName.Length > 0)
                return petName;
        }

        var name = Text(card, "name");
        if (name.Length > 0)
            return name;
        var display = Text(card, "displayName");
        if (display.Length > 0)
            return display;
        var nickname = Text(card, "nickname");
        if (nickname.Length > 0)
            return nickname;
        var pet = Text(card, "petName");
        return pet.Length > 0 ? pet : Text(card, "realName");
    }

    private static bool Marked(JsonElement card)
    {
        return card.TryGetProperty("marked", out var marked) && marked.ValueKind == JsonValueKind.True;
    }

    private static void DrawChain(ImDrawListPtr draw, Vector2 center, uint color)
    {
        draw.AddRect(
            center + new Vector2(-8.4f, -2.2f),
            center + new Vector2(-0.4f, 3.4f),
            color,
            2.8f,
            ImDrawFlags.None,
            1.5f);
        draw.AddRect(
            center + new Vector2(0.4f, -3.4f),
            center + new Vector2(8.4f, 2.2f),
            color,
            2.8f,
            ImDrawFlags.None,
            1.5f);
    }

    private static void DrawEdge(ImDrawListPtr draw, Vector2 origin, Vector2 max, Vector2 tilt, float scale)
    {
        var peek = new Vector2(tilt.X, tilt.Y) * (8f * Math.Max(scale, 0.25f));
        if (peek.LengthSquared() < 0.4f)
            return;

        var dark = Rgb(0x3A, 0x2A, 0x1C);
        var mid = Border;
        var lite = Flourish;
        for (var i = 3; i >= 1; i--)
        {
            var offset = peek * (i / 3f);
            var color = i == 3 ? dark : i == 2 ? mid : lite;
            draw.AddRectFilled(origin + offset, max + offset, Color(color), 8f * scale);
        }
    }

    private static void DrawDivider(ImDrawListPtr draw, float left, float y, float width, float scale)
    {
        var mid = left + width * 0.5f;
        var half = width * 0.39f;
        var color = Color(Rgb(0xC0, 0x84, 0xC8, 0xCC));
        draw.AddLine(new Vector2(mid - half, y + 8f * scale), new Vector2(mid - 12f * scale, y + 8f * scale), color, Math.Max(1f, 1.6f * scale));
        draw.AddLine(new Vector2(mid + 12f * scale, y + 8f * scale), new Vector2(mid + half, y + 8f * scale), color, Math.Max(1f, 1.6f * scale));
        DrawSpark(draw, new Vector2(mid, y + 8f * scale), 5.5f * scale, 0.9f);
    }

    private static void DrawHeart(ImDrawListPtr draw, Vector2 center, float size)
    {
        var color = Color(Rgb(0xD7, 0xB4, 0xA4));
        draw.AddCircleFilled(center + new Vector2(-size * 0.38f, -size * 0.18f), size * 0.42f, color, 16);
        draw.AddCircleFilled(center + new Vector2(size * 0.38f, -size * 0.18f), size * 0.42f, color, 16);
        draw.PathClear();
        draw.PathLineTo(center + new Vector2(-size * 0.78f, -size * 0.02f));
        draw.PathLineTo(center + new Vector2(size * 0.78f, -size * 0.02f));
        draw.PathLineTo(center + new Vector2(0f, size * 0.82f));
        draw.PathFillConvex(color);
    }

    private static void DrawFlourishes(ImDrawListPtr draw, Vector2 origin, Vector2 max, float scale)
    {
        var color = Color(Flourish);
        var inset = 6f * scale;
        var arm = 34f * scale;
        var thickness = Math.Max(1f, 2f * scale);
        draw.AddLine(new Vector2(origin.X + inset, origin.Y + inset + arm), new Vector2(origin.X + inset, origin.Y + inset), color, thickness);
        draw.AddLine(new Vector2(origin.X + inset, origin.Y + inset), new Vector2(origin.X + inset + arm, origin.Y + inset), color, thickness);
        draw.AddLine(new Vector2(max.X - inset - arm, origin.Y + inset), new Vector2(max.X - inset, origin.Y + inset), color, thickness);
        draw.AddLine(new Vector2(max.X - inset, origin.Y + inset), new Vector2(max.X - inset, origin.Y + inset + arm), color, thickness);
        draw.AddLine(new Vector2(origin.X + inset, max.Y - inset - arm), new Vector2(origin.X + inset, max.Y - inset), color, thickness);
        draw.AddLine(new Vector2(origin.X + inset, max.Y - inset), new Vector2(origin.X + inset + arm, max.Y - inset), color, thickness);
        draw.AddLine(new Vector2(max.X - inset - arm, max.Y - inset), new Vector2(max.X - inset, max.Y - inset), color, thickness);
        draw.AddLine(new Vector2(max.X - inset, max.Y - inset - arm), new Vector2(max.X - inset, max.Y - inset), color, thickness);
    }

    private static void DrawSpark(ImDrawListPtr draw, Vector2 at, float size, float alpha)
    {
        var color = Color(new Vector4(1f, 0.95f, 0.82f, Math.Clamp(alpha, 0f, 1f)));
        draw.AddLine(at + new Vector2(-size, 0f), at + new Vector2(size, 0f), color, 1.2f);
        draw.AddLine(at + new Vector2(0f, -size), at + new Vector2(0f, size), color, 1.2f);
        draw.AddCircleFilled(at, Math.Max(0.8f, size * 0.28f), color, 8);
    }

    private static float Hash(int index, int salt)
    {
        var n = MathF.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return n - MathF.Floor(n);
    }

    private static void DrawCentered(ImDrawListPtr draw, Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, float y, float left, float cardWidth, Vector4 color)
    {
        using (font.Push())
        {
            var measured = ImGui.CalcTextSize(text);
            var textScale = size / Math.Max(1f, ImGui.GetFontSize());
            var width = measured.X * textScale;
            var x = left + (cardWidth - width) * 0.5f;
            draw.AddText(ImGui.GetFont(), size, new Vector2(x, y), Color(color), text);
        }
    }

    private static void CoverUv(int width, int height, out Vector2 uv0, out Vector2 uv1)
    {
        uv0 = Vector2.Zero;
        uv1 = Vector2.One;
        if (width == height)
            return;

        if (width > height)
        {
            var trim = (width - height) / (2f * width);
            uv0 = new Vector2(trim, 0f);
            uv1 = new Vector2(1f - trim, 1f);
        }
        else
        {
            var trim = (height - width) / (2f * height);
            uv0 = new Vector2(0f, trim);
            uv1 = new Vector2(1f, 1f - trim);
        }
    }

    private static string Text(JsonElement card, string field)
    {
        return card.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static string Initial(string name)
    {
        return string.IsNullOrWhiteSpace(name) ? "?" : char.ToUpperInvariant(name.Trim()[0]).ToString();
    }

    private static Vector4 Rgb(byte r, byte g, byte b, byte a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);

    private readonly record struct Line(string Text, float Size, bool Strong, bool Soft, bool Kanji, bool Divider = false, bool Heart = false);
}
