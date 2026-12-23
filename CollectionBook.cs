using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using PetoDex.V1;

namespace PetoDex;

internal static class CollectionBook
{
    private static readonly Vector4 Ink = Rgb(0xF4, 0xEF, 0xE6);
    private static readonly Vector4 Gold = Rgb(0xF2, 0xC8, 0x88);
    private static readonly Vector4 GoldDeep = Rgb(0xC9, 0xA1, 0x5A);
    private static readonly Vector4 Border = Rgb(0x8D, 0x73, 0x54);
    private static readonly Vector4 Leather = Rgb(0x2A, 0x1C, 0x18);
    private static readonly Vector4 LeatherDeep = Rgb(0x16, 0x10, 0x0E);
    private static readonly Vector4 Page = Rgb(0xE7, 0xD7, 0xBE);
    private static readonly Vector4 PageInk = Rgb(0x3A, 0x2A, 0x22);
    private static readonly Vector4 PageMute = Rgb(0x7A, 0x64, 0x52);
    private static readonly Vector4 Pocket = Rgb(0xD8, 0xC4, 0xA6);
    private static readonly Vector4 Empty = Rgb(0xCD, 0xB8, 0x98);

    private static int spread;
    private static string? openDeckId;

    public static void Draw(
        ref bool open,
        CardFonts fonts,
        IReadOnlyList<Companion.Summary> cards,
        Func<string, bool> unlocked,
        CompanionUi.DeckView deck,
        bool busy,
        Action<string> onOpenDeck,
        Action<string> onOpenGeneral,
        Action<string> onFacet)
    {
        ImGui.SetNextWindowSize(new Vector2(760f, 520f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(680f, 460f), new Vector2(980f, 720f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var visible = ImGui.Begin(
            "PetoDex collection",
            ref open,
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoCollapse);
        ImGui.PopStyleVar(2);
        if (!visible)
        {
            ImGui.End();
            return;
        }

        try
        {
            var origin = ImGui.GetWindowPos();
            var size = ImGui.GetWindowSize();
            DrawBook(origin, size);

            using (fonts.Ui.Push())
            {
                ImGui.SetCursorPos(new Vector2(28f, 22f));
                ImGui.BeginChild("##book-page", new Vector2(size.X - 56f, size.Y - 44f), false, ImGuiWindowFlags.NoBackground);
                try
                {
                    DrawSpread(fonts, cards, unlocked, deck, busy, onOpenDeck, onOpenGeneral, onFacet);
                }
                finally
                {
                    ImGui.EndChild();
                }
            }

            DrawClose(origin, size, ref open);
            Drag(origin, size);
        }
        finally
        {
            ImGui.End();
        }
    }

    private static void DrawSpread(
        CardFonts fonts,
        IReadOnlyList<Companion.Summary> cards,
        Func<string, bool> unlocked,
        CompanionUi.DeckView deck,
        bool busy,
        Action<string> onOpenDeck,
        Action<string> onOpenGeneral,
        Action<string> onFacet)
    {
        using (fonts.Name.Push())
            ImGui.TextColored(PageInk, "Card Collection");
        ImGui.TextColored(PageMute, "Empty pockets stay empty until a card is obtained.");

        const int perSpread = 8;
        var spreads = Math.Max(1, (cards.Count + perSpread - 1) / perSpread);
        spread = Math.Clamp(spread, 0, spreads - 1);

        if (openDeckId != null)
        {
            DrawDeckPage(cards, unlocked, deck, busy, onOpenDeck, onOpenGeneral, onFacet);
        }
        else
        {
            var start = spread * perSpread;
            var width = (ImGui.GetContentRegionAvail().X - 28f) * 0.5f;
            ImGui.BeginChild("##left-page", new Vector2(width, ImGui.GetContentRegionAvail().Y - 42f), false, ImGuiWindowFlags.NoBackground);
            try
            {
                DrawPageSlots(cards, unlocked, start, 4, onOpenDeck);
            }
            finally
            {
                ImGui.EndChild();
            }

            ImGui.SameLine(0f, 28f);
            ImGui.BeginChild("##right-page", new Vector2(width, ImGui.GetContentRegionAvail().Y - 42f), false, ImGuiWindowFlags.NoBackground);
            try
            {
                DrawPageSlots(cards, unlocked, start + 4, 4, onOpenDeck);
            }
            finally
            {
                ImGui.EndChild();
            }
        }

        ImGui.SetCursorPosY(ImGui.GetWindowSize().Y - 34f);
        if (GoldButton("Previous", openDeckId == null && spread > 0))
            spread--;
        ImGui.SameLine();
        ImGui.TextColored(PageInk, openDeckId == null ? $"Spread {spread + 1} / {spreads}" : "Deck");
        ImGui.SameLine();
        if (GoldButton("Next", openDeckId == null && spread < spreads - 1))
            spread++;
        if (openDeckId != null)
        {
            ImGui.SameLine();
            if (GoldButton("Back to book", true))
                openDeckId = null;
        }
    }

    private static void DrawPageSlots(
        IReadOnlyList<Companion.Summary> cards,
        Func<string, bool> unlocked,
        int start,
        int count,
        Action<string> onOpenDeck)
    {
        for (var i = 0; i < count; i++)
        {
            var index = start + i;
            if (index >= cards.Count)
            {
                DrawEmptyPocket(index + 1, false);
                continue;
            }

            var id = cards[index].Id ?? "";
            var have = id.Length > 0 && unlocked(id);
            if (!have)
            {
                DrawEmptyPocket(index + 1, true);
                continue;
            }

            var name = string.IsNullOrWhiteSpace(cards[index].DisplayName) ? "Unknown" : cards[index].DisplayName;
            if (DrawFilledPocket(index + 1, name))
            {
                openDeckId = id;
                onOpenDeck(id);
            }
        }
    }

    private static void DrawDeckPage(
        IReadOnlyList<Companion.Summary> cards,
        Func<string, bool> unlocked,
        CompanionUi.DeckView deck,
        bool busy,
        Action<string> onOpenDeck,
        Action<string> onOpenGeneral,
        Action<string> onFacet)
    {
        if (openDeckId == null || !unlocked(openDeckId))
        {
            openDeckId = null;
            return;
        }

        var owner = "Unknown";
        foreach (var card in cards)
        {
            if (card.Id == openDeckId)
            {
                owner = string.IsNullOrWhiteSpace(card.DisplayName) ? "Unknown" : card.DisplayName;
                break;
            }
        }

        ImGui.TextColored(PageInk, owner);
        if (deck.CardId != openDeckId || deck.Loading || deck.Cards.Count == 0)
        {
            ImGui.TextColored(PageMute, busy || deck.Loading ? "Opening this deck…" : "This deck is still closed.");
            if (!deck.Loading && GoldButton("Open deck", true))
                onOpenDeck(openDeckId);
            return;
        }

        var width = (ImGui.GetContentRegionAvail().X - 12f) * 0.5f;
        for (var i = 0; i < deck.Cards.Count; i++)
        {
            if (i % 2 == 1)
                ImGui.SameLine(0f, 12f);
            var card = deck.Cards[i];
            if (DrawDeckCard(card, new Vector2(width, 48f)))
            {
                if (card.General)
                    onOpenGeneral(openDeckId);
                else
                    onFacet(card.Id);
            }
        }
    }

    private static void DrawEmptyPocket(int number, bool waiting)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 72f);
        ImGui.Dummy(size);
        draw.AddRectFilled(pos, pos + size - new Vector2(0f, 8f), Color(Empty), 8f);
        draw.AddRect(pos, pos + size - new Vector2(0f, 8f), Color(Border), 8f, ImDrawFlags.None, 1.2f);
        draw.AddText(pos + new Vector2(12f, 12f), Color(PageMute), number.ToString("00"));
        draw.AddText(pos + new Vector2(12f, 34f), Color(PageMute), waiting ? "Empty" : "");
    }

    private static bool DrawFilledPocket(int number, string name)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 72f);
        var clicked = ImGui.InvisibleButton("##pocket-" + number, size);
        var hovered = ImGui.IsItemHovered();
        draw.AddRectFilled(pos, pos + size - new Vector2(0f, 8f), Color(hovered ? Page : Pocket), 8f);
        draw.AddRect(pos, pos + size - new Vector2(0f, 8f), Color(GoldDeep), 8f, ImDrawFlags.None, 1.4f);
        draw.AddText(pos + new Vector2(12f, 12f), Color(PageMute), number.ToString("00"));
        draw.AddText(pos + new Vector2(12f, 34f), Color(PageInk), name);
        return clicked;
    }

    private static bool DrawDeckCard(Deck.Card card, Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##book-deck-" + card.Id, size);
        var hovered = ImGui.IsItemHovered();
        draw.AddRectFilled(pos, pos + size, Color(hovered ? Page : Pocket), 8f);
        draw.AddRect(pos, pos + size, Color(card.General ? GoldDeep : Border), 8f, ImDrawFlags.None, 1.2f);
        draw.AddText(pos + new Vector2(10f, 8f), Color(PageInk), card.Title);
        draw.AddText(pos + new Vector2(10f, 26f), Color(PageMute), card.General ? "General card" : card.Filled ? "In deck" : "Blank page");
        return clicked;
    }

    private static bool GoldButton(string label, bool enabled)
    {
        if (!enabled)
            ImGui.BeginDisabled();
        var clicked = ImGui.Button(label);
        if (!enabled)
            ImGui.EndDisabled();
        return clicked && enabled;
    }

    private static void DrawBook(Vector2 origin, Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = origin + size;
        draw.AddRectFilled(origin + new Vector2(4f, 8f), max + new Vector2(4f, 8f), Color(new Vector4(0f, 0f, 0f, 0.35f)), 16f);
        draw.AddRectFilled(origin, max, Color(LeatherDeep), 16f);
        draw.AddRectFilled(origin + new Vector2(10f, 10f), max - new Vector2(10f, 10f), Color(Leather), 12f);
        draw.AddRectFilled(origin + new Vector2(22f, 18f), max - new Vector2(22f, 18f), Color(Page), 6f);
        var mid = origin.X + size.X * 0.5f;
        draw.AddRectFilled(new Vector2(mid - 7f, origin.Y + 18f), new Vector2(mid + 7f, max.Y - 18f), Color(Leather));
        draw.AddRect(origin + new Vector2(10f, 10f), max - new Vector2(10f, 10f), Color(GoldDeep), 12f, ImDrawFlags.None, 1.6f);
    }

    private static void DrawClose(Vector2 origin, Vector2 size, ref bool open)
    {
        var draw = ImGui.GetWindowDrawList();
        var at = origin + new Vector2(size.X - 36f, 16f);
        draw.AddText(at, Color(Gold), "×");
        ImGui.SetCursorScreenPos(at - new Vector2(4f, 4f));
        if (ImGui.InvisibleButton("##book-close", new Vector2(22f, 22f)))
            open = false;
    }

    private static void Drag(Vector2 origin, Vector2 size)
    {
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##book-drag", new Vector2(size.X - 48f, 28f));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private static Vector4 Rgb(int r, int g, int b, int a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);
}
