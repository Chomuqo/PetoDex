using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using PetoDex.V2;

namespace PetoDex;

internal static class CollectionBook
{
    private static readonly Vector4 Gold = Rgb(0xF2, 0xC8, 0x88);
    private static readonly Vector4 GoldDeep = Rgb(0xC9, 0xA1, 0x5A);
    private static readonly Vector4 Border = Rgb(0x8D, 0x73, 0x54);
    private static readonly Vector4 Chassis = Rgb(0x12, 0x0E, 0x17);
    private static readonly Vector4 Plum = Rgb(0x30, 0x24, 0x38);
    private static readonly Vector4 PlumDeep = Rgb(0x1B, 0x16, 0x22);
    private static readonly Vector4 Ink = Rgb(0xF4, 0xEF, 0xE6);
    private static readonly Vector4 Mute = Rgb(0xBE, 0xAA, 0xBA);
    private static readonly Vector4 Pocket = Rgb(0x18, 0x13, 0x1E);
    private static float PreviewScale => 0.42f * CardFace.UiScale;

    private static string? openDeckId;
    private static bool wasOpen;

    public static void Draw(
        ref bool open,
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        IReadOnlyList<CompanionV2.Summary> cards,
        IReadOnlyList<Plugin.GalleryFace> faces,
        CompanionUi.DeckView deck,
        JsonElement? profile,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        bool busy,
        Action<string> onOpenDeck,
        Action<string> onOpenGeneral,
        Action<string> onFacet)
    {
        if (open && !wasOpen)
            openDeckId = null;
        wasOpen = open;

        var scale = CardFace.ScreenScale;
        ImGui.SetNextWindowSize(new Vector2(820f, 640f) * scale, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(700f, 500f) * scale, new Vector2(1100f, 860f) * scale);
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
            ImGui.SetWindowFontScale(CardFace.ScreenFontBoost);
            if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
                CardFace.ApplyWheelZoom();

            using (fonts.Ui.Push())
            {
                ImGui.SetCursorPos(new Vector2(28f, 40f) * scale);
                ImGui.BeginChild("##book-page", new Vector2(size.X - 56f * scale, size.Y - 62f * scale), false, ImGuiWindowFlags.NoBackground);
                try
                {
                    DrawSpread(fonts, seal, cards, faces, deck, profile, portrait, portraitWidth, portraitHeight, busy, onOpenDeck, onOpenGeneral, onFacet);
                }
                finally
                {
                    ImGui.EndChild();
                }
            }

            Drag(origin, size);
            DrawClose(origin, size, ref open);
        }
        finally
        {
            ImGui.End();
        }
    }

    private static void DrawSpread(
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        IReadOnlyList<CompanionV2.Summary> cards,
        IReadOnlyList<Plugin.GalleryFace> faces,
        CompanionUi.DeckView deck,
        JsonElement? profile,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        bool busy,
        Action<string> onOpenDeck,
        Action<string> onOpenGeneral,
        Action<string> onFacet)
    {
        if (openDeckId != null)
        {
            DrawDeckPage(fonts, seal, cards, faces, deck, profile, portrait, portraitWidth, portraitHeight, busy, onOpenDeck, onOpenGeneral, onFacet);
            ImGui.SetCursorPosY(ImGui.GetWindowSize().Y - 34f * CardFace.UiScale);
            if (GoldButton("Back to gallery", true))
                openDeckId = null;
            return;
        }

        using (fonts.Name.Push())
            ImGui.TextColored(Gold, "Card Collection");

        ImGui.TextColored(Mute, "Every main card. Open one to see that character's deck.");
        ImGui.BeginChild("##gallery", new Vector2(-1f, ImGui.GetContentRegionAvail().Y - 8f), false, ImGuiWindowFlags.NoBackground);
        try
        {
            var tileWidth = CardFace.Width * PreviewScale;
            var tileHeight = CardFace.Height * PreviewScale;
            var gap = 12f * CardFace.ScreenScale;
            var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (tileWidth + gap)));
            var general = DeckBook.General()[0];
            if (DrawDeckPreview(fonts, seal, default, general, "General", null, 0, 0, new Vector2(tileWidth, tileHeight)))
            {
                openDeckId = DeckBook.GeneralId;
                onOpenDeck(DeckBook.GeneralId);
            }

            if (cards.Count == 0)
            {
                ImGui.TextColored(Mute, "No main cards are available.");
                return;
            }

            for (var i = 0; i < cards.Count; i++)
            {
                if ((i + 1) % columns != 0)
                    ImGui.SameLine(0f, gap);

                var id = cards[i].Id ?? "";
                var name = string.IsNullOrWhiteSpace(cards[i].DisplayName) ? "Unknown" : cards[i].DisplayName;
                var face = FindFace(faces, id);

                if (id.Length > 0 && DrawGalleryCard(fonts, seal, face, id, name, new Vector2(tileWidth, tileHeight)))
                {
                    openDeckId = id;
                    onOpenDeck(id);
                }
            }
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private static void DrawDeckPage(
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        IReadOnlyList<CompanionV2.Summary> cards,
        IReadOnlyList<Plugin.GalleryFace> faces,
        CompanionUi.DeckView deck,
        JsonElement? profile,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        bool busy,
        Action<string> onOpenDeck,
        Action<string> onOpenGeneral,
        Action<string> onFacet)
    {
        if (openDeckId == null)
            return;

        var generalDeck = openDeckId == DeckBook.GeneralId;
        var owner = generalDeck ? "General" : "Unknown";
        foreach (var card in cards)
        {
            if (card.Id == openDeckId)
            {
                owner = string.IsNullOrWhiteSpace(card.DisplayName) ? "Unknown" : card.DisplayName;
                break;
            }
        }

        var face = FindFace(faces, openDeckId);
        var cardJson = profile ?? face?.Card;
        var art = portrait ?? face?.Texture;
        var artWidth = portrait != null ? portraitWidth : face?.Width ?? 0;
        var artHeight = portrait != null ? portraitHeight : face?.Height ?? 0;

        using (fonts.Name.Push())
            ImGui.TextColored(Gold, owner);
        ImGui.TextColored(Mute, generalDeck ? "Lands that belong to no character. Open a card to view it." : "This character's deck. Open a card to view it.");

        if (deck.CardId != openDeckId || deck.Loading || deck.Cards.Count == 0 || (!generalDeck && cardJson == null))
        {
            ImGui.TextColored(Mute, busy || deck.Loading ? "Opening this deck…" : "This deck is still closed.");
            if (!deck.Loading && GoldButton("Open deck", true))
                onOpenDeck(openDeckId);
            return;
        }

        ImGui.BeginChild("##deck", new Vector2(-1f, ImGui.GetContentRegionAvail().Y - 40f * CardFace.UiScale), false, ImGuiWindowFlags.NoBackground);
        try
        {
            var tileWidth = CardFace.Width * PreviewScale;
            var tileHeight = CardFace.Height * PreviewScale;
            var gap = 12f * CardFace.ScreenScale;
            var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (tileWidth + gap)));
            for (var i = 0; i < deck.Cards.Count; i++)
            {
                if (i % columns != 0)
                    ImGui.SameLine(0f, gap);

                var card = deck.Cards[i];
                if (!DrawDeckPreview(fonts, seal, cardJson ?? default, card, owner, art, artWidth, artHeight, new Vector2(tileWidth, tileHeight)))
                    continue;

                if (card.General)
                    onOpenGeneral(openDeckId);
                else
                    onFacet(card.Id);
            }
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private static Plugin.GalleryFace? FindFace(IReadOnlyList<Plugin.GalleryFace> faces, string id)
    {
        foreach (var item in faces)
        {
            if (item.Id == id)
                return item;
        }

        return null;
    }

    private static bool DrawGalleryCard(
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        Plugin.GalleryFace? face,
        string id,
        string name,
        Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##gallery-" + id, size);
        var hovered = ImGui.IsItemHovered();
        if (face != null)
        {
            CardFace.DrawFront(
                draw,
                pos,
                PreviewScale,
                PreviewScale,
                Vector2.Zero,
                face.Card,
                face.Texture,
                face.Width,
                face.Height,
                seal,
                fonts);
        }
        else
        {
            draw.AddRectFilled(pos, pos + size, Color(Pocket), 10f);
            draw.AddRect(pos, pos + size, Color(Border), 10f, ImDrawFlags.None, 1.3f);
            var label = name.Length > 16 ? name[..15] + "…" : name;
            draw.AddText(pos + new Vector2(10f, size.Y * 0.5f - 8f), Color(Mute), label);
        }

        if (hovered)
            draw.AddRect(pos, pos + size, Color(Gold), 10f, ImDrawFlags.None, 2f);
        return clicked;
    }

    private static bool DrawDeckPreview(
        CardFonts fonts,
        IDalamudTextureWrap? seal,
        JsonElement profile,
        Deck.Card card,
        string owner,
        IDalamudTextureWrap? portrait,
        int portraitWidth,
        int portraitHeight,
        Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##book-deck-" + card.Id, size);
        var hovered = ImGui.IsItemHovered();
        if (card.General)
        {
            CardFace.DrawFront(
                draw,
                pos,
                PreviewScale,
                PreviewScale,
                Vector2.Zero,
                profile,
                portrait,
                portraitWidth,
                portraitHeight,
                seal,
                fonts);
        }
        else
        {
            var art = portrait;
            var artWidth = portraitWidth;
            var artHeight = portraitHeight;
            if (DeckArt.TryGet(card.Art, out var custom, out var customWidth, out var customHeight))
            {
                art = custom;
                artWidth = customWidth;
                artHeight = customHeight;
            }

            DeckCard.DrawFront(
                draw,
                pos,
                PreviewScale,
                DeckCard.FromDeck(card, owner),
                art,
                artWidth,
                artHeight,
                fonts);
        }

        if (hovered)
            draw.AddRect(pos, pos + size, Color(Gold), 10f, ImDrawFlags.None, 2f);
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
        draw.AddRectFilled(origin, max, Color(Chassis), 16f);
        draw.AddRectFilledMultiColor(
            origin + new Vector2(8f, 8f),
            max - new Vector2(8f, 8f),
            Color(Plum),
            Color(Rgb(0x2A, 0x1E, 0x32)),
            Color(PlumDeep),
            Color(Rgb(0x14, 0x10, 0x1A)));
        draw.AddRect(origin, max, Color(Border), 16f, ImDrawFlags.None, 2.2f);
        draw.AddRect(origin + new Vector2(8f, 8f), max - new Vector2(8f, 8f), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 12f, ImDrawFlags.None, 1.1f);
    }

    private static void DrawClose(Vector2 origin, Vector2 size, ref bool open)
    {
        var draw = ImGui.GetWindowDrawList();
        var scale = CardFace.ScreenScale;
        var at = origin + new Vector2(size.X - 24f * scale, 20f * scale);
        var hit = new Vector2(14f, 14f) * scale;
        var hovered = ImGui.IsMouseHoveringRect(at - hit, at + hit);
        CardFace.DrawCloseMark(draw, at, 10f * scale, Color(hovered ? Ink : Gold));
        ImGui.SetCursorScreenPos(at - hit);
        if (ImGui.InvisibleButton("##book-close", hit * 2f))
            open = false;
    }

    private static void Drag(Vector2 origin, Vector2 size)
    {
        var scale = CardFace.ScreenScale;
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##book-drag", new Vector2(size.X - 48f * scale, 36f * scale));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private static Vector4 Rgb(int r, int g, int b, int a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);
}
