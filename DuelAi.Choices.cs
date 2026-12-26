using System;
using System.Linq;

namespace PetoDex;

internal static partial class DuelAi
{
    // Prefer missing colors, especially those needed for a turn-one play.
    private static int LandValue(DuelSide side, DuelCard land)
    {
        var sources = side.Field.Count(p => p.Card.LandColor == land.LandColor);
        if (sources > 0)
            return side.Field.Count(p => p.Card.Kind == DuelKind.Land) < 4 ? 8 : 0;

        var value = 12;
        foreach (var card in side.Hand)
        {
            var cost = card.Cost;
            var needed = land.LandColor switch
            {
                ManaColor.White => cost.White,
                ManaColor.Blue => cost.Blue,
                ManaColor.Black => cost.Black,
                ManaColor.Red => cost.Red,
                ManaColor.Green => cost.Green,
                _ => 0,
            };
            if (needed > 0)
                value += cost.Total == 1 ? 5 : 1;
        }
        return value;
    }

    private static bool PlayLandSmart(DuelMatch match)
    {
        var side = match.Sides[1];
        var index = Enumerable.Range(0, side.Hand.Count)
            .Where(i => match.CanPlayLand(1, i))
            .OrderByDescending(i => LandValue(side, side.Hand[i]))
            .FirstOrDefault(-1);
        return index >= 0 && match.PlayLand(1, index);
    }

    private static bool CastBest(DuelMatch match) => TrySpell(match, fastOnly: false);
    private static bool CastFast(DuelMatch match) => TrySpell(match, fastOnly: true);

    private static bool TrySpell(DuelMatch match, bool fastOnly)
    {
        var hand = match.Sides[1].Hand;
        var best = -1;
        var score = 0;
        for (var i = 0; i < hand.Count; i++)
        {
            var card = hand[i];
            if (card.Kind == DuelKind.Land || (fastOnly && !card.Fast))
                continue;
            // While a spell is waiting, only an interrupt can respond without replacing it.
            if (match.Waiting != null && card.Kind != DuelKind.Interrupt)
                continue;
            if (!match.CanCastNow(1, i))
                continue;
            var value = SpellScore(match, card);
            if (value > score)
                (best, score) = (i, value);
        }
        return best >= 0 && match.Cast(1, best);
    }

    private static bool PayForFinish(DuelMatch match, string key)
    {
        var life = match.Sides[0].Life;
        var mine = match.Sides[1].Life;
        return key == "hurty-fangy" && life == 4 && mine > 2
            || key == "vix-totally-worth-it" && life is 5 or 6 && mine > 3;
    }

    private static int SpellScore(DuelMatch match, DuelCard card)
    {
        var side = match.Sides[1];
        var foe = match.Sides[0];
        var top = match.Waiting ?? match.Stack.LastOrDefault();
        if (top != null && (top.Seat == 1 || top.Countered))
            return 0;

        var key = card.Key;
        if (key == "i-told-you-so")
            return top != null && top.Card.Key != "mistress-privilege" && side.Deck.Count > 1
                && side.Field.Any(p => p.Card.Key is "blonde" or "trashy-pet" or "shia-unleashed") ? 90 : 0;

        if (key == "vix-got-carried-away" && (side.Life <= 1 || side.Life <= 4 && foe.Life > 3))
            return 0;
        var damage = key switch
        {
            "vix-come-on" or "vix-bring-a-friend" or "mock-jab" => 1,
            "mock-spark" => 2,
            "vix-right-now" or "vix-got-carried-away" or "vix-no-holding-back" or "hurty-fangy" => 3,
            "vix-totally-worth-it" => 4,
            _ => 0,
        };
        if (damage > 0 && (damage >= foe.Life || PayForFinish(match, key)))
            return 120 - (PayForFinish(match, key) || key == "vix-got-carried-away" ? 5 : 0);

        if (key == "behave")
            return side.Field.Any(p => p.Card.Pet && !p.PreventUntilEnd &&
                ((match.Phase == DuelPhase.Damage && p.Damage >= match.ToughnessOf(p))
                 || (top?.TargetUid == p.Uid && top.Card.Key is "the-shank" or "vix-excuse-me"))) ? 80 : 0;
        if (key is "first-step" or "not-yet" or "earn-it")
            return SpellTarget(match, key) != null ? 70 : 0;
        if (top != null)
            return 0;

        return key switch
        {
            "finger-snap" => 65,
            "the-shank" or "vix-excuse-me" => SpellTarget(match, key) != null ? 55 : 0,
            "outgrow" => side.Deck.Count > 2 && side.Hand.Count <= 5
                && side.Field.Count(p => p.Card.Kind == DuelKind.Creature) >= 2
                && SpellTarget(match, key) != null ? 8 : 0,
            "benevolent-micromanagement" or "higher-standard" or "mistress-time" =>
                side.Field.Any(p => p.Card.Key == key) ? 0 : 34,
            "left-and-right" or "i-remain" or "vix-again" => 35,
            "stay-close" => 26,
            "im-here" when match.Turn == 0 && match.Phase == DuelPhase.AttackEffects => 45,
            _ when card.Kind == DuelKind.Creature => 22 + card.Power + card.Toughness + damage,
            _ when card.Fast && match.Phase != DuelPhase.End
                && !(match.Turn == 1 && match.Phase == DuelPhase.Main) => 0,
            _ => 10 + damage,
        };
    }

    // Use the same selection before spending a card and when answering its prompt.
    private static DuelPiece? SpellTarget(DuelMatch match, string key)
    {
        var enemy = key is "the-shank" or "vix-excuse-me" or "finger-snap";
        var candidates = match.Sides[enemy ? 0 : 1].Field.Where(p =>
            p.Card.Kind == DuelKind.Creature && (!p.UntargetableUntilEnd || key == "apprentice"));
        int Value(DuelPiece p) => match.PowerOf(p) + match.ToughnessOf(p) + p.Card.Cost.Total;
        return key switch
        {
            "the-shank" => candidates.Where(p => p.EnteredThisTurn).MaxBy(Value),
            "finger-snap" => candidates.Where(p => p.Card.Pet).MaxBy(Value),
            "vix-excuse-me" => candidates.Where(p => match.ToughnessOf(p) - p.Damage <= 3)
                .MaxBy(p => Value(p) + (p.Attacking && !p.WasBlocked ? 20 : 0)),
            "apprentice" => candidates.OrderByDescending(p => !p.Sick && !p.Tapped)
                .ThenByDescending(Value).FirstOrDefault(),
            "outgrow" => candidates.Where(p => match.PowerOf(p) <= 1 && match.ToughnessOf(p) <= 2
                && (p.Card.Token || p.Card.Key == "apprentice")).MinBy(Value),
            "first-step" or "not-yet" or "earn-it" => candidates.Where(p => CanSave(match, p, key)).MaxBy(Value),
            _ => null,
        };
    }

    private static bool CanSave(DuelMatch match, DuelPiece piece, string key)
    {
        var left = match.ToughnessOf(piece) - piece.Damage;
        var boost = key == "first-step" ? 2 : 3;
        var top = match.Stack.LastOrDefault();
        // Excuse Me deals damage directly. Earn It only absorbs combat damage.
        if (top != null)
            return key != "earn-it" && top.Card.Key == "vix-excuse-me" && top.TargetUid == piece.Uid
                && left <= 3 && left + boost > 3;
        if (match.Phase != DuelPhase.BlockEffects || piece.PreventUntilEnd)
            return false;
        var attackers = match.Sides[0].Field;
        var damage = piece.Attacking
            ? attackers.Where(p => p.Blocking == piece.Uid && !p.Tapped).Sum(match.PowerOf)
            : attackers.Where(p => p.Uid == piece.Blocking).Sum(match.PowerOf);
        damage -= piece.Shield;
        return damage >= left && damage < left + boost;
    }

    private static bool UseHeart(DuelMatch match)
    {
        var side = match.Sides[1];
        var heart = side.Field.FirstOrDefault(p => p.Card.Key == "the-heart" && !p.HeartUsed);
        return heart != null && side.Hand.Count < 7 && side.Grave.Any(c => c.Pet)
            && match.ActivateHeart(1, heart.Uid);
    }

    private static void Answer(DuelMatch match)
    {
        var choices = match.Prompt!.Choices;
        var side = match.Sides[1];
        var key = match.PendingEffect;
        var id = choices[0].Id;
        if (choices.Any(c => c.Id == "life"))
            id = PayForFinish(match, key) ? "life" : "nolife";
        else if (choices.Any(c => c.Id == "blonde:yes"))
            id = "blonde:yes";
        else if (id.StartsWith("discard:", StringComparison.Ordinal))
        {
            int Keep(DuelCard card) => card.Kind == DuelKind.Land ? LandValue(side, card)
                : 10 + card.Power + card.Toughness + card.Cost.Total;
            id = "discard:" + Enumerable.Range(0, side.Hand.Count).MinBy(i => Keep(side.Hand[i]));
        }
        else if (key == "contingency-plan")
        {
            var index = Enumerable.Range(0, side.Grave.Count)
                .Where(i => side.Grave[i].Kind == DuelKind.Creature)
                .MaxBy(i => side.Grave[i].Power + side.Grave[i].Toughness);
            id = "grave:" + index;
        }
        else if (SpellTarget(match, key) is { } target)
            id = "target:" + target.Uid;
        match.Choose(1, choices.Any(c => c.Id == id) ? id : choices[0].Id);
    }
}
