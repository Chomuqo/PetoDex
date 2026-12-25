using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;

namespace PetoDex;

internal static class CardFace
{
    public const float Width = 340f;
    public const float Height = 540f;
    public const float LiftRoom = 16f;
    public const float EdgePad = 44f;

    public static float Zoom { get; set; } = 1f;

    public static float ScreenScale
    {
        get
        {
            var global = ImGuiHelpers.GlobalScale;
            if (global < 0.75f)
                global = 1f;

            var view = ImGui.GetMainViewport().Size;
            var byScreen = view.Y > 1f ? view.Y / 1080f : 1f;
            var wanted = MathF.Max(global, byScreen);
            var fit = view.Y > 1f
                ? MathF.Max(1f, (view.Y - 48f) / (Height + LiftRoom + EdgePad * 2f))
                : wanted;
            return Math.Clamp(MathF.Min(wanted, fit), 1f, 2.5f);
        }
    }

    public static float UiScale
    {
        get
        {
            var view = ImGui.GetMainViewport().Size;
            var fit = view.Y > 1f
                ? MathF.Max(0.55f, (view.Y - 48f) / (Height + LiftRoom + EdgePad * 2f))
                : 3.2f;
            return Math.Clamp(ScreenScale * Math.Clamp(Zoom, 0.55f, 2.4f), 0.55f, MathF.Min(fit, 3.2f));
        }
    }

    public static float FontBoost => UiScale / MathF.Max(ImGuiHelpers.GlobalScale, 0.01f);
    public static float ScreenFontBoost => ScreenScale / MathF.Max(ImGuiHelpers.GlobalScale, 0.01f);
    public static float DrawWidth => Width * UiScale;
    public static float DrawHeight => Height * UiScale;
    public static float DrawPad => EdgePad * UiScale;
    public static float DrawLift => LiftRoom * UiScale;

    public static bool ApplyWheelZoom()
    {
        var io = ImGui.GetIO();
        if (!io.KeyCtrl || io.MouseWheel == 0f)
            return false;

        var next = Math.Clamp(Zoom * MathF.Pow(1.12f, io.MouseWheel), 0.55f, 2.4f);
        io.MouseWheel = 0f;
        if (MathF.Abs(next - Zoom) < 0.001f)
            return false;

        Zoom = next;
        return true;
    }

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
        CardFonts fonts,
        string? shownName = null,
        string? footer = null)
    {
        scaleX = Math.Clamp(scaleX, 0.04f, 3.2f);
        scaleY = Math.Clamp(scaleY, 0.04f, 3.2f);
        var width = Width * scaleX;
        var height = Height * scaleY;
        var plane = new Plane(origin, width, height, tilt);
        DrawChrome(draw, plane, card, Math.Min(scaleX, scaleY));

        if (scaleX < 0.38f)
            return;

        var diameter = width * (shownName == null && Kind(card) == "mistress" ? 0.80f : 0.85f);
        var portraitLocal = new Vector2((width - diameter) * 0.5f, 22f * scaleY);
        DrawWarpedDisc(draw, plane, portraitLocal, diameter, Color(PortraitBack), default, Vector2.Zero, Vector2.Zero, false);
        if (portrait != null && portraitWidth > 0 && portraitHeight > 0)
        {
            CoverUv(portraitWidth, portraitHeight, out var uv0, out var uv1);
            DrawWarpedDisc(draw, plane, portraitLocal, diameter, 0xFFFFFFFF, portrait.Handle, uv0, uv1, true);
        }
        else
        {
            var initial = Initial(shownName ?? FaceName(card));
            DrawOnPlane(draw, plane, fonts.Name, 42f * scaleY, initial, portraitLocal + new Vector2(diameter * 0.5f, diameter * 0.38f), Ink);
        }

        DrawDiscRing(draw, plane, portraitLocal + new Vector2(diameter * 0.5f), diameter * 0.5f, Color(Ring), Math.Max(1.4f, 3.2f * scaleY));

        if (shownName == null && Marked(card) && seal != null)
        {
            var sealSize = width * 0.22f;
            var sealLocal = new Vector2(width - sealSize - 10f * scaleX, 10f * scaleY);
            DrawWarpedImage(draw, plane, seal.Handle, sealLocal, new Vector2(sealSize), Vector2.Zero, Vector2.One, 0xFFFFFFFF);
        }

        var y = portraitLocal.Y + diameter + 12f * scaleY;
        if (shownName != null)
        {
            DrawOnPlane(draw, plane, fonts.Body, 16f * scaleY, "Alternate", new Vector2(width * 0.5f, y + 8f * scaleY), InkSoft);
            DrawOnPlane(draw, plane, fonts.Name, 28f * scaleY, shownName, new Vector2(width * 0.5f, y + 34f * scaleY), Ink);
            DrawOnPlane(draw, plane, fonts.Body, 15f * scaleY, footer ?? "", new Vector2(width * 0.5f, height - 22f * scaleY), InkSoft);
            return;
        }

        foreach (var line in Lines(card))
        {
            if (line.Divider)
            {
                DrawDivider(draw, plane, y, scaleY);
                y += 18f * scaleY;
                continue;
            }

            if (line.Heart)
            {
                DrawHeart(draw, plane.Project(width * 0.5f, y + 12f * scaleY), 7f * plane.Scale(width * 0.5f, y));
                y += 22f * scaleY;
                continue;
            }

            var font = line.Kanji ? fonts.Kanji : line.Strong ? fonts.Name : fonts.Body;
            DrawOnPlane(draw, plane, font, line.Size * scaleY, line.Text, new Vector2(width * 0.5f, y + line.Size * 0.35f * scaleY), line.Soft ? InkSoft : Ink);
            y += (line.Size + 4f) * scaleY;
        }

        DrawOnPlane(draw, plane, fonts.Body, 15f * scaleY, footer ?? "", new Vector2(width * 0.5f, height - 22f * scaleY), InkSoft);
    }

    internal readonly record struct Plane(Vector2 Origin, float Width, float Height, Vector2 Tilt)
    {
        public Vector2 Project(float x, float y)
        {
            return Project(x, y, out _);
        }

        public float Scale(float x, float y)
        {
            Project(x, y, out var scale);
            return scale;
        }

        private Vector2 Project(float x, float y, out float scale)
        {
            var nx = x / Math.Max(Width, 1f) * 2f - 1f;
            var ny = y / Math.Max(Height, 1f) * 2f - 1f;
            var tx = Math.Clamp(Tilt.X, -0.8f, 0.8f);
            var ty = Math.Clamp(Tilt.Y, -0.8f, 0.8f);
            var depth = Math.Clamp(-(nx * tx * 0.11f + ny * ty * 0.08f), -0.12f, 0.12f);
            var maxScale = 1f / (1f - Math.Min(0.12f, MathF.Abs(tx) * 0.11f + MathF.Abs(ty) * 0.08f));
            var fit = Math.Min(1f, 1.025f / maxScale);
            scale = fit / (1f + depth);
            var center = Origin + new Vector2(Width, Height) * 0.5f;
            return center + new Vector2(nx * Width * 0.5f, ny * Height * 0.5f) * scale;
        }
    }

    public static void ResetBack()
    {
        recordScroll = 0f;
        facetScroll = 0f;
    }

    public static void DrawFacet(
        ImDrawListPtr draw,
        Vector2 origin,
        JsonElement card,
        string owner,
        string title,
        string body,
        bool filled,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        CardFonts fonts,
        Vector2 tilt,
        bool showPortrait,
        float scale = 1f,
        bool preview = false)
    {
        scale = Math.Clamp(scale, 0.04f, 3.2f);
        var width = Width * scale;
        var height = Height * scale;
        var plane = new Plane(origin, width, height, tilt);
        DrawChrome(draw, plane, card, scale);
        if (scale < 0.38f)
            return;

        DrawOnPlane(draw, plane, fonts.Body, 14f * scale, owner, new Vector2(width * 0.5f, 28f * scale), Label);
        DrawOnPlane(draw, plane, fonts.Name, 30f * scale, title, new Vector2(width * 0.5f, 52f * scale), Ink);

        var textTop = 108f * scale;
        if (showPortrait)
        {
            var diameter = 168f * scale;
            var portraitLocal = new Vector2((width - diameter) * 0.5f, 100f * scale);
            DrawWarpedDisc(draw, plane, portraitLocal, diameter, Color(PortraitBack), default, Vector2.Zero, Vector2.Zero, false);
            if (portrait != null && portraitWidth > 0 && portraitHeight > 0)
            {
                CoverUv(portraitWidth, portraitHeight, out var uv0, out var uv1);
                DrawWarpedDisc(draw, plane, portraitLocal, diameter, 0xFFFFFFFF, portrait.Handle, uv0, uv1, true);
            }

            DrawDiscRing(draw, plane, portraitLocal + new Vector2(diameter * 0.5f), diameter * 0.5f, Color(Ring), Math.Max(1.2f, 3f * scale));
            textTop = 286f * scale;
        }

        var lines = WrapLines(fonts.Body, 16f * scale, filled ? body : "This page is still blank.", width - 64f * scale);
        var viewBottom = height - 36f * scale;
        var lineStep = 22f * scale;
        var scroll = 0f;
        if (!preview)
        {
            var mouse = ImGui.GetMousePos();
            var over = mouse.X >= origin.X && mouse.Y >= origin.Y && mouse.X <= origin.X + width && mouse.Y <= origin.Y + height;
            if (over && !ImGui.GetIO().KeyCtrl)
                facetScroll -= ImGui.GetIO().MouseWheel * 28f;

            var content = lines.Count * lineStep;
            facetScroll = Math.Clamp(facetScroll, 0f, Math.Max(0f, content - (viewBottom - textTop)));
            scroll = facetScroll;
        }

        var clipMin = plane.Project(24f * scale, textTop);
        var clipMax = clipMin;
        foreach (var corner in new[]
        {
            plane.Project(width - 24f * scale, textTop),
            plane.Project(width - 24f * scale, viewBottom),
            plane.Project(24f * scale, viewBottom),
        })
        {
            clipMin = Vector2.Min(clipMin, corner);
            clipMax = Vector2.Max(clipMax, corner);
        }

        draw.PushClipRect(clipMin, clipMax, true);
        var y = textTop - scroll;
        foreach (var line in lines)
        {
            if (y + 18f * scale >= textTop && y <= viewBottom)
                DrawOnPlane(draw, plane, fonts.Body, 16f * scale, line, new Vector2(width * 0.5f, y), filled ? Ink : InkSoft);
            y += lineStep;
        }

        draw.PopClipRect();
    }

    public static void DrawBack(JsonElement card, CardFonts fonts, Vector2 tilt, float scaleX = 1f, bool showRecord = true, float scaleY = -1f)
    {
        scaleX = Math.Clamp(scaleX, 0.04f, 3.2f);
        scaleY = scaleY < 0f ? 1f : Math.Clamp(scaleY, 0.04f, 3.2f);
        var origin = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var width = Width * scaleX;
        var height = Height * scaleY;
        var plane = new Plane(origin, width, height, tilt);
        DrawChrome(draw, plane, card, Math.Min(scaleX, scaleY));

        if (scaleX < 0.38f * scaleY)
        {
            ImGui.Dummy(new Vector2(width, height));
            return;
        }

        DrawOnPlane(draw, plane, fonts.Body, 13f * scaleY, "✦  Character record  ✦", new Vector2(width * 0.5f, 22f * scaleY), Label);
        DrawOnPlane(draw, plane, fonts.Name, 26f * scaleY, FaceName(card), new Vector2(width * 0.5f, 42f * scaleY), Ink);

        if (scaleX < 0.98f * scaleY || !showRecord)
        {
            ImGui.Dummy(new Vector2(width, height));
            return;
        }

        DrawRecord(draw, plane, card, fonts, scaleY);
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, height));
    }

    public static void DrawEffects(ImDrawListPtr draw, Vector2 origin, float width, float height, Vector2 tilt, float time, bool hover, float burst)
    {
        var plane = new Plane(origin, width, height, tilt);
        var pad = EdgePad * Math.Max(width / Width, 0.2f);
        draw.PushClipRect(origin - new Vector2(pad), origin + new Vector2(width, height) + new Vector2(pad), true);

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
                Quad(
                    draw,
                    plane.Project(width * u0, y0 - origin.Y),
                    plane.Project(width * u1, y0 - origin.Y),
                    plane.Project(width * u1, y1 - origin.Y),
                    plane.Project(width * u0, y1 - origin.Y),
                    Color(color));
            }
        }

        var lightLocal = new Vector2(shineCenter * width, (tilt.Y * 0.5f + 0.5f) * height);
        for (var i = 6; i >= 1; i--)
        {
            var radius = (18f + i * 16f) * Math.Max(width / Width, 0.2f);
            DrawWarpedDisc(
                draw,
                plane,
                lightLocal - new Vector2(radius),
                radius * 2f,
                Color(new Vector4(1f, 0.96f, 0.88f, 0.012f * glow)),
                default,
                Vector2.Zero,
                Vector2.Zero,
                false);
        }

        for (var i = 0; i < 10; i++)
        {
            var px = origin.X + width * (0.1f + Hash(i, 1) * 0.8f);
            var py = origin.Y + height * (0.08f + Hash(i, 2) * 0.84f);
            var twinkle = 0.5f + 0.5f * MathF.Sin(time * (1.4f + Hash(i, 3) * 2.2f) + i);
            var size = (0.7f + Hash(i, 4) * 1.3f) * (0.4f + twinkle);
            var alpha = (hover ? 0.55f : 0.22f) * twinkle * twinkle;
            DrawSpark(draw, plane.Project(px - origin.X, py - origin.Y), size * plane.Scale(px - origin.X, py - origin.Y), alpha);
        }

        if (burst > 0f)
        {
            for (var i = 0; i < 12; i++)
            {
                var angle = i * MathF.PI / 6f;
                var dist = (1f - burst) * Math.Min(width, height) * 0.48f;
                var local = new Vector2(width, height) * 0.5f + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * dist;
                DrawSpark(draw, plane.Project(local.X, local.Y), 2.4f + burst * 2f, burst);
            }
        }

        draw.PopClipRect();
    }

    public static void DrawShadow(ImDrawListPtr draw, Vector2 origin, Vector2 tilt, float lift)
    {
        var width = DrawWidth;
        var height = DrawHeight;
        var scale = UiScale;
        var plane = new Plane(origin, width, height, tilt);
        var drop = new Vector2(-tilt.X * 10f, 8f + lift * 0.7f) * scale;
        for (var i = 3; i >= 1; i--)
        {
            var shift = drop + new Vector2(0f, 5f * i * scale);
            Quad(
                draw,
                plane.Project(0f, 0f) + shift,
                plane.Project(width, 0f) + shift,
                plane.Project(width, height) + shift,
                plane.Project(0f, height) + shift,
                Color(new Vector4(0f, 0f, 0f, 0.05f + i * 0.035f)));
        }
    }

    public static bool DrawTurn(Vector2 origin, float width, bool back, Vector2 tilt)
    {
        var scale = width / Width;
        var height = Height * scale;
        var plane = new Plane(origin, width, height, tilt);
        var corner = plane.Project(width, height);
        var draw = ImGui.GetWindowDrawList();
        var radius = 58f * scale;
        draw.PathClear();
        draw.PathArcTo(corner, radius, MathF.PI, MathF.PI * 1.5f, 18);
        draw.PathLineTo(corner);
        draw.PathFillConvex(Color(Gold));

        var label = back ? "Front" : "Flip";
        var textSize = ImGui.CalcTextSize(label);
        draw.AddText(new Vector2(corner.X - textSize.X - 10f * scale, corner.Y - textSize.Y - 8f * scale), Color(TurnInk), label);

        ImGui.SetCursorScreenPos(new Vector2(corner.X - radius, corner.Y - radius));
        return ImGui.InvisibleButton("##flip", new Vector2(radius, radius));
    }

    public static bool DrawAlts(Vector2 origin, int count, bool open, Vector2 tilt)
    {
        var draw = ImGui.GetWindowDrawList();
        var scale = UiScale;
        var plane = new Plane(origin, DrawWidth, DrawHeight, tilt);
        var center = plane.Project(DrawWidth - 30f * scale, 30f * scale);
        var radius = 15f * scale;
        ImGui.SetCursorScreenPos(center - new Vector2(radius, radius));
        var clicked = ImGui.InvisibleButton("##alts", new Vector2(radius * 2f, radius * 2f));
        var hovered = ImGui.IsItemHovered();
        var fill = open || hovered ? Rgb(0x4A, 0x34, 0x28) : Rgb(0x1A, 0x16, 0x20);
        var ink = open || hovered ? Gold : Flourish;
        draw.AddCircleFilled(center, radius, Color(fill), 24);
        draw.AddCircle(center, radius, Color(ink), 24, 1.4f);
        var label = count > 9 ? "9+" : count.ToString();
        var size = ImGui.CalcTextSize(label);
        draw.AddText(center - size * 0.5f, Color(ink), label);
        return clicked;
    }

    public static bool DrawLinks(Vector2 origin, bool open, Vector2 tilt)
    {
        var draw = ImGui.GetWindowDrawList();
        var scale = UiScale;
        var plane = new Plane(origin, DrawWidth, DrawHeight, tilt);
        var center = plane.Project(30f * scale, DrawHeight - 30f * scale);
        var radius = 15f * scale;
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

    public static bool DrawClose(Vector2 origin, Vector2 tilt)
    {
        var draw = ImGui.GetWindowDrawList();
        var scale = UiScale;
        var plane = new Plane(origin, DrawWidth, DrawHeight, tilt);
        var hit = new Vector2(22f * scale, 22f * scale);
        var corner = plane.Project(8f * scale, 8f * scale);
        var center = corner + hit * 0.5f;
        DrawCloseMark(draw, center, 9f * scale, Color(InkSoft));
        ImGui.SetCursorScreenPos(corner);
        return ImGui.InvisibleButton("##close", hit);
    }

    public static void DrawCloseMark(ImDrawListPtr draw, Vector2 center, float size, uint color)
    {
        var arm = size * 0.5f;
        var thickness = MathF.Max(1.5f, size * 0.18f);
        draw.AddLine(center + new Vector2(-arm, -arm), center + new Vector2(arm, arm), color, thickness);
        draw.AddLine(center + new Vector2(arm, -arm), center + new Vector2(-arm, arm), color, thickness);
    }

    public static Vector2 OnCard(Vector2 origin, float width, Vector2 tilt, float x, float y)
    {
        var scale = width / Width;
        var height = Height * scale;
        return new Plane(origin, width, height, tilt).Project(x * scale, y * scale);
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
        DrawChrome(draw, new Plane(origin, max.X - origin.X, max.Y - origin.Y, tilt), card, scale);
    }

    private static void DrawChrome(ImDrawListPtr draw, Plane plane, JsonElement card, float scale)
    {
        var accent = Accent(card);
        var round = FrameRound(card) * scale;
        DrawSlab(draw, plane, scale);
        FillRoundPlane(draw, plane, 0f, round, Color(Bottom));
        FillRoundPlane(draw, plane, 6f * scale, Math.Max(2f, round - 4f * scale), Color(Top));
        StrokeRoundPlane(draw, plane, 0f, round, Color(accent), Math.Max(1.4f, 3f * scale));
        StrokeRoundPlane(draw, plane, 8f * scale, Math.Max(2f, round - 6f * scale), Color(new Vector4(accent.X, accent.Y, accent.Z, 0.45f)), Math.Max(1f, 2f * scale));
        StrokeRoundPlane(draw, plane, 14f * scale, Math.Max(2f, round - 8f * scale), Color(InnerGold), Math.Max(1f, 1.2f * scale));

        var kind = Kind(card);
        if (kind is "pet" or "mistress")
            DrawFlourishes(draw, plane, scale);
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

    private static Vector4 Accent(JsonElement card)
    {
        var accent = Text(card, "accent");
        if (accent.Length == 7 && accent[0] == '#'
            && byte.TryParse(accent.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out var r)
            && byte.TryParse(accent.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out var g)
            && byte.TryParse(accent.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
            return Rgb(r, g, b);

        return Text(card, "frame") switch
        {
            "Rose" => Rgb(0xFF, 0xA0, 0xBB),
            "Moonstone" => Rgb(0x97, 0xE3, 0xEC),
            "Ember" => Rgb(0xFF, 0x99, 0x5E),
            _ => Border,
        };
    }

    private static float FrameRound(JsonElement card)
    {
        return Text(card, "frame") switch
        {
            "Rose" => 18f,
            "Moonstone" => 22f,
            "Ember" => 6f,
            _ => 8f,
        };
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

    private static void DrawSlab(ImDrawListPtr draw, Plane plane, float scale)
    {
        if (plane.Tilt.LengthSquared() < 0.004f)
            return;

        var thick = new Vector2(-plane.Tilt.X, -plane.Tilt.Y) * (8f * Math.Max(scale, 0.25f));
        var face = new[]
        {
            plane.Project(0f, 0f),
            plane.Project(plane.Width, 0f),
            plane.Project(plane.Width, plane.Height),
            plane.Project(0f, plane.Height),
        };
        var dark = Color(Rgb(0x3A, 0x2A, 0x1C));
        var lite = Color(Flourish);
        for (var i = 0; i < 4; i++)
        {
            var a = face[i];
            var b = face[(i + 1) % 4];
            var mid = (a + b) * 0.5f - (face[0] + face[2]) * 0.5f;
            var facing = Vector2.Dot(mid, thick);
            Quad(draw, a, b, b + thick, a + thick, facing > 0f ? lite : dark);
        }
    }

    internal static void FillRoundPlane(ImDrawListPtr draw, Plane plane, float inset, float radius, uint color)
    {
        var points = RoundPoints(plane, inset, radius);
        draw.PathClear();
        foreach (var point in points)
            draw.PathLineTo(point);
        draw.PathFillConvex(color);
    }

    internal static void StrokeRoundPlane(ImDrawListPtr draw, Plane plane, float inset, float radius, uint color, float thickness)
    {
        var points = RoundPoints(plane, inset, radius);
        var closed = new Vector2[points.Length + 1];
        points.CopyTo(closed, 0);
        closed[^1] = points[0];
        draw.AddPolyline(ref closed[0], closed.Length, color, ImDrawFlags.None, thickness);
    }

    private static Vector2[] RoundPoints(Plane plane, float inset, float radius)
    {
        var left = inset;
        var top = inset;
        var right = plane.Width - inset;
        var bottom = plane.Height - inset;
        var limit = Math.Max(1f, Math.Min(right - left, bottom - top) * 0.5f);
        radius = Math.Clamp(radius, 0f, limit);
        const int steps = 7;
        var points = new Vector2[steps * 4];
        var index = 0;
        void Arc(float cx, float cy, float start)
        {
            for (var i = 0; i < steps; i++)
            {
                var angle = start + i / (float)(steps - 1) * MathF.PI * 0.5f;
                points[index++] = plane.Project(cx + MathF.Cos(angle) * radius, cy + MathF.Sin(angle) * radius);
            }
        }

        Arc(right - radius, top + radius, -MathF.PI * 0.5f);
        Arc(right - radius, bottom - radius, 0f);
        Arc(left + radius, bottom - radius, MathF.PI * 0.5f);
        Arc(left + radius, top + radius, MathF.PI);
        return points;
    }

    private static void Quad(ImDrawListPtr draw, Vector2 a, Vector2 b, Vector2 c, Vector2 d, uint color)
    {
        draw.AddQuadFilled(a, b, c, d, color);
    }

    internal static void DrawWarpedImage(
        ImDrawListPtr draw,
        Plane plane,
        ImTextureID image,
        Vector2 local,
        Vector2 size,
        Vector2 uv0,
        Vector2 uv1,
        uint tint)
    {
        draw.AddImageQuad(
            image,
            plane.Project(local.X, local.Y),
            plane.Project(local.X + size.X, local.Y),
            plane.Project(local.X + size.X, local.Y + size.Y),
            plane.Project(local.X, local.Y + size.Y),
            uv0,
            new Vector2(uv1.X, uv0.Y),
            uv1,
            new Vector2(uv0.X, uv1.Y),
            tint);
    }

    private static void DrawWarpedDisc(
        ImDrawListPtr draw,
        Plane plane,
        Vector2 local,
        float diameter,
        uint tint,
        ImTextureID image,
        Vector2 uv0,
        Vector2 uv1,
        bool textured)
    {
        var radius = diameter * 0.5f;
        var center = local + new Vector2(radius);
        const int slices = 48;
        for (var i = 0; i < slices; i++)
        {
            var y0 = center.Y - radius + diameter * i / slices;
            var y1 = center.Y - radius + diameter * (i + 1) / slices;
            Chord(center, radius, y0, out var left0, out var right0);
            Chord(center, radius, y1, out var left1, out var right1);
            if (right0 <= left0 || right1 <= left1)
                continue;

            var p0 = plane.Project(left0, y0);
            var p1 = plane.Project(right0, y0);
            var p2 = plane.Project(right1, y1);
            var p3 = plane.Project(left1, y1);
            if (!textured)
            {
                Quad(draw, p0, p1, p2, p3, tint);
                continue;
            }

            var v0 = uv0.Y + (uv1.Y - uv0.Y) * ((y0 - (center.Y - radius)) / diameter);
            var v1 = uv0.Y + (uv1.Y - uv0.Y) * ((y1 - (center.Y - radius)) / diameter);
            var u0 = uv0.X + (uv1.X - uv0.X) * ((left0 - (center.X - radius)) / diameter);
            var u1 = uv0.X + (uv1.X - uv0.X) * ((right0 - (center.X - radius)) / diameter);
            var u2 = uv0.X + (uv1.X - uv0.X) * ((right1 - (center.X - radius)) / diameter);
            var u3 = uv0.X + (uv1.X - uv0.X) * ((left1 - (center.X - radius)) / diameter);
            draw.AddImageQuad(image, p0, p1, p2, p3, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u2, v1), new Vector2(u3, v1), tint);
        }
    }

    private static void Chord(Vector2 center, float radius, float y, out float left, out float right)
    {
        var dy = y - center.Y;
        var half = MathF.Sqrt(Math.Max(0f, radius * radius - dy * dy));
        left = center.X - half;
        right = center.X + half;
    }

    private static void DrawDiscRing(ImDrawListPtr draw, Plane plane, Vector2 center, float radius, uint color, float thickness)
    {
        const int steps = 36;
        var points = new Vector2[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var angle = i / (float)steps * MathF.PI * 2f;
            points[i] = plane.Project(center.X + MathF.Cos(angle) * radius, center.Y + MathF.Sin(angle) * radius);
        }

        draw.AddPolyline(ref points[0], points.Length, color, ImDrawFlags.None, thickness);
    }

    private static float recordScroll;
    private static float facetScroll;

    private static void DrawRecord(ImDrawListPtr draw, Plane plane, JsonElement card, CardFonts fonts, float scale)
    {
        var viewTop = 86f * scale;
        var viewBottom = plane.Height - 72f * scale;
        var left = 28f * scale;
        var wrapWidth = plane.Width - 56f * scale;
        var mouse = ImGui.GetMousePos();
        var over = mouse.X >= plane.Origin.X && mouse.Y >= plane.Origin.Y
            && mouse.X <= plane.Origin.X + plane.Width
            && mouse.Y <= plane.Origin.Y + plane.Height;
        if (over && !ImGui.GetIO().KeyCtrl)
            recordScroll -= ImGui.GetIO().MouseWheel * 36f * scale;

        var blocks = new List<(string Label, List<string> Lines, bool Soft)>();
        foreach (var detail in Details(card))
            blocks.Add((detail.Label, WrapLines(fonts.Body, 15f * scale, detail.Value, wrapWidth), false));
        if (blocks.Count == 0)
            blocks.Add(("", WrapLines(fonts.Body, 15f * scale, "This story is still being written.", wrapWidth), true));

        var content = 0f;
        foreach (var block in blocks)
            content += (block.Label.Length > 0 ? 18f * scale : 0f) + block.Lines.Count * 18f * scale + 10f * scale;

        var view = viewBottom - viewTop;
        recordScroll = Math.Clamp(recordScroll, 0f, Math.Max(0f, content - view));

        var clipMin = plane.Project(16f * scale, viewTop);
        var clipMax = clipMin;
        foreach (var corner in new[]
        {
            plane.Project(plane.Width - 16f * scale, viewTop),
            plane.Project(plane.Width - 16f * scale, viewBottom),
            plane.Project(16f * scale, viewBottom),
        })
        {
            clipMin = Vector2.Min(clipMin, corner);
            clipMax = Vector2.Max(clipMax, corner);
        }

        draw.PushClipRect(clipMin, clipMax, true);
        var y = viewTop - recordScroll;
        foreach (var block in blocks)
        {
            if (block.Label.Length > 0)
            {
                if (y + 16f * scale >= viewTop && y <= viewBottom)
                    DrawOnPlaneLeft(draw, plane, fonts.Body, 13f * scale, block.Label, new Vector2(left, y), Label);
                y += 18f * scale;
            }

            foreach (var line in block.Lines)
            {
                if (y + 16f * scale >= viewTop && y <= viewBottom)
                    DrawOnPlaneLeft(draw, plane, fonts.Body, 15f * scale, line, new Vector2(left, y), block.Soft ? InkSoft : Ink);
                y += 18f * scale;
            }

            y += 10f * scale;
        }

        draw.PopClipRect();
    }

    private static List<string> WrapLines(Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, float maxWidth)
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

    internal static void DrawOnPlaneLeft(
        ImDrawListPtr draw,
        Plane plane,
        Dalamud.Interface.ManagedFontAtlas.IFontHandle font,
        float size,
        string text,
        Vector2 local,
        Vector4 color)
    {
        if (text.Length == 0)
            return;

        using (font.Push())
        {
            var before = draw.VtxBuffer.Size;
            draw.AddText(ImGui.GetFont(), size, plane.Origin + local, Color(color), text);
            WarpText(draw, plane, before);
        }
    }

    internal static void DrawOnPlane(
        ImDrawListPtr draw,
        Plane plane,
        Dalamud.Interface.ManagedFontAtlas.IFontHandle font,
        float size,
        string text,
        Vector2 local,
        Vector4 color)
    {
        if (text.Length == 0)
            return;

        using (font.Push())
        {
            var measured = ImGui.CalcTextSize(text);
            var textScale = size / Math.Max(1f, ImGui.GetFontSize());
            var width = measured.X * textScale;
            var flat = plane.Origin + local;
            var before = draw.VtxBuffer.Size;
            draw.AddText(ImGui.GetFont(), size, new Vector2(flat.X - width * 0.5f, flat.Y), Color(color), text);
            WarpText(draw, plane, before);
        }
    }

    private static void WarpText(ImDrawListPtr draw, Plane plane, int before)
    {
        var verts = draw.VtxBuffer;
        for (var i = before; i < verts.Size; i++)
        {
            var vert = verts[i];
            var local = vert.Pos - plane.Origin;
            vert.Pos = plane.Project(local.X, local.Y);
            verts[i] = vert;
        }
    }

    private static void DrawDivider(ImDrawListPtr draw, Plane plane, float y, float scale)
    {
        var color = Color(Rgb(0xC0, 0x84, 0xC8, 0xCC));
        var left = plane.Width * 0.12f;
        var right = plane.Width * 0.88f;
        var mid = plane.Width * 0.5f;
        var lineY = y + 8f * scale;
        draw.AddLine(plane.Project(left, lineY), plane.Project(mid - 12f * scale, lineY), color, Math.Max(1f, 1.6f * scale));
        draw.AddLine(plane.Project(mid + 12f * scale, lineY), plane.Project(right, lineY), color, Math.Max(1f, 1.6f * scale));
        DrawSpark(draw, plane.Project(mid, lineY), 5.5f * scale * plane.Scale(mid, lineY), 0.9f);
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

    private static void DrawFlourishes(ImDrawListPtr draw, Plane plane, float scale)
    {
        var color = Color(Flourish);
        var inset = 8f * scale;
        var arm = 34f * scale;
        var thickness = Math.Max(1f, 2f * scale);
        void Corner(float x, float y, float dx, float dy)
        {
            draw.AddLine(plane.Project(x, y), plane.Project(x + dx, y), color, thickness);
            draw.AddLine(plane.Project(x, y), plane.Project(x, y + dy), color, thickness);
        }

        Corner(inset, inset, arm, arm);
        Corner(plane.Width - inset, inset, -arm, arm);
        Corner(inset, plane.Height - inset, arm, -arm);
        Corner(plane.Width - inset, plane.Height - inset, -arm, -arm);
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
