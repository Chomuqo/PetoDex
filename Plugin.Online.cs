using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PetoDex;

public sealed partial class Plugin
{
    // Only the framework thread mutates these fields. One reader, one independent write.
    private CancellationTokenSource? duelReader;
    private long duelEpoch, nextReadMs, preferSingleUntilMs;
    private bool needsReconcile;
#if SHIA_FINAL
    private int terminalSeq = -1;
#endif
#if SHIA_BURST
    private bool burstCapable;
#endif
    private bool terminalConfirmed;
    private static long Clock => Environment.TickCount64;
    private bool Current(long epoch) => !lifetime.IsCancellationRequested && epoch == duelEpoch;
    private bool Finished => duelWire.Match is { Winner: not null } or { DrawGame: true };

    private void InterruptDuelRead()
    {
        var old = duelReader;
        duelReader = null;
        old?.Cancel(); // Each owner disposes its source in finally.
    }

    private void ClearLocalDuel(string message = "")
    {
        ++duelEpoch;
        InterruptDuelRead();
        pairSession = null;
        pairPartner = announcedKey = duelWire.Partner = "";
        needsReconcile = pairBusy = terminalConfirmed = false;
#if SHIA_FINAL
        terminalSeq = -1;
#endif
#if SHIA_BURST
        burstCapable = false;
#endif
        nextReadMs = 0;
        duelWire.Clear(message);
        PairStore.Clear();
    }

    private void StartOnlineDuel() => BeginLobby(null);
    private void JoinOnlineDuel(string code) => BeginLobby(code);

    private void BeginLobby(string? code)
    {
        if (pairBusy || duelWire.Busy) return;
        if (string.IsNullOrWhiteSpace(identityCardId))
        {
            duelWire.Notice = "Find your card first.";
            return;
        }
        var prior = pairSession;
        var deck = LocalDuelDeck();
        ClearLocalDuel(code == null ? "Opening a lobby…" : "Joining…");
        duelWire.Busy = pairBusy = true;
        _ = EnterLobbyAsync(duelEpoch, prior, deck, code, lifetime.Token);
    }

    private async Task EnterLobbyAsync(long epoch, string? prior, string deck, string? code, CancellationToken ct)
    {
        try
        {
            if (prior != null) await pairing.LeaveAsync(prior, ct);
            if (!Current(epoch)) return;
            var created = code == null ? await pairing.CreateAsync(deck, ct) : null;
            var session = created?.Token ?? await pairing.JoinAsync(code!, deck, ct);
            bool adopted = false;
            await OnFramework(() =>
            {
                if (!Current(epoch) || !duelOpen) return;
                adopted = true;
                PairStore.Save(session);
                pairSession = session;
                duelWire.Code = created?.Code ?? "";
                duelWire.Notice = created == null ? "Joined. Waiting for both cards." : "Give this code to the other player.";
                duelWire.Busy = pairBusy = false;
                TickDuel(); // One announcement and one scheduled read, sharing the same clock.
            });
            if (!adopted && !ct.IsCancellationRequested)
                await pairing.LeaveAsync(session, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (!Current(epoch)) return;
                duelWire.Notice = ex is InvalidOperationException ? ex.Message : "Could not reach the lobby server.";
            });
        }
        finally
        {
            await OnFramework(() =>
            {
                if (Current(epoch) && pairBusy)
                    duelWire.Busy = pairBusy = false;
            });
        }
    }

    private void LeaveLobby()
    {
        var session = pairSession;
        ClearLocalDuel();
        if (session != null) _ = LeaveOldSessionAsync(session, lifetime.Token);
    }

    private async Task LeaveOldSessionAsync(string session, CancellationToken ct)
    {
        try { await pairing.LeaveAsync(session, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { Log.Warning("PetoDex could not leave the previous lobby cleanly."); }
    }

    private void TickDuel()
    {
        if (!duelOpen || pairSession == null || duelReader != null || pairBusy ||
            duelWire.Busy || terminalConfirmed || Clock < nextReadMs) return;

        var reader = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        duelReader = reader;
        _ = ReadDuelAsync(pairSession, duelEpoch, reader);
    }

    private bool OwnsRead(long epoch, CancellationTokenSource reader) =>
        Current(epoch) && ReferenceEquals(reader, duelReader) && !reader.IsCancellationRequested && duelOpen;

    private async Task ReadDuelAsync(string session, long epoch, CancellationTokenSource reader)
    {
        var ct = reader.Token;
        bool streaming = false;
        nextReadMs = Clock + (duelWire.Live ? 1000 : 2000);
        try
        {
            // Identity is read synchronously on the game thread, only on a due poll.
            var card = identityCardId;
            var player = Objects.LocalPlayer;
            if (!string.IsNullOrWhiteSpace(card) && player != null)
            {
                var name = player.Name.ToString()?.Trim() ?? "";
                var world = player.HomeWorld.ValueNullable?.Name.ToString() ?? "";
                var key = card + "@" + name + "@" + world;
                if (name.Length > 0 && world.Length > 0 && announcedKey != key)
                {
                    await pairing.AnnounceAsync(session, card, NameOf(card), name, world, ct);
                    await OnFramework(() => { if (OwnsRead(epoch, reader)) announcedKey = key; });
                }
            }

            long start = Clock;
            await OnFramework(() =>
            {
                if (!OwnsRead(epoch, reader)) return;
                start = Clock;
                nextReadMs = start + (duelWire.Live ? 1000 : 2000);
#if SHIA_BURST
                streaming = burstCapable && duelWire.Live && !Finished && !needsReconcile && start >= preferSingleUntilMs;
#endif
            });
            ct.ThrowIfCancellationRequested();

            async Task<bool> Apply(PairingClient.DuelTable? table, int index)
            {
                bool more = false;
                await OnFramework(() =>
                {
                    if (!OwnsRead(epoch, reader)) return;
#if SHIA_BURST
                    if (table != null) burstCapable = table.BurstCapable;
#endif
                    if (table != null) AcceptDuelState(table);
                    if (!OwnsRead(epoch, reader)) return;
                    nextReadMs = start + 1000L * index + (duelWire.Live ? 1000 : 2000);
                    more = duelWire.Live && !Finished && !needsReconcile;
                });
                return more;
            }

            if (streaming)
            {
                var mode = await pairing.BurstAsync(session, Apply, ct);
                if (mode == PairingClient.ReadMode.SingleReply)
                    await OnFramework(() => { if (OwnsRead(epoch, reader)) preferSingleUntilMs = Clock + 60000; });
            }
            else
            {
                await Apply(await pairing.DuelStateAsync(session, ct), 0);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (!OwnsRead(epoch, reader)) return;
                if (ex is InvalidOperationException && ex.Message == "Pair again.")
                {
                    ClearLocalDuel("Lobby expired. Start a new online duel.");
                    return;
                }
                if (streaming)
                {
                    preferSingleUntilMs = Clock + 60000;
                    nextReadMs = Clock; // fall back once, no retry loop
                }
                else duelWire.Notice = "Could not reach the duel.";
            });
        }
        finally
        {
            await OnFramework(() => { if (ReferenceEquals(duelReader, reader)) duelReader = null; });
            reader.Dispose();
        }
    }

    private void AcceptDuelState(PairingClient.DuelTable table)
    {
        if (!table.Paired)
        {
            ClearLocalDuel("Lobby expired. Start a new online duel.");
            return;
        }
        if (table.Partner is { Name.Length: > 0, World.Length: > 0, CardId.Length: > 0 } partner)
        {
            var key = Key(partner.Name, partner.World);
            var existing = maps.FirstOrDefault(entry => entry.Key == key);
            if (existing == null || existing.CardId != partner.CardId)
            {
                maps.RemoveAll(entry => entry.Key == key);
                maps.Add(new MapEntry(partner.Name, partner.World, partner.CardId));
                SaveMaps();
            }
            pairPartner = partner.CardName;
        }
        duelWire.Partner = pairPartner;
        if (duelWire.Notice is "Could not reach the duel." or "Checking the last move…")
            duelWire.Notice = "";
        needsReconcile = false;
        if (table.Status != "active")
        {
            duelWire.ReadLobby(table);
            // A waiting code cannot be claimed after the server reports expiry.
            // Keep the existing Leave control available, but stop the idle timer.
            if (table.Status == "lobby" && !table.Seated && string.IsNullOrEmpty(table.Code))
                terminalConfirmed = true;
            return;
        }
        if (!duelWire.Start(table))
        {
            needsReconcile = true;
            return;
        }
#if SHIA_FINAL
        // Two matching, complete terminal snapshots. Never close the lobby on behalf of the opponent.
        if (Finished && table.Actions.Count > 0 && table.Actions[^1].Seq == duelWire.Applied)
        {
            terminalConfirmed = terminalSeq == duelWire.Applied;
            terminalSeq = duelWire.Applied;
        }
        else terminalSeq = -1;
#endif
    }

    private bool SendDuelMove(DuelMove move)
    {
        if (pairSession == null || pairBusy || duelWire.Busy || needsReconcile || Finished ||
            duelWire.Match == null || move.Seq != duelWire.Applied + 1) return false;
        if (!duelWire.Match.Allows(move, out var refused))
        {
            duelWire.Notice = refused.Length > 0 ? refused : "That move is not legal now.";
            return false;
        }
        // Immediately prioritize a move. Old read callbacks cannot replace the move result.
        InterruptDuelRead();
        duelWire.Busy = true;
        _ = SendDuelMoveAsync(pairSession, duelEpoch, move, lifetime.Token);
        return true;
    }

    private async Task SendDuelMoveAsync(string session, long epoch, DuelMove move, CancellationToken ct)
    {
        try
        {
            var started = Clock;
            var table = await pairing.DuelActAsync(session, move, ct);
            if (table == null)
            {
                if (!Current(epoch)) return;
                started = Clock;
                table = await pairing.DuelStateAsync(session, ct);
            }
            await OnFramework(() =>
            {
                if (!Current(epoch)) return;
                AcceptDuelState(table);
                if (Current(epoch)) nextReadMs = started + (duelWire.Live ? 1000 : 2000);
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (!Current(epoch)) return;
                if (ex is InvalidOperationException && ex.Message == "Pair again.")
                {
                    ClearLocalDuel("Lobby expired. Start a new online duel.");
                    return;
                }
                // Never retry a possibly committed write. Reconcile with a normal read first.
                needsReconcile = true;
                nextReadMs = Clock;
                duelWire.Notice = ex is InvalidOperationException ? ex.Message : "Checking the last move…";
            });
        }
        finally { await OnFramework(() => { if (Current(epoch)) duelWire.Busy = false; }); }
    }
}
