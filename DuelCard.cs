using System;
using System.Collections.Generic;

namespace PetoDex;

internal enum DuelKind
{
    Land,
    Creature,
    Instant,
    Interrupt,
    Sorcery,
    Enchantment,
}

internal enum ManaColor
{
    White,
    Blue,
    Black,
    Red,
    Green,
}

internal sealed class ManaCost
{
    public int Generic { get; init; }
    public int White { get; init; }
    public int Blue { get; init; }
    public int Black { get; init; }
    public int Red { get; init; }
    public int Green { get; init; }

    public int Colored => White + Blue + Black + Red + Green;
    public int Total => Generic + Colored;

    public string Text()
    {
        if (Total == 0)
            return "";
        var text = Generic > 0 || Colored == 0 ? Generic.ToString() : "";
        text += new string('D', White) + new string('I', Blue) + new string('A', Black) + new string('P', Red) + new string('K', Green);
        return "{" + text + "}";
    }

    public string Words()
    {
        var parts = new List<string>();
        if (Generic > 0 || Colored == 0)
            parts.Add(Generic.ToString());
        if (White > 0)
            parts.Add(White == 1 ? "Devotion" : White + " Devotion");
        if (Blue > 0)
            parts.Add(Blue == 1 ? "Independence" : Blue + " Independence");
        if (Red > 0)
            parts.Add(Red == 1 ? "Impulse" : Red + " Impulse");
        if (Green > 0)
            parts.Add(Green == 1 ? "Kinship" : Green + " Kinship");
        if (Black > 0)
            parts.Add(Black == 1 ? "Authority" : Black + " Authority");
        return string.Join(", ", parts);
    }
}

internal static class ManaNames
{
    public static string Of(ManaColor color) => color switch
    {
        ManaColor.White => "Devotion",
        ManaColor.Blue => "Independence",
        ManaColor.Black => "Authority",
        ManaColor.Red => "Impulse",
        _ => "Kinship",
    };
}

internal sealed class DuelCard
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Text { get; init; } = "";
    public string Art { get; init; } = "";
    public string TypeLine { get; init; } = "";
    public string Owner { get; init; } = "";
    public DuelKind Kind { get; init; }
    public ManaCost Cost { get; init; } = new();
    public ManaColor? LandColor { get; init; }
    public bool Pet { get; init; }
    public bool Token { get; init; }
    public bool Legendary { get; init; }
    public bool Magic { get; init; }
    public int Power { get; init; }
    public int Toughness { get; init; }
    public DeckCard.Rarity Rarity { get; init; }

    public bool Spell => Kind is DuelKind.Instant or DuelKind.Interrupt or DuelKind.Sorcery or DuelKind.Enchantment;
    public bool Fast => Kind is DuelKind.Instant or DuelKind.Interrupt;
    public bool Permanent => Kind is DuelKind.Land or DuelKind.Creature or DuelKind.Enchantment;

    public DeckCard.Face Face()
    {
        var stats = Kind == DuelKind.Creature ? Power + "/" + Toughness : Cost.Text();
        return new DeckCard.Face(
            Title,
            Owner,
            string.IsNullOrWhiteSpace(TypeLine) ? Title : TypeLine,
            Text.Length > 0 ? Text : "This page is still blank.",
            Rarity,
            Math.Clamp(Cost.Total, 1, 8),
            Kind == DuelKind.Creature ? Power : 0,
            Kind == DuelKind.Creature ? Toughness : 0,
            "PDX-" + Key.ToUpperInvariant(),
            Kind is DuelKind.Instant or DuelKind.Interrupt or DuelKind.Sorcery,
            Kind == DuelKind.Enchantment,
            Legendary,
            Kind == DuelKind.Land,
            Magic,
            Kind == DuelKind.Land ? "" : Cost.Text(),
            Kind == DuelKind.Creature);
    }
}

internal sealed class DuelLoadout
{
    public string Name { get; init; } = "";
    public List<DuelCard> Main { get; init; } = [];
    public List<DuelCard> Extra { get; init; } = [];
}

internal static class DuelDeck
{
    public static string KeyOrShia(string? key)
    {
        if (string.Equals(key, "cecilia", StringComparison.OrdinalIgnoreCase) && HasCards("cecilia"))
            return "cecilia";
        if (string.Equals(key, "kiku", StringComparison.OrdinalIgnoreCase) && HasCards("kiku"))
            return "kiku";
        if (string.Equals(key, "kina", StringComparison.OrdinalIgnoreCase) && HasCards("kina"))
            return "kina";
        if (string.Equals(key, "vix", StringComparison.OrdinalIgnoreCase) && HasCards("vix"))
            return "vix";
        return "shia";
    }

    public static bool HasCards(string? key)
    {
        return Practice(key).Main.Count > 0;
    }

    public static DuelLoadout Practice(string? key)
    {
        if (string.Equals(key, "mock", StringComparison.OrdinalIgnoreCase))
            return Build("Mock", Mock());
        var named = string.Equals(key, "cecilia", StringComparison.OrdinalIgnoreCase) ? "cecilia"
            : string.Equals(key, "kiku", StringComparison.OrdinalIgnoreCase) ? "kiku"
            : string.Equals(key, "kina", StringComparison.OrdinalIgnoreCase) ? "kina"
            : string.Equals(key, "vix", StringComparison.OrdinalIgnoreCase) ? "vix"
            : "shia";
        var loadout = Named(named);
        return loadout.Main.Count > 0 ? loadout : Named("shia");
    }

    private static DuelLoadout Named(string key)
    {
        return key switch
        {
            "cecilia" => Build("Cecilia", Cecilia()),
            "kiku" => Build("Kiku", Kiku()),
            "kina" => Build("Kina", Kina()),
            "vix" => Build("Vix", Vix()),
            _ => Build("Shia", Shia()),
        };
    }

    private static List<DuelCard> Mock()
    {
        var cards = new List<DuelCard>();
        Add(cards, Land("mock-mountain", "Bonfire", ManaColor.Red, "mock"), 17);
        Add(cards, Creature("mock-cub", "Mock Cub", "Summon Beast", Cost(red: 1), 2, 1, "A plain test Summon.", "", DeckCard.Rarity.Common), 4);
        Add(cards, Creature("mock-guard", "Mock Guard", "Summon Soldier", Cost(1, red: 1), 1, 3, "A plain test Summon.", "", DeckCard.Rarity.Common), 4);
        Add(cards, Creature("mock-hound", "Mock Hound", "Summon Hound", Cost(2, red: 1), 3, 2, "A plain test Summon.", "", DeckCard.Rarity.Common), 4);
        Add(cards, Creature("mock-brute", "Mock Brute", "Summon Giant", Cost(3, red: 1), 4, 3, "A plain test Summon.", "", DeckCard.Rarity.Common), 3);
        Add(cards, Spell("mock-spark", "Mock Spark", "Sorcery", DuelKind.Sorcery, Cost(red: 1), "Mock Spark deals 2 damage to target opponent.", "", DeckCard.Rarity.Common), 4);
        Add(cards, Spell("mock-jab", "Mock Jab", "Instant", DuelKind.Instant, Cost(red: 1), "Mock Jab deals 1 damage to target opponent.", "", DeckCard.Rarity.Common), 4);
        return cards;
    }

    private static DuelLoadout Build(string owner, List<DuelCard> cards)
    {
        return new DuelLoadout { Name = owner, Main = cards, Extra = [] };
    }

    private static List<DuelCard> Shia()
    {
        var cards = new List<DuelCard>();
        Add(cards, Land("sanctuary", "Sanctuary", ManaColor.White, "shia", "Rules, documentation, and a clean place to stand."), 11);
        Add(cards, Land("crossroads", "Crossroads", ManaColor.Blue, "shia", "Cool blues, and a road that does not forgive hesitation."), 11);
        Add(cards, Spell("i-told-you-so", "I Told you so", "Interrupt", DuelKind.Interrupt, Cost(1, blue: 1), "You already covered this. If you control a Summon named Blonde, Trashy Pet, or Shia, Unleashed, counter target spell. If that spell is countered this way, draw a card.\n\"We discussed this. At length.\"", "shia-i-told-you-so", DeckCard.Rarity.Rare, magic: true, owner: "Shia"), 3);
        Add(cards, Spell("benevolent-micromanagement", "The Fixer", "Enchantment", DuelKind.Enchantment, Cost(white: 1), "Someone has to keep this mess standing. Summons you control get +1/+1.\n\"Please stop making me fix everything.\"", "shia-benevolent-micromanagement", DeckCard.Rarity.Rare, magic: true, owner: "Shia"), 3);
        Add(cards, Spell("contingency-plan", "Contingency Plan", "Sorcery", DuelKind.Sorcery, Cost(1, blue: 1), "The first plan is already in the graveyard. Fetch it. Return target Summon card from your graveyard to your hand. If you control Shia, Unleashed, you may also return target instant or sorcery card from your graveyard to your hand.\n\"There was a backup plan for the backup plan.\"", "shia-contingency-plan", DeckCard.Rarity.Common, magic: true, owner: "Shia"), 3);
        Add(cards, Creature("blonde", "Blonde", "Summon Pet Human Advisor", Cost(1, white: 1), 3, 3, "Once each turn, when an opponent casts a spell that targets a permanent you control, you may counter that spell. Treat this as an interrupt. Blonde already filed the objection.\n\"I don't need recognition. I need results.\"", "shia-blonde", DeckCard.Rarity.Ultra, pet: true, magic: true, owner: "Shia"), 3);
        Add(cards, Creature("trashy-pet", "Trashy Pet", "Summon Pet Beast", Cost(white: 1), 1, 2, "Nobody put her on the roster. She showed up anyway. When Trashy Pet is put into the graveyard, return her to play at the beginning of your next upkeep.\n\"Nobody knows why she's here. Nobody has the heart to kick her out.\"", "shia-trashy-pet", DeckCard.Rarity.Common, pet: true, magic: true, owner: "Shia"), 3);
        Add(cards, Spell("the-shank", "The Shank!", "Instant", DuelKind.Instant, Cost(1, blue: 1), "They just arrived. That was the mistake. Destroy target Summon that came into play this turn.\n\"No.\"", "shia-the-shank", DeckCard.Rarity.Rare, magic: true, owner: "Shia"), 3);
        Add(cards, Creature("shia-unleashed", "Shia, Unleashed", "Summon Pet Human Spellcaster", Cost(white: 1, blue: 1), 5, 5, "You may cast Shia, Unleashed by sacrificing a Summon named Blonde and a Summon named Trashy Pet. When she comes into play, you may cast an instant or sorcery card from your graveyard without paying its essence cost. The paperwork was perfect. The outcome was not.\n\"One part meticulous planning. One part absolute nonsense. Somehow, it works.\"", "shia-unleashed", DeckCard.Rarity.Ultra, pet: true, magic: true, owner: "Shia"), 2);
        return cards;
    }

    private static List<DuelCard> Cecilia()
    {
        var cards = new List<DuelCard>();
        Add(cards, Land("estate", "Estate", ManaColor.Black, "cecilia"), 11);
        Add(cards, Land("homestead", "Homestead", ManaColor.Green, "cecilia"), 11);
        Add(cards, Creature("loyal-pet", "Loyal Pet", "Summon Pet Beast", Cost(green: 1), 1, 2, "No abilities.", "cecilia-loyal-pet", DeckCard.Rarity.Common, pet: true, magic: true), 3);
        Add(cards, Creature("spoiled-pet", "Spoiled Pet", "Summon Pet Beast", Cost(1, green: 1), 2, 2, "Whenever Spoiled Pet deals combat damage to an opponent, you gain 1 life.", "cecilia-spoiled-pet", DeckCard.Rarity.Common, pet: true, magic: true), 2);
        Add(cards, Creature("grouchy-pet", "Grouchy Pet", "Summon Pet Beast", Cost(1, black: 1), 2, 1, "When Grouchy Pet attacks, it gets +1/+0 until end of turn.", "cecilia-grouchy-pet", DeckCard.Rarity.Common, pet: true, magic: true), 2);
        Add(cards, Creature("mistress-privilege", "Mistress Privilege", "Summon Human Noble", Cost(2, black: 1), 3, 3, "Mistress Privilege can't be countered.", "cecilia-privilege", DeckCard.Rarity.Ultra, magic: true), 2);
        Add(cards, Creature("the-heart", "The Heart", "Summon Spirit", Cost(2, green: 1), 1, 3, "Other Pet Summons you control get +1/+1. Once during the game: return all Pet Summon cards from your graveyard to your hand.\n\"The household remembers every name.\"", "cecilia-the-heart", DeckCard.Rarity.Ultra, magic: true), 2);
        Add(cards, Creature("nuris-furry", "Nuri's Furry", "Summon Human Berserker", Cost(2, black: 1, green: 1), 4, 4, "Whenever a Pet you control is dealt damage, Nuri's Furry gets +2/+2 until end of turn.", "cecilia-nuris-furry", DeckCard.Rarity.Ultra, magic: true), 1);
        Add(cards, Spell("hurty-fangy", "Hurty Fangy", "Sorcery", DuelKind.Sorcery, Cost(black: 1), "Hurty Fangy deals 3 damage to target opponent. You may pay 2 life. If you do, it deals 4 damage instead.", "cecilia-hurty-fangy", DeckCard.Rarity.Rare, magic: true), 3);
        Add(cards, Spell("finger-snap", "Snap", "Sorcery", DuelKind.Sorcery, Cost(1, black: 1), "Gain control of target Pet Summon an opponent controls.\n\"Those belong on my side of the leash.\"", "cecilia-finger-snap", DeckCard.Rarity.Ultra, magic: true), 3);
        Add(cards, Spell("mistress-time", "Mistress time", "Enchantment", DuelKind.Enchantment, Cost(1, black: 1), "Summons your opponents control can't attack.\n\"You may speak when spoken to. You weren't.\"", "cecilia-mistress-time", DeckCard.Rarity.Ultra, magic: true), 2);
        Add(cards, Spell("behave", "Behave", "Instant", DuelKind.Instant, Cost(green: 1), "Pets you control gain protection this turn: prevent all damage that would be dealt to them and they can't be the target of spells.", "cecilia-behave", DeckCard.Rarity.Rare, magic: true), 3);
        return cards;
    }

    private static List<DuelCard> Kiku()
    {
        var cards = new List<DuelCard>();
        Add(cards, Land("bonfire", "Bonfire", ManaColor.Red, "kiku", "Heat, ambition, and the next inch."), 11);
        Add(cards, Land("sanctuary", "Sanctuary", ManaColor.White, "kiku", "Rules, documentation, and a clean place to stand."), 11);
        Add(cards, Creature("kiku", "Kiku", "Summon Pet", Cost(1, white: 1, red: 1), 2, 2, "Kiku's power and toughness are each equal to 2 plus the number of other Summons you control.\n\"Good. Now do it better.\"", "kiku", DeckCard.Rarity.Ultra, pet: true, magic: true, owner: "Kiku"), 3);
        Add(cards, Creature("apprentice", "Apprentice", "Summon", Cost(white: 1), 1, 1, "When Apprentice comes into play, target Summon you control gets +1/+1 until end of turn.\n\"Everyone starts somewhere. Stay there and I will be disappointed.\"", "kiku-apprentice", DeckCard.Rarity.Common, magic: true, owner: "Kiku"), 3);
        Add(cards, Creature("kiku-ascendant", "Kiku, Ascendant", "Summon Pet", Cost(2, white: 1, red: 1), 4, 5, "You may cast Kiku, Ascendant by sacrificing a Summon named Kiku. When Kiku, Ascendant comes into play, Summons you control get +1/+1 until end of turn.\n\"The horns were never the finished shape.\"", "kiku-ascendant", DeckCard.Rarity.Ultra, pet: true, magic: true, owner: "Kiku"), 2);
        Add(cards, Spell("first-step", "First Step", "Instant", DuelKind.Instant, Cost(white: 1), "Target Summon you control gets +0/+2 until end of turn.\n\"Improvement starts with not falling over.\"", "kiku-first-step", DeckCard.Rarity.Common, magic: true, owner: "Kiku"), 3);
        Add(cards, Spell("higher-standard", "Higher Standard", "Enchantment", DuelKind.Enchantment, Cost(red: 1), "Summons you control get +1/+0.\n\"Respect is earned. So is the next inch.\"", "kiku-higher-standard", DeckCard.Rarity.Rare, magic: true, owner: "Kiku"), 3);
        Add(cards, Spell("outgrow", "Outgrow", "Sorcery", DuelKind.Sorcery, Cost(1, red: 1), "Sacrifice a Summon. Draw two cards.\n\"That version of you is finished.\"", "kiku-outgrow", DeckCard.Rarity.Rare, magic: true, owner: "Kiku"), 2);
        Add(cards, Spell("earn-it", "Earn It", "Instant", DuelKind.Instant, Cost(1, white: 1), "Prevent the next 3 damage that would be dealt to target Summon you control this turn.\n\"You may try. You will not be handed it.\"", "kiku-earn-it", DeckCard.Rarity.Rare, magic: true, owner: "Kiku"), 2);
        return cards;
    }

    public static DuelCard Already()
    {
        return TokenPet("kina-already", "Present", 1, 1, "She was already here. If Present leaves play, it ceases to exist.\n\"She was here before you arrived.\"", "kina-already");
    }

    public static DuelCard OnIt()
    {
        return TokenPet("kina-on-it", "Assistant", 1, 2, "She'll get to it. If Assistant leaves play, it ceases to exist.\n\"She's been given a task.\"", "kina-on-it");
    }

    public static DuelCard Gobbo()
    {
        return TokenPet("kina-gobbo", "Little Helper", 1, 1, "Yeah, she's here. If Little Helper leaves play, it ceases to exist.\n\"Don't worry. She's helping.\"", "kina-gobbo");
    }

    public static DuelCard Still()
    {
        return TokenPet("kina-still", "The Holdout", 1, 2, "She's not moving. If The Holdout leaves play, it ceases to exist.\n\"Someone has to stay.\"", "kina-still");
    }

    public static DuelCard Ginger()
    {
        return TokenPet("kina-ginger", "The Other One", 2, 1, "Mm. Fine. If The Other One leaves play, it ceases to exist.\n\"Which one? Yes.\"", "kina-ginger");
    }

    public static DuelCard? TokenByKey(string key) => key switch
    {
        "kina-already" => Already(),
        "kina-on-it" => OnIt(),
        "kina-gobbo" => Gobbo(),
        "kina-still" => Still(),
        "kina-ginger" => Ginger(),
        _ => null,
    };

    private static DuelCard TokenPet(string key, string title, int power, int toughness, string text, string art)
    {
        return Creature(key, title, "Token Creature Pet", Cost(), power, toughness, text, art, DeckCard.Rarity.Common, pet: true, magic: true, owner: "Kina", token: true);
    }

    private static List<DuelCard> Kina()
    {
        var cards = new List<DuelCard>();
        Add(cards, Land("sanctuary", "Sanctuary", ManaColor.White, "kina", "Rules, documentation, and a clean place to stand."), 11);
        Add(cards, Land("homestead", "Homestead", ManaColor.Green, "kina", "A kept house, and the work that stays done."), 11);
        Add(cards, Creature("kina", "Kina, Ever at Hand", "Summon Pet", Cost(1, white: 1, green: 1), 2, 4, "Other tokens you control get +0/+1.\n\"Yes, Mistress. I know.\"", "kina", DeckCard.Rarity.Ultra, pet: true, magic: true, owner: "Kina"), 3);
        Add(cards, Creature("ive-got-it", "Leave It to Me", "Summon", Cost(green: 1), 1, 2, "When Leave It to Me comes into play, create a 1/2 Assistant token.\n\"It's already taken care of.\"", "kina-ive-got-it", DeckCard.Rarity.Common, magic: true, owner: "Kina"), 3);
        Add(cards, Spell("stay-close", "A Few Extra Hands", "Sorcery", DuelKind.Sorcery, Cost(1, green: 1), "Create two 1/1 Little Helper tokens.\n\"I'll have someone help.\"", "kina-stay-close", DeckCard.Rarity.Common, magic: true, owner: "Kina"), 3);
        Add(cards, Spell("im-here", "Right Behind You", "Instant", DuelKind.Instant, Cost(white: 1), "Create a 1/1 Present token.\n\"You didn't have to look.\"", "kina-im-here", DeckCard.Rarity.Common, magic: true, owner: "Kina"), 3);
        Add(cards, Spell("i-remain", "Until It's Done", "Enchantment", DuelKind.Enchantment, Cost(1, white: 1), "At the beginning of your upkeep, create a 1/2 token named The Holdout.\n\"There's still work to do.\"", "kina-i-remain", DeckCard.Rarity.Rare, magic: true, owner: "Kina"), 2);
        Add(cards, Spell("not-yet", "Not So Fast", "Instant", DuelKind.Instant, Cost(white: 1), "Target Summon you control gets +0/+3 until end of turn.\n\"I wouldn't count that out just yet.\"", "kina-not-yet", DeckCard.Rarity.Common, magic: true, owner: "Kina"), 2);
        Add(cards, Spell("left-and-right", "Triple Coverage", "Sorcery", DuelKind.Sorcery, Cost(2, white: 1, green: 1), "Create a 2/1 token named The Other One and two 1/1 Little Helper tokens. If you control a Summon named Kina, Ever at Hand, those tokens get +1/+1 until end of turn.\n\"Three. Close enough.\"", "kina-left-and-right", DeckCard.Rarity.Rare, magic: true, owner: "Kina"), 2);
        return cards;
    }

    private static List<DuelCard> Vix()
    {
        var cards = new List<DuelCard>();
        Add(cards, Land("bonfire", "Bonfire", ManaColor.Red, "vix", "She was already halfway there."), 11);
        Add(cards, Land("estate", "Estate", ManaColor.Black, "vix", "Come in. Stay a while. Then stay longer."), 11);
        Add(cards, Creature("vix-come-on", "Vix, Come On!", "Summon", Cost(1, black: 1, red: 1), 2, 3, "When Vix, Come On! comes into play, she deals 1 damage to target opponent.\n\"Oh, you're here! This is going to be fun!\"", "vix-come-on", DeckCard.Rarity.Ultra, magic: true, owner: "Vix"), 3);
        Add(cards, Creature("vix-bring-a-friend", "Bring a Friend", "Summon", Cost(red: 1), 2, 1, "When Bring a Friend comes into play, it deals 1 damage to target opponent.\n\"There's room for one more!\"", "vix-bring-a-friend", DeckCard.Rarity.Common, magic: true, owner: "Vix"), 3);
        Add(cards, Spell("vix-right-now", "Right Now!", "Instant", DuelKind.Instant, Cost(red: 1), "Right Now! deals 3 damage to target opponent.\n\"Come on, come on!\"", "vix-right-now", DeckCard.Rarity.Rare, magic: true, owner: "Vix"), 3);
        Add(cards, Spell("vix-got-carried-away", "Got Carried Away", "Sorcery", DuelKind.Sorcery, Cost(black: 1), "Got Carried Away deals 3 damage to target opponent. You lose 1 life.\n\"Okay, maybe I overdid it.\"", "vix-got-carried-away", DeckCard.Rarity.Common, magic: true, owner: "Vix"), 2);
        Add(cards, Spell("vix-excuse-me", "Excuse Me!", "Instant", DuelKind.Instant, Cost(1, red: 1), "Excuse Me! deals 3 damage to target Summon an opponent controls.\n\"Just need to get past you!\"", "vix-excuse-me", DeckCard.Rarity.Rare, magic: true, owner: "Vix"), 2);
        Add(cards, Spell("vix-totally-worth-it", "Totally Worth It", "Sorcery", DuelKind.Sorcery, Cost(1, black: 1), "Totally Worth It deals 4 damage to target opponent. You may pay 3 life. If you do, it deals 6 damage instead.\n\"I regret nothing!\"", "vix-totally-worth-it", DeckCard.Rarity.Rare, magic: true, owner: "Vix"), 2);
        Add(cards, Spell("vix-again", "Again!", "Enchantment", DuelKind.Enchantment, Cost(1, black: 1, red: 1), "At the beginning of your upkeep, Again! deals 1 damage to target opponent.\n\"That was fun! Let's do it again!\"", "vix-again", DeckCard.Rarity.Rare, magic: true, owner: "Vix"), 2);
        Add(cards, Creature("vix-no-holding-back", "Vix, No Holding Back", "Summon", Cost(2, black: 1, red: 1), 4, 3, "You may cast Vix, No Holding Back by sacrificing a Summon named Vix, Come On! When she comes into play, she deals 3 damage to target opponent.\n\"If we're doing this, we're doing it properly!\"", "vix-no-holding-back", DeckCard.Rarity.Ultra, magic: true, owner: "Vix"), 2);
        return cards;
    }

    private static void Add(List<DuelCard> cards, DuelCard card, int count)
    {
        for (var i = 0; i < count; i++)
            cards.Add(card);
    }

    private static ManaCost Cost(int generic = 0, int white = 0, int blue = 0, int black = 0, int red = 0, int green = 0)
    {
        return new ManaCost { Generic = generic, White = white, Blue = blue, Black = black, Red = red, Green = green };
    }

    private static DuelCard Land(string key, string title, ManaColor color, string owner, string flavor = "")
    {
        var text = "Tap: Add one " + ManaNames.Of(color) + " essence to your essence pool.";
        if (flavor.Length > 0)
            text += "\n\"" + flavor + "\"";
        return new DuelCard
        {
            Key = key,
            Title = title,
            Text = text,
            TypeLine = "Land — " + ManaNames.Of(color),
            Owner = owner,
            Kind = DuelKind.Land,
            LandColor = color,
            Art = color switch
            {
                ManaColor.White => "land-sanctuary",
                ManaColor.Blue => "land-crossroads",
                ManaColor.Red => "land-bonfire",
                ManaColor.Green => "land-homestead",
                _ => "land-estate",
            },
            Rarity = DeckCard.Rarity.Common,
        };
    }

    private static DuelCard Spell(string key, string title, string type, DuelKind kind, ManaCost cost, string text, string art, DeckCard.Rarity rarity, bool magic = false, string owner = "Cecilia")
    {
        return new DuelCard
        {
            Key = key,
            Title = title,
            Text = text,
            Art = art,
            TypeLine = magic ? type : type + "  " + cost.Text(),
            Owner = magic ? owner : "",
            Kind = kind,
            Cost = cost,
            Magic = magic,
            Rarity = rarity,
        };
    }

    private static DuelCard Creature(string key, string title, string type, ManaCost cost, int power, int toughness, string text, string art, DeckCard.Rarity rarity, bool pet = false, bool legendary = false, bool magic = false, string owner = "Cecilia", bool token = false)
    {
        return new DuelCard
        {
            Key = key,
            Title = title,
            Text = text,
            Art = art,
            TypeLine = magic ? type : type + "  " + cost.Text(),
            Owner = magic ? owner : "",
            Kind = DuelKind.Creature,
            Cost = cost,
            Pet = pet,
            Token = token,
            Legendary = legendary,
            Magic = magic,
            Power = power,
            Toughness = toughness,
            Rarity = rarity,
        };
    }
}
