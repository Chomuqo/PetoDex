using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace PetoDex;

internal static class Deck
{
    public sealed record Card(string Id, string Title, string Body, bool Filled, bool General);

    public static List<Card> Build(JsonElement profile)
    {
        if (profile.TryGetProperty("deck", out var deck) && deck.ValueKind == JsonValueKind.Array)
        {
            var custom = Read(deck);
            if (custom.Count > 0)
                return custom;
        }

        return FromCharacter(profile);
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
            cards.Add(new Card(id, title, body, body.Length > 0, general && cards.Count == 0));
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
                Text(profile, "rarity")), true),
            Slot("likeness", "Likeness", PortraitNote(profile), false),
            Slot("calling", "Calling", Join(
                Text(profile, "nickname"),
                Text(profile, "title"),
                Text(profile, "epithet"),
                Text(profile, "kanji"),
                Text(profile, "meaning")), false),
            Slot("nature", "Nature", Join(
                Label("Race", Text(profile, "race")),
                Label("Age", Text(profile, "age")),
                Label("Temperament", Text(profile, "temper")),
                Label("Personality", Text(profile, "traits"))), false),
            Slot("ground", "Ground", Join(
                Label("Habitat", Text(profile, "habitat")),
                Label("Met", Text(profile, "met")),
                Label("Activity", Text(profile, "activity"))), false),
            Slot("bonds", "Bonds", Join(
                Label("Likes", Text(profile, "likes")),
                Label("Dislikes", Text(profile, "dislikes"))), false),
            Slot("power", "Power", Join(
                Label("Abilities", Text(profile, "powers")),
                Label("Weaknesses", Text(profile, "weakness"))), false),
            Slot("story", "Story", Join(
                Text(profile, "note"),
                Text(profile, "story")), false),
        ];
    }

    private static Card Slot(string id, string title, string body, bool general)
    {
        body = Clip(body, 800);
        return new Card(id, title, body, body.Length > 0, general);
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
