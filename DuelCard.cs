using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PetoDex;

internal enum DuelKind
{
    Monster,
    Spell,
    Trap,
}

internal enum DuelSpell
{
    None,
    Normal,
    Quick,
    Continuous,
}

internal enum DuelTrap
{
    None,
    Normal,
    Continuous,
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
    public DuelSpell Spell { get; init; }
    public DuelTrap Trap { get; init; }
    public bool Fusion { get; init; }
    public bool Pet { get; init; }
    public bool Shia { get; init; }
    public bool Petcord { get; init; }
    public int Level { get; init; } = 1;
    public int Attack { get; init; }
    public int Defense { get; init; }
    public DeckCard.Rarity Rarity { get; init; }

    public DeckCard.Face Face()
    {
        return new DeckCard.Face(
            Title,
            Owner,
            string.IsNullOrWhiteSpace(TypeLine) ? Title : TypeLine,
            Text.Length > 0 ? Text : "This page is still blank.",
            Rarity,
            Math.Clamp(Level, 1, 8),
            Attack,
            Defense,
            "PDX-" + Key.ToUpperInvariant(),
            Kind == DuelKind.Spell,
            Kind == DuelKind.Trap,
            Fusion);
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
    private static readonly HashSet<string> ShiaKeys =
    [
        "i-told-you-so",
        "benevolent-micromanagement",
        "contingency-plan",
        "blonde",
        "trashy-pet",
        "the-shank",
        "shia-unleashed",
    ];

    public static string KeyOrShia(string? key)
    {
        return string.Equals(key, "cecilia", StringComparison.OrdinalIgnoreCase) && HasCards("cecilia")
            ? "cecilia"
            : "shia";
    }

    public static bool HasCards(string? key)
    {
        return Named(key).Main.Count > 0;
    }

    public static DuelLoadout Practice(string? key)
    {
        var loadout = Named(key);
        return loadout.Main.Count > 0 ? loadout : Named("shia");
    }

    private static DuelLoadout Named(string? key)
    {
        var cecilia = string.Equals(key, "cecilia", StringComparison.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(cecilia ? "{\"displayName\":\"Cecilia\"}" : "{\"displayName\":\"Shia\"}");
        var cards = DeckBook.For(doc.RootElement) ?? [];
        return Build(cecilia ? "Cecilia" : "Shia", cards);
    }

    public static DuelLoadout Build(string owner, IReadOnlyList<Deck.Card> cards)
    {
        var unique = new List<DuelCard>();
        var extra = new List<DuelCard>();
        foreach (var card in cards)
        {
            if (card.General)
                continue;

            var playable = From(owner, card);
            if (playable.Fusion)
                extra.Add(playable);
            else
                unique.Add(playable);
        }

        var main = new List<DuelCard>();
        for (var copy = 0; copy < 3 && main.Count < 20; copy++)
        {
            foreach (var card in unique)
            {
                if (main.Count >= 20)
                    break;
                main.Add(card);
            }
        }

        return new DuelLoadout
        {
            Name = string.IsNullOrWhiteSpace(owner) ? "Deck" : owner,
            Main = main,
            Extra = extra,
        };
    }

    public static DuelCard From(string owner, Deck.Card card)
    {
        var key = card.Id ?? "";
        var shia = ShiaKeys.Contains(key);
        var spell = SpellOf(key, card);
        var trap = TrapOf(key, card);
        var kind = card.Trap || trap != DuelTrap.None
            ? DuelKind.Trap
            : card.Spell || spell != DuelSpell.None
                ? DuelKind.Spell
                : DuelKind.Monster;

        return new DuelCard
        {
            Key = key,
            Title = card.Title,
            Text = card.Body,
            Art = card.Art,
            TypeLine = card.TypeLine,
            Owner = owner,
            Kind = kind,
            Spell = kind == DuelKind.Spell ? spell : DuelSpell.None,
            Trap = kind == DuelKind.Trap ? trap : DuelTrap.None,
            Fusion = card.Fusion,
            Pet = key is "trashy-pet" or "the-heart",
            Shia = shia && kind == DuelKind.Monster,
            Petcord = shia,
            Level = Math.Clamp(card.Level, 1, 8),
            Attack = card.Attack,
            Defense = card.Defense,
            Rarity = card.Rarity,
        };
    }

    private static DuelSpell SpellOf(string key, Deck.Card card)
    {
        return key switch
        {
            "i-told-you-so" => DuelSpell.Quick,
            "benevolent-micromanagement" => DuelSpell.Continuous,
            "hurty-fangy" or "finger-snap" or "behave" or "contingency-plan" => DuelSpell.Normal,
            _ => card.Spell ? DuelSpell.Normal : DuelSpell.None,
        };
    }

    private static DuelTrap TrapOf(string key, Deck.Card card)
    {
        return key switch
        {
            "mistress-time" => DuelTrap.Continuous,
            "the-shank" => DuelTrap.Normal,
            _ => card.Trap ? DuelTrap.Normal : DuelTrap.None,
        };
    }
}
