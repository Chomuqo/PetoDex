using System;
using System.Collections.Generic;
using System.Linq;

namespace PetoDex;

internal enum DuelPhase
{
    Main,
    Battle,
    Ended,
}

internal sealed class DuelPiece
{
    public int Uid { get; init; }
    public DuelCard Card { get; init; } = null!;
    public int Owner { get; set; }
    public bool FaceUp { get; set; }
    public bool Defense { get; set; }
    public bool Attacked { get; set; }
    public bool SummonedThisTurn { get; set; }
    public bool SetThisTurn { get; set; }
    public bool PositionChanged { get; set; }
    public int AttackMod { get; set; }
    public int DefenseMod { get; set; }
    public bool UsedTurn { get; set; }
    public bool UsedDuel { get; set; }
    public int Furious { get; set; }
    public bool BlondeMaterial { get; set; }
    public bool ReviveNextStandby { get; set; }
}

internal sealed class DuelSide
{
    public string Name { get; set; } = "";
    public int Life { get; set; } = 8000;
    public List<DuelCard> Deck { get; } = [];
    public List<DuelCard> Extra { get; } = [];
    public List<DuelCard> Hand { get; } = [];
    public List<DuelPiece> Grave { get; } = [];
    public DuelPiece?[] Monsters { get; } = new DuelPiece?[5];
    public DuelPiece?[] Spells { get; } = new DuelPiece?[5];
    public bool NormalSummoned { get; set; }
    public bool PetsSafe { get; set; }
}

internal sealed class DuelChoice
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
}

internal sealed class DuelPrompt
{
    public int Seat { get; init; }
    public string Text { get; init; } = "";
    public List<DuelChoice> Choices { get; init; } = [];
}

internal sealed class DuelMatch
{
    public DuelSide[] Sides { get; } = [new DuelSide(), new DuelSide()];
    public int Turn { get; private set; }
    public int TurnNumber { get; private set; } = 1;
    public DuelPhase Phase { get; private set; } = DuelPhase.Main;
    public int? Winner { get; private set; }
    public DuelPrompt? Prompt { get; private set; }
    public string LastError { get; private set; } = "";
    public IReadOnlyList<string> Log => log;

    private readonly List<string> log = [];
    private readonly Random rng;
    private int nextUid = 1;
    private bool skipFirstDraw = true;
    private Pending? pending;
    private int attackZone = -1;

    private DuelMatch(int seed)
    {
        rng = new Random(seed);
    }

    public static DuelMatch Start(DuelLoadout you, DuelLoadout foe, int seed)
    {
        var match = new DuelMatch(seed);
        match.Load(0, you);
        match.Load(1, foe);
        match.Shuffle(match.Sides[0].Deck);
        match.Shuffle(match.Sides[1].Deck);
        for (var i = 0; i < 5; i++)
        {
            match.Draw(0, silent: true);
            match.Draw(1, silent: true);
        }

        match.Note(you.Name + " opens against " + foe.Name + ".");
        match.BeginTurn();
        return match;
    }

    public int AttackOf(DuelPiece piece)
    {
        var attack = piece.Card.Attack + piece.AttackMod;
        if (piece.Card.Pet && HeartBonus(piece.Owner, piece))
            attack += 300;
        return Math.Max(0, attack);
    }

    public int DefenseOf(DuelPiece piece)
    {
        var defense = piece.Card.Defense + piece.DefenseMod;
        if (piece.Card.Pet && HeartBonus(piece.Owner, piece))
            defense += 300;
        return Math.Max(0, defense);
    }

    public bool NormalSummon(int handIndex, bool defense)
    {
        if (!CanAct(Turn) || Phase != DuelPhase.Main)
            return Fail("Summon during your Main Phase.");
        if (Sides[Turn].NormalSummoned)
            return Fail("One Normal Summon a turn.");
        if (!TryHand(handIndex, out var card) || card.Kind != DuelKind.Monster || card.Fusion)
            return Fail("Choose a monster in your hand.");
        var zone = FreeMonster(Turn);
        if (zone < 0)
            return Fail("No free monster zone.");

        Sides[Turn].Hand.RemoveAt(handIndex);
        var piece = PlaceMonster(Turn, zone, card, faceUp: true, defense);
        Sides[Turn].NormalSummoned = true;
        Note(Sides[Turn].Name + " summons " + card.Title + ".");
        AfterSummon(Turn, piece);
        return true;
    }

    public bool SetFromHand(int handIndex)
    {
        if (!CanAct(Turn) || Phase != DuelPhase.Main)
            return Fail("Set cards during your Main Phase.");
        if (!TryHand(handIndex, out var card) || card.Fusion)
            return Fail("Choose a card in your hand.");

        if (card.Kind == DuelKind.Monster)
        {
            if (Sides[Turn].NormalSummoned)
                return Fail("One Normal Summon a turn.");
            var zone = FreeMonster(Turn);
            if (zone < 0)
                return Fail("No free monster zone.");
            Sides[Turn].Hand.RemoveAt(handIndex);
            PlaceMonster(Turn, zone, card, faceUp: false, defense: true);
            Sides[Turn].NormalSummoned = true;
            Note(Sides[Turn].Name + " sets a monster.");
            return true;
        }

        var spellZone = FreeSpell(Turn);
        if (spellZone < 0)
            return Fail("No free Spell or Trap zone.");
        Sides[Turn].Hand.RemoveAt(handIndex);
        Sides[Turn].Spells[spellZone] = new DuelPiece
        {
            Uid = nextUid++,
            Card = card,
            Owner = Turn,
            FaceUp = false,
            SetThisTurn = true,
        };
        Note(Sides[Turn].Name + " sets a card.");
        return true;
    }

    public bool ActivateHand(int handIndex)
    {
        if (!TryHand(handIndex, out var card))
            return Fail("Choose a card in your hand.");
        if (card.Kind == DuelKind.Spell && card.Spell == DuelSpell.Quick)
            return BeginSpell(Turn, card, handIndex, fromHand: true);
        if (!CanAct(Turn) || Phase != DuelPhase.Main)
            return Fail("Activate that during your Main Phase.");
        if (card.Kind != DuelKind.Spell || card.Spell == DuelSpell.Quick)
            return Fail("That card is set first, or it is not a Spell.");
        return BeginSpell(Turn, card, handIndex, fromHand: true);
    }

    public bool ActivateField(bool monster, int zone)
    {
        if (Turn < 0 || Winner != null)
            return Fail("The duel is over.");
        if (monster)
        {
            var piece = Sides[Turn].Monsters[zone];
            if (piece == null || !piece.FaceUp)
                return Fail("Choose a face-up monster.");
            if (!CanAct(Turn) || Phase != DuelPhase.Main)
                return Fail("Use monster effects in your Main Phase.");
            return BeginMonsterEffect(piece);
        }

        var spell = Sides[Prompt?.Seat ?? Turn].Spells[zone];
        var seat = Prompt?.Seat ?? Turn;
        if (spell == null)
            return Fail("Choose a set card.");
        if (spell.Card.Kind == DuelKind.Trap)
            return BeginTrap(seat, spell, zone);
        if (spell.Card.Spell == DuelSpell.Quick)
            return BeginSpell(seat, spell.Card, zone, fromHand: false);
        if (!CanAct(Turn) || Phase != DuelPhase.Main || spell.Owner != Turn)
            return Fail("Activate that during your Main Phase.");
        return BeginSpell(Turn, spell.Card, zone, fromHand: false);
    }

    public bool ChangePosition(int zone)
    {
        if (!CanAct(Turn) || Phase != DuelPhase.Main)
            return Fail("Change position in your Main Phase.");
        var piece = Sides[Turn].Monsters[zone];
        if (piece == null)
            return Fail("Choose a monster.");
        if (piece.SummonedThisTurn || piece.PositionChanged)
            return Fail("That monster already changed position.");
        if (!piece.FaceUp)
        {
            piece.FaceUp = true;
            piece.Defense = false;
            piece.SummonedThisTurn = true;
            Note(Sides[Turn].Name + " flip summons " + piece.Card.Title + ".");
            AfterSummon(Turn, piece);
            return true;
        }

        piece.Defense = !piece.Defense;
        piece.PositionChanged = true;
        Note(piece.Card.Title + (piece.Defense ? " switches to Defense." : " switches to Attack."));
        return true;
    }

    public bool EnterBattle()
    {
        if (!CanAct(Turn) || Phase != DuelPhase.Main)
            return Fail("Battle follows your Main Phase.");
        if (TurnNumber == 1)
            return Fail("The first turn has no Battle Phase.");
        Phase = DuelPhase.Battle;
        Note(Sides[Turn].Name + " enters the Battle Phase.");
        return true;
    }

    public bool Attack(int zone)
    {
        if (!CanAct(Turn) || Phase != DuelPhase.Battle)
            return Fail("Attack during the Battle Phase.");
        if (Sides[1 - Turn].Spells.Any(piece => piece is { FaceUp: true, Card.Key: "mistress-time" }))
            return Fail("Mistress time stops the attack.");
        var piece = Sides[Turn].Monsters[zone];
        if (piece == null || !piece.FaceUp || piece.Defense || piece.Attacked)
            return Fail("Choose an Attack Position monster that can still attack.");

        attackZone = zone;
        var targets = Living(1 - Turn);
        if (targets.Count == 0)
            return ResolveAttack(null);

        Prompt = new DuelPrompt
        {
            Seat = Turn,
            Text = "Choose an attack target.",
            Choices = targets.Select(target => new DuelChoice
            {
                Id = "atk:" + target.Uid,
                Label = target.FaceUp ? target.Card.Title : "Set monster",
            }).ToList(),
        };
        return true;
    }

    public bool FusionSummon()
    {
        if (!CanAct(Turn) || Phase != DuelPhase.Main)
            return Fail("Fusion Summon in your Main Phase.");
        var extra = Sides[Turn].Extra.FirstOrDefault(card => card.Key == "shia-unleashed");
        if (extra == null)
            return Fail("No Fusion monster is available.");
        if (!HasMaterial("blonde") || !HasMaterial("trashy-pet"))
            return Fail("Fusion needs Blonde and Trashy Pet.");
        var zone = FreeMonster(Turn);
        if (zone < 0 && !MaterialOnField("blonde") && !MaterialOnField("trashy-pet"))
            return Fail("No free monster zone.");

        var blonde = TakeMaterial("blonde");
        TakeMaterial("trashy-pet");
        if (zone < 0)
            zone = FreeMonster(Turn);
        Sides[Turn].Extra.Remove(extra);
        var piece = PlaceMonster(Turn, zone, extra, faceUp: true, defense: false);
        piece.BlondeMaterial = blonde;
        Note(Sides[Turn].Name + " Fusion Summons Shia, Unleashed.");
        AfterSummon(Turn, piece);
        return true;
    }

    public bool EndTurn()
    {
        if (!CanAct(Turn))
            return Fail("Finish the current choice first.");
        foreach (var side in Sides)
        {
            foreach (var piece in side.Monsters.Concat(side.Spells))
            {
                if (piece == null)
                    continue;
                piece.Attacked = false;
                piece.SummonedThisTurn = false;
                piece.SetThisTurn = false;
                piece.PositionChanged = false;
                piece.UsedTurn = false;
            }

            side.NormalSummoned = false;
            side.PetsSafe = false;
            foreach (var piece in side.Monsters)
            {
                if (piece is { Furious: > 0 })
                    piece.Furious--;
            }
        }

        Turn = 1 - Turn;
        TurnNumber++;
        Phase = DuelPhase.Main;
        attackZone = -1;
        Note(Sides[Turn].Name + " starts turn " + TurnNumber + ".");
        BeginTurn();
        return true;
    }

    public bool Choose(string choiceId)
    {
        if (Prompt == null)
            return Fail("Nothing to choose.");
        if (Prompt.Choices.All(choice => choice.Id != choiceId))
            return Fail("That choice is not available.");

        var prompt = Prompt;
        Prompt = null;
        if (choiceId == "pass")
        {
            if (pending?.Kind == PendingKind.Protect)
            {
                var doomed = Find(pending.Subject ?? -1);
                var battle = pending.Target == 1;
                pending = null;
                if (doomed != null)
                    Destroy(doomed, battle, forced: true);
                return true;
            }

            Note(Sides[prompt.Seat].Name + " does not respond.");
            Resume();
            return true;
        }

        if (choiceId.StartsWith("atk:", StringComparison.Ordinal))
        {
            var uid = int.Parse(choiceId[4..]);
            var target = Find(uid);
            return ResolveAttack(target);
        }

        if (choiceId.StartsWith("respond:", StringComparison.Ordinal))
        {
            var uid = int.Parse(choiceId[8..]);
            return ResolveResponse(prompt.Seat, uid);
        }

        if (choiceId.StartsWith("target:", StringComparison.Ordinal))
        {
            var uid = int.Parse(choiceId[7..]);
            return ResolveTarget(uid);
        }

        if (choiceId.StartsWith("hand:", StringComparison.Ordinal))
        {
            var index = int.Parse(choiceId[5..]);
            return ResolveHandCost(index);
        }

        return Fail("Unknown choice.");
    }

    public bool CanAct(int seat)
    {
        return Winner == null && Prompt == null && Turn == seat && Phase != DuelPhase.Ended;
    }

    private void Load(int seat, DuelLoadout loadout)
    {
        Sides[seat].Name = loadout.Name;
        Sides[seat].Deck.AddRange(loadout.Main);
        Sides[seat].Extra.AddRange(loadout.Extra);
    }

    private void BeginTurn()
    {
        if (Winner != null)
            return;

        if (skipFirstDraw && Turn == 0 && TurnNumber == 1)
            skipFirstDraw = false;
        else if (!Draw(Turn, silent: false))
            return;

        foreach (var piece in Sides[Turn].Grave.Where(card => card.ReviveNextStandby).ToList())
        {
            var zone = FreeMonster(Turn);
            if (zone < 0)
                continue;
            piece.ReviveNextStandby = false;
            Sides[Turn].Grave.Remove(piece);
            piece.FaceUp = true;
            piece.Defense = false;
            piece.SummonedThisTurn = true;
            Sides[Turn].Monsters[zone] = piece;
            Note(piece.Card.Title + " returns in the Standby Phase.");
            AfterSummon(Turn, piece);
            if (Prompt != null)
                return;
        }
    }

    private bool Draw(int seat, bool silent)
    {
        if (Sides[seat].Deck.Count == 0)
        {
            Win(1 - seat, Sides[seat].Name + " cannot draw.");
            return false;
        }

        var card = Sides[seat].Deck[0];
        Sides[seat].Deck.RemoveAt(0);
        Sides[seat].Hand.Add(card);
        if (!silent)
            Note(Sides[seat].Name + " draws.");
        return true;
    }

    private DuelPiece PlaceMonster(int seat, int zone, DuelCard card, bool faceUp, bool defense)
    {
        var piece = new DuelPiece
        {
            Uid = nextUid++,
            Card = card,
            Owner = seat,
            FaceUp = faceUp,
            Defense = defense,
            SummonedThisTurn = true,
        };
        Sides[seat].Monsters[zone] = piece;
        return piece;
    }

    private void AfterSummon(int seat, DuelPiece summoned)
    {
        pending = new Pending { Kind = PendingKind.Summon, Seat = seat, Subject = summoned.Uid };
        OfferSummonResponses(1 - seat);
    }

    private void OfferSummonResponses(int seat)
    {
        var choices = new List<DuelChoice>();
        foreach (var trap in Sides[seat].Spells)
        {
            if (trap is { FaceUp: false, Card.Key: "the-shank" } && !trap.SetThisTurn)
                choices.Add(new DuelChoice { Id = "respond:" + trap.Uid, Label = "Activate The Shank!" });
        }

        foreach (var monster in Sides[seat].Monsters)
        {
            if (monster is { FaceUp: true, Card.Key: "shia-unleashed" } && !monster.UsedTurn)
                choices.Add(new DuelChoice { Id = "respond:" + monster.Uid, Label = "Unleashed: -500 ATK" });
        }

        if (choices.Count == 0)
        {
            Resume();
            return;
        }

        choices.Add(new DuelChoice { Id = "pass", Label = "Pass" });
        Prompt = new DuelPrompt
        {
            Seat = seat,
            Text = "A monster was summoned.",
            Choices = choices,
        };
    }

    private bool BeginSpell(int seat, DuelCard card, int index, bool fromHand)
    {
        if (Winner != null)
            return Fail("The duel is over.");
        if (card.Spell == DuelSpell.Quick)
        {
            if (Prompt != null && Prompt.Seat != seat)
                return Fail("Wait for the current choice.");
        }
        else if (!CanAct(seat) && !(Prompt == null && Turn == seat))
        {
            return Fail("Activate that on your turn.");
        }

        if (card.Key == "i-told-you-so")
            return Fail("I Told you so answers a monster effect.");
        if (card.Key == "hurty-fangy" && Sides[seat].Life <= 800)
            return Fail("Not enough LP.");
        if (card.Key == "contingency-plan" && !Sides[seat].Grave.Any(piece => piece.Card.Shia))
            return Fail("No Shia monster is in the Graveyard.");
        if (card.Key == "benevolent-micromanagement" && !Living(seat).Any(piece => piece.Card.Shia && piece.FaceUp))
            return Fail("No Shia monster is on the field.");

        pending = new Pending
        {
            Kind = PendingKind.Spell,
            Seat = seat,
            Card = card,
            HandIndex = fromHand ? index : -1,
            Zone = fromHand ? -1 : index,
        };
        Note(Sides[seat].Name + " activates " + card.Title + ".");
        OfferEffectResponses(1 - seat, monsterEffect: false, targeted: card.Key is "hurty-fangy" or "finger-snap");
        return true;
    }

    private bool BeginTrap(int seat, DuelPiece trap, int zone)
    {
        if (trap.SetThisTurn)
            return Fail("That Trap was set this turn.");
        if (trap.Card.Key == "the-shank")
            return Fail("The Shank! answers a summon.");
        if (trap.Card.Key != "mistress-time")
            return Fail("That Trap has no open activation.");
        if (Turn != seat || !CanAct(seat) || Phase != DuelPhase.Main)
            return Fail("Mistress time is activated on your turn.");

        trap.FaceUp = true;
        Note(Sides[seat].Name + " activates Mistress time.");
        return true;
    }

    private bool BeginMonsterEffect(DuelPiece piece)
    {
        if (piece.UsedTurn)
            return Fail("That effect was already used this turn.");
        if (piece.Card.Key == "trashy-pet")
        {
            var targets = Living(1 - Turn).Where(target => target.FaceUp).ToList();
            if (targets.Count == 0)
                return Fail("No face-up monster to weaken.");
            pending = new Pending { Kind = PendingKind.Monster, Seat = Turn, Subject = piece.Uid, Card = piece.Card };
            Prompt = new DuelPrompt
            {
                Seat = Turn,
                Text = "Trashy Pet chooses a monster.",
                Choices = targets.Select(target => new DuelChoice { Id = "target:" + target.Uid, Label = target.Card.Title }).ToList(),
            };
            return true;
        }

        if (piece.Card.Key == "the-heart")
        {
            if (piece.UsedDuel)
                return Fail("The Heart already called the pets back.");
            pending = new Pending { Kind = PendingKind.Monster, Seat = Turn, Subject = piece.Uid, Card = piece.Card };
            Note(Sides[Turn].Name + " activates The Heart.");
            OfferEffectResponses(1 - Turn, monsterEffect: true, targeted: false);
            return true;
        }

        if (piece.Card.Key == "shia-unleashed")
        {
            var spells = Sides[Turn].Grave.Where(card => card.Card.Petcord && card.Card.Kind != DuelKind.Monster).ToList();
            if (spells.Count == 0)
                return Fail("No Shia Spell or Trap is in the Graveyard.");
            pending = new Pending { Kind = PendingKind.Monster, Seat = Turn, Subject = piece.Uid, Card = piece.Card };
            Prompt = new DuelPrompt
            {
                Seat = Turn,
                Text = "Unleashed copies a card from the Graveyard.",
                Choices = spells.Select(card => new DuelChoice { Id = "target:" + card.Uid, Label = card.Card.Title }).ToList(),
            };
            return true;
        }

        if (piece.Card.Key == "blonde")
            return Fail("Blonde answers a targeting effect.");

        return Fail("That monster has no Main Phase effect.");
    }

    private void OfferEffectResponses(int seat, bool monsterEffect, bool targeted)
    {
        var choices = new List<DuelChoice>();
        if (monsterEffect)
        {
            for (var i = 0; i < Sides[seat].Hand.Count; i++)
            {
                if (Sides[seat].Hand[i].Key == "i-told-you-so" && Living(seat).Any(piece => piece.Card.Shia && piece.FaceUp))
                    choices.Add(new DuelChoice { Id = "respond:" + (1000 + i), Label = "I Told you so" });
            }
        }

        if (targeted)
        {
            foreach (var monster in Sides[seat].Monsters)
            {
                if (monster is { FaceUp: true, Card.Key: "blonde" } && !monster.UsedTurn)
                    choices.Add(new DuelChoice { Id = "respond:" + monster.Uid, Label = "Blonde negates" });
            }
        }

        if (choices.Count == 0)
        {
            Resume();
            return;
        }

        choices.Add(new DuelChoice { Id = "pass", Label = "Pass" });
        Prompt = new DuelPrompt
        {
            Seat = seat,
            Text = monsterEffect ? "A monster effect was activated." : "A card was activated.",
            Choices = choices,
        };
    }

    private bool ResolveResponse(int seat, int uid)
    {
        if (uid >= 1000)
        {
            var index = uid - 1000;
            if (index < 0 || index >= Sides[seat].Hand.Count || Sides[seat].Hand[index].Key != "i-told-you-so")
                return Fail("That response is gone.");
            Sides[seat].Hand.RemoveAt(index);
            Note(Sides[seat].Name + " activates I Told you so.");
            if (pending != null)
                pending.Negated = true;
            Draw(seat, silent: false);
            Resume();
            return true;
        }

        var piece = Find(uid);
        if (piece == null)
            return Fail("That response is gone.");

        if (piece.Card.Key == "the-shank")
        {
            piece.FaceUp = true;
            var summoned = pending?.Subject != null ? Find(pending.Subject.Value) : null;
            Note(Sides[seat].Name + " springs The Shank!.");
            if (summoned != null)
                Destroy(summoned, battle: false);
            if (Living(seat).Any(monster => monster.Card.Shia && monster.FaceUp))
            {
                var buff = Living(seat).First(monster => monster.Card.Shia && monster.FaceUp);
                buff.AttackMod += 300;
            }

            SendSpell(piece);
            pending = null;
            return true;
        }

        if (piece.Card.Key == "shia-unleashed")
        {
            var summoned = pending?.Subject != null ? Find(pending.Subject.Value) : null;
            if (summoned != null)
            {
                summoned.AttackMod -= 500;
                Note("Shia, Unleashed cuts " + summoned.Card.Title + " by 500 ATK.");
            }

            piece.UsedTurn = true;
            pending = null;
            return true;
        }

        if (piece.Card.Key == "blonde")
        {
            piece.UsedTurn = true;
            if (pending != null)
                pending.Negated = true;
            Note("Blonde negates the effect.");
            var recover = Sides[seat].Grave.FirstOrDefault(card => card.Card.Petcord && card.Card.Kind != DuelKind.Monster);
            if (recover != null)
            {
                Sides[seat].Grave.Remove(recover);
                Sides[seat].Hand.Add(recover.Card);
                Note("Blonde adds " + recover.Card.Title + " to the hand.");
            }

            Resume();
            return true;
        }

        return Fail("That response failed.");
    }

    private bool ResolveTarget(int uid)
    {
        if (pending == null)
            return Fail("Nothing is waiting on a target.");
        var target = Find(uid);
        if (target == null)
            return Fail("That target is gone.");

        if (pending.Card?.Key == "trashy-pet")
        {
            var pet = Find(pending.Subject ?? -1);
            if (pet != null)
                pet.UsedTurn = true;
            pending.Target = uid;
            Note("Trashy Pet marks " + target.Card.Title + ".");
            OfferEffectResponses(1 - pending.Seat, monsterEffect: true, targeted: true);
            return true;
        }

        if (pending.Card?.Key == "benevolent-micromanagement")
        {
            target.AttackMod += 500;
            target.DefenseMod += 500;
            var fixer = FindSpell(pending.Seat, pending.Zone);
            if (fixer != null)
                fixer.UsedTurn = true;
            Note("The Fixer gives " + target.Card.Title + " 500 ATK and DEF.");
            pending = null;
            return true;
        }

        if (pending.Card?.Key == "contingency-plan")
        {
            SpecialFromGrave(pending.Seat, target);
            if (Living(pending.Seat).Any(piece => piece.Card.Fusion))
            {
                var trap = Sides[pending.Seat].Grave.FirstOrDefault(card => card.Card.Key == "the-shank");
                if (trap != null)
                {
                    Sides[pending.Seat].Grave.Remove(trap);
                    Sides[pending.Seat].Hand.Add(trap.Card);
                    Note("Contingency Plan adds The Shank! to the hand.");
                }
            }

            pending = null;
            return true;
        }

        if (pending.Card?.Key == "shia-unleashed")
        {
            var unleashed = Find(pending.Subject ?? -1);
            if (unleashed != null)
                unleashed.UsedTurn = true;
            Sides[pending.Seat].Grave.Remove(target);
            Note("Shia, Unleashed activates " + target.Card.Title + " from the Graveyard.");
            return BeginSpell(pending.Seat, target.Card, -1, fromHand: true);
        }

        return Fail("That target does not fit.");
    }

    private bool ResolveHandCost(int index)
    {
        if (pending?.Kind != PendingKind.Protect || index < 0 || index >= Sides[pending.Seat].Hand.Count)
            return Fail("Choose a card in your hand.");
        var card = Sides[pending.Seat].Hand[index];
        Sides[pending.Seat].Hand.RemoveAt(index);
        Sides[pending.Seat].Grave.Add(new DuelPiece { Uid = nextUid++, Card = card, Owner = pending.Seat, FaceUp = true });
        Note(Sides[pending.Seat].Name + " sends " + card.Title + " to the Graveyard instead.");
        pending = null;
        return true;
    }

    private bool ResolveAttack(DuelPiece? target)
    {
        var attacker = Sides[Turn].Monsters[attackZone];
        if (attacker == null)
            return Fail("The attacker is gone.");
        attacker.Attacked = true;
        attackZone = -1;

        if (target != null && target.Card.Pet && NuriReady(1 - Turn))
        {
            TriggerNuri(1 - Turn);
            if (Sides[1 - Turn].PetsSafe)
            {
                Note("Nuri's Furry stops the attack on her pets.");
                Hurt(Turn, 400 + 200 * Living(1 - Turn).Count(piece => piece.Card.Pet));
                return true;
            }
        }

        if (target == null)
        {
            Note(attacker.Card.Title + " attacks directly.");
            Hurt(1 - Turn, AttackOf(attacker));
            return true;
        }

        if (!target.FaceUp)
        {
            target.FaceUp = true;
            target.Defense = true;
        }

        Note(attacker.Card.Title + " attacks " + target.Card.Title + ".");
        if (target.Defense)
        {
            var attack = AttackOf(attacker);
            var defense = DefenseOf(target);
            if (attack > defense)
                Destroy(target, battle: true, attacker);
            else if (attack < defense)
                Hurt(Turn, defense - attack);
        }
        else
        {
            var attack = AttackOf(attacker);
            var other = AttackOf(target);
            if (attack > other)
            {
                Hurt(1 - Turn, attack - other);
                Destroy(target, battle: true, attacker);
            }
            else if (attack < other)
            {
                Hurt(Turn, other - attack);
                Destroy(attacker, battle: true, target);
            }
            else
            {
                Destroy(attacker, battle: true, target);
                Destroy(target, battle: true, attacker);
            }
        }

        return true;
    }

    private void Resume()
    {
        if (pending == null || Winner != null)
        {
            pending = null;
            return;
        }

        if (pending.Negated)
        {
            Note((pending.Card?.Title ?? "The effect") + " is negated.");
            if (pending.Kind == PendingKind.Spell)
                FinishSpellCard(pending, resolved: false);
            pending = null;
            return;
        }

        if (pending.Kind == PendingKind.Summon)
        {
            pending = null;
            return;
        }

        if (pending.Kind == PendingKind.Spell)
        {
            ResolveSpell(pending);
            return;
        }

        if (pending.Kind == PendingKind.Monster)
        {
            ResolveMonster(pending);
            return;
        }

        pending = null;
    }

    private void ResolveSpell(Pending action)
    {
        var seat = action.Seat;
        var card = action.Card!;
        if (card.Key == "hurty-fangy")
        {
            Sides[seat].Life -= 800;
            Note(Sides[seat].Name + " pays 800 LP.");
            Hurt(1 - seat, 1600);
        }
        else if (card.Key == "finger-snap")
        {
            StealPets(seat);
        }
        else if (card.Key == "behave")
        {
            foreach (var piece in Living(seat))
            {
                if (piece.AttackMod < 0)
                    piece.AttackMod = 0;
                if (piece.DefenseMod < 0)
                    piece.DefenseMod = 0;
            }

            Note("Behave clears the bad moods.");
        }
        else if (card.Key == "benevolent-micromanagement")
        {
            if (action.HandIndex >= 0 && action.HandIndex < Sides[seat].Hand.Count)
                Sides[seat].Hand.RemoveAt(action.HandIndex);
            var zone = PlaceSpell(seat, card, action);
            var targets = Living(seat).Where(piece => piece.Card.Shia && piece.FaceUp).ToList();
            pending = new Pending { Kind = PendingKind.Spell, Seat = seat, Card = card, Zone = zone };
            Prompt = new DuelPrompt
            {
                Seat = seat,
                Text = "The Fixer chooses a Shia monster.",
                Choices = targets.Select(target => new DuelChoice { Id = "target:" + target.Uid, Label = target.Card.Title }).ToList(),
            };
            return;
        }
        else if (card.Key == "contingency-plan")
        {
            var targets = Sides[seat].Grave.Where(piece => piece.Card.Shia).ToList();
            FinishSpellCard(action, resolved: true);
            pending = new Pending { Kind = PendingKind.Spell, Seat = seat, Card = card };
            Prompt = new DuelPrompt
            {
                Seat = seat,
                Text = "Contingency Plan chooses a Shia monster.",
                Choices = targets.Select(target => new DuelChoice { Id = "target:" + target.Uid, Label = target.Card.Title }).ToList(),
            };
            return;
        }
        else
        {
            Note(card.Title + " resolves with no extra effect.");
        }

        FinishSpellCard(action, resolved: true);
        pending = null;
        CheckLife();
    }

    private void ResolveMonster(Pending action)
    {
        var piece = Find(action.Subject ?? -1);
        if (piece == null)
        {
            pending = null;
            return;
        }

        if (piece.Card.Key == "trashy-pet")
        {
            var target = Find(action.Target ?? -1);
            if (target != null)
            {
                target.AttackMod -= 300;
                Note(target.Card.Title + " loses 300 ATK.");
            }
        }
        else if (piece.Card.Key == "the-heart")
        {
            piece.UsedDuel = true;
            foreach (var pet in Sides[piece.Owner].Grave.Where(card => card.Card.Pet).ToList())
            {
                var zone = FreeMonster(piece.Owner);
                if (zone < 0)
                    break;
                Sides[piece.Owner].Grave.Remove(pet);
                pet.FaceUp = true;
                pet.Defense = true;
                pet.DefenseMod = 100 - pet.Card.Defense;
                pet.SummonedThisTurn = true;
                Sides[piece.Owner].Monsters[zone] = pet;
                Note(pet.Card.Title + " returns with 100 DEF.");
            }
        }

        piece.UsedTurn = true;
        pending = null;
    }

    private void FinishSpellCard(Pending action, bool resolved)
    {
        var seat = action.Seat;
        var card = action.Card!;
        if (action.HandIndex >= 0 && action.HandIndex < Sides[seat].Hand.Count && Sides[seat].Hand[action.HandIndex] == card)
            Sides[seat].Hand.RemoveAt(action.HandIndex);
        else if (action.Zone >= 0)
            Sides[seat].Spells[action.Zone] = null;

        if (card.Spell == DuelSpell.Continuous && resolved)
            PlaceSpell(seat, card, action);
        else
            Sides[seat].Grave.Add(new DuelPiece { Uid = nextUid++, Card = card, Owner = seat, FaceUp = true });
    }

    private int PlaceSpell(int seat, DuelCard card, Pending action)
    {
        if (action.Zone >= 0 && Sides[seat].Spells[action.Zone] == null)
        {
            Sides[seat].Spells[action.Zone] = new DuelPiece { Uid = nextUid++, Card = card, Owner = seat, FaceUp = true };
            return action.Zone;
        }

        var zone = FreeSpell(seat);
        if (zone < 0)
        {
            Sides[seat].Grave.Add(new DuelPiece { Uid = nextUid++, Card = card, Owner = seat, FaceUp = true });
            return -1;
        }

        Sides[seat].Spells[zone] = new DuelPiece { Uid = nextUid++, Card = card, Owner = seat, FaceUp = true };
        return zone;
    }

    private void StealPets(int seat)
    {
        var foe = 1 - seat;
        for (var zone = 0; zone < 5; zone++)
        {
            var piece = Sides[foe].Monsters[zone];
            if (piece == null || !piece.Card.Pet)
                continue;
            var open = FreeMonster(seat);
            if (open < 0)
                break;
            Sides[foe].Monsters[zone] = null;
            piece.Owner = seat;
            Sides[seat].Monsters[open] = piece;
            Note(Sides[seat].Name + " takes " + piece.Card.Title + ".");
        }
    }

    private void SpecialFromGrave(int seat, DuelPiece piece)
    {
        var zone = FreeMonster(seat);
        if (zone < 0)
        {
            Note("No zone is free for the Special Summon.");
            return;
        }

        Sides[seat].Grave.Remove(piece);
        piece.FaceUp = true;
        piece.Defense = false;
        piece.SummonedThisTurn = true;
        piece.Owner = seat;
        Sides[seat].Monsters[zone] = piece;
        Note(piece.Card.Title + " is Special Summoned.");
        AfterSummon(seat, piece);
    }

    private void Destroy(DuelPiece piece, bool battle, DuelPiece? killer = null, bool forced = false)
    {
        if (Protected(piece, battle))
        {
            Note(piece.Card.Title + " stays on the field.");
            return;
        }

        var unleashed = Living(piece.Owner).FirstOrDefault(card => card.Card.Key == "shia-unleashed" && card.Uid != piece.Uid);
        if (!forced && unleashed != null && Sides[piece.Owner].Hand.Count > 0 && piece.Card.Petcord)
        {
            pending = new Pending { Kind = PendingKind.Protect, Seat = piece.Owner, Subject = piece.Uid };
            Prompt = new DuelPrompt
            {
                Seat = piece.Owner,
                Text = "Send 1 card to the Graveyard to protect " + piece.Card.Title + "?",
                Choices =
                [
                    .. Sides[piece.Owner].Hand.Select((card, index) => new DuelChoice { Id = "hand:" + index, Label = card.Title }),
                    new DuelChoice { Id = "pass", Label = "Let it be destroyed" },
                ],
            };
            pending.Target = battle ? 1 : 0;
            pending.Subject = piece.Uid;
            return;
        }

        var fixer = Sides[piece.Owner].Spells.FirstOrDefault(card => card is { FaceUp: true, Card.Key: "benevolent-micromanagement" });
        if (!forced && fixer != null && piece.Card.Shia)
        {
            SendSpell(fixer);
            Note("The Fixer is sent to the Graveyard instead.");
            return;
        }

        RemoveMonster(piece);
        if (piece.Card.Key == "trashy-pet")
            piece.ReviveNextStandby = true;
        Sides[piece.Owner].Grave.Add(piece);
        Note(piece.Card.Title + " is destroyed.");

        if (battle && killer?.Card.Key == "shia-unleashed")
        {
            var pet = Sides[killer.Owner].Grave.FirstOrDefault(card => card.Card.Key == "trashy-pet");
            if (pet != null)
                SpecialFromGrave(killer.Owner, pet);
        }
    }

    private bool Protected(DuelPiece piece, bool battle)
    {
        if (Sides[piece.Owner].PetsSafe && piece.Card.Pet)
            return true;
        if (battle && piece.Card.Key == "trashy-pet" && Living(piece.Owner).Any(card => card.Uid != piece.Uid && card.Card.Shia && card.FaceUp))
            return true;
        return false;
    }

    private void TriggerNuri(int seat)
    {
        var nuri = Living(seat).FirstOrDefault(piece => piece.Card.Key == "nuris-furry" && piece.FaceUp);
        if (nuri == null)
            return;
        nuri.Furious = 3;
        Sides[seat].PetsSafe = true;
        foreach (var pet in Living(seat).Where(piece => piece.Card.Pet))
        {
            if (pet.AttackMod < 0)
                pet.AttackMod = 0;
            if (pet.DefenseMod < 0)
                pet.DefenseMod = 0;
        }

        Note("Nuri's Furry becomes FURIOUS.");
    }

    private bool NuriReady(int seat)
    {
        return Living(seat).Any(piece => piece.Card.Key == "nuris-furry" && piece.FaceUp);
    }

    private void Hurt(int seat, int amount)
    {
        if (amount <= 0 || Winner != null)
            return;
        Sides[seat].Life = Math.Max(0, Sides[seat].Life - amount);
        Note(Sides[seat].Name + " takes " + amount + " damage.");
        CheckLife();
    }

    private void CheckLife()
    {
        if (Sides[0].Life <= 0)
            Win(1, Sides[0].Name + " has no LP left.");
        else if (Sides[1].Life <= 0)
            Win(0, Sides[1].Name + " has no LP left.");
    }

    private void Win(int seat, string reason)
    {
        Winner = seat;
        Phase = DuelPhase.Ended;
        Prompt = null;
        pending = null;
        Note(reason);
        Note(Sides[seat].Name + " wins.");
    }

    private void RemoveMonster(DuelPiece piece)
    {
        for (var seat = 0; seat < 2; seat++)
        {
            for (var zone = 0; zone < 5; zone++)
            {
                if (Sides[seat].Monsters[zone]?.Uid == piece.Uid)
                    Sides[seat].Monsters[zone] = null;
            }
        }
    }

    private void SendSpell(DuelPiece piece)
    {
        for (var zone = 0; zone < 5; zone++)
        {
            if (Sides[piece.Owner].Spells[zone]?.Uid == piece.Uid)
                Sides[piece.Owner].Spells[zone] = null;
        }

        Sides[piece.Owner].Grave.Add(piece);
    }

    private DuelPiece? Find(int uid)
    {
        foreach (var side in Sides)
        {
            foreach (var piece in side.Monsters.Concat(side.Spells).Concat(side.Grave))
            {
                if (piece?.Uid == uid)
                    return piece;
            }
        }

        return null;
    }

    private DuelPiece? FindSpell(int seat, int zone)
    {
        return zone >= 0 && zone < 5 ? Sides[seat].Spells[zone] : null;
    }

    private List<DuelPiece> Living(int seat)
    {
        return Sides[seat].Monsters.Where(piece => piece != null).Cast<DuelPiece>().ToList();
    }

    private bool HeartBonus(int seat, DuelPiece piece)
    {
        return Living(seat).Any(card => card.Uid != piece.Uid && card.Card.Key == "the-heart" && card.FaceUp);
    }

    private bool HasMaterial(string key)
    {
        return Sides[Turn].Hand.Any(card => card.Key == key) || Living(Turn).Any(piece => piece.Card.Key == key);
    }

    private bool MaterialOnField(string key)
    {
        return Living(Turn).Any(piece => piece.Card.Key == key);
    }

    private bool TakeMaterial(string key)
    {
        var field = Living(Turn).FirstOrDefault(piece => piece.Card.Key == key);
        if (field != null)
        {
            RemoveMonster(field);
            Sides[Turn].Grave.Add(field);
            return key == "blonde";
        }

        var index = Sides[Turn].Hand.FindIndex(card => card.Key == key);
        if (index >= 0)
        {
            var card = Sides[Turn].Hand[index];
            Sides[Turn].Hand.RemoveAt(index);
            Sides[Turn].Grave.Add(new DuelPiece { Uid = nextUid++, Card = card, Owner = Turn, FaceUp = true });
        }

        return key == "blonde";
    }

    private int FreeMonster(int seat)
    {
        for (var zone = 0; zone < 5; zone++)
        {
            if (Sides[seat].Monsters[zone] == null)
                return zone;
        }

        return -1;
    }

    private int FreeSpell(int seat)
    {
        for (var zone = 0; zone < 5; zone++)
        {
            if (Sides[seat].Spells[zone] == null)
                return zone;
        }

        return -1;
    }

    private bool TryHand(int index, out DuelCard card)
    {
        card = null!;
        if (index < 0 || index >= Sides[Turn].Hand.Count)
            return false;
        card = Sides[Turn].Hand[index];
        return true;
    }

    private void Shuffle(List<DuelCard> cards)
    {
        for (var i = cards.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
    }

    private bool Fail(string error)
    {
        LastError = error;
        return false;
    }

    private void Note(string line)
    {
        log.Add(line);
        if (log.Count > 40)
            log.RemoveAt(0);
        LastError = "";
    }

    private enum PendingKind
    {
        Summon,
        Spell,
        Monster,
        Protect,
    }

    private sealed class Pending
    {
        public PendingKind Kind;
        public int Seat;
        public int? Subject;
        public int? Target;
        public DuelCard? Card;
        public int HandIndex = -1;
        public int Zone = -1;
        public bool Negated;
    }
}
