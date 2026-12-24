using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace PetoDex;

internal static class DeckBook
{
    private sealed record Assignment(string Match, Func<JsonElement, List<Deck.Card>> Build);

    private static readonly Assignment[] Assignments =
    [
        new("cecilia", Cecilia),
        new("shia", Shia),
    ];

    public static List<Deck.Card>? For(JsonElement profile)
    {
        foreach (var assignment in Assignments)
        {
            if (Named(profile, assignment.Match))
                return assignment.Build(profile);
        }

        return null;
    }

    public static string? KeyFor(JsonElement profile)
    {
        foreach (var assignment in Assignments)
        {
            if (Named(profile, assignment.Match))
                return assignment.Match;
        }

        return null;
    }

    private static bool Named(JsonElement profile, string match)
    {
        foreach (var field in new[] { "displayName", "name", "petName", "nickname" })
        {
            var value = Text(profile, field);
            if (value.Contains(match, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static List<Deck.Card> Cecilia(JsonElement profile)
    {
        var name = FaceName(profile);
        if (name.Length == 0)
            name = "Cecilia";

        return
        [
            Card("general", name, Join(
                name,
                Text(profile, "kind"),
                Text(profile, "title"),
                Text(profile, "rarity")), true, DeckCard.Rarity.Common, 1, 0, 0, "General"),
            Card(
                "mistress-privilege",
                "Mistress Privilege",
                "Continuous Effect: This card is always treated as a correct play, even when it was wrong. Negate any effect that would correct it. If an ally tries to help, you may snap at them, then quietly use the help anyway.",
                false,
                DeckCard.Rarity.Ultra,
                8,
                2600,
                2200,
                "Privilege",
                "cecilia-privilege"),
            Card(
                "hurty-fangy",
                "Hurty Fangy",
                "Pay 800 LP; inflict 1600 damage to your opponent. If this card's controller has a toothache, her tolerance becomes 0: pay 400 LP instead and inflict 2400 damage.",
                false,
                DeckCard.Rarity.Rare,
                1,
                0,
                0,
                "Spell Card",
                "cecilia-hurty-fangy",
                true),
            Card(
                "finger-snap",
                "Snap",
                "Take control of every card your opponent controls that belongs to a PetoDex pet deck. Cards from any other deck are unaffected.",
                false,
                DeckCard.Rarity.Ultra,
                1,
                0,
                0,
                "Spell Card",
                "cecilia-finger-snap",
                true),
            Card(
                "mistress-time",
                "Mistress time",
                "Continuous Trap: While this card is face-up on the field, your opponent cannot interact with you, except with Spell Cards.",
                false,
                DeckCard.Rarity.Ultra,
                1,
                0,
                0,
                "Trap Card",
                "cecilia-mistress-time",
                false,
                true),
            Card(
                "behave",
                "Behave",
                "Remove all negative effects and statuses from cards you control.",
                false,
                DeckCard.Rarity.Rare,
                1,
                0,
                0,
                "Spell Card",
                "cecilia-behave",
                true),
            Card(
                "the-heart",
                "The Heart",
                "Each other pet card you control gains 300 ATK and DEF. Once per duel: return all destroyed pet cards you control to the field with 100 DEF.",
                false,
                DeckCard.Rarity.Ultra,
                8,
                1800,
                2800,
                "Household",
                "cecilia-the-heart"),
            Card(
                "nuris-furry",
                "Nuri's Furry",
                "You were warned. You should have left my pets alone.\nMama Bear Protocol: When a pet you control is threatened or attacked, clear all negative effects from your pets. Your pets take no damage or hostile effects this turn. This card becomes FURIOUS for 3 turns. While FURIOUS, each hostile action against your pets deals 400 damage, plus 200 for each pet under threat.\nYou Touched My Pets: This card cannot be forced to retreat, silenced, or controlled until FURIOUS ends.\nNuri is a very loving person. This is not a contradiction.",
                false,
                DeckCard.Rarity.Ultra,
                8,
                2800,
                2200,
                "Fusion / Berserk",
                "cecilia-nuris-furry",
                false,
                false,
                true),
        ];
    }

    private static List<Deck.Card> Shia(JsonElement profile)
    {
        var name = FaceName(profile);
        if (name.Length == 0)
            name = "Shia";

        return
        [
            Card("general", name, Join(
                name,
                Text(profile, "kind"),
                Text(profile, "title"),
                Text(profile, "rarity")), true, DeckCard.Rarity.Common, 1, 0, 0, "General"),
            Card(
                "i-told-you-so",
                "I Told you so",
                "Quick-Play: When your opponent activates a monster effect, you can reveal this card and negate that effect if you control a Shia monster. If the effect is negated, draw 1 card.\n\"We discussed this. At length.\"",
                false,
                DeckCard.Rarity.Rare,
                1,
                0,
                0,
                "Quick-Play Spell",
                "shia-i-told-you-so",
                true),
            Card(
                "benevolent-micromanagement",
                "The Fixer",
                "Once per turn, target 1 Shia monster you control. It gains 500 ATK and DEF. If it would be destroyed or have its effects negated, you can send this card to the GY instead.\n\"Please stop making me fix everything.\"",
                false,
                DeckCard.Rarity.Rare,
                1,
                0,
                0,
                "Continuous Spell",
                "shia-benevolent-micromanagement",
                true),
            Card(
                "contingency-plan",
                "Contingency Plan",
                "Special Summon 1 Shia monster from your GY. If you control a Fusion monster, you can also add 1 Shia Trap from your GY to your hand. You can only activate 1 Contingency Plan per turn.\n\"There was a backup plan for the backup plan.\"",
                false,
                DeckCard.Rarity.Common,
                1,
                0,
                0,
                "Normal Spell",
                "shia-contingency-plan",
                true),
            Card(
                "blonde",
                "Blonde",
                "Once per turn, when your opponent activates a card or effect that targets a Petcord card you control, you can negate that effect. If this card successfully negates an effect, you can add 1 Shia Spell or Trap from your GY to your hand.\n\"I don't need recognition. I need results.\"",
                false,
                DeckCard.Rarity.Ultra,
                4,
                1900,
                1600,
                "Spellcaster / Effect",
                "shia-blonde"),
            Card(
                "trashy-pet",
                "Trashy Pet",
                "When this card is destroyed by battle or card effect, you can Special Summon it from your GY during your next Standby Phase. While this card is on the field, you can reduce the ATK of one opponent's monster by 300 once per turn. If you control another Shia monster, Trashy Pet cannot be destroyed by battle.\n\"Nobody knows why she's here. Nobody has the heart to kick her out.\"",
                false,
                DeckCard.Rarity.Common,
                2,
                300,
                200,
                "Beast / Effect",
                "shia-trashy-pet"),
            Card(
                "the-shank",
                "The Shank!",
                "When your opponent Normal or Special Summons a monster: Destroy that monster. If you control a Shia monster when this card is flipped face-up, that monster gains 300 ATK.\n\"No.\"",
                false,
                DeckCard.Rarity.Rare,
                1,
                0,
                0,
                "Normal Trap",
                "shia-the-shank",
                false,
                true),
            Card(
                "shia-unleashed",
                "Shia, Unleashed",
                "Fusion Materials: \"Blonde\" + \"Trashy Pet\". Once per turn, you can activate 1 Shia Spell or Trap from your GY, ignoring its activation conditions. When your opponent Summons a monster, you can reduce its ATK by 500. If a Shia card you control would be destroyed, you can send 1 card from your hand to the GY instead. If this card destroys an opponent's monster by battle, you can Special Summon \"Trashy Pet\" from your GY. If \"Blonde\" was used as Fusion Material, this card cannot be targeted by your opponent's card effects.\n\"One part meticulous planning. One part absolute nonsense. Somehow, it works.\"",
                false,
                DeckCard.Rarity.Ultra,
                8,
                2800,
                2500,
                "Fusion / Spellcaster",
                "shia-unleashed",
                false,
                false,
                true),
        ];
    }

    private static Deck.Card Card(string id, string title, string body, bool general, DeckCard.Rarity rarity, int level, int attack, int defense, string typeLine, string art = "", bool spell = false, bool trap = false, bool fusion = false)
    {
        body = Clip(body, 800);
        return new Deck.Card(id, title, body, body.Length > 0, general, rarity, level, attack, defense, typeLine, art, spell, trap, fusion);
    }

    private static string FaceName(JsonElement profile)
    {
        foreach (var field in new[] { "displayName", "name", "petName", "nickname", "realName" })
        {
            var value = Text(profile, field);
            if (value.Length > 0)
                return value;
        }

        return "";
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
