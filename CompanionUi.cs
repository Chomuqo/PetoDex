using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using PetoDex.V1;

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

    public readonly record struct Binding(string Name, string World, string CardId, string CardName);

    public readonly record struct DeckView(string? CardId, string OwnerName, IReadOnlyList<Deck.Card> Cards, bool Loading);

    private static int tab;
    private static string? bindCardId;
    private static string cardFilter = "";
    private static bool favoritesOnly;

    public static void OpenOptions() => tab = 2;

    public static void Draw(
        ref bool windowOpen,
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        string status,
        bool paired,
        bool busy,
        ref string code,
        IReadOnlyList<Companion.Summary> cards,
        string? selectedId,
        IReadOnlyList<Binding> bindings,
        string target,
        string selectedName,
        Action onPair,
        Action onRefresh,
        Action onDisconnect,
        Action<string> onSelect,
        Action<string> onOpen,
        Action onBind,
        Action onClear,
        Action<string, string> onUnbind,
        IReadOnlyCollection<string> favorites,
        IReadOnlyCollection<string> seen,
        Action<string> onFavorite,
        Action onCollection)
    {
        ImGui.SetNextWindowSize(new Vector2(460f, 700f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(430f, 580f), new Vector2(640f, 920f));
        PushChrome();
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
                DrawShadow(origin, size);
                DrawChassis(origin, size, fonts, seal, paired, busy);

                HandleDrag(origin, size);
                DrawClose(origin, size, ref windowOpen);

                using (fonts.Ui.Push())
                {
                    ImGui.SetCursorPos(new Vector2(22f, 108f));
                    ImGui.BeginChild("##companion-screen", new Vector2(size.X - 44f, size.Y - 148f), false, ImGuiWindowFlags.NoBackground);
                    try
                    {
                        DrawScreenWell();
                        ImGui.SetCursorPos(new Vector2(14f, 12f));
                        ImGui.BeginChild("##companion-body", new Vector2(ImGui.GetWindowSize().X - 28f, ImGui.GetWindowSize().Y - 24f), false, ImGuiWindowFlags.NoBackground);
                        try
                        {
                            DrawStatus(status, busy);
                            ImGui.Dummy(new Vector2(0f, 8f));
                            if (!paired)
                                DrawPairing(ref code, busy, onPair);
                            else
                                DrawHome(cards, selectedId, bindings, target, selectedName, busy, onRefresh, onDisconnect, onSelect, onOpen, onBind, onClear, onUnbind, favorites, seen, onFavorite, onCollection);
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

                    DrawFooter(origin, size, paired, cards.Count, bindings.Count, fonts);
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

    private static void PushChrome()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 8f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10f, 7f));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 7f));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 12f);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 10f);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 8f);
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

    private static void DrawShadow(Vector2 origin, Vector2 size)
    {
        var draw = ImGui.GetBackgroundDrawList();
        for (var i = 5; i >= 1; i--)
        {
            var shift = new Vector2(1.2f * i, 3.4f * i);
            draw.AddRectFilled(origin + shift, origin + shift + size, Color(new Vector4(0f, 0f, 0f, 0.05f + i * 0.03f)), 18f);
        }
    }

    private static void DrawChassis(
        Vector2 origin,
        Vector2 size,
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        bool paired,
        bool busy)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = origin + size;
        var time = (float)ImGui.GetTime();

        draw.AddRectFilled(origin, max, Color(Chassis), 18f);
        draw.AddRectFilledMultiColor(
            origin + new Vector2(7f, 7f),
            max - new Vector2(7f, 7f),
            Color(Plum),
            Color(Rgb(0x2A, 0x1E, 0x32)),
            Color(PlumDeep),
            Color(Rgb(0x14, 0x10, 0x1A)));
        draw.AddRect(origin, max, Color(Border), 18f, ImDrawFlags.None, 2.4f);
        draw.AddRect(origin + new Vector2(6f, 6f), max - new Vector2(6f, 6f), Color(Rgb(0xF4, 0xEF, 0xE6, 0x18)), 14f, ImDrawFlags.None, 1.2f);
        draw.AddRect(origin + new Vector2(10f, 10f), max - new Vector2(10f, 10f), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 12f, ImDrawFlags.None, 1.1f);
        DrawFlourishes(draw, origin + new Vector2(12f, 12f), max - new Vector2(12f, 12f));
        DrawMotes(draw, origin, size, time);

        var lens = origin + new Vector2(48f, 50f);
        for (var i = 4; i >= 1; i--)
            draw.AddCircleFilled(lens, 30f + i * 5f, Color(new Vector4(0.95f, 0.78f, 0.48f, 0.025f * i)), 32);
        draw.AddCircleFilled(lens, 30f, Color(Rgb(0x1A, 0x12, 0x20)), 40);
        draw.AddCircle(lens, 31.5f, Color(GoldDeep), 40, 2.2f);
        draw.AddCircle(lens, 27.5f, Color(Ring), 40, 1.4f);
        if (seal != null)
            draw.AddImageRounded(seal.Handle, lens - new Vector2(24f, 24f), lens + new Vector2(24f, 24f), Vector2.Zero, Vector2.One, 0xFFFFFFFF, 24f);
        else
            draw.AddCircleFilled(lens, 10f, Color(Gold), 20);

        using (fonts.Name.Push())
            draw.AddText(ImGui.GetFont(), 28f, origin + new Vector2(88f, 26f), Color(Gold), "PETODEX");
        DrawTracked(draw, fonts.Ui, 13f, "COMPANION", origin + new Vector2(90f, 58f), GoldDeep, 3.2f);

        DrawLamp(draw, origin + new Vector2(size.X - 78f, 34f), paired, paired ? Gold : Rgb(0x6A, 0x4A, 0x58), "LINK", fonts);
        var scan = busy ? 0.45f + 0.55f * (0.5f + 0.5f * MathF.Sin(time * 8f)) : paired ? 0.85f : 0.28f;
        DrawLamp(draw, origin + new Vector2(size.X - 78f, 58f), busy || paired, new Vector4(Gold.X, Gold.Y, Gold.Z, scan), "SCAN", fonts);

        draw.AddLine(origin + new Vector2(24f, 92f), new Vector2(max.X - 24f, origin.Y + 92f), Color(Rgb(0xC9, 0xA1, 0x5A, 0x88)), 1.2f);
        draw.AddCircleFilled(origin + new Vector2(size.X * 0.5f, 92f), 3.2f, Color(Gold), 12);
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

    private static void DrawFooter(Vector2 origin, Vector2 size, bool paired, int entries, int bindings, CardFonts fonts)
    {
        var draw = ImGui.GetWindowDrawList();
        var y = origin.Y + size.Y - 30f;
        draw.AddLine(new Vector2(origin.X + 24f, y), new Vector2(origin.X + size.X - 24f, y), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 1f);
        var left = paired ? entries + (entries == 1 ? " entry" : " entries") : "Unlinked";
        var right = bindings + (bindings == 1 ? " binding" : " bindings");
        using (fonts.Ui.Push())
        {
            draw.AddText(ImGui.GetFont(), 13f, new Vector2(origin.X + 26f, y + 8f), Color(Mute), left);
            var width = ImGui.CalcTextSize(right).X * (13f / Math.Max(1f, ImGui.GetFontSize()));
            draw.AddText(ImGui.GetFont(), 13f, new Vector2(origin.X + size.X - 26f - width, y + 8f), Color(Mute), right);
        }
    }

    private static void HandleDrag(Vector2 origin, Vector2 size)
    {
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##companion-drag", new Vector2(size.X - 40f, 90f));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private static void DrawClose(Vector2 origin, Vector2 size, ref bool windowOpen)
    {
        var draw = ImGui.GetWindowDrawList();
        var at = origin + new Vector2(size.X - 28f, 28f);
        var hovered = ImGui.IsMouseHoveringRect(at - new Vector2(12f, 12f), at + new Vector2(12f, 12f));
        draw.AddCircle(at, 11f, Color(hovered ? Gold : Border), 20, 1.3f);
        draw.AddText(at + new Vector2(-4.5f, -8f), Color(hovered ? Cream : InkSoft), "×");
        ImGui.SetCursorScreenPos(at - new Vector2(12f, 12f));
        if (ImGui.InvisibleButton("##companion-close", new Vector2(24f, 24f)))
            windowOpen = false;
    }

    private static void DrawStatus(string status, bool busy)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var wrap = Math.Max(40f, width - 40f);
        var textHeight = ImGui.CalcTextSize(status, false, wrap).Y;
        var barHeight = Math.Max(34f, textHeight + 16f);
        draw.AddRectFilled(pos, pos + new Vector2(width, barHeight), Color(Rgb(0x1E, 0x16, 0x24)), 8f);
        draw.AddRect(pos, pos + new Vector2(width, barHeight), Color(Rgb(0x8D, 0x73, 0x54, 0x66)), 8f, ImDrawFlags.None, 1f);
        var pip = busy ? Gold : Rgb(0xD7, 0xB4, 0xA4);
        draw.AddCircleFilled(pos + new Vector2(14f, barHeight * 0.5f), 4f, Color(pip), 12);
        ImGui.SetCursorScreenPos(pos + new Vector2(26f, 8f));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        ImGui.TextWrapped(status);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
        ImGui.SetCursorScreenPos(pos + new Vector2(0f, barHeight + 6f));
    }

    private static void DrawPairing(ref string code, bool busy, Action onPair)
    {
        ImGui.Dummy(new Vector2(0f, 18f));
        Caption("AWAITING LINK");
        ImGui.Dummy(new Vector2(0f, 6f));
        ImGui.TextWrapped("Generate a pairing code in PetoDex under Settings, Connected Apps. Paste it once.");
        ImGui.Dummy(new Vector2(0f, 14f));
        Caption("PAIRING CODE");
        ImGui.SetNextItemWidth(-1f);
        var submit = ImGui.InputText("##code", ref code, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.Dummy(new Vector2(0f, 8f));
        if ((GoldButton("Pair", new Vector2(-1f, 36f), primary: true) || submit) && !busy)
            onPair();
        ImGui.Dummy(new Vector2(0f, 10f));
        ImGui.TextDisabled("The code expires in five minutes and works once.");
    }

    private static void DrawHome(
        IReadOnlyList<Companion.Summary> cards,
        string? selectedId,
        IReadOnlyList<Binding> bindings,
        string target,
        string selectedName,
        bool busy,
        Action onRefresh,
        Action onDisconnect,
        Action<string> onSelect,
        Action<string> onOpen,
        Action onBind,
        Action onClear,
        Action<string, string> onUnbind,
        IReadOnlyCollection<string> favorites,
        IReadOnlyCollection<string> seen,
        Action<string> onFavorite,
        Action onCollection)
    {
        DrawTabs();
        ImGui.Dummy(new Vector2(0f, 8f));
        if (tab == 1)
            DrawBinds(cards, bindings, onUnbind);
        else if (tab == 2)
            DrawOptions(busy, onRefresh, onDisconnect);
        else
            DrawCards(cards, selectedId, target, selectedName, busy, onRefresh, onSelect, onOpen, onBind, onClear, favorites, seen, onFavorite, onCollection);
    }

    private static void DrawTabs()
    {
        var labels = new[] { "Cards", "Binds", "Options" };
        var width = (ImGui.GetContentRegionAvail().X - 16f) / 3f;
        for (var i = 0; i < labels.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, 8f);
            if (TabButton(labels[i], new Vector2(width, 30f), tab == i))
                tab = i;
        }
    }

    private static void DrawCards(
        IReadOnlyList<Companion.Summary> cards,
        string? selectedId,
        string target,
        string selectedName,
        bool busy,
        Action onRefresh,
        Action<string> onSelect,
        Action<string> onOpen,
        Action onBind,
        Action onClear,
        IReadOnlyCollection<string> favorites,
        IReadOnlyCollection<string> seen,
        Action<string> onFavorite,
        Action onCollection)
    {
        if (GoldButton("Refresh", new Vector2(100f, 30f), primary: false) && !busy)
            onRefresh();
        ImGui.SameLine();
        if (GoldButton(favoritesOnly ? "Favorites" : "All cards", new Vector2(100f, 30f), favoritesOnly))
            favoritesOnly = !favoritesOnly;
        ImGui.SameLine();
        DisabledButton("Collection  W.I.P.", new Vector2(148f, 30f));

        ImGui.Dummy(new Vector2(0f, 8f));
        Caption("DEX");
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##card-filter", "Search cards", ref cardFilter, 64);
        var listHeight = Math.Max(120f, ImGui.GetContentRegionAvail().Y - 148f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Rgb(0x12, 0x0E, 0x16));
        ImGui.BeginChild("##entries", new Vector2(-1f, listHeight), true);
        try
        {
            if (cards.Count == 0)
            {
                ImGui.Dummy(new Vector2(0f, 12f));
                ImGui.TextDisabled("No entries are available.");
            }

            var shown = 0;
            for (var i = 0; i < cards.Count; i++)
            {
                var id = cards[i].Id ?? "";
                var name = cards[i].DisplayName ?? "";
                if (favoritesOnly && !favorites.Contains(id))
                    continue;
                if (cardFilter.Length > 0 && name.IndexOf(cardFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                shown++;
                DrawDexTile(i + 1, cards[i], selectedId == id, favorites.Contains(id), seen.Contains(id), onSelect, onOpen, onFavorite);
            }

            if (cards.Count > 0 && shown == 0)
            {
                ImGui.Dummy(new Vector2(0f, 12f));
                ImGui.TextDisabled("No cards match that search.");
            }
        }
        finally
        {
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }

        ImGui.Dummy(new Vector2(0f, 8f));
        Caption("BIND");
        DrawBindPanel(target, selectedName, onBind, onClear);
    }

    private static void DrawBinds(
        IReadOnlyList<Companion.Summary> cards,
        IReadOnlyList<Binding> bindings,
        Action<string, string> onUnbind)
    {
        if (bindCardId != null && cards.All(card => card.Id != bindCardId))
            bindCardId = null;

        Caption("CARD");
        var preview = "Select a card";
        if (bindCardId != null)
        {
            var chosen = cards.FirstOrDefault(card => card.Id == bindCardId);
            preview = chosen == null || string.IsNullOrWhiteSpace(chosen.DisplayName) ? bindCardId : chosen.DisplayName;
        }

        ImGui.PushStyleColor(ImGuiCol.PopupBg, Screen);
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.BeginCombo("##bind-card", preview))
        {
            try
            {
                for (var i = 0; i < cards.Count; i++)
                {
                    var card = cards[i];
                    var id = card.Id ?? "";
                    if (id.Length == 0)
                        continue;

                    var name = string.IsNullOrWhiteSpace(card.DisplayName) ? "Unknown" : card.DisplayName;
                    if (ImGui.Selectable(name + "##bind-pick-" + id, bindCardId == id))
                        bindCardId = id;
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }

        ImGui.PopStyleColor();
        ImGui.Dummy(new Vector2(0f, 8f));
        Caption("BOUND");

        var shown = bindCardId == null
            ? Array.Empty<Binding>()
            : bindings.Where(entry => entry.CardId == bindCardId).ToArray();

        var listHeight = Math.Max(120f, ImGui.GetContentRegionAvail().Y - 8f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Rgb(0x12, 0x0E, 0x16));
        ImGui.BeginChild("##binds", new Vector2(-1f, listHeight), true);
        try
        {
            if (bindCardId == null)
            {
                ImGui.Dummy(new Vector2(0f, 12f));
                ImGui.TextDisabled("Pick a card to see its bindings.");
            }
            else if (shown.Length == 0)
            {
                ImGui.Dummy(new Vector2(0f, 12f));
                ImGui.TextDisabled("No characters are bound to this card.");
            }

            for (var i = 0; i < shown.Length; i++)
                DrawBindingRow(i, shown[i], onUnbind);
        }
        finally
        {
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }
    }

    private static void DrawOptions(bool busy, Action onRefresh, Action onDisconnect)
    {
        Caption("LINK");
        ImGui.TextWrapped("Refresh pulls the card list again. Disconnect drops the companion token from this computer.");
        ImGui.Dummy(new Vector2(0f, 8f));
        if (GoldButton("Refresh", new Vector2(118f, 30f), primary: false) && !busy)
            onRefresh();
        ImGui.SameLine();
        if (GoldButton("Disconnect", new Vector2(128f, 30f), primary: false))
            onDisconnect();
        ImGui.Dummy(new Vector2(0f, 14f));
        Caption("BINDINGS");
        ImGui.TextWrapped("Character bindings stay on this computer. They are not sent to PetoDex.");
    }

    private static void DrawBindingRow(int index, Binding entry, Action<string, string> onUnbind)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        const float height = 46f;
        draw.AddRectFilled(pos, pos + new Vector2(width, height - 4f), Color(Rgb(0x18, 0x13, 0x1E)), 7f);
        draw.AddText(pos + new Vector2(12f, 6f), Color(Ink), entry.Name);
        draw.AddText(pos + new Vector2(12f, 24f), Color(Mute), entry.World + "  ·  " + entry.CardName);

        ImGui.SetCursorScreenPos(pos + new Vector2(width - 86f, 8f));
        if (GoldButton("##unbind-" + index, "Remove", new Vector2(74f, 26f), primary: false))
            onUnbind(entry.Name, entry.World);

        ImGui.SetCursorScreenPos(pos + new Vector2(0f, height));
        ImGui.Dummy(new Vector2(width, 0f));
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

    private static void DrawDexTile(
        int index,
        Companion.Summary card,
        bool selected,
        bool favorite,
        bool seen,
        Action<string> onSelect,
        Action<string> onOpen,
        Action<string> onFavorite)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        const float height = 78f;
        var id = card.Id ?? "";
        var name = string.IsNullOrWhiteSpace(card.DisplayName) ? "Unknown" : card.DisplayName;
        if (id.Length == 0)
            return;

        ImGui.InvisibleButton("##entry-" + id, new Vector2(width - 36f, height));
        var hovered = ImGui.IsItemHovered();
        if (ImGui.IsItemClicked())
            onSelect(id);
        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            onOpen(id);

        var fill = selected ? Rgb(0x4A, 0x34, 0x28, 0xE6) : hovered ? Rgb(0x2A, 0x20, 0x30) : Rgb(0x18, 0x13, 0x1E);
        draw.AddRectFilled(pos, pos + new Vector2(width, height - 6f), Color(fill), 10f);
        draw.AddRect(pos, pos + new Vector2(width, height - 6f), Color(selected ? Gold : Border), 10f, ImDrawFlags.None, 1.2f);
        draw.AddRectFilled(pos + new Vector2(10f, 12f), pos + new Vector2(54f, 60f), Color(Rgb(0x2A, 0x20, 0x30)), 8f);
        draw.AddText(pos + new Vector2(18f, 26f), Color(GoldDeep), index.ToString("00"));
        draw.AddText(pos + new Vector2(66f, 16f), Color(selected ? Gold : Ink), name);
        draw.AddText(pos + new Vector2(66f, 40f), Color(seen ? GoldDeep : Mute), seen ? "Seen" : "Unseen");

        ImGui.SetCursorScreenPos(pos + new Vector2(width - 32f, 22f));
        if (ImGui.InvisibleButton("##fav-" + id, new Vector2(24f, 24f)))
            onFavorite(id);
        draw.AddText(pos + new Vector2(width - 28f, 24f), Color(favorite ? Gold : Mute), favorite ? "★" : "☆");

        ImGui.SetCursorScreenPos(pos + new Vector2(0f, height));
        ImGui.Dummy(new Vector2(width, 0f));
    }

    private static void DrawEntry(int index, Companion.Summary card, bool selected, Action<string> onSelect, Action<string> onOpen)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        const float height = 34f;
        var id = card.Id ?? "";
        var name = string.IsNullOrWhiteSpace(card.DisplayName) ? "Unknown" : card.DisplayName;
        if (id.Length == 0)
            return;

        ImGui.InvisibleButton("##entry-" + id, new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        if (ImGui.IsItemClicked())
            onSelect(id);
        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            onOpen(id);

        var fill = selected ? Rgb(0x4A, 0x34, 0x28, 0xE6) : hovered ? Rgb(0x2A, 0x20, 0x30) : Rgb(0x18, 0x13, 0x1E);
        draw.AddRectFilled(pos, pos + new Vector2(width, height - 3f), Color(fill), 7f);
        if (selected)
            draw.AddRectFilled(pos, pos + new Vector2(3.5f, height - 3f), Color(Gold), 2f);
        draw.AddText(pos + new Vector2(12f, 8f), Color(selected ? Gold : GoldDeep), index.ToString("00"));
        draw.AddText(pos + new Vector2(46f, 8f), Color(Ink), name);
        if (hovered || selected)
            draw.AddText(pos + new Vector2(width - 52f, 8f), Color(GoldDeep), "Open");
    }

    private static void DrawBindPanel(string target, string selectedName, Action onBind, Action onClear)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        const float height = 92f;
        draw.AddRectFilled(pos, pos + new Vector2(width, height), Color(Rgb(0x1E, 0x16, 0x24)), 10f);
        draw.AddRect(pos, pos + new Vector2(width, height), Color(Rgb(0x8D, 0x73, 0x54, 0x77)), 10f, ImDrawFlags.None, 1f);

        ImGui.SetCursorScreenPos(pos + new Vector2(12f, 8f));
        ImGui.BeginGroup();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width - 24f);
        ImGui.PushStyleColor(ImGuiCol.Text, InkSoft);
        ImGui.TextWrapped(selectedName.Length == 0 ? "Select an entry, then target a player." : "Selected: " + selectedName);
        ImGui.PopStyleColor();
        ImGui.PushStyleColor(ImGuiCol.Text, target.Length == 0 ? Mute : Gold);
        ImGui.TextWrapped(target.Length == 0 ? "No player targeted." : "Target: " + target);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
        if (GoldButton("Bind selected", new Vector2(140f, 28f), primary: true))
            onBind();
        ImGui.SameLine();
        if (GoldButton("Clear target", new Vector2(120f, 28f), primary: false))
            onClear();
        ImGui.EndGroup();
        ImGui.SetCursorScreenPos(pos + new Vector2(0f, height + 4f));
        ImGui.Dummy(new Vector2(width, 0f));
    }

    private static void DisabledButton(string label, Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##disabled-" + label, size);
        draw.AddRectFilled(pos, pos + size, Color(Rgb(0x2A, 0x24, 0x30)), 8f);
        draw.AddRect(pos, pos + size, Color(Rgb(0x5A, 0x4C, 0x58)), 8f, ImDrawFlags.None, 1.2f);
        var textSize = ImGui.CalcTextSize(label);
        draw.AddText(pos + (size - textSize) * 0.5f, Color(Mute), label);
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

    private static void DrawLamp(ImDrawListPtr draw, Vector2 at, bool lit, Vector4 color, string label, CardFonts fonts)
    {
        draw.AddCircleFilled(at, 6.5f, Color(Rgb(0x10, 0x0C, 0x14)), 16);
        draw.AddCircleFilled(at, 4.4f, Color(lit ? color : Rgb(0x3A, 0x2C, 0x38)), 16);
        if (lit)
            draw.AddCircleFilled(at, 8.5f, Color(new Vector4(color.X, color.Y, color.Z, 0.16f)), 16);
        using (fonts.Ui.Push())
            draw.AddText(ImGui.GetFont(), 11f, at + new Vector2(12f, -6f), Color(Mute), label);
    }

    private static void DrawFlourishes(ImDrawListPtr draw, Vector2 origin, Vector2 max)
    {
        var color = Color(GoldDeep);
        const float arm = 22f;
        draw.AddLine(new Vector2(origin.X, origin.Y + arm), origin, color, 1.6f);
        draw.AddLine(origin, new Vector2(origin.X + arm, origin.Y), color, 1.6f);
        draw.AddLine(new Vector2(max.X - arm, origin.Y), new Vector2(max.X, origin.Y), color, 1.6f);
        draw.AddLine(new Vector2(max.X, origin.Y), new Vector2(max.X, origin.Y + arm), color, 1.6f);
        draw.AddLine(new Vector2(origin.X, max.Y - arm), new Vector2(origin.X, max.Y), color, 1.6f);
        draw.AddLine(new Vector2(origin.X, max.Y), new Vector2(origin.X + arm, max.Y), color, 1.6f);
        draw.AddLine(new Vector2(max.X - arm, max.Y), max, color, 1.6f);
        draw.AddLine(max, new Vector2(max.X, max.Y - arm), color, 1.6f);
    }

    private static void DrawMotes(ImDrawListPtr draw, Vector2 origin, Vector2 size, float time)
    {
        draw.PushClipRect(origin, origin + size, true);
        for (var i = 0; i < 9; i++)
        {
            var drift = time * (0.08f + Hash(i, 3) * 0.07f);
            var x = origin.X + size.X * ((Hash(i, 1) + drift * 0.15f) % 1f);
            var y = origin.Y + size.Y * ((Hash(i, 2) + drift) % 1f);
            var pulse = 0.25f + 0.55f * (0.5f + 0.5f * MathF.Sin(time * 1.7f + i));
            DrawSpark(draw, new Vector2(x, y), 2.2f + Hash(i, 4) * 1.6f, 0.18f * pulse);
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
