using System.Linq;

namespace PetoDex;

internal static class DuelAi
{
    public static void Act(DuelMatch match)
    {
        if (match.Winner != null || match.DrawGame)
            return;

        if (match.Prompt != null)
        {
            if (match.Prompt.Seat == 1)
                Answer(match);
            return;
        }

        if (match.Declaring && match.Phase == DuelPhase.Attackers && match.Turn == 1)
        {
            foreach (var piece in match.Sides[1].Field.Where(item => item.Card.Kind == DuelKind.Creature && !item.Tapped && !item.Sick && !item.Attacking).ToList())
                match.DeclareAttack(1, piece.Uid);
            match.Pass(1);
            return;
        }

        if (match.Declaring && match.Phase == DuelPhase.Blockers && match.Turn == 0)
        {
            Block(match);
            match.Pass(1);
            return;
        }

        if (match.Priority != 1)
            return;

        if (match.Turn == 1 && match.Phase == DuelPhase.Main && match.Stack.Count == 0)
        {
            if (PlayLand(match) || CastBest(match) || UseHeart(match) || BeginAttack(match))
                return;
        }
        else if (CastFast(match))
            return;

        match.Pass(1);
    }

    private static bool PlayLand(DuelMatch match)
    {
        for (var i = 0; i < match.Sides[1].Hand.Count; i++)
        {
            if (match.CanPlayLand(1, i) && match.PlayLand(1, i))
                return true;
        }

        return false;
    }

    private static bool CastBest(DuelMatch match)
    {
        var best = -1;
        var score = -1;
        for (var i = 0; i < match.Sides[1].Hand.Count; i++)
        {
            var card = match.Sides[1].Hand[i];
            if (card.Kind == DuelKind.Land || card.Fast || !match.CanCastNow(1, i))
                continue;
            var value = card.Kind == DuelKind.Creature ? 20 + card.Power + card.Toughness : 10 + card.Cost.Total;
            if (value > score)
            {
                score = value;
                best = i;
            }
        }

        return best >= 0 && match.Cast(1, best);
    }

    private static bool BeginAttack(DuelMatch match)
    {
        if (match.Sides[1].Attacked)
            return false;
        if (!match.Sides[1].Field.Any(piece => piece.Card.Kind == DuelKind.Creature && !piece.Tapped && !piece.Sick))
            return false;
        return match.BeginAttack(1);
    }

    private static bool CastFast(DuelMatch match)
    {
        for (var i = 0; i < match.Sides[1].Hand.Count; i++)
        {
            var card = match.Sides[1].Hand[i];
            if (!card.Fast || !match.CanCastNow(1, i))
                continue;
            if (card.Key == "behave" && match.Phase != DuelPhase.Damage)
                continue;
            if (card.Key is not "behave" and not "mock-jab" and not "vix-right-now" and not "vix-excuse-me" && match.Stack.Count == 0 && match.Phase is not DuelPhase.AttackEffects and not DuelPhase.BlockEffects)
                continue;
            if (match.Cast(1, i))
                return true;
        }

        return false;
    }

    private static bool UseHeart(DuelMatch match)
    {
        var heart = match.Sides[1].Field.FirstOrDefault(piece => piece.Card.Key == "the-heart" && !piece.HeartUsed);
        return heart != null && match.Sides[1].Grave.Any(card => card.Pet) && match.ActivateHeart(1, heart.Uid);
    }

    private static void Block(DuelMatch match)
    {
        var attackers = match.Sides[0].Field.Where(piece => piece.Attacking).OrderByDescending(match.PowerOf).ToList();
        var blockers = match.Sides[1].Field.Where(piece => piece.Card.Kind == DuelKind.Creature && !piece.Tapped && piece.Blocking < 0).ToList();
        foreach (var attacker in attackers)
        {
            var blocker = blockers
                .Where(piece => piece.Blocking < 0)
                .OrderBy(piece => match.PowerOf(piece) >= match.ToughnessOf(attacker) ? 0 : 1)
                .ThenBy(match.PowerOf)
                .FirstOrDefault();
            if (blocker == null)
                continue;
            if (match.Sides[1].Life - match.PowerOf(attacker) <= 0 || match.PowerOf(blocker) >= match.ToughnessOf(attacker) || match.ToughnessOf(blocker) > match.PowerOf(attacker))
                match.DeclareBlock(1, blocker.Uid, attacker.Uid);
        }
    }

    private static void Answer(DuelMatch match)
    {
        var prompt = match.Prompt!;
        if (prompt.Choices.Any(choice => choice.Id == "life"))
        {
            match.Choose(1, match.Sides[1].Life > 8 ? "life" : "nolife");
            return;
        }

        if (prompt.Choices.Any(choice => choice.Id == "blonde:yes"))
        {
            match.Choose(1, "blonde:yes");
            return;
        }

        match.Choose(1, prompt.Choices[0].Id);
    }
}
