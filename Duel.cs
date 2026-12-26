using System;
using System.Collections.Generic;
using System.Linq;

namespace PetoDex;

internal enum DuelPhase
{
    Untap,
    Upkeep,
    Draw,
    Main,
    Attackers,
    AttackEffects,
    Blockers,
    BlockEffects,
    Damage,
    Discard,
    End,
    Heal,
    Over,
}

internal sealed class DuelPiece
{
    public int Uid { get; init; }
    public DuelCard Card { get; init; } = null!;
    public int Controller { get; set; }
    public bool Tapped { get; set; }
    public bool Sick { get; set; }
    public int Damage { get; set; }
    public int PowerUntilEnd { get; set; }
    public int ToughUntilEnd { get; set; }
    public bool PreventUntilEnd { get; set; }
    public bool UntargetableUntilEnd { get; set; }
    public bool Attacking { get; set; }
    public bool WasBlocked { get; set; }
    public int Blocking { get; set; } = -1;
    public bool EnteredThisTurn { get; set; }
    public bool HeartUsed { get; set; }
    public bool BlondeUsed { get; set; }
    public bool AttackBonusUsed { get; set; }
    public int Shield { get; set; }
}

internal sealed class DuelSide
{
    public string Name { get; init; } = "";
    public int Life { get; set; } = 20;
    public List<DuelCard> Deck { get; } = [];
    public List<DuelCard> Hand { get; } = [];
    public List<DuelCard> Grave { get; } = [];
    public List<DuelPiece> Field { get; } = [];
    public int[] Mana { get; } = new int[5];
    public int LandsPlayed { get; set; }
    public bool Attacked { get; set; }
    public bool DrewFromEmpty { get; set; }
    public bool ReturnTrashy { get; set; }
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

internal sealed class StackItem
{
    public int Seat { get; init; }
    public DuelCard Card { get; init; } = null!;
    public int TargetUid { get; set; } = -1;
    public int GraveIndex { get; set; } = -1;
    public bool PaidLife { get; set; }
    public bool AltCost { get; set; }
    public bool Countered { get; set; }
}

internal sealed class DuelMatch
{
    private readonly Random rng;
    private int nextUid = 1;
    private int passes;
    private int pendingTarget = -1;
    private string pending = "";
    private DuelCard? pendingCard;
    private int pendingHand = -1;
    private bool pendingAlt;
    private bool declaring;
    private StackItem? waiting;
    private int pendingCombat;
    private int spoiledLife;
    private bool quietPass;

    public DuelSide[] Sides { get; }
    public int Turn { get; private set; }
    public int TurnNumber { get; private set; }
    public int Priority { get; private set; }
    public DuelPhase Phase { get; private set; } = DuelPhase.Upkeep;
    public int? Winner { get; private set; }
    public bool DrawGame { get; private set; }
    public DuelPrompt? Prompt { get; private set; }
    public string LastError { get; private set; } = "";
    public List<string> Log { get; } = [];
    public List<StackItem> Stack { get; } = [];
    public StackItem? Waiting => waiting;

    private DuelMatch(DuelLoadout you, DuelLoadout foe, int seed)
    {
        rng = new Random(seed);
        Sides =
        [
            new DuelSide { Name = string.IsNullOrWhiteSpace(you.Name) ? "You" : you.Name },
            new DuelSide { Name = string.IsNullOrWhiteSpace(foe.Name) ? "Opponent" : foe.Name },
        ];
        Fill(0, you);
        Fill(1, foe);
    }

    public static DuelMatch Start(DuelLoadout you, DuelLoadout foe, int seed = 0, bool practice = false)
    {
        var match = new DuelMatch(you, foe, seed == 0 ? Environment.TickCount : seed) { Practice = practice };
        match.Note("The game begins. Both players start with 20 life.");
        match.Draw(0, 7);
        match.Draw(1, 7);
        match.BeginTurn(0);
        return match;
    }

    private bool Practice { get; init; }
    internal string PendingEffect => pendingCard?.Key ?? pending;
    public bool Declaring => declaring;

    public DuelMatch Clone() => new(this);

    // Rendering repeatedly asks identical questions on an unchanged board.
    // Cache UI hints only. Sending, receiving and applying still use full validation.
    private Dictionary<(int, string, int, int, bool), bool>? previews;
    internal bool Preview(int seat, string op, int hand, int zone, bool defense)
    {
        var key = (seat, op, hand, zone, defense);
        previews ??= new();
        if (previews.TryGetValue(key, out var value))
            return value;
        value = Allows(new DuelMove { Seat = seat, Op = op, Hand = hand, Zone = zone, Defense = defense }, out _);
        if (previews.Count >= 128)
            previews.Clear();
        return previews[key] = value;
    }

    public bool Allows(DuelMove move, out string error)
    {
        var probe = Clone();
        if (move.Apply(probe))
        {
            error = "";
            return true;
        }

        error = probe.LastError;
        return false;
    }

    private DuelMatch(DuelMatch other)
    {
        Practice = other.Practice;
        rng = other.rng;
        nextUid = other.nextUid;
        passes = other.passes;
        pendingTarget = other.pendingTarget;
        pending = other.pending;
        pendingCard = other.pendingCard;
        pendingHand = other.pendingHand;
        pendingAlt = other.pendingAlt;
        declaring = other.declaring;
        waiting = other.waiting == null ? null : CopyItem(other.waiting);
        pendingCombat = other.pendingCombat;
        spoiledLife = other.spoiledLife;
        quietPass = other.quietPass;
        Sides = [CopySide(other.Sides[0]), CopySide(other.Sides[1])];
        Turn = other.Turn;
        TurnNumber = other.TurnNumber;
        Priority = other.Priority;
        Phase = other.Phase;
        Winner = other.Winner;
        DrawGame = other.DrawGame;
        Prompt = other.Prompt == null ? null : new DuelPrompt
        {
            Seat = other.Prompt.Seat,
            Text = other.Prompt.Text,
            Choices = [.. other.Prompt.Choices],
        };
        LastError = other.LastError;
        Log.AddRange(other.Log);
        foreach (var item in other.Stack)
            Stack.Add(CopyItem(item));
    }

    private static DuelSide CopySide(DuelSide side)
    {
        var copy = new DuelSide { Name = side.Name, Life = side.Life, LandsPlayed = side.LandsPlayed, Attacked = side.Attacked, DrewFromEmpty = side.DrewFromEmpty, ReturnTrashy = side.ReturnTrashy };
        copy.Deck.AddRange(side.Deck);
        copy.Hand.AddRange(side.Hand);
        copy.Grave.AddRange(side.Grave);
        Array.Copy(side.Mana, copy.Mana, side.Mana.Length);
        foreach (var piece in side.Field)
        {
            copy.Field.Add(new DuelPiece
            {
                Uid = piece.Uid,
                Card = piece.Card,
                Controller = piece.Controller,
                Tapped = piece.Tapped,
                Sick = piece.Sick,
                Damage = piece.Damage,
                PowerUntilEnd = piece.PowerUntilEnd,
                ToughUntilEnd = piece.ToughUntilEnd,
                PreventUntilEnd = piece.PreventUntilEnd,
                UntargetableUntilEnd = piece.UntargetableUntilEnd,
                Attacking = piece.Attacking,
                WasBlocked = piece.WasBlocked,
                Blocking = piece.Blocking,
                EnteredThisTurn = piece.EnteredThisTurn,
                HeartUsed = piece.HeartUsed,
                BlondeUsed = piece.BlondeUsed,
                AttackBonusUsed = piece.AttackBonusUsed,
                Shield = piece.Shield,
            });
        }

        return copy;
    }

    private static StackItem CopyItem(StackItem item) => new()
    {
        Seat = item.Seat,
        Card = item.Card,
        TargetUid = item.TargetUid,
        GraveIndex = item.GraveIndex,
        PaidLife = item.PaidLife,
        AltCost = item.AltCost,
        Countered = item.Countered,
    };

    public string PhaseName => Phase switch
    {
        DuelPhase.Untap => "Untap",
        DuelPhase.Upkeep => "Upkeep",
        DuelPhase.Draw => "Draw",
        DuelPhase.Main => "Main",
        DuelPhase.Attackers => "Assign attackers",
        DuelPhase.AttackEffects => "Fast effects",
        DuelPhase.Blockers => "Assign defenders",
        DuelPhase.BlockEffects => "Fast effects",
        DuelPhase.Damage => "Damage prevention",
        DuelPhase.Discard => "Discard",
        DuelPhase.End => "End of turn",
        DuelPhase.Heal => "Heal creatures",
        _ => "Game over",
    };

    public bool CanAct(int seat)
    {
        return Winner == null && !DrawGame && Prompt == null && !declaring && Priority == seat
            && Phase is not DuelPhase.Untap and not DuelPhase.Heal and not DuelPhase.Over;
    }

    public int PowerOf(DuelPiece piece)
    {
        var power = BasePower(piece) + piece.PowerUntilEnd;
        if (HasFixer(piece.Controller) && piece.Card.Kind == DuelKind.Creature)
            power += 1;
        if (HasStandard(piece.Controller) && piece.Card.Kind == DuelKind.Creature)
            power += 1;
        if (piece.Card.Pet && HasOtherHeart(piece))
            power += 1;
        return Math.Max(0, power);
    }

    public int ToughnessOf(DuelPiece piece)
    {
        var toughness = BaseToughness(piece) + piece.ToughUntilEnd;
        if (HasFixer(piece.Controller) && piece.Card.Kind == DuelKind.Creature)
            toughness += 1;
        if (piece.Card.Pet && HasOtherHeart(piece))
            toughness += 1;
        if (piece.Card.Token)
            toughness += KinaCount(piece.Controller);
        return toughness;
    }

    private int BasePower(DuelPiece piece)
    {
        return piece.Card.Key == "kiku" ? 2 + OtherSummons(piece) : piece.Card.Power;
    }

    private int BaseToughness(DuelPiece piece)
    {
        return piece.Card.Key == "kiku" ? 2 + OtherSummons(piece) : piece.Card.Toughness;
    }

    private int OtherSummons(DuelPiece piece)
    {
        return Sides[piece.Controller].Field.Count(other => other.Card.Kind == DuelKind.Creature && other.Uid != piece.Uid);
    }

    public string ManaText(int seat)
    {
        var mana = Sides[seat].Mana;
        return "D" + mana[0] + " I" + mana[1] + " A" + mana[2] + " P" + mana[3] + " K" + mana[4];
    }

    public bool PlayLand(int seat, int hand)
    {
        previews?.Clear();
        if (!CanAct(seat) || seat != Turn || Phase != DuelPhase.Main || Stack.Count > 0 || waiting != null)
            return Fail("A land can be played only during your main phase, and not during an attack.");
        var side = Sides[seat];
        if (side.LandsPlayed >= 1)
            return Fail("You already played a land this turn.");
        if (!TakeHand(seat, hand, out var card) || card.Kind != DuelKind.Land)
            return Fail("That is not a land in your hand.");
        side.LandsPlayed++;
        Enter(seat, card, sick: false);
        Note(side.Name + " plays " + card.Title + ".");
        Priority = seat;
        passes = 0;
        BuryDead();
        return true;
    }

    public bool TapLand(int seat, int uid)
    {
        previews?.Clear();
        if (!CanAct(seat) && !(declaring && Priority == seat))
        {
            if (Winner != null || Prompt != null || Priority != seat || declaring)
                return Fail("You cannot draw essence now.");
        }

        if (Winner != null || Prompt != null || Priority != seat)
            return Fail("You cannot draw essence now.");
        var piece = Find(uid);
        if (piece == null || piece.Controller != seat || piece.Card.Kind != DuelKind.Land || piece.Tapped || piece.Card.LandColor == null)
            return Fail("That land cannot be tapped for essence.");
        piece.Tapped = true;
        Sides[seat].Mana[(int)piece.Card.LandColor.Value]++;
        Note(Sides[seat].Name + " taps " + piece.Card.Title + ".");
        passes = 0;
        return true;
    }

    public bool Cast(int seat, int hand, bool alt = false)
    {
        previews?.Clear();
        if (Prompt != null || Winner != null || Priority != seat || declaring)
            return Fail("You cannot cast now.");
        if (hand < 0 || hand >= Sides[seat].Hand.Count)
            return Fail("That card is not in your hand.");
        var card = Sides[seat].Hand[hand];
        if (card.Kind == DuelKind.Land)
            return PlayLand(seat, hand);
        if (!CanCastTiming(seat, card))
            return Fail(card.Title + " cannot be cast now.");
        if (card.Key == "i-told-you-so" && waiting == null && Stack.Count == 0)
            return Fail("I Told you so needs a spell to interrupt.");
        if (alt && card.Key is not "shia-unleashed" and not "kiku-ascendant" and not "vix-no-holding-back")
            return Fail("That card has no alternate cost.");
        if (alt && card.Key == "shia-unleashed" && !CanAltUnleashed(seat))
            return Fail("You need Blonde and Trashy Pet in play.");
        if (alt && card.Key == "kiku-ascendant" && !CanAltAscendant(seat))
            return Fail("You need Kiku in play.");
        if (alt && card.Key == "vix-no-holding-back" && !CanAltVix(seat))
            return Fail("You need Vix, Come On! in play.");
        if (!alt && !CanPay(seat, card.Cost))
            return Fail("You cannot pay " + card.Cost.Words() + ".");
        if (NeedsTarget(card) && TargetsFor(seat, card).Count == 0)
            return Fail(card.Title + " has no legal target.");

        pending = "cast";
        pendingCard = card;
        pendingHand = hand;
        pendingAlt = alt;
        if (NeedsTarget(card))
        {
            Prompt = new DuelPrompt { Seat = seat, Text = "Choose a target for " + card.Title + ".", Choices = TargetsFor(seat, card) };
            return true;
        }

        return FinishCast(seat, -1, -1);
    }

    public bool BeginAttack(int seat)
    {
        previews?.Clear();
        if (!CanAct(seat) || seat != Turn || Phase != DuelPhase.Main || Stack.Count > 0)
            return Fail("You may announce an attack only during your main phase.");
        if (Sides[seat].Attacked)
            return Fail("You cannot attack more than once per turn.");
        EmptyMana();
        CheckLife();
        if (Winner != null || DrawGame)
            return true;
        Sides[seat].Attacked = true;
        Phase = DuelPhase.Attackers;
        declaring = true;
        Priority = seat;
        passes = 0;
        Note(Sides[seat].Name + " announces an attack.");
        return true;
    }

    public bool DeclareAttack(int seat, int uid)
    {
        previews?.Clear();
        if (Phase != DuelPhase.Attackers || seat != Turn || Prompt != null || !declaring)
            return Fail("Attackers are chosen right after the attack is announced.");
        var piece = Find(uid);
        if (piece == null || piece.Controller != seat || piece.Card.Kind != DuelKind.Creature)
            return Fail("That Summon cannot attack.");
        if (piece.Attacking)
        {
            piece.Attacking = false;
            piece.Tapped = false;
            return true;
        }

        if (piece.Sick)
            return Fail(piece.Card.Title + " entered this turn. It can block, but it cannot attack yet.");
        if (piece.Tapped)
            return Fail(piece.Card.Title + " is tapped and cannot attack.");
        if (OpponentHas(1 - seat, "mistress-time"))
            return Fail("Mistress time: those Summons can't attack.");
        piece.Attacking = true;
        piece.Tapped = true;
        if (piece.Card.Key == "grouchy-pet" && !piece.AttackBonusUsed)
        {
            piece.AttackBonusUsed = true;
            piece.PowerUntilEnd += 1;
        }

        Note(Sides[seat].Name + " attacks with " + piece.Card.Title + ".");
        return true;
    }

    public bool DeclareBlock(int seat, int blockerUid, int attackerUid)
    {
        previews?.Clear();
        if (Phase != DuelPhase.Blockers || seat == Turn || Prompt != null || !declaring)
            return Fail("Defenders are assigned by the defending player.");
        var blocker = Find(blockerUid);
        var attacker = Find(attackerUid);
        if (blocker == null || blocker.Controller != seat || blocker.Card.Kind != DuelKind.Creature || blocker.Tapped)
            return Fail("That Summon cannot defend.");
        if (attacker == null || !attacker.Attacking || attacker.Controller == seat)
            return Fail("That Summon is not attacking.");
        if (blocker.Blocking >= 0 && blocker.Blocking != attackerUid)
            return Fail("One Summon cannot block two attackers.");
        if (blocker.Blocking == attackerUid)
        {
            blocker.Blocking = -1;
            if (!Sides[1 - seat].Field.Any(piece => piece.Blocking == attackerUid))
                attacker.WasBlocked = false;
            return true;
        }

        blocker.Blocking = attackerUid;
        attacker.WasBlocked = true;
        Note(blocker.Card.Title + " blocks " + attacker.Card.Title + ".");
        return true;
    }

    public bool Pass(int seat)
    {
        previews?.Clear();
        if (Winner != null || DrawGame)
            return Fail("The game is over.");
        if (Prompt != null)
            return Fail("Answer the prompt first.");
        if (declaring && Phase == DuelPhase.Attackers && seat == Turn)
            return ConfirmAttackers(seat);
        if (declaring && Phase == DuelPhase.Blockers && seat != Turn)
            return ConfirmBlockers(seat);
        if (Priority != seat)
            return Fail("Your opponent has the chance to act.");

        passes++;
        if (!quietPass)
            Note(Sides[seat].Name + " passes.");
        if (passes < 2)
        {
            Priority = 1 - seat;
            SkipIdle();
            return true;
        }

        passes = 0;
        if (waiting != null)
        {
            var spell = waiting;
            waiting = null;
            if (!spell.Countered)
                Settle(spell);
            BuryDead();
            if (Winner == null && !DrawGame)
                GivePriority(Turn);
            return true;
        }

        if (Stack.Count > 0)
        {
            ResolveChain();
            BuryDead();
            if (Winner == null && !DrawGame)
                GivePriority(Turn);
            return true;
        }

        AdvancePhase();
        return true;
    }

    public bool Choose(int seat, string choice)
    {
        previews?.Clear();
        if (Prompt == null || Prompt.Seat != seat)
            return Fail("There is nothing to choose.");
        if (Prompt.Choices.All(item => item.Id != choice))
            return Fail("That choice is not available.");

        if (choice.StartsWith("target:", StringComparison.Ordinal) && int.TryParse(choice["target:".Length..], out var uid))
        {
            Prompt = null;
            if (pending == "apprentice")
                return FinishApprentice(seat, uid);
            return FinishCast(seat, uid, -1);
        }

        if (choice.StartsWith("grave:", StringComparison.Ordinal) && int.TryParse(choice["grave:".Length..], out var grave))
        {
            Prompt = null;
            return FinishCast(seat, -1, grave);
        }

        if (choice is "life" or "nolife")
        {
            Prompt = null;
            return FinishCast(seat, pendingTarget, -1, paidLife: choice == "life", lifeDecided: Practice);
        }

        if (choice.StartsWith("discard:", StringComparison.Ordinal) && int.TryParse(choice["discard:".Length..], out var discard))
            return Discard(seat, discard);

        if (choice is "blonde:yes" or "blonde:no")
        {
            Prompt = null;
            if (choice == "blonde:yes")
                UseBlonde(seat);
            return true;
        }

        return Fail("That choice does nothing.");
    }

    public bool CanPlayLand(int seat, int hand)
    {
        return CanAct(seat) && seat == Turn && Phase == DuelPhase.Main && Stack.Count == 0 && waiting == null
            && Sides[seat].LandsPlayed < 1 && hand >= 0 && hand < Sides[seat].Hand.Count && Sides[seat].Hand[hand].Kind == DuelKind.Land;
    }

    public bool CanCastNow(int seat, int hand)
    {
        if (Prompt != null || Winner != null || Priority != seat || declaring || hand < 0 || hand >= Sides[seat].Hand.Count)
            return false;
        var card = Sides[seat].Hand[hand];
        if (card.Kind == DuelKind.Land)
            return CanPlayLand(seat, hand);
        if (card.Key == "i-told-you-so" && waiting == null && Stack.Count == 0)
            return false;
        return CanCastTiming(seat, card) && CanPay(seat, card.Cost) && (!NeedsTarget(card) || TargetsFor(seat, card).Count > 0);
    }

    public bool ActivateHeart(int seat, int uid)
    {
        previews?.Clear();
        if (!CanAct(seat) || seat != Turn || Phase != DuelPhase.Main || Stack.Count > 0 || waiting != null)
            return Fail("The Heart can be used only during your main phase.");
        var piece = Find(uid);
        if (piece == null || piece.Controller != seat || piece.Card.Key != "the-heart" || piece.HeartUsed)
            return Fail("The Heart cannot be used.");
        piece.HeartUsed = true;
        var side = Sides[seat];
        var pets = side.Grave.Where(card => card.Pet).ToList();
        foreach (var card in pets)
        {
            side.Grave.Remove(card);
            side.Hand.Add(card);
        }

        Note(side.Name + " returns " + pets.Count + " Pet cards with The Heart.");
        Priority = 1 - seat;
        passes = 0;
        SkipIdle();
        return true;
    }

    private bool FinishCast(int seat, int targetUid, int graveIndex, bool paidLife = false, bool lifeDecided = false)
    {
        if (pending != "cast" || pendingCard == null)
            return Fail("There is no spell waiting.");
        var card = pendingCard;
        var hand = pendingHand;
        var alt = pendingAlt;
        // Declining the optional expense must finish the cast in practice.
        // Preserve v4 online replay until all peers can change that rule together.
        if (!lifeDecided && (card.Key is "hurty-fangy" or "vix-totally-worth-it") && Prompt == null && !paidLife && targetUid >= 0)
        {
            var worth = card.Key == "vix-totally-worth-it";
            var lifeCost = worth ? 3 : 2;
            if (Sides[seat].Life > lifeCost)
            {
                pendingTarget = targetUid;
                Prompt = new DuelPrompt
                {
                    Seat = seat,
                    Text = worth ? "Pay 3 life so Totally Worth It deals 6?" : "Pay 2 life so Hurty Fangy deals 4?",
                    Choices =
                    [
                        new DuelChoice { Id = "life", Label = worth ? "Pay 3 life" : "Pay 2 life" },
                        new DuelChoice { Id = "nolife", Label = worth ? "Deal 4" : "Deal 3" },
                    ],
                };
                return true;
            }
        }

        if (hand < 0 || hand >= Sides[seat].Hand.Count || !ReferenceEquals(Sides[seat].Hand[hand], card))
            return Fail("That spell left your hand.");
        if (paidLife)
        {
            var lifeCost = card.Key == "vix-totally-worth-it" ? 3 : 2;
            if (Sides[seat].Life <= lifeCost)
                return Fail("You cannot pay " + lifeCost + " life.");
            Sides[seat].Life -= lifeCost;
        }

        if (alt && card.Key == "kiku-ascendant")
            SacrificeOne(seat, "Kiku");
        else if (alt && card.Key == "vix-no-holding-back")
            SacrificeOne(seat, "Vix, Come On!");
        else if (alt)
            SacrificeNamed(seat, "Blonde", "Trashy Pet");
        else if (!Pay(seat, card.Cost))
            return Fail("You cannot pay for " + card.Title + ".");

        Sides[seat].Hand.RemoveAt(hand);
        var item = new StackItem
        {
            Seat = seat,
            Card = card,
            TargetUid = targetUid,
            GraveIndex = graveIndex,
            PaidLife = paidLife,
            AltCost = alt,
        };
        Note(Sides[seat].Name + " casts " + card.Title + ".");
        pending = "";
        pendingCard = null;

        if (card.Kind == DuelKind.Interrupt)
        {
            ResolveInterrupt(item);
            AfterSpell(seat);
            return true;
        }

        waiting = item;
        TryBlonde(1 - seat, item);
        AfterSpell(seat);
        return true;
    }

    private void AfterSpell(int seat)
    {
        passes = 0;
        Priority = 1 - seat;
        BuryDead();
        SkipIdle();
    }

    private void ResolveInterrupt(StackItem item)
    {
        if (item.Card.Key == "i-told-you-so")
            ResolveCounter(item);
        else
            Sides[item.Seat].Grave.Add(item.Card);
    }

    private void TryBlonde(int seat, StackItem spell)
    {
        if (spell.Card.Key == "mistress-privilege" || spell.TargetUid < 0)
            return;
        var blonde = Sides[seat].Field.FirstOrDefault(piece => piece.Card.Key == "blonde" && !piece.BlondeUsed);
        var target = Find(spell.TargetUid);
        if (blonde == null || target == null || target.Controller != seat)
            return;
        Prompt = new DuelPrompt
        {
            Seat = seat,
            Text = "Blonde may counter " + spell.Card.Title + ".",
            Choices =
            [
                new DuelChoice { Id = "blonde:yes", Label = "Counter " + spell.Card.Title },
                new DuelChoice { Id = "blonde:no", Label = "Let it resolve" },
            ],
        };
    }

    private void UseBlonde(int seat)
    {
        var blonde = Sides[seat].Field.FirstOrDefault(piece => piece.Card.Key == "blonde" && !piece.BlondeUsed);
        if (blonde == null || waiting == null || waiting.Countered)
            return;
        blonde.BlondeUsed = true;
        waiting.Countered = true;
        Note("Blonde counters " + waiting.Card.Title + ".");
    }

    private void Settle(StackItem item)
    {
        if (item.Card.Fast)
        {
            Stack.Add(item);
            Note(item.Card.Title + " waits to take effect.");
            return;
        }

        ResolveItem(item);
    }

    private void ResolveChain()
    {
        while (Stack.Count > 0)
        {
            var item = Stack[^1];
            Stack.RemoveAt(Stack.Count - 1);
            if (!item.Countered)
                ResolveItem(item);
            else
                Sides[item.Seat].Grave.Add(item.Card);
        }
    }

    private void ResolveItem(StackItem item)
    {
        Note(item.Card.Title + " takes effect.");
        switch (item.Card.Key)
        {
            case "the-shank":
                ResolveShank(item);
                break;
            case "hurty-fangy":
                Sides[1 - item.Seat].Life -= item.PaidLife ? 4 : 3;
                Sides[item.Seat].Grave.Add(item.Card);
                Note("Hurty Fangy deals " + (item.PaidLife ? 4 : 3) + " damage.");
                CheckLife();
                break;
            case "vix-come-on":
                Enter(item.Seat, item.Card, sick: true);
                BurnOpponent(item.Seat, 1, item.Card.Title);
                break;
            case "vix-bring-a-friend":
                Enter(item.Seat, item.Card, sick: true);
                BurnOpponent(item.Seat, 1, item.Card.Title);
                break;
            case "vix-no-holding-back":
                Enter(item.Seat, item.Card, sick: true);
                BurnOpponent(item.Seat, 3, item.Card.Title);
                break;
            case "vix-right-now":
                BurnOpponent(item.Seat, 3, item.Card.Title);
                Sides[item.Seat].Grave.Add(item.Card);
                break;
            case "vix-got-carried-away":
                BurnOpponent(item.Seat, 3, item.Card.Title);
                Sides[item.Seat].Life -= 1;
                Note(Sides[item.Seat].Name + " loses 1 life.");
                Sides[item.Seat].Grave.Add(item.Card);
                CheckLife();
                break;
            case "vix-totally-worth-it":
                BurnOpponent(item.Seat, item.PaidLife ? 6 : 4, item.Card.Title);
                Sides[item.Seat].Grave.Add(item.Card);
                break;
            case "vix-excuse-me":
                ResolveExcuseMe(item);
                break;
            case "vix-again":
                Enter(item.Seat, item.Card, sick: false);
                break;
            case "mock-spark":
            case "mock-jab":
                var mockDamage = item.Card.Key == "mock-spark" ? 2 : 1;
                Sides[1 - item.Seat].Life -= mockDamage;
                Sides[item.Seat].Grave.Add(item.Card);
                Note(item.Card.Title + " deals " + mockDamage + " damage.");
                break;
            case "finger-snap":
                ResolveSnap(item);
                break;
            case "behave":
                foreach (var piece in Sides[item.Seat].Field.Where(piece => piece.Card.Pet))
                {
                    piece.PreventUntilEnd = true;
                    piece.UntargetableUntilEnd = true;
                }

                Sides[item.Seat].Grave.Add(item.Card);
                break;
            case "contingency-plan":
                ResolveContingency(item);
                break;
            case "shia-unleashed":
                Enter(item.Seat, item.Card, sick: true);
                FreeCastFromGrave(item.Seat);
                break;
            case "apprentice":
                Enter(item.Seat, item.Card, sick: true);
                BeginApprentice(item.Seat);
                break;
            case "kiku-ascendant":
                Enter(item.Seat, item.Card, sick: true);
                foreach (var piece in Sides[item.Seat].Field.Where(piece => piece.Card.Kind == DuelKind.Creature))
                {
                    piece.PowerUntilEnd += 1;
                    piece.ToughUntilEnd += 1;
                }

                Note("Kiku, Ascendant improves each Summon you control.");
                break;
            case "first-step":
                ResolvePump(item, 0, 2);
                break;
            case "earn-it":
                ResolveEarn(item);
                break;
            case "outgrow":
                ResolveOutgrow(item);
                break;
            case "ive-got-it":
                Enter(item.Seat, item.Card, sick: true);
                CreateToken(item.Seat, DuelDeck.OnIt(), 1);
                break;
            case "stay-close":
                CreateToken(item.Seat, DuelDeck.Gobbo(), 2);
                Sides[item.Seat].Grave.Add(item.Card);
                break;
            case "im-here":
                CreateToken(item.Seat, DuelDeck.Already(), 1);
                Sides[item.Seat].Grave.Add(item.Card);
                break;
            case "left-and-right":
                ResolveLeftAndRight(item);
                break;
            case "not-yet":
                ResolvePump(item, 0, 3);
                break;
            default:
                if (item.Card.Permanent)
                    Enter(item.Seat, item.Card, sick: item.Card.Kind == DuelKind.Creature);
                else
                    Sides[item.Seat].Grave.Add(item.Card);
                break;
        }
    }

    private void ResolveCounter(StackItem item)
    {
        var side = Sides[item.Seat];
        var controls = side.Field.Any(piece => piece.Card.Key is "blonde" or "trashy-pet" or "shia-unleashed");
        var target = waiting ?? (Stack.Count > 0 ? Stack[^1] : null);
        if (controls && target != null && target.Card.Key != "mistress-privilege")
        {
            target.Countered = true;
            if (waiting == target)
            {
                Sides[target.Seat].Grave.Add(target.Card);
                waiting = null;
            }

            DrawOne(item.Seat);
            Note("I Told you so counters " + target.Card.Title + ".");
        }
        else
            Note("I Told you so does nothing.");
        side.Grave.Add(item.Card);
    }

    private void ResolveShank(StackItem item)
    {
        var target = Find(item.TargetUid);
        if (target != null && target.EnteredThisTurn && target.Card.Kind == DuelKind.Creature && !target.UntargetableUntilEnd)
            Bury(target);
        Sides[item.Seat].Grave.Add(item.Card);
    }

    private void ResolveSnap(StackItem item)
    {
        var target = Find(item.TargetUid);
        if (target != null && target.Card.Pet && target.Controller != item.Seat && !target.UntargetableUntilEnd)
        {
            foreach (var side in Sides)
                side.Field.Remove(target);
            target.Controller = item.Seat;
            target.Sick = true;
            target.Attacking = false;
            target.Blocking = -1;
            if (!Sides[item.Seat].Field.Contains(target))
                Sides[item.Seat].Field.Add(target);
            Note(Sides[item.Seat].Name + " gains control of " + target.Card.Title + ".");
        }

        Sides[item.Seat].Grave.Add(item.Card);
    }

    private void ResolveContingency(StackItem item)
    {
        var side = Sides[item.Seat];
        if (item.GraveIndex >= 0 && item.GraveIndex < side.Grave.Count && side.Grave[item.GraveIndex].Kind == DuelKind.Creature)
        {
            var card = side.Grave[item.GraveIndex];
            side.Grave.RemoveAt(item.GraveIndex);
            side.Hand.Add(card);
            Note(side.Name + " returns " + card.Title + ".");
        }

        side.Grave.Add(item.Card);
    }

    private void FreeCastFromGrave(int seat)
    {
        var side = Sides[seat];
        var card = side.Grave.FirstOrDefault(item => item.Kind is DuelKind.Instant or DuelKind.Sorcery);
        if (card == null)
            return;
        side.Grave.Remove(card);
        side.Hand.Add(card);
        Note(side.Name + " returns " + card.Title + " from the graveyard.");
    }

    private void BeginTurn(int seat)
    {
        Turn = seat;
        TurnNumber++;
        var side = Sides[seat];
        side.LandsPlayed = 0;
        side.Attacked = false;
        foreach (var piece in side.Field)
        {
            piece.Tapped = false;
            piece.Sick = false;
            piece.EnteredThisTurn = false;
            piece.BlondeUsed = false;
        }

        foreach (var other in Sides[1 - seat].Field)
            other.EnteredThisTurn = false;

        Phase = DuelPhase.Untap;
        Note(side.Name + "'s turn " + TurnNumber + ". Untap.");
        EmptyMana();
        Phase = DuelPhase.Upkeep;
        if (side.ReturnTrashy)
        {
            side.ReturnTrashy = false;
            var pet = side.Grave.FirstOrDefault(card => card.Key == "trashy-pet");
            if (pet != null)
            {
                side.Grave.Remove(pet);
                Enter(seat, pet, sick: true);
                Note("Trashy Pet returns to play.");
            }
        }

        var remains = side.Field.Count(piece => piece.Card.Key == "i-remain");
        if (remains > 0)
            CreateToken(seat, DuelDeck.Still(), remains);

        var again = side.Field.Count(piece => piece.Card.Key == "vix-again");
        if (again > 0 && Winner == null && !DrawGame)
            BurnOpponent(seat, again, "Again!");

        GivePriority(seat);
    }

    private void AdvancePhase()
    {
        EmptyMana();
        CheckLife();
        if (Winner != null || DrawGame)
            return;

        switch (Phase)
        {
            case DuelPhase.Upkeep:
                Phase = DuelPhase.Draw;
                Draw(Turn, 1);
                if (Sides[Turn].DrewFromEmpty)
                {
                    Lose(Turn);
                    return;
                }

                Note(Sides[Turn].Name + " draws.");
                GivePriority(Turn);
                break;
            case DuelPhase.Draw:
                Phase = DuelPhase.Main;
                Note("Main phase.");
                GivePriority(Turn);
                break;
            case DuelPhase.Main:
            case DuelPhase.AttackEffects:
            case DuelPhase.BlockEffects:
            case DuelPhase.Damage:
                if (Phase == DuelPhase.Damage)
                {
                    ResolveCombatDamage();
                    EmptyMana();
                    CheckLife();
                    if (Winner != null || DrawGame)
                        return;
                    ClearAttack();
                    Phase = DuelPhase.Main;
                    Note("Main phase.");
                    GivePriority(Turn);
                    break;
                }

                if (Phase == DuelPhase.AttackEffects)
                {
                    Phase = DuelPhase.Blockers;
                    Priority = 1 - Turn;
                    if (!Sides[1 - Turn].Field.Any(piece => piece.Card.Kind == DuelKind.Creature && !piece.Tapped))
                    {
                        Note("No defenders.");
                        ConfirmBlockers(1 - Turn);
                        break;
                    }

                    declaring = true;
                    Note("Assign defenders.");
                    break;
                }

                if (Phase == DuelPhase.BlockEffects)
                {
                    AssignCombatDamage();
                    Phase = DuelPhase.Damage;
                    Note("Damage is assigned. Prevent or redirect it now.");
                    GivePriority(Turn);
                    break;
                }

                Phase = DuelPhase.Discard;
                Note("Discard phase.");
                if (Sides[Turn].Hand.Count > 7)
                {
                    Prompt = new DuelPrompt { Seat = Turn, Text = "Discard down to seven cards.", Choices = HandChoices(Turn, "discard:") };
                    return;
                }

                GivePriority(Turn);
                break;
            case DuelPhase.Discard:
                Phase = DuelPhase.End;
                Note(Sides[Turn].Name + " is finished.");
                GivePriority(Turn);
                break;
            case DuelPhase.End:
                Phase = DuelPhase.Heal;
                Heal();
                break;
        }
    }

    private bool ConfirmAttackers(int seat)
    {
        declaring = false;
        if (!Sides[seat].Field.Any(piece => piece.Attacking))
        {
            Note("No attackers.");
            ClearAttack();
            Phase = DuelPhase.Main;
            GivePriority(Turn);
            return true;
        }

        Phase = DuelPhase.AttackEffects;
        Note("Fast effects may be used.");
        GivePriority(Turn);
        return true;
    }

    private bool ConfirmBlockers(int seat)
    {
        declaring = false;
        Phase = DuelPhase.BlockEffects;
        Note("Fast effects may be used.");
        GivePriority(Turn);
        return true;
    }

    private void AssignCombatDamage()
    {
        spoiledLife = 0;
        foreach (var attacker in Sides[Turn].Field.Where(piece => piece.Attacking).ToList())
        {
            var blockers = Sides[1 - Turn].Field.Where(piece => piece.Blocking == attacker.Uid).ToList();
            var power = PowerOf(attacker);
            if (!attacker.WasBlocked)
            {
                pendingCombat += power;
                if (attacker.Card.Key == "spoiled-pet" && power > 0)
                    spoiledLife += 1;
                Note(attacker.Card.Title + " deals " + power + " to " + Sides[1 - Turn].Name + ".");
                continue;
            }

            if (blockers.Count == 0)
            {
                Note(attacker.Card.Title + " is blocked, but the defender is gone. It deals no damage.");
                continue;
            }

            var remaining = power;
            for (var i = 0; i < blockers.Count; i++)
            {
                var blocker = blockers[i];
                var dealt = i == blockers.Count - 1 ? remaining : Math.Min(remaining, Math.Max(1, ToughnessOf(blocker) - blocker.Damage));
                if (blockers.Count == 1)
                    dealt = power;
                var stuck = Absorb(blocker, dealt);
                blocker.Damage += stuck;
                remaining -= dealt;
                Note(attacker.Card.Title + " deals " + stuck + " to " + blocker.Card.Title + ".");
                if (blocker.Card.Pet)
                    BoostNuri(blocker.Controller);
            }

            foreach (var blocker in blockers.Where(piece => !piece.Tapped))
            {
                var returned = Absorb(attacker, PowerOf(blocker));
                attacker.Damage += returned;
                Note(blocker.Card.Title + " deals " + returned + " to " + attacker.Card.Title + ".");
                if (attacker.Card.Pet)
                    BoostNuri(attacker.Controller);
            }
        }
    }

    private void ResolveCombatDamage()
    {
        foreach (var piece in Sides.SelectMany(side => side.Field))
        {
            if (piece.PreventUntilEnd)
                piece.Damage = 0;
        }

        Sides[1 - Turn].Life -= pendingCombat;
        if (spoiledLife > 0)
        {
            Sides[Turn].Life += spoiledLife;
            Note(Sides[Turn].Name + " gains " + spoiledLife + " life.");
            spoiledLife = 0;
        }

        pendingCombat = 0;
        BuryDead(true);
        Note("Damage resolves.");
    }

    private void Heal()
    {
        foreach (var piece in Sides.SelectMany(side => side.Field))
        {
            piece.Damage = 0;
            piece.PowerUntilEnd = 0;
            piece.ToughUntilEnd = 0;
            piece.PreventUntilEnd = false;
            piece.Shield = 0;
            piece.UntargetableUntilEnd = false;
            piece.Attacking = false;
            piece.WasBlocked = false;
            piece.Blocking = -1;
            piece.AttackBonusUsed = false;
        }

        EmptyMana();
        BuryDead();
        Note("Creatures heal.");
        BeginTurn(1 - Turn);
    }

    private bool Discard(int seat, int hand)
    {
        if (Phase != DuelPhase.Discard || Prompt?.Seat != seat)
            return Fail("You are not discarding.");
        if (hand < 0 || hand >= Sides[seat].Hand.Count)
            return Fail("That card is not in your hand.");
        var card = Sides[seat].Hand[hand];
        Sides[seat].Hand.RemoveAt(hand);
        Sides[seat].Grave.Add(card);
        if (Sides[seat].Hand.Count > 7)
        {
            Prompt = new DuelPrompt { Seat = seat, Text = "Discard down to seven cards.", Choices = HandChoices(seat, "discard:") };
            return true;
        }

        Prompt = null;
        GivePriority(Turn);
        return true;
    }

    private void CheckLife()
    {
        var dead0 = Sides[0].Life < 1;
        var dead1 = Sides[1].Life < 1;
        if (dead0 && dead1)
        {
            DrawGame = true;
            Phase = DuelPhase.Over;
            Prompt = null;
            Note("The game is a draw.");
            return;
        }

        if (dead0 || dead1)
            Lose(dead0 ? 0 : 1);
    }

    private void Lose(int seat)
    {
        Winner = 1 - seat;
        Phase = DuelPhase.Over;
        Prompt = null;
        Note(Sides[Winner.Value].Name + " wins.");
    }

    private void BuryDead(bool resolveCombat = false)
    {
        if (Phase == DuelPhase.Damage && !resolveCombat)
            return;
        var buried = true;
        while (buried)
        {
            buried = false;
            foreach (var side in Sides)
            {
                foreach (var piece in side.Field.ToList())
                {
                    if (piece.Card.Kind != DuelKind.Creature)
                        continue;
                    if (ToughnessOf(piece) <= 0 || piece.Damage >= ToughnessOf(piece))
                    {
                        Bury(piece);
                        buried = true;
                    }
                }
            }
        }
    }

    private void Bury(DuelPiece piece)
    {
        var side = Sides[piece.Controller];
        if (!side.Field.Remove(piece))
            return;
        if (piece.Card.Token)
            Note(piece.Card.Title + " ceases to exist.");
        else
        {
            side.Grave.Add(piece.Card);
            Note(piece.Card.Title + " is buried.");
        }
        if (piece.Card.Key == "trashy-pet")
            side.ReturnTrashy = true;
        foreach (var other in Sides.SelectMany(item => item.Field))
        {
            if (other.Blocking == piece.Uid)
                other.Blocking = -1;
        }
    }

    private void Enter(int seat, DuelCard card, bool sick)
    {
        Sides[seat].Field.Add(new DuelPiece
        {
            Uid = nextUid++,
            Card = card,
            Controller = seat,
            Sick = sick,
            EnteredThisTurn = true,
        });
    }

    private void ClearAttack()
    {
        foreach (var piece in Sides.SelectMany(side => side.Field))
        {
            piece.Attacking = false;
            piece.WasBlocked = false;
            piece.Blocking = -1;
        }
    }

    private void GivePriority(int seat)
    {
        declaring = false;
        Priority = seat;
        passes = 0;
        SkipIdle();
    }

    private void SkipIdle()
    {
        var guard = 0;
        while (guard++ < 8
            && Winner == null
            && !DrawGame
            && Prompt == null
            && !declaring
            && Priority != Turn
            && !HasResponse(Priority))
        {
            quietPass = true;
            var passed = Pass(Priority);
            quietPass = false;
            if (!passed)
                break;
        }
    }

    private bool HasResponse(int seat)
    {
        if (Priority != seat || Prompt != null || declaring)
            return true;

        for (var i = 0; i < Sides[seat].Hand.Count; i++)
        {
            if (Sides[seat].Hand[i].Fast && CanCastNow(seat, i))
                return true;
        }

        return false;
    }

    private bool CanCastTiming(int seat, DuelCard card)
    {
        if (Phase is DuelPhase.Untap or DuelPhase.Heal or DuelPhase.Over or DuelPhase.Attackers or DuelPhase.Blockers)
            return false;
        if (Phase == DuelPhase.Damage)
            return card.Key == "behave" || card.Kind == DuelKind.Interrupt;
        if (card.Fast)
            return Phase is DuelPhase.Upkeep or DuelPhase.Draw or DuelPhase.Main or DuelPhase.AttackEffects or DuelPhase.BlockEffects or DuelPhase.Discard or DuelPhase.End;
        return seat == Turn && Phase == DuelPhase.Main && Stack.Count == 0 && waiting == null;
    }

    private bool NeedsTarget(DuelCard card) => card.Key is "the-shank" or "finger-snap" or "hurty-fangy" or "contingency-plan" or "mock-spark" or "mock-jab" or "first-step" or "earn-it" or "outgrow" or "not-yet" or "vix-right-now" or "vix-got-carried-away" or "vix-totally-worth-it" or "vix-excuse-me";

    private List<DuelChoice> TargetsFor(int seat, DuelCard card)
    {
        var choices = new List<DuelChoice>();
        if (card.Key is "hurty-fangy" or "mock-spark" or "mock-jab" or "vix-right-now" or "vix-got-carried-away" or "vix-totally-worth-it")
        {
            choices.Add(new DuelChoice { Id = "target:" + (1000 + 1 - seat), Label = Sides[1 - seat].Name });
            return choices;
        }

        if (card.Key == "contingency-plan")
        {
            for (var i = 0; i < Sides[seat].Grave.Count; i++)
            {
                if (Sides[seat].Grave[i].Kind == DuelKind.Creature)
                    choices.Add(new DuelChoice { Id = "grave:" + i, Label = Sides[seat].Grave[i].Title });
            }

            return choices;
        }

        foreach (var piece in Sides.SelectMany(side => side.Field))
        {
            if (piece.UntargetableUntilEnd)
                continue;
            if (card.Key == "the-shank" && piece.Card.Kind == DuelKind.Creature && piece.EnteredThisTurn)
                choices.Add(new DuelChoice { Id = "target:" + piece.Uid, Label = piece.Card.Title });
            if (card.Key == "finger-snap" && piece.Card.Pet && piece.Controller != seat)
                choices.Add(new DuelChoice { Id = "target:" + piece.Uid, Label = piece.Card.Title });
            if (card.Key == "vix-excuse-me" && piece.Card.Kind == DuelKind.Creature && piece.Controller != seat)
                choices.Add(new DuelChoice { Id = "target:" + piece.Uid, Label = piece.Card.Title });
            if (card.Key is "first-step" or "earn-it" or "outgrow" or "not-yet" && piece.Card.Kind == DuelKind.Creature && piece.Controller == seat)
                choices.Add(new DuelChoice { Id = "target:" + piece.Uid, Label = piece.Card.Title });
        }

        return choices;
    }

    private bool CanPay(int seat, ManaCost cost)
    {
        var pool = (int[])Sides[seat].Mana.Clone();
        var lands = Sides[seat].Field.Where(piece => piece.Card.Kind == DuelKind.Land && !piece.Tapped && piece.Card.LandColor != null).ToList();
        return Spend(pool, cost, lands, pay: false);
    }

    private bool Pay(int seat, ManaCost cost)
    {
        var lands = Sides[seat].Field.Where(piece => piece.Card.Kind == DuelKind.Land && !piece.Tapped && piece.Card.LandColor != null).ToList();
        return Spend(Sides[seat].Mana, cost, lands, pay: true);
    }

    private static bool Spend(int[] pool, ManaCost cost, List<DuelPiece> lands, bool pay)
    {
        var need = new[] { cost.White, cost.Blue, cost.Black, cost.Red, cost.Green };
        var used = new bool[lands.Count];
        for (var color = 0; color < 5; color++)
        {
            while (need[color] > 0)
            {
                if (pool[color] > 0)
                {
                    pool[color]--;
                    need[color]--;
                    continue;
                }

                var index = -1;
                for (var i = 0; i < lands.Count; i++)
                {
                    if (!used[i] && lands[i].Card.LandColor == (ManaColor)color)
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0)
                    return false;
                used[index] = true;
                need[color]--;
            }
        }

        var generic = cost.Generic;
        for (var color = 0; color < 5 && generic > 0; color++)
        {
            var take = Math.Min(generic, pool[color]);
            pool[color] -= take;
            generic -= take;
        }

        for (var i = 0; i < lands.Count && generic > 0; i++)
        {
            if (used[i])
                continue;
            used[i] = true;
            generic--;
        }

        if (generic > 0)
            return false;
        if (!pay)
            return true;
        for (var i = 0; i < lands.Count; i++)
        {
            if (used[i])
                lands[i].Tapped = true;
        }

        return true;
    }

    private bool CanAltUnleashed(int seat)
    {
        return Sides[seat].Field.Any(piece => piece.Card.Title == "Blonde") && Sides[seat].Field.Any(piece => piece.Card.Title == "Trashy Pet");
    }

    private bool CanAltAscendant(int seat)
    {
        return Sides[seat].Field.Any(piece => piece.Card.Title == "Kiku");
    }

    private bool CanAltVix(int seat)
    {
        return Sides[seat].Field.Any(piece => piece.Card.Title == "Vix, Come On!");
    }

    private void BurnOpponent(int seat, int amount, string title)
    {
        Sides[1 - seat].Life -= amount;
        Note(title + " deals " + amount + " damage.");
        CheckLife();
    }

    private void ResolveExcuseMe(StackItem item)
    {
        var target = Find(item.TargetUid);
        if (target != null && target.Controller != item.Seat && target.Card.Kind == DuelKind.Creature && !target.UntargetableUntilEnd)
        {
            target.Damage += 3;
            Note(item.Card.Title + " deals 3 damage to " + target.Card.Title + ".");
        }

        Sides[item.Seat].Grave.Add(item.Card);
    }

    private void SacrificeOne(int seat, string title)
    {
        var piece = Sides[seat].Field.FirstOrDefault(item => item.Card.Title == title);
        if (piece != null)
            Bury(piece);
    }

    private void BeginApprentice(int seat)
    {
        var choices = Sides[seat].Field
            .Where(piece => piece.Card.Kind == DuelKind.Creature)
            .Select(piece => new DuelChoice { Id = "target:" + piece.Uid, Label = piece.Card.Title })
            .ToList();
        if (choices.Count == 0)
            return;
        if (choices.Count == 1)
        {
            FinishApprentice(seat, int.Parse(choices[0].Id["target:".Length..]));
            return;
        }

        pending = "apprentice";
        Prompt = new DuelPrompt { Seat = seat, Text = "Choose a Summon for Apprentice.", Choices = choices };
    }

    private bool FinishApprentice(int seat, int uid)
    {
        pending = "";
        var piece = Find(uid);
        if (piece != null && piece.Controller == seat && piece.Card.Kind == DuelKind.Creature)
        {
            piece.PowerUntilEnd += 1;
            piece.ToughUntilEnd += 1;
            Note(piece.Card.Title + " gets +1/+1 until end of turn.");
        }

        return true;
    }

    private void ResolvePump(StackItem item, int power, int toughness)
    {
        var target = Find(item.TargetUid);
        if (target != null && target.Controller == item.Seat && target.Card.Kind == DuelKind.Creature && !target.UntargetableUntilEnd)
        {
            target.PowerUntilEnd += power;
            target.ToughUntilEnd += toughness;
            Note(target.Card.Title + " gets +" + power + "/+" + toughness + " until end of turn.");
        }

        Sides[item.Seat].Grave.Add(item.Card);
    }

    private void ResolveEarn(StackItem item)
    {
        var target = Find(item.TargetUid);
        if (target != null && target.Controller == item.Seat && target.Card.Kind == DuelKind.Creature && !target.UntargetableUntilEnd)
        {
            target.Shield += 3;
            Note(target.Card.Title + " ignores the next 3 damage this turn.");
        }

        Sides[item.Seat].Grave.Add(item.Card);
    }

    private void ResolveOutgrow(StackItem item)
    {
        var target = Find(item.TargetUid);
        if (target != null && target.Controller == item.Seat && target.Card.Kind == DuelKind.Creature)
        {
            Bury(target);
            Draw(item.Seat, 2);
            Note(Sides[item.Seat].Name + " outgrows " + target.Card.Title + ".");
        }

        Sides[item.Seat].Grave.Add(item.Card);
    }

    private int Absorb(DuelPiece piece, int amount)
    {
        if (amount <= 0 || piece.PreventUntilEnd)
            return piece.PreventUntilEnd ? 0 : amount;
        if (piece.Shield <= 0)
            return amount;
        var prevented = Math.Min(piece.Shield, amount);
        piece.Shield -= prevented;
        return amount - prevented;
    }

    private void SacrificeNamed(int seat, string first, string second)
    {
        foreach (var name in new[] { first, second })
        {
            var piece = Sides[seat].Field.FirstOrDefault(item => item.Card.Title == name);
            if (piece != null)
                Bury(piece);
        }
    }

    private bool HasFixer(int seat) => Sides[seat].Field.Any(piece => piece.Card.Key == "benevolent-micromanagement");

    private bool HasKina(int seat) => KinaCount(seat) > 0;

    private int KinaCount(int seat) => Sides[seat].Field.Count(piece => piece.Card.Key == "kina");

    private void CreateToken(int seat, DuelCard token, int count)
    {
        for (var i = 0; i < count; i++)
            Enter(seat, DuelDeck.TokenByKey(token.Key) ?? token, sick: true);
        if (count == 1)
            Note(Sides[seat].Name + " creates a " + token.Title + " token.");
        else if (count > 1)
            Note(Sides[seat].Name + " creates " + count + " " + token.Title + " tokens.");
    }

    private void ResolveLeftAndRight(StackItem item)
    {
        var before = Sides[item.Seat].Field.Select(piece => piece.Uid).ToHashSet();
        CreateToken(item.Seat, DuelDeck.Ginger(), 1);
        CreateToken(item.Seat, DuelDeck.Gobbo(), 2);
        if (HasKina(item.Seat))
        {
            foreach (var piece in Sides[item.Seat].Field.Where(piece => piece.Card.Token && !before.Contains(piece.Uid)))
            {
                piece.PowerUntilEnd += 1;
                piece.ToughUntilEnd += 1;
            }

            Note("Kina, Ever at Hand steadies the new tokens.");
        }

        Sides[item.Seat].Grave.Add(item.Card);
    }

    private bool HasStandard(int seat) => Sides[seat].Field.Any(piece => piece.Card.Key == "higher-standard");

    private bool HasOtherHeart(DuelPiece piece)
    {
        return Sides[piece.Controller].Field.Any(other => other.Card.Key == "the-heart" && other.Uid != piece.Uid);
    }

    private bool OpponentHas(int seat, string key) => Sides[seat].Field.Any(piece => piece.Card.Key == key);

    private void BoostNuri(int seat)
    {
        foreach (var piece in Sides[seat].Field.Where(item => item.Card.Key == "nuris-furry"))
        {
            piece.PowerUntilEnd += 2;
            piece.ToughUntilEnd += 2;
        }
    }

    private void Fill(int seat, DuelLoadout loadout)
    {
        Sides[seat].Deck.AddRange(loadout.Main);
        Shuffle(Sides[seat].Deck);
    }

    private void Shuffle(List<DuelCard> cards)
    {
        for (var i = cards.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
    }

    private void Draw(int seat, int count)
    {
        for (var i = 0; i < count; i++)
            DrawOne(seat);
    }

    private bool DrawOne(int seat)
    {
        var side = Sides[seat];
        if (side.Deck.Count == 0)
        {
            side.DrewFromEmpty = true;
            Note(side.Name + " cannot draw.");
            return false;
        }

        side.Hand.Add(side.Deck[0]);
        side.Deck.RemoveAt(0);
        return true;
    }

    private bool TakeHand(int seat, int hand, out DuelCard card)
    {
        card = null!;
        if (hand < 0 || hand >= Sides[seat].Hand.Count)
            return false;
        card = Sides[seat].Hand[hand];
        Sides[seat].Hand.RemoveAt(hand);
        return true;
    }

    private DuelPiece? Find(int uid) => Sides.SelectMany(side => side.Field).FirstOrDefault(piece => piece.Uid == uid);

    private List<DuelChoice> HandChoices(int seat, string prefix)
    {
        var choices = new List<DuelChoice>();
        for (var i = 0; i < Sides[seat].Hand.Count; i++)
            choices.Add(new DuelChoice { Id = prefix + i, Label = Sides[seat].Hand[i].Title });
        return choices;
    }

    private void EmptyMana()
    {
        foreach (var side in Sides)
            Array.Clear(side.Mana);
    }

    private bool Fail(string error)
    {
        LastError = error;
        return false;
    }

    private void Note(string line)
    {
        LastError = "";
        Log.Add(line);
        if (Log.Count > 48)
            Log.RemoveAt(0);
    }
}
