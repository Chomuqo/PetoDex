using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace PetoDex;

internal static class Deck
{
    public sealed record Card(
        string Id,
        string Title,
        string Body,
        bool Filled,
        bool General,
        DeckCard.Rarity Rarity = DeckCard.Rarity.Common,
        int Level = 1,
        int Attack = 0,
        int Defense = 0,
        string TypeLine = "",
        string Art = "",
        bool Spell = false,
        bool Trap = false,
        bool Fusion = false,
        bool Land = false,
        bool Magic = false,
        string Cost = "",
        bool Creature = false);

    public static List<Card> Build(JsonElement profile)
    {
        var assigned = DeckBook.For(profile);
        if (assigned != null)
            return Sort(assigned);

        if (profile.TryGetProperty("deck", out var deck) && deck.ValueKind == JsonValueKind.Array)
        {
            var custom = Read(deck);
            if (custom.Count > 0)
                return Sort(custom);
        }

        return Sort(FromCharacter(profile));
    }

    private static List<Card> Sort(List<Card> cards)
    {
        var ordered = new List<Card>(cards.Count);
        foreach (var card in cards)
        {
            var rank = Rank(card);
            var index = ordered.Count;
            while (index > 0 && Rank(ordered[index - 1]) > rank)
                index--;
            ordered.Insert(index, card);
        }

        return ordered;
    }

    private static int Rank(Card card)
    {
        if (card.General)
            return 0;
        if (card.Land)
            return 5;
        if (card.Fusion)
            return 2;
        if (card.Spell)
            return 3;
        if (card.Trap)
            return 4;
        return 1;
    }

    private static List<Card> Read(JsonElement deck)
    {
        var cards = new List<Card>();
        foreach (var item in deck.EnumerateArray())
        {
            if (cards.Count >= 16)
                break;
            if (item.ValueKind != JsonValueKind.Object)
                continue;

            var id = Clip(Text(item, "id"), 40);
            var title = Clip(Text(item, "title"), 40);
            var body = Clip(Text(item, "text"), 800);
            if (title.Length == 0)
                continue;
            if (id.Length == 0)
                id = "deck-" + cards.Count;

            var general = cards.Count == 0 || string.Equals(id, "general", StringComparison.OrdinalIgnoreCase);
            cards.Add(new Card(
                id,
                title,
                body,
                body.Length > 0,
                general && cards.Count == 0,
                ReadRarity(Text(item, "rarity")),
                ReadNumber(item, "level", 4),
                ReadNumber(item, "attack", 1000),
                ReadNumber(item, "defense", 1000),
                Clip(Text(item, "type"), 40)));
        }

        return cards;
    }

    private static List<Card> FromCharacter(JsonElement profile)
    {
        var name = FaceName(profile);
        return
        [
            Slot("general", "General", Join(
                name,
                Text(profile, "kind"),
                Text(profile, "title"),
                Text(profile, "rarity")), true, DeckCard.Rarity.Common, 1, 0, 0, ""),
            Slot("likeness", "Likeness", PortraitNote(profile), false, DeckCard.Rarity.Rare, 4, 1400, 1200, "Likeness"),
            Slot("calling", "Calling", Join(
                Text(profile, "nickname"),
                Text(profile, "title"),
                Text(profile, "epithet"),
                Text(profile, "kanji"),
                Text(profile, "meaning")), false, DeckCard.Rarity.Common, 3, 1100, 900, "Calling"),
            Slot("nature", "Nature", Join(
                Label("Race", Text(profile, "race")),
                Label("Age", Text(profile, "age")),
                Label("Temperament", Text(profile, "temper")),
                Label("Personality", Text(profile, "traits"))), false, DeckCard.Rarity.Common, 3, 1000, 1300, "Nature"),
            Slot("ground", "Ground", Join(
                Label("Habitat", Text(profile, "habitat")),
                Label("Met", Text(profile, "met")),
                Label("Activity", Text(profile, "activity"))), false, DeckCard.Rarity.Common, 2, 800, 1500, "Ground"),
            Slot("bonds", "Bonds", Join(
                Label("Likes", Text(profile, "likes")),
                Label("Dislikes", Text(profile, "dislikes"))), false, DeckCard.Rarity.Rare, 5, 1600, 1400, "Bonds"),
            Slot("power", "Power", Join(
                Label("Abilities", Text(profile, "powers")),
                Label("Weaknesses", Text(profile, "weakness"))), false, DeckCard.Rarity.Ultra, 7, 2400, 1800, "Power"),
            Slot("story", "Story", Join(
                Text(profile, "note"),
                Text(profile, "story")), false, DeckCard.Rarity.Rare, 6, 1800, 1600, "Story"),
        ];
    }

    private static Card Slot(string id, string title, string body, bool general, DeckCard.Rarity rarity, int level, int attack, int defense, string typeLine)
    {
        body = Clip(body, 800);
        return new Card(id, title, body, body.Length > 0, general, rarity, level, attack, defense, typeLine);
    }

    private static DeckCard.Rarity ReadRarity(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "rare" => DeckCard.Rarity.Rare,
            "ultra" or "mythic" => DeckCard.Rarity.Ultra,
            _ => DeckCard.Rarity.Common,
        };
    }

    private static int ReadNumber(JsonElement item, string field, int fallback)
    {
        if (!item.TryGetProperty(field, out var value))
            return fallback;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return Math.Clamp(number, 0, 9999);
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number))
            return Math.Clamp(number, 0, 9999);
        return fallback;
    }

    private static string PortraitNote(JsonElement profile)
    {
        return profile.TryGetProperty("portrait", out var portrait) && portrait.ValueKind == JsonValueKind.String && portrait.GetString()?.Length > 0
            ? "Portrait recorded."
            : "";
    }

    private static string FaceName(JsonElement profile)
    {
        foreach (var field in new[] { "petName", "name", "displayName", "nickname", "realName" })
        {
            var value = Text(profile, field);
            if (value.Length > 0)
                return value;
        }

        return "";
    }

    private static string Label(string label, string value)
    {
        return value.Length == 0 ? "" : label + ": " + value;
    }

    private static string Join(params string[] parts)
    {
        var text = new StringBuilder();
        foreach (var part in parts)
        {
            var clean = part.Trim();
            if (clean.Length == 0)
                continue;
            if (text.Length > 0)
                text.Append('\n');
            text.Append(clean);
        }

        return text.ToString();
    }

    private static string Text(JsonElement card, string field)
    {
        return card.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? ""
            : "";
    }

    private static string Clip(string value, int max)
    {
        value = value.Trim();
        return value.Length <= max ? value : value[..max];
    }
}
