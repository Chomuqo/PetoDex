using System.Linq;

namespace PetoDex;

internal static partial class DuelAi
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
            new CombatPlan(match, attacking: true).Declare(match);
            match.Pass(1);
            return;
        }

        if (match.Declaring && match.Phase == DuelPhase.Blockers && match.Turn == 0)
        {
            new CombatPlan(match, attacking: false).Declare(match);
            match.Pass(1);
            return;
        }

        if (match.Priority != 1)
            return;

        if (match.Turn == 1 && match.Phase == DuelPhase.Main && match.Stack.Count == 0 && match.Waiting == null)
        {
            if (PlayLandSmart(match) || CastBest(match) || UseHeart(match) || BeginAttack(match))
                return;
        }
        else if (CastFast(match))
            return;

        match.Pass(1);
    }

    private static bool BeginAttack(DuelMatch match)
    {
        if (match.Sides[1].Attacked || match.Sides[0].Field.Any(p => p.Card.Key == "mistress-time"))
            return false;
        if (!match.Sides[1].Field.Any(piece => piece.Card.Kind == DuelKind.Creature && !piece.Tapped && !piece.Sick))
            return false;
        return match.BeginAttack(1);
    }
}
