using System.Linq;

namespace PetoDex;

internal static class DuelAi
{
    public static void Act(DuelMatch match)
    {
        if (match.Winner != null)
            return;

        if (match.Prompt != null)
        {
            if (match.Prompt.Seat == 1)
                Answer(match);
            return;
        }

        if (match.Turn != 1 || match.Phase == DuelPhase.Ended)
            return;

        if (match.Phase == DuelPhase.Main)
        {
            if (PlayMain(match))
                return;
            if (match.TurnNumber > 1 && match.Sides[1].Monsters.Any(piece => piece is { FaceUp: true, Defense: false, Attacked: false }))
            {
                match.EnterBattle();
                return;
            }

            match.EndTurn();
            return;
        }

        if (match.Phase == DuelPhase.Battle)
        {
            for (var zone = 0; zone < 5; zone++)
            {
                var piece = match.Sides[1].Monsters[zone];
                if (piece is { FaceUp: true, Defense: false, Attacked: false })
                {
                    if (!match.Attack(zone))
                        piece.Attacked = true;
                    return;
                }
            }

            match.EndTurn();
        }
    }

    private static bool PlayMain(DuelMatch match)
    {
        var side = match.Sides[1];
        for (var i = 0; i < side.Hand.Count; i++)
        {
            var card = side.Hand[i];
            if (card.Kind == DuelKind.Spell && card.Spell != DuelSpell.Quick && match.ActivateHand(i))
                return true;
        }

        if (!side.NormalSummoned)
        {
            var best = -1;
            var bestAttack = -1;
            for (var i = 0; i < side.Hand.Count; i++)
            {
                var card = side.Hand[i];
                if (card.Kind != DuelKind.Monster || card.Fusion)
                    continue;
                if (card.Attack > bestAttack)
                {
                    bestAttack = card.Attack;
                    best = i;
                }
            }

            if (best >= 0 && match.NormalSummon(best, defense: bestAttack < 1000))
                return true;
        }

        for (var i = 0; i < side.Hand.Count; i++)
        {
            if (side.Hand[i].Kind == DuelKind.Trap && match.SetFromHand(i))
                return true;
        }

        if (match.FusionSummon())
            return true;

        for (var zone = 0; zone < 5; zone++)
        {
            var monster = side.Monsters[zone];
            if (monster is { FaceUp: true, Card.Key: "trashy-pet" or "the-heart" or "shia-unleashed" } && match.ActivateField(true, zone))
                return true;
        }

        return false;
    }

    private static void Answer(DuelMatch match)
    {
        var prompt = match.Prompt!;
        var respond = prompt.Choices.FirstOrDefault(choice => choice.Id != "pass" && !choice.Id.StartsWith("hand:"));
        if (prompt.Text.Contains("protect") && prompt.Choices.Any(choice => choice.Id.StartsWith("hand:")))
        {
            match.Choose(prompt.Choices.First(choice => choice.Id.StartsWith("hand:")).Id);
            return;
        }

        if (prompt.Text.Contains("attack target"))
        {
            match.Choose(prompt.Choices[0].Id);
            return;
        }

        if (respond != null && (prompt.Choices.Any(choice => choice.Id == "pass") || prompt.Choices.Count == 1 || !prompt.Choices.Any(choice => choice.Id == "pass")))
        {
            match.Choose(respond.Id);
            return;
        }

        match.Choose(prompt.Choices.Any(choice => choice.Id == "pass") ? "pass" : prompt.Choices[0].Id);
    }
}
