using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace PetoDex;

internal static class CompanionUi
{
    private static readonly Vector4 Ink = Rgb(0xF4, 0xEF, 0xE6);
    private static readonly Vector4 InkSoft = Rgb(0xD8, 0xD0, 0xC6);
    private static readonly Vector4 Gold = Rgb(0xF2, 0xC8, 0x88);
    private static readonly Vector4 GoldDeep = Rgb(0xC9, 0xA1, 0x5A);
    private static readonly Vector4 Border = Rgb(0x8D, 0x73, 0x54);
    private static readonly Vector4 Ring = Rgb(0xD7, 0xB4, 0xA4);
    private static readonly Vector4 Chassis = Rgb(0x12, 0x0E, 0x17);
    private static readonly Vector4 Plum = Rgb(0x30, 0x24, 0x38);
    private static readonly Vector4 PlumDeep = Rgb(0x1B, 0x16, 0x22);
    private static readonly Vector4 Screen = Rgb(0x16, 0x11, 0x1C);
    private static readonly Vector4 Cream = Rgb(0xED, 0xCE, 0xA2);
    private static readonly Vector4 CreamInk = Rgb(0x26, 0x19, 0x26);
    private static readonly Vector4 Mute = Rgb(0xBE, 0xAA, 0xBA);

    public readonly record struct DeckView(string? CardId, string OwnerName, IReadOnlyList<Deck.Card> Cards, bool Loading);

    private static int tab;
    private static string pairJoin = "";

    public static void OpenOptions() => tab = 2;

    public static void Draw(
        ref bool windowOpen,
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        string status,
        bool paired,
        bool busy,
        ref string code,
        int entries,
        Action onPair,
        Action onRefresh,
        Action onDisconnect,
        Action onCollection,
        Action onDuel,
        string identity,
        Action onFindCard,
        string pairStatus,
        string pairCode,
        Action onCreatePair,
        Action<string> onJoinPair,
        Action onLeavePair)
    {
        var scale = CardFace.ScreenScale;
        ImGui.SetNextWindowSize(new Vector2(420f, 620f) * scale, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(400f, 520f) * scale, new Vector2(560f, 820f) * scale);
        PushChrome(scale);
        try
        {
            var open = ImGui.Begin(
                "PetoDex",
                ref windowOpen,
                ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoCollapse);
            try
            {
                if (!open)
                    return;

                var origin = ImGui.GetWindowPos();
                var size = ImGui.GetWindowSize();
                DrawShadow(origin, size, scale);
                DrawChassis(origin, size, fonts, seal, paired, busy, scale);

                HandleDrag(origin, size, scale);
                DrawClose(origin, size, fonts, ref windowOpen, scale);

                using (fonts.Ui.Push())
                {
                    ImGui.SetWindowFontScale(CardFace.ScreenFontBoost);
                    ImGui.SetCursorPos(new Vector2(22f, 108f) * scale);
                    ImGui.BeginChild("##companion-screen", new Vector2(size.X - 44f * scale, size.Y - 148f * scale), false, ImGuiWindowFlags.NoBackground);
                    try
                    {
                        DrawScreenWell();
                        ImGui.SetCursorPos(new Vector2(14f, 12f) * scale);
                        ImGui.BeginChild("##companion-body", new Vector2(ImGui.GetWindowSize().X - 28f * scale, ImGui.GetWindowSize().Y - 24f * scale), false, ImGuiWindowFlags.NoBackground);
                        try
                        {
                            DrawStatus(status, busy, scale);
                            ImGui.Dummy(new Vector2(0f, 8f * scale));
                            if (!paired)
                                DrawPairing(ref code, busy, onPair, scale);
                            else
                                DrawHome(busy, onRefresh, onDisconnect, onCollection, onDuel, identity, onFindCard, pairStatus, pairCode, onCreatePair, onJoinPair, onLeavePair, scale);
                        }
                        finally
                        {
                            ImGui.EndChild();
                        }
                    }
                    finally
                    {
                        ImGui.EndChild();
                    }

                    DrawFooter(origin, size, paired, entries, fonts, scale);
                    ImGui.SetWindowFontScale(1f);
                }
            }
            finally
            {
                ImGui.End();
            }
        }
        finally
        {
            PopChrome();
        }
    }

    private static void PushChrome(float scale)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 8f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10f, 7f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 7f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 12f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 10f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 8f * scale);
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, Mute);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Rgb(0x18, 0x12, 0x1F));
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Rgb(0x24, 0x1B, 0x2C));
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Rgb(0x2C, 0x21, 0x34));
        ImGui.PushStyleColor(ImGuiCol.Border, Rgb(0x71, 0x60, 0x79));
        ImGui.PushStyleColor(ImGuiCol.Button, Rgb(0x3B, 0x2F, 0x44));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Rgb(0x52, 0x40, 0x5C));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Rgb(0x68, 0x50, 0x3A));
        ImGui.PushStyleColor(ImGuiCol.Header, Rgb(0x4A, 0x34, 0x28, 0xD0));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Rgb(0x62, 0x46, 0x30, 0xE0));
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, Rgb(0x78, 0x56, 0x34));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Screen);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Rgb(0x12, 0x0E, 0x16, 0x80));
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, GoldDeep);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, Gold);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, Cream);
        ImGui.PushStyleColor(ImGuiCol.ResizeGrip, Rgb(0xC9, 0xA1, 0x5A, 0x66));
        ImGui.PushStyleColor(ImGuiCol.ResizeGripHovered, Gold);
        ImGui.PushStyleColor(ImGuiCol.ResizeGripActive, Cream);
        ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, Rgb(0xC9, 0xA1, 0x5A, 0x66));
    }

    private static void PopChrome()
    {
        ImGui.PopStyleColor(21);
        ImGui.PopStyleVar(9);
    }

    private static void DrawShadow(Vector2 origin, Vector2 size, float scale)
    {
        var draw = ImGui.GetBackgroundDrawList();
        for (var i = 5; i >= 1; i--)
        {
            var shift = new Vector2(1.2f * i, 3.4f * i) * scale;
            draw.AddRectFilled(origin + shift, origin + shift + size, Color(new Vector4(0f, 0f, 0f, 0.05f + i * 0.03f)), 18f * scale);
        }
    }

    private static void DrawChassis(
        Vector2 origin,
        Vector2 size,
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        bool paired,
        bool busy,
        float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = origin + size;
        var time = (float)ImGui.GetTime();

        draw.AddRectFilled(origin, max, Color(Chassis), 18f * scale);
        draw.AddRectFilledMultiColor(
            origin + new Vector2(7f, 7f) * scale,
            max - new Vector2(7f, 7f) * scale,
            Color(Plum),
            Color(Rgb(0x2A, 0x1E, 0x32)),
            Color(PlumDeep),
            Color(Rgb(0x14, 0x10, 0x1A)));
        draw.AddRect(origin, max, Color(Border), 18f * scale, ImDrawFlags.None, 2.4f * scale);
        draw.AddRect(origin + new Vector2(6f, 6f) * scale, max - new Vector2(6f, 6f) * scale, Color(Rgb(0xF4, 0xEF, 0xE6, 0x18)), 14f * scale, ImDrawFlags.None, 1.2f);
        draw.AddRect(origin + new Vector2(10f, 10f) * scale, max - new Vector2(10f, 10f) * scale, Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 12f * scale, ImDrawFlags.None, 1.1f);
        DrawFlourishes(draw, origin + new Vector2(12f, 12f) * scale, max - new Vector2(12f, 12f) * scale, scale);
        DrawMotes(draw, origin, size, time, scale);

        var lens = origin + new Vector2(48f, 50f) * scale;
        for (var i = 4; i >= 1; i--)
            draw.AddCircleFilled(lens, (30f + i * 5f) * scale, Color(new Vector4(0.95f, 0.78f, 0.48f, 0.025f * i)), 32);
        draw.AddCircleFilled(lens, 30f * scale, Color(Rgb(0x1A, 0x12, 0x20)), 40);
        draw.AddCircle(lens, 31.5f * scale, Color(GoldDeep), 40, 2.2f);
        draw.AddCircle(lens, 27.5f * scale, Color(Ring), 40, 1.4f);
        if (seal != null)
            draw.AddImageRounded(seal.Handle, lens - new Vector2(24f, 24f) * scale, lens + new Vector2(24f, 24f) * scale, Vector2.Zero, Vector2.One, 0xFFFFFFFF, 24f * scale);
        else
            draw.AddCircleFilled(lens, 10f * scale, Color(Gold), 20);

        using (fonts.Name.Push())
            draw.AddText(ImGui.GetFont(), 28f * scale, origin + new Vector2(88f, 26f) * scale, Color(Gold), "PETODEX");
        DrawTracked(draw, fonts.Ui, 13f * scale, "COMPANION", origin + new Vector2(90f, 58f) * scale, GoldDeep, 3.2f * scale);

        DrawLamp(draw, origin + new Vector2(size.X - 78f * scale, 34f * scale), paired, paired ? Gold : Rgb(0x6A, 0x4A, 0x58), "LINK", fonts, scale);
        var scan = busy ? 0.45f + 0.55f * (0.5f + 0.5f * MathF.Sin(time * 8f)) : paired ? 0.85f : 0.28f;
        DrawLamp(draw, origin + new Vector2(size.X - 78f * scale, 58f * scale), busy || paired, new Vector4(Gold.X, Gold.Y, Gold.Z, scan), "SCAN", fonts, scale);

        draw.AddLine(origin + new Vector2(24f, 92f) * scale, new Vector2(max.X - 24f * scale, origin.Y + 92f * scale), Color(Rgb(0xC9, 0xA1, 0x5A, 0x88)), 1.2f);
        draw.AddCircleFilled(origin + new Vector2(size.X * 0.5f, 92f * scale), 3.2f * scale, Color(Gold), 12);
    }

    private static void DrawScreenWell()
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        draw.AddRectFilled(min, max, Color(Screen), 12f);
        draw.AddRect(min, max, Color(Rgb(0x8D, 0x73, 0x54, 0x99)), 12f, ImDrawFlags.None, 1.2f);
        draw.AddRect(min + new Vector2(3f, 3f), max - new Vector2(3f, 3f), Color(Rgb(0xF4, 0xEF, 0xE6, 0x12)), 10f, ImDrawFlags.None, 1f);
    }

    private static void DrawFooter(Vector2 origin, Vector2 size, bool paired, int entries, CardFonts fonts, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var y = origin.Y + size.Y - 30f * scale;
        draw.AddLine(new Vector2(origin.X + 24f * scale, y), new Vector2(origin.X + size.X - 24f * scale, y), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 1f);
        var left = paired ? entries + (entries == 1 ? " card" : " cards") : "Unlinked";
        using (fonts.Ui.Push())
            draw.AddText(ImGui.GetFont(), 13f * scale, new Vector2(origin.X + 26f * scale, y + 8f * scale), Color(Mute), left);
    }

    private static void HandleDrag(Vector2 origin, Vector2 size, float scale)
    {
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##companion-drag", new Vector2(size.X - 40f * scale, 90f * scale));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private static void DrawClose(Vector2 origin, Vector2 size, CardFonts fonts, ref bool windowOpen, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var at = origin + new Vector2(size.X - 28f * scale, 28f * scale);
        var hit = new Vector2(12f, 12f) * scale;
        var hovered = ImGui.IsMouseHoveringRect(at - hit, at + hit);
        draw.AddCircle(at, 11f * scale, Color(hovered ? Gold : Border), 20, 1.3f);
        CardFace.DrawCloseMark(draw, at, 9f * scale, Color(hovered ? Cream : InkSoft));

        ImGui.SetCursorScreenPos(at - hit);
        if (ImGui.InvisibleButton("##companion-close", hit * 2f))
            windowOpen = false;
    }

    private static void DrawStatus(string status, bool busy, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var wrap = Math.Max(40f * scale, width - 40f * scale);
        var textHeight = ImGui.CalcTextSize(status, false, wrap).Y;
        var barHeight = Math.Max(34f * scale, textHeight + 16f * scale);
        draw.AddRectFilled(pos, pos + new Vector2(width, barHeight), Color(Rgb(0x1E, 0x16, 0x24)), 8f * scale);
        draw.AddRect(pos, pos + new Vector2(width, barHeight), Color(Rgb(0x8D, 0x73, 0x54, 0x66)), 8f * scale, ImDrawFlags.None, 1f);
        var pip = busy ? Gold : Rgb(0xD7, 0xB4, 0xA4);
        draw.AddCircleFilled(pos + new Vector2(14f * scale, barHeight * 0.5f), 4f * scale, Color(pip), 12);
        ImGui.SetCursorScreenPos(pos + new Vector2(26f * scale, 8f * scale));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        ImGui.TextWrapped(status);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
        ImGui.SetCursorScreenPos(pos + new Vector2(0f, barHeight + 6f * scale));
    }

    private static void DrawPairing(ref string code, bool busy, Action onPair, float scale)
    {
        ImGui.Dummy(new Vector2(0f, 18f * scale));
        Caption("AWAITING LINK");
        ImGui.Dummy(new Vector2(0f, 6f * scale));
        ImGui.TextWrapped("Generate a pairing code in PetoDex under Settings, Connected Apps. Paste it once.");
        ImGui.Dummy(new Vector2(0f, 14f * scale));
        Caption("PAIRING CODE");
        ImGui.SetNextItemWidth(-1f);
        var submit = ImGui.InputText("##code", ref code, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.Dummy(new Vector2(0f, 8f * scale));
        if ((GoldButton("Pair", new Vector2(-1f, 36f * scale), primary: true) || submit) && !busy)
            onPair();
        ImGui.Dummy(new Vector2(0f, 10f * scale));
        ImGui.TextDisabled("The code expires in five minutes and works once.");
    }

    private static void DrawHome(
        bool busy,
        Action onRefresh,
        Action onDisconnect,
        Action onCollection,
        Action onDuel,
        string identity,
        Action onFindCard,
        string pairStatus,
        string pairCode,
        Action onCreatePair,
        Action<string> onJoinPair,
        Action onLeavePair,
        float scale)
    {
        DrawTabs(scale);
        ImGui.Dummy(new Vector2(0f, 10f * scale));
        if (tab == 1)
            DrawPair(busy, identity, onFindCard, pairStatus, pairCode, onCreatePair, onJoinPair, onLeavePair, scale);
        else if (tab == 2)
            DrawOptions(busy, onRefresh, onDisconnect, scale);
        else
            DrawPlay(onCollection, onDuel, scale);
    }

    private static void DrawTabs(float scale)
    {
        var labels = new[] { "Home", "Pair", "Options" };
        var width = (ImGui.GetContentRegionAvail().X - 16f * scale) / 3f;
        for (var i = 0; i < labels.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, 8f * scale);
            if (TabButton(labels[i], new Vector2(width, 30f * scale), tab == i))
                tab = i;
        }
    }

    private static void DrawPlay(Action onCollection, Action onDuel, float scale)
    {
        Caption("PLAY");
        ImGui.Dummy(new Vector2(0f, 4f * scale));
        if (GoldButton("Collection", new Vector2(-1f, 36f * scale), primary: true))
            onCollection();
        ImGui.Dummy(new Vector2(0f, 4f * scale));
        if (GoldButton("Duel", new Vector2(-1f, 32f * scale), primary: false))
            onDuel();
    }

    private static void DrawPair(
        bool busy,
        string identity,
        Action onFindCard,
        string pairStatus,
        string pairCode,
        Action onCreatePair,
        Action<string> onJoinPair,
        Action onLeavePair,
        float scale)
    {
        Caption("YOU");
        ImGui.TextWrapped(identity);
        ImGui.Dummy(new Vector2(0f, 4f * scale));
        if (GoldButton("Find my card", new Vector2(-1f, 32f * scale), primary: true) && !busy)
            onFindCard();

        ImGui.Dummy(new Vector2(0f, 12f * scale));
        Caption("PAIR");
        ImGui.TextWrapped(pairStatus);
        if (pairCode.Length > 0)
            ImGui.TextColored(Gold, "Code: " + pairCode);
        ImGui.Dummy(new Vector2(0f, 4f * scale));
        if (GoldButton("Create pair code", new Vector2(-1f, 32f * scale), primary: true) && !busy)
            onCreatePair();
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##pair-join", "Enter pair code", ref pairJoin, 8);
        if (GoldButton("Join pair", new Vector2(-1f, 32f * scale), primary: false) && !busy)
            onJoinPair(pairJoin);
        if (GoldButton("Leave pair", new Vector2(-1f, 28f * scale), primary: false) && !busy)
            onLeavePair();
    }

    private static void DrawOptions(bool busy, Action onRefresh, Action onDisconnect, float scale)
    {
        Caption("LINK");
        ImGui.TextWrapped("Refresh pulls the card list again. Disconnect drops the companion token from this computer.");
        ImGui.Dummy(new Vector2(0f, 8f * scale));
        if (GoldButton("Refresh", new Vector2(118f * scale, 30f * scale), primary: false) && !busy)
            onRefresh();
        ImGui.SameLine();
        if (GoldButton("Disconnect", new Vector2(128f * scale, 30f * scale), primary: false))
            onDisconnect();
        ImGui.Dummy(new Vector2(0f, 14f * scale));
        Caption("CARDS");
        ImGui.TextWrapped("Open Collection to browse cards. Pair holds your card and the link to another player.");
    }

    private static bool TabButton(string label, Vector2 size, bool selected)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##tab-" + label, size);
        var hovered = ImGui.IsItemHovered();
        var fill = selected ? Rgb(0x4A, 0x34, 0x28, 0xE6) : hovered ? Rgb(0x2A, 0x20, 0x30) : Rgb(0x18, 0x13, 0x1E);
        draw.AddRectFilled(pos, pos + size, Color(fill), 8f);
        draw.AddRect(pos, pos + size, Color(selected ? Gold : Border), 8f, ImDrawFlags.None, 1.2f);
        var textSize = ImGui.CalcTextSize(label);
        draw.AddText(pos + (size - textSize) * 0.5f, Color(selected ? Gold : InkSoft), label);
        return clicked;
    }

    private static bool GoldButton(string label, Vector2 size, bool primary)
    {
        return GoldButton("##btn-" + label, label, size, primary);
    }

    private static bool GoldButton(string id, string label, Vector2 size, bool primary)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        if (size.X < 0f)
            size.X = ImGui.GetContentRegionAvail().X;
        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        var fill = primary
            ? held ? Cream : hovered ? Rgb(0xF6, 0xDC, 0xB4) : Cream
            : held ? Rgb(0x68, 0x50, 0x3A) : hovered ? Rgb(0x52, 0x40, 0x5C) : Rgb(0x3B, 0x2F, 0x44);
        var text = primary ? CreamInk : Ink;
        draw.AddRectFilled(pos, pos + size, Color(fill), 8f);
        draw.AddRect(pos, pos + size, Color(primary ? GoldDeep : Border), 8f, ImDrawFlags.None, 1.2f);
        var textSize = ImGui.CalcTextSize(label);
        draw.AddText(pos + (size - textSize) * 0.5f, Color(text), label);
        return clicked;
    }

    private static void Caption(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, GoldDeep);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    private static void DrawLamp(ImDrawListPtr draw, Vector2 at, bool lit, Vector4 color, string label, CardFonts fonts, float scale)
    {
        draw.AddCircleFilled(at, 6.5f * scale, Color(Rgb(0x10, 0x0C, 0x14)), 16);
        draw.AddCircleFilled(at, 4.4f * scale, Color(lit ? color : Rgb(0x3A, 0x2C, 0x38)), 16);
        if (lit)
            draw.AddCircleFilled(at, 8.5f * scale, Color(new Vector4(color.X, color.Y, color.Z, 0.16f)), 16);
        using (fonts.Ui.Push())
            draw.AddText(ImGui.GetFont(), 11f * scale, at + new Vector2(12f, -6f) * scale, Color(Mute), label);
    }

    private static void DrawFlourishes(ImDrawListPtr draw, Vector2 origin, Vector2 max, float scale)
    {
        var color = Color(GoldDeep);
        var arm = 22f * scale;
        draw.AddLine(new Vector2(origin.X, origin.Y + arm), origin, color, 1.6f);
        draw.AddLine(origin, new Vector2(origin.X + arm, origin.Y), color, 1.6f);
        draw.AddLine(new Vector2(max.X - arm, origin.Y), new Vector2(max.X, origin.Y), color, 1.6f);
        draw.AddLine(new Vector2(max.X, origin.Y), new Vector2(max.X, origin.Y + arm), color, 1.6f);
        draw.AddLine(new Vector2(origin.X, max.Y - arm), new Vector2(origin.X, max.Y), color, 1.6f);
        draw.AddLine(new Vector2(origin.X, max.Y), new Vector2(origin.X + arm, max.Y), color, 1.6f);
        draw.AddLine(new Vector2(max.X - arm, max.Y), max, color, 1.6f);
        draw.AddLine(max, new Vector2(max.X, max.Y - arm), color, 1.6f);
    }

    private static void DrawMotes(ImDrawListPtr draw, Vector2 origin, Vector2 size, float time, float scale)
    {
        draw.PushClipRect(origin, origin + size, true);
        for (var i = 0; i < 9; i++)
        {
            var drift = time * (0.08f + Hash(i, 3) * 0.07f);
            var x = origin.X + size.X * ((Hash(i, 1) + drift * 0.15f) % 1f);
            var y = origin.Y + size.Y * ((Hash(i, 2) + drift) % 1f);
            var pulse = 0.25f + 0.55f * (0.5f + 0.5f * MathF.Sin(time * 1.7f + i));
            DrawSpark(draw, new Vector2(x, y), (2.2f + Hash(i, 4) * 1.6f) * scale, 0.18f * pulse);
        }

        draw.PopClipRect();
    }

    private static void DrawSpark(ImDrawListPtr draw, Vector2 at, float size, float alpha)
    {
        var color = Color(new Vector4(1f, 0.95f, 0.82f, Math.Clamp(alpha, 0f, 1f)));
        draw.AddLine(at + new Vector2(-size, 0f), at + new Vector2(size, 0f), color, 1.1f);
        draw.AddLine(at + new Vector2(0f, -size), at + new Vector2(0f, size), color, 1.1f);
    }

    private static void DrawTracked(ImDrawListPtr draw, Dalamud.Interface.ManagedFontAtlas.IFontHandle font, float size, string text, Vector2 pos, Vector4 color, float tracking)
    {
        using (font.Push())
        {
            var x = pos.X;
            foreach (var ch in text)
            {
                var glyph = ch.ToString();
                draw.AddText(ImGui.GetFont(), size, new Vector2(x, pos.Y), Color(color), glyph);
                x += ImGui.CalcTextSize(glyph).X * (size / Math.Max(1f, ImGui.GetFontSize())) + tracking;
            }
        }
    }

    private static float Hash(int index, int salt)
    {
        var n = MathF.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return n - MathF.Floor(n);
    }

    private static Vector4 Rgb(byte r, byte g, byte b, byte a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);
}
