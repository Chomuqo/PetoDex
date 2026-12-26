using System;
using System.Linq;

namespace PetoDex;

internal static partial class DuelAi
{
    // Called only at practice declaration time. Snapshot public pieces once. No simulated
    // casts, deck inspection, RNG, or writes to the actual board while searching.
    private sealed class CombatPlan
    {
        private const int Win = 1_000_000;
        private const int SearchBudget = 18000;
        private readonly record struct Unit(int Id, int Power, int Health, int Shield,
            int Worth, int ReturnPower, bool Ready, bool Drains);

        private readonly Unit[] attackers, defenders;
        private readonly bool[] selected, chosen, fallen;
        private readonly int[] blocks, bestBlocks, counterOrder;
        private readonly int life, enemyLife, reserves, upkeep;
        private readonly bool attacking, canCounter;
        private int best = int.MinValue, worst, count;

        internal CombatPlan(DuelMatch match, bool attacking)
        {
            this.attacking = attacking;
            var offense = match.Sides[match.Turn];
            var defense = match.Sides[1 - match.Turn];
            life = offense.Life;
            enemyLife = defense.Life;
            canCounter = attacking && !offense.Field.Any(p => p.Card.Key == "mistress-time");
            upkeep = defense.Field.Count(p => p.Card.Key == "vix-again");
            reserves = offense.Field.Count(p => p.Card.Kind == DuelKind.Creature && !p.Tapped);
            Unit Read(DuelPiece p, bool willAttack)
            {
                int bonus = p.Card.Key == "grouchy-pet" ? 1 : 0;
                int power = match.PowerOf(p);
                int health = Math.Max(1, match.ToughnessOf(p) - p.Damage);
                int value = 4 + 2 * power + Math.Max(1, match.ToughnessOf(p)) + p.Card.Cost.Total;
                if (p.Card.Token) value -= 2;
                if (p.Card.Key == "trashy-pet") value = 3; // Comes back next upkeep.
                if (p.Card.Key is "the-heart" or "kina" or "blonde") value += 4;
                int next = Math.Max(0, power - p.PowerUntilEnd + bonus);
                if (willAttack && !p.AttackBonusUsed) power += bonus;
                return new Unit(p.Uid, power, health, p.PreventUntilEnd ? Win : p.Shield,
                    value, next, !p.Tapped && p.Blocking < 0, p.Card.Key == "spoiled-pet");
            }
            attackers = offense.Field.Where(p => p.Card.Kind == DuelKind.Creature &&
                    (attacking ? !p.Sick && !p.Tapped && !p.Attacking : p.Attacking))
                .Select(p => Read(p, attacking)).OrderByDescending(u => u.Power).ToArray();
            // Field order matters for damage distribution in a group block.
            defenders = defense.Field.Where(p => p.Card.Kind == DuelKind.Creature)
                .Select(p => Read(p, false)).ToArray();
            counterOrder = Enumerable.Range(0, defenders.Length)
                .OrderByDescending(i => defenders[i].ReturnPower).ToArray();
            selected = new bool[attackers.Length];
            chosen = new bool[attackers.Length];
            fallen = new bool[defenders.Length];
            blocks = new int[defenders.Length];
            bestBlocks = new int[blocks.Length];
            Array.Fill(blocks, -1);
            Array.Fill(bestBlocks, -1);
        }

        internal void Declare(DuelMatch match)
        {
            if (attackers.Length == 0) return;
            if (!attacking)
            {
                Array.Fill(selected, true);
                count = attackers.Length;
                Evaluate();
                for (int i = 0; i < bestBlocks.Length; i++)
                    if (bestBlocks[i] >= 0)
                        match.DeclareBlock(1, defenders[i].Id, attackers[bestBlocks[i]].Id);
                return;
            }

            if (attackers.Length <= 6)
            {
                // The empty set competes with every attack, including a sacrificial finish.
                for (int mask = 0; mask < (1 << attackers.Length); mask++)
                {
                    count = 0;
                    for (int i = 0; i < attackers.Length; i++)
                    {
                        selected[i] = (mask & (1 << i)) != 0;
                        if (selected[i]) count++;
                    }
                    Evaluate();
                }
            }
            else
            {
                // Token boards must stay bounded. Try strong groups, then the entire field.
                Evaluate();
                for (int i = 0; i < attackers.Length; i++)
                {
                    selected[i] = true;
                    count++;
                    if (count <= 8 || count == attackers.Length || count == attackers.Length - 1 ||
                        count == attackers.Length / 2) Evaluate();
                }
            }
            for (int i = 0; i < chosen.Length; i++)
                if (chosen[i]) match.DeclareAttack(1, attackers[i].Id);
        }

        private void Evaluate()
        {
            worst = int.MaxValue;
            Array.Fill(blocks, -1);
            // Enumerate every legal block (including multiple defenders on one target)
            // on small boards. Bound the complete turn, not each individual attack.
            long cost = attacking ? 1 << Math.Min(attackers.Length, 6) : 1;
            foreach (var u in defenders)
                if (u.Ready && (cost *= count + 1) > SearchBudget) break;
            if (count == 0) Assess();
            else if (cost <= SearchBudget && defenders.Length <= 10 && attackers.Length <= 10)
                SearchBlocks(0);
            else
            {
                Assess();
                AssignLargeBoard();
                Assess();
            }
            if (attacking && worst > best)
            {
                best = worst;
                selected.CopyTo(chosen, 0);
            }
        }

        private void SearchBlocks(int index)
        {
            if (attacking && worst <= best) return;
            if (index == blocks.Length) { Assess(); return; }
            blocks[index] = -1;
            SearchBlocks(index + 1);
            if (!defenders[index].Ready) return;
            for (int j = 0; j < attackers.Length; j++)
            {
                if (!selected[j]) continue;
                blocks[index] = j;
                SearchBlocks(index + 1);
            }
            blocks[index] = -1;
        }

        private void AssignLargeBoard()
        {
            int incoming = 0;
            for (int j = 0; j < attackers.Length; j++)
                if (selected[j]) incoming += attackers[j].Power;
            for (int j = 0; j < attackers.Length; j++)
            {
                if (!selected[j]) continue;
                var a = attackers[j];
                int pick = -1, value = int.MinValue;
                for (int i = 0; i < defenders.Length; i++)
                {
                    var b = defenders[i];
                    if (!b.Ready || blocks[i] != -1) continue;
                    int score = (b.Power >= a.Health + a.Shield ? a.Worth : 0)
                        - (a.Power >= b.Health + b.Shield ? b.Worth : 0);
                    if (score > value) { value = score; pick = i; }
                }
                if (pick != -1 && (incoming >= enemyLife || value >= 0))
                {
                    blocks[pick] = j;
                    incoming -= a.Power;
                }
            }
        }

        // Score from the attacking seat. The defender takes the least favorable reply.
        // This is a visible-board estimate. Hidden responses and future draws are unknown.
        private void Assess()
        {
            Array.Clear(fallen);
            int damage = 0, heal = 0, trades = 0;
            for (int j = 0; j < attackers.Length; j++)
            {
                if (!selected[j]) continue;
                var a = attackers[j];
                int remaining = a.Power, retaliation = 0;
                int last = Array.LastIndexOf(blocks, j);
                for (int i = 0; i <= last; i++)
                {
                    if (blocks[i] != j) continue;
                    var b = defenders[i];
                    int assigned = i == last ? remaining : Math.Min(remaining, b.Health);
                    if (assigned >= b.Health + b.Shield)
                    {
                        trades += b.Worth;
                        fallen[i] = true;
                    }
                    // Earlier blockers are assigned remaining toughness before prevention.
                    remaining -= assigned;
                    retaliation += b.Power;
                }
                if (last < 0)
                {
                    damage += a.Power;
                    if (a.Drains && a.Power > 0) heal++;
                }
                else if (retaliation >= a.Health + a.Shield) trades -= a.Worth;
            }
            int score = 4 * trades + (enemyLife <= 6 ? 14 : 8) * damage + 7 * heal - count;
            if (damage >= enemyLife) score += Win;
            else if (attacking)
            {
                // Their tapped/sick pieces untap next turn. Our new pieces can block.
                int back = upkeep, held = reserves - count;
                if (canCounter)
                    foreach (int i in counterOrder)
                        if (!fallen[i] && held-- <= 0) back += defenders[i].ReturnPower;
                if (back >= life + heal) score -= Win;
                else score -= (life + heal - back <= 3 ? 6 : 2) * back;
            }
            if (score >= worst) return;
            worst = score;
            if (!attacking) blocks.CopyTo(bestBlocks, 0);
        }
    }
}
