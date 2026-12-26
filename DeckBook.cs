using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace PetoDex;

internal static class DeckBook
{
    public const string GeneralId = "general";

    public static List<Deck.Card> General()
    {
        return
        [
            Land("sanctuary", "Sanctuary", "Devotion", "land-sanctuary", "Rules, documentation, and a clean place to stand."),
            Land("crossroads", "Crossroads", "Independence", "land-crossroads", "Cool blues, and a road that does not forgive hesitation."),
            Land("bonfire", "Bonfire", "Impulse", "land-bonfire", "Heat, ambition, and the next inch."),
            Land("homestead", "Homestead", "Kinship", "land-homestead"),
            Land("estate", "Estate", "Authority", "land-estate"),
        ];
    }

    private static Deck.Card Land(string id, string title, string color, string art, string flavor = "")
    {
        var body = "Tap: Add one " + color + " essence to your essence pool.";
        if (flavor.Length > 0)
            body += "\n\"" + flavor + "\"";
        return Card(id, title, body, false, DeckCard.Rarity.Common, 1, 0, 0, "Land — " + color, art, land: true);
    }

    private static Deck.Card Magic(string id, string title, string body, DeckCard.Rarity rarity, string cost, bool creature, int power, int toughness, string typeLine, string art, bool spell = false)
    {
        var level = 0;
        foreach (var mark in cost)
        {
            if (char.IsLetter(mark))
                level++;
            else if (char.IsDigit(mark))
                level += mark - '0';
        }

        return Card(id, title, body, false, rarity, Math.Clamp(level, 1, 8), power, toughness, typeLine, art, spell, magic: true, cost: cost, creature: creature);
    }

    private sealed record Assignment(string Key, string Match, Func<JsonElement, List<Deck.Card>> Build);

    private static readonly Assignment[] Assignments =
    [
        new("cecilia", "cecilia", Cecilia),
        new("shia", "shia", Shia),
        new("kiku", "kiku", Kiku),
        new("kina", "nkimi", Kina),
        new("kina", "lilirah", Kina),
        new("kina", "mhakaracca", Kina),
        new("vix", "vixen", Vix),
        new("vix", "mrinali", Vix),
        new("vix", "vix", Vix),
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
                return assignment.Key;
        }

        return null;
    }

    private static bool Named(JsonElement profile, string match)
    {
        foreach (var field in new[] { "displayName", "name", "petName", "nickname", "realName" })
        {
            var value = Fold(Text(profile, field));
            if (value.Contains(match, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string Fold(string value)
    {
        return value.Replace("'", "", StringComparison.Ordinal)
            .Replace("’", "", StringComparison.Ordinal)
            .Replace("`", "", StringComparison.Ordinal)
            .ToLowerInvariant();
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
            Land("estate", "Estate", "Authority", "land-estate"),
            Land("homestead", "Homestead", "Kinship", "land-homestead"),
            Magic("loyal-pet", "Loyal Pet", "No abilities.", DeckCard.Rarity.Common, "{K}", true, 1, 2, "Summon Pet Beast", "cecilia-loyal-pet"),
            Magic("spoiled-pet", "Spoiled Pet", "Whenever Spoiled Pet deals combat damage to an opponent, you gain 1 life.", DeckCard.Rarity.Common, "{1K}", true, 2, 2, "Summon Pet Beast", "cecilia-spoiled-pet"),
            Magic("grouchy-pet", "Grouchy Pet", "When Grouchy Pet attacks, it gets +1/+0 until end of turn.", DeckCard.Rarity.Common, "{1A}", true, 2, 1, "Summon Pet Beast", "cecilia-grouchy-pet"),
            Magic("mistress-privilege", "Mistress Privilege", "Mistress Privilege can't be countered.", DeckCard.Rarity.Ultra, "{2A}", true, 3, 3, "Summon Human Noble", "cecilia-privilege"),
            Magic("the-heart", "The Heart", "Other Pet Summons you control get +1/+1. Once during the game: return all Pet Summon cards from your graveyard to your hand.\n\"The household remembers every name.\"", DeckCard.Rarity.Ultra, "{2K}", true, 1, 3, "Summon Spirit", "cecilia-the-heart"),
            Magic("nuris-furry", "Nuri's Furry", "Whenever a Pet you control is dealt damage, Nuri's Furry gets +2/+2 until end of turn.", DeckCard.Rarity.Ultra, "{2AK}", true, 4, 4, "Summon Human Berserker", "cecilia-nuris-furry"),
            Magic("hurty-fangy", "Hurty Fangy", "Hurty Fangy deals 3 damage to target opponent. You may pay 2 life. If you do, it deals 4 damage instead.", DeckCard.Rarity.Rare, "{A}", false, 0, 0, "Sorcery", "cecilia-hurty-fangy", spell: true),
            Magic("finger-snap", "Snap", "Gain control of target Pet Summon an opponent controls.\n\"Those belong on my side of the leash.\"", DeckCard.Rarity.Ultra, "{1A}", false, 0, 0, "Sorcery", "cecilia-finger-snap", spell: true),
            Magic("mistress-time", "Mistress time", "Summons your opponents control can't attack.\n\"You may speak when spoken to. You weren't.\"", DeckCard.Rarity.Ultra, "{1A}", false, 0, 0, "Enchantment", "cecilia-mistress-time", spell: true),
            Magic("behave", "Behave", "Pets you control gain protection this turn: prevent all damage that would be dealt to them and they can't be the target of spells.", DeckCard.Rarity.Rare, "{K}", false, 0, 0, "Instant", "cecilia-behave", spell: true),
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
            Land("sanctuary", "Sanctuary", "Devotion", "land-sanctuary", "Rules, documentation, and a clean place to stand."),
            Land("crossroads", "Crossroads", "Independence", "land-crossroads", "Cool blues, and a road that does not forgive hesitation."),
            Magic("trashy-pet", "Trashy Pet", "Nobody put her on the roster. She showed up anyway. When Trashy Pet is put into the graveyard, return her to play at the beginning of your next upkeep.\n\"Nobody knows why she's here. Nobody has the heart to kick her out.\"", DeckCard.Rarity.Common, "{D}", true, 1, 2, "Summon Pet Beast", "shia-trashy-pet"),
            Magic("blonde", "Blonde", "Once each turn, when an opponent casts a spell that targets a permanent you control, you may counter that spell. Treat this as an interrupt. Blonde already filed the objection.\n\"I don't need recognition. I need results.\"", DeckCard.Rarity.Ultra, "{1D}", true, 3, 3, "Summon Pet Human Advisor", "shia-blonde"),
            Magic("shia-unleashed", "Shia, Unleashed", "You may cast Shia, Unleashed by sacrificing a Summon named Blonde and a Summon named Trashy Pet. When she comes into play, you may cast an instant or sorcery card from your graveyard without paying its essence cost. The paperwork was perfect. The outcome was not.\n\"One part meticulous planning. One part absolute nonsense. Somehow, it works.\"", DeckCard.Rarity.Ultra, "{DI}", true, 5, 5, "Summon Pet Human Spellcaster", "shia-unleashed"),
            Magic("benevolent-micromanagement", "The Fixer", "Someone has to keep this mess standing. Summons you control get +1/+1.\n\"Please stop making me fix everything.\"", DeckCard.Rarity.Rare, "{D}", false, 0, 0, "Enchantment", "shia-benevolent-micromanagement", spell: true),
            Magic("i-told-you-so", "I Told you so", "You already covered this. If you control a Summon named Blonde, Trashy Pet, or Shia, Unleashed, counter target spell. If that spell is countered this way, draw a card.\n\"We discussed this. At length.\"", DeckCard.Rarity.Rare, "{1I}", false, 0, 0, "Interrupt", "shia-i-told-you-so", spell: true),
            Magic("contingency-plan", "Contingency Plan", "The first plan is already in the graveyard. Fetch it. Return target Summon card from your graveyard to your hand. If you control Shia, Unleashed, you may also return target instant or sorcery card from your graveyard to your hand.\n\"There was a backup plan for the backup plan.\"", DeckCard.Rarity.Common, "{1I}", false, 0, 0, "Sorcery", "shia-contingency-plan", spell: true),
            Magic("the-shank", "The Shank!", "They just arrived. That was the mistake. Destroy target Summon that came into play this turn.\n\"No.\"", DeckCard.Rarity.Rare, "{1I}", false, 0, 0, "Instant", "shia-the-shank", spell: true),
        ];
    }

    private static List<Deck.Card> Kiku(JsonElement profile)
    {
        var name = FaceName(profile);
        if (name.Length == 0)
            name = "Kiku";

        return
        [
            Card("general", name, Join(
                name,
                Text(profile, "kind"),
                Text(profile, "title"),
                Text(profile, "rarity")), true, DeckCard.Rarity.Common, 1, 0, 0, "General"),
            Land("bonfire", "Bonfire", "Impulse", "land-bonfire", "Heat, ambition, and the next inch."),
            Land("sanctuary", "Sanctuary", "Devotion", "land-sanctuary", "Rules, documentation, and a clean place to stand."),
            Magic("kiku", "Kiku", "Kiku's power and toughness are each equal to 2 plus the number of other Summons you control.\n\"Good. Now do it better.\"", DeckCard.Rarity.Ultra, "{1DP}", true, 2, 2, "Summon Pet", "kiku"),
            Magic("apprentice", "Apprentice", "When Apprentice comes into play, target Summon you control gets +1/+1 until end of turn.\n\"Everyone starts somewhere. Stay there and I will be disappointed.\"", DeckCard.Rarity.Common, "{D}", true, 1, 1, "Summon", "kiku-apprentice"),
            Magic("kiku-ascendant", "Kiku, Ascendant", "You may cast Kiku, Ascendant by sacrificing a Summon named Kiku. When Kiku, Ascendant comes into play, Summons you control get +1/+1 until end of turn.\n\"The horns were never the finished shape.\"", DeckCard.Rarity.Ultra, "{2DP}", true, 4, 5, "Summon Pet", "kiku-ascendant"),
            Magic("first-step", "First Step", "Target Summon you control gets +0/+2 until end of turn.\n\"Improvement starts with not falling over.\"", DeckCard.Rarity.Common, "{D}", false, 0, 0, "Instant", "kiku-first-step", spell: true),
            Magic("higher-standard", "Higher Standard", "Summons you control get +1/+0.\n\"Respect is earned. So is the next inch.\"", DeckCard.Rarity.Rare, "{P}", false, 0, 0, "Enchantment", "kiku-higher-standard", spell: true),
            Magic("outgrow", "Outgrow", "Sacrifice a Summon. Draw two cards.\n\"That version of you is finished.\"", DeckCard.Rarity.Rare, "{1P}", false, 0, 0, "Sorcery", "kiku-outgrow", spell: true),
            Magic("earn-it", "Earn It", "Prevent the next 3 damage that would be dealt to target Summon you control this turn.\n\"You may try. You will not be handed it.\"", DeckCard.Rarity.Rare, "{1D}", false, 0, 0, "Instant", "kiku-earn-it", spell: true),
        ];
    }

    private static List<Deck.Card> Kina(JsonElement profile)
    {
        var name = FaceName(profile);
        if (name.Length == 0)
            name = "Kina";

        return
        [
            Card("general", name, Join(
                name,
                Text(profile, "kind"),
                Text(profile, "title"),
                Text(profile, "rarity")), true, DeckCard.Rarity.Common, 1, 0, 0, "General"),
            Land("sanctuary", "Sanctuary", "Devotion", "land-sanctuary", "Rules, documentation, and a clean place to stand."),
            Land("homestead", "Homestead", "Kinship", "land-homestead", "A kept house, and the work that stays done."),
            Magic("kina", "Kina, Ever at Hand", "Other tokens you control get +0/+1.\n\"Yes, Mistress. I know.\"", DeckCard.Rarity.Ultra, "{1DK}", true, 2, 4, "Summon Pet", "kina"),
            Magic("ive-got-it", "Leave It to Me", "When Leave It to Me comes into play, create a 1/2 Assistant token.\n\"It's already taken care of.\"", DeckCard.Rarity.Common, "{K}", true, 1, 2, "Summon", "kina-ive-got-it"),
            Magic("stay-close", "A Few Extra Hands", "Create two 1/1 Little Helper tokens.\n\"I'll have someone help.\"", DeckCard.Rarity.Common, "{1K}", false, 0, 0, "Sorcery", "kina-stay-close", spell: true),
            Magic("im-here", "Right Behind You", "Create a 1/1 Present token.\n\"You didn't have to look.\"", DeckCard.Rarity.Common, "{D}", false, 0, 0, "Instant", "kina-im-here", spell: true),
            Magic("i-remain", "Until It's Done", "At the beginning of your upkeep, create a 1/2 token named The Holdout.\n\"There's still work to do.\"", DeckCard.Rarity.Rare, "{1D}", false, 0, 0, "Enchantment", "kina-i-remain", spell: true),
            Magic("not-yet", "Not So Fast", "Target Summon you control gets +0/+3 until end of turn.\n\"I wouldn't count that out just yet.\"", DeckCard.Rarity.Common, "{D}", false, 0, 0, "Instant", "kina-not-yet", spell: true),
            Magic("left-and-right", "Triple Coverage", "Create a 2/1 token named The Other One and two 1/1 Little Helper tokens. If you control a Summon named Kina, Ever at Hand, those tokens get +1/+1 until end of turn.\n\"Three. Close enough.\"", DeckCard.Rarity.Rare, "{2DK}", false, 0, 0, "Sorcery", "kina-left-and-right", spell: true),
            Magic("kina-already", "Present", "She was already here. If Present leaves play, it ceases to exist.\n\"She was here before you arrived.\"", DeckCard.Rarity.Common, "", true, 1, 1, "Token Creature Pet", "kina-already"),
            Magic("kina-on-it", "Assistant", "She'll get to it. If Assistant leaves play, it ceases to exist.\n\"She's been given a task.\"", DeckCard.Rarity.Common, "", true, 1, 2, "Token Creature Pet", "kina-on-it"),
            Magic("kina-gobbo", "Little Helper", "Yeah, she's here. If Little Helper leaves play, it ceases to exist.\n\"Don't worry. She's helping.\"", DeckCard.Rarity.Common, "", true, 1, 1, "Token Creature Pet", "kina-gobbo"),
            Magic("kina-still", "The Holdout", "She's not moving. If The Holdout leaves play, it ceases to exist.\n\"Someone has to stay.\"", DeckCard.Rarity.Common, "", true, 1, 2, "Token Creature Pet", "kina-still"),
            Magic("kina-ginger", "The Other One", "Mm. Fine. If The Other One leaves play, it ceases to exist.\n\"Which one? Yes.\"", DeckCard.Rarity.Common, "", true, 2, 1, "Token Creature Pet", "kina-ginger"),
        ];
    }

    private static List<Deck.Card> Vix(JsonElement profile)
    {
        var name = FaceName(profile);
        if (name.Length == 0)
            name = "Vix";

        return
        [
            Card("general", name, Join(
                name,
                Text(profile, "kind"),
                Text(profile, "title"),
                Text(profile, "rarity")), true, DeckCard.Rarity.Common, 1, 0, 0, "General"),
            Land("bonfire", "Bonfire", "Impulse", "land-bonfire", "She was already halfway there."),
            Land("estate", "Estate", "Authority", "land-estate", "Come in. Stay a while. Then stay longer."),
            Magic("vix-come-on", "Vix, Come On!", "When Vix, Come On! comes into play, she deals 1 damage to target opponent.\n\"Oh, you're here! This is going to be fun!\"", DeckCard.Rarity.Ultra, "{1PA}", true, 2, 3, "Summon", "vix-come-on"),
            Magic("vix-bring-a-friend", "Bring a Friend", "When Bring a Friend comes into play, it deals 1 damage to target opponent.\n\"There's room for one more!\"", DeckCard.Rarity.Common, "{P}", true, 2, 1, "Summon", "vix-bring-a-friend"),
            Magic("vix-right-now", "Right Now!", "Right Now! deals 3 damage to target opponent.\n\"Come on, come on!\"", DeckCard.Rarity.Rare, "{P}", false, 0, 0, "Instant", "vix-right-now", spell: true),
            Magic("vix-got-carried-away", "Got Carried Away", "Got Carried Away deals 3 damage to target opponent. You lose 1 life.\n\"Okay, maybe I overdid it.\"", DeckCard.Rarity.Common, "{A}", false, 0, 0, "Sorcery", "vix-got-carried-away", spell: true),
            Magic("vix-excuse-me", "Excuse Me!", "Excuse Me! deals 3 damage to target Summon an opponent controls.\n\"Just need to get past you!\"", DeckCard.Rarity.Rare, "{1P}", false, 0, 0, "Instant", "vix-excuse-me", spell: true),
            Magic("vix-totally-worth-it", "Totally Worth It", "Totally Worth It deals 4 damage to target opponent. You may pay 3 life. If you do, it deals 6 damage instead.\n\"I regret nothing!\"", DeckCard.Rarity.Rare, "{1A}", false, 0, 0, "Sorcery", "vix-totally-worth-it", spell: true),
            Magic("vix-again", "Again!", "At the beginning of your upkeep, Again! deals 1 damage to target opponent.\n\"That was fun! Let's do it again!\"", DeckCard.Rarity.Rare, "{1PA}", false, 0, 0, "Enchantment", "vix-again", spell: true),
            Magic("vix-no-holding-back", "Vix, No Holding Back", "You may cast Vix, No Holding Back by sacrificing a Summon named Vix, Come On! When she comes into play, she deals 3 damage to target opponent.\n\"If we're doing this, we're doing it properly!\"", DeckCard.Rarity.Ultra, "{2PA}", true, 4, 3, "Summon", "vix-no-holding-back"),
        ];
    }

    private static Deck.Card Card(string id, string title, string body, bool general, DeckCard.Rarity rarity, int level, int attack, int defense, string typeLine, string art = "", bool spell = false, bool trap = false, bool fusion = false, bool land = false, bool magic = false, string cost = "", bool creature = false)
    {
        body = Clip(body, 800);
        return new Deck.Card(id, title, body, body.Length > 0, general, rarity, level, attack, defense, typeLine, art, spell, trap, fusion, land, magic, cost, creature);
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
