using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PetoDex;

internal sealed partial class PairingClient : IDisposable
{
    private const string PublishableKey = "sb_publishable_3jsCUrDLOTbLeWyTqDeEtA_u1FU97qm";
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        BaseAddress = new Uri("https://ibyzuxlmxodzrhprtcah.supabase.co/functions/v1/"),
        Timeout = TimeSpan.FromSeconds(15),
    };

    public sealed record Created(string Token, string Code);
    public sealed record Partner(string CardId, string CardName, string Name, string World);
    public sealed record Status(bool Paired, string? Code, Partner? Partner);
    public sealed record DuelTable(bool Paired, bool Seated, string? Code, int Seat, string Status, bool Incoming, bool Waiting, string HostDeck, string GuestDeck, int Seed, IReadOnlyList<DuelMove> Actions, Partner? Partner, bool BurstCapable = false);

    public async Task<Created> CreateAsync(string deck, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "create", deck }, ct);
        var token = Text(doc, "token");
        var code = Text(doc, "code");
        if (token.Length != 64 || code.Length != 6)
            throw new InvalidOperationException(Error(doc, "Could not open a lobby."));
        return new Created(token, code);
    }

    public async Task<string> JoinAsync(string code, string deck, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "join", code, deck }, ct);
        var token = Text(doc, "token");
        if (token.Length != 64)
            throw new InvalidOperationException(Error(doc, "Could not join that lobby."));
        return token;
    }

    public async Task AnnounceAsync(string session, string cardId, string cardName, string name, string world, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "announce", session, cardId, cardName, name, world }, ct);
        if (doc.TryGetProperty("error", out _))
            throw new InvalidOperationException(Error(doc, "Could not announce your character."));
    }

    public async Task<Status> StatusAsync(string session, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "status", session }, ct);
        if (doc.TryGetProperty("error", out _))
            throw new InvalidOperationException(Error(doc, "Pair again."));

        Partner? partner = null;
        if (doc.TryGetProperty("partner", out var partnerValue) && partnerValue.ValueKind == JsonValueKind.Object)
        {
            partner = new Partner(
                Text(partnerValue, "cardId"),
                Text(partnerValue, "cardName"),
                Text(partnerValue, "name"),
                Text(partnerValue, "world"));
        }

        var paired = doc.TryGetProperty("paired", out var pairedValue) && pairedValue.ValueKind == JsonValueKind.True;
        var seated = doc.TryGetProperty("seated", out var seatedValue) && seatedValue.ValueKind == JsonValueKind.True;
        var code = Text(doc, "code");
        return new Status(paired || seated || code.Length > 0, code.Length == 0 ? null : code, partner);
    }

    public async Task LeaveAsync(string session, CancellationToken ct)
    {
        await PostAsync(new { action = "leave", session }, ct);
    }

    public async Task DuelOfferAsync(string session, string deck, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "duelOffer", session, deck }, ct);
        if (doc.TryGetProperty("error", out _))
            throw new InvalidOperationException(Error(doc, "Could not challenge."));
    }

    public async Task DuelAcceptAsync(string session, string deck, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "duelAccept", session, deck }, ct);
        if (doc.TryGetProperty("error", out _))
            throw new InvalidOperationException(Error(doc, "Could not accept the duel."));
    }

    public async Task<DuelTable?> DuelActAsync(string session, DuelMove move, CancellationToken ct)
    {
        var doc = await PostAsync(new
        {
            action = "duelAct",
#if SHIA_COMBINE
            returnState = true,
#endif
            session,
            seq = move.Seq,
            seat = move.Seat,
            op = move.Op,
            hand = move.Hand,
            zone = move.Zone,
            defense = move.Defense,
            monster = move.Monster,
            choice = move.Choice,
        }, ct);
        if (doc.TryGetProperty("error", out _))
            throw new InvalidOperationException(Error(doc, "Could not send that move."));
        // Never replay the write. A missing or incomplete state triggers a GET-equivalent state read.
        if (doc.TryGetProperty("table", out var t) && t.ValueKind == JsonValueKind.Object)
        {
            try
            {
                var table = ParseTable(t);
                if (table.Paired && table.Status == "active" && table.Seat == move.Seat &&
                    table.Actions.Count > 0 && table.Actions[^1].Seq >= move.Seq)
                    return table;
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                // Reconcile via the normal read below the caller.
            }
        }
        return null;
    }

    public async Task<DuelTable> DuelStateAsync(string session, CancellationToken ct)
    {
        var doc = await PostAsync(new { action = "duelState", session }, ct);
        return ParseTable(doc);
    }

    internal static DuelTable ParseTable(JsonElement doc)
    {
        if (doc.ValueKind != JsonValueKind.Object)
            throw new JsonException("Unexpected pairing response.");
        if (doc.TryGetProperty("error", out _))
            throw new InvalidOperationException(Error(doc, "State read failed."));
        if (!doc.TryGetProperty("paired", out var pairFlag) ||
            pairFlag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new JsonException("State is missing the pairing flag.");
        if (pairFlag.GetBoolean() && Text(doc, "status").Length == 0)
            throw new JsonException("State is missing its status.");

        if (Text(doc, "status") == "active" &&
            (!pairFlag.GetBoolean() || !doc.TryGetProperty("seat", out var side) ||
             side.ValueKind != JsonValueKind.Number || !side.TryGetInt32(out var seat) || seat is not (0 or 1) ||
             Number(doc, "seed") <= 0 || Text(doc, "hostDeck").Length == 0 || Text(doc, "guestDeck").Length == 0 ||
             !doc.TryGetProperty("actions", out var history) || history.ValueKind != JsonValueKind.Array))
            throw new JsonException("Incomplete active duel.");

        var actions = new List<DuelMove>();
        if (doc.TryGetProperty("actions", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            actions.EnsureCapacity(list.GetArrayLength());
            foreach (var item in list.EnumerateArray())
                actions.Add(DuelMove.Read(item));
        }

        Partner? partner = null;
        if (doc.TryGetProperty("partner", out var partnerValue) && partnerValue.ValueKind == JsonValueKind.Object)
        {
            partner = new Partner(
                Text(partnerValue, "cardId"),
                Text(partnerValue, "cardName"),
                Text(partnerValue, "name"),
                Text(partnerValue, "world"));
        }

        var code = Text(doc, "code");
        return new DuelTable(
            doc.TryGetProperty("paired", out var paired) && paired.ValueKind == JsonValueKind.True,
            doc.TryGetProperty("seated", out var seated) && seated.ValueKind == JsonValueKind.True,
            code.Length == 0 ? null : code,
            Number(doc, "seat"),
            Text(doc, "status"),
            doc.TryGetProperty("incoming", out var incoming) && incoming.ValueKind == JsonValueKind.True,
            doc.TryGetProperty("waiting", out var waiting) && waiting.ValueKind == JsonValueKind.True,
            Text(doc, "hostDeck"),
            Text(doc, "guestDeck"),
            Number(doc, "seed"),
            actions,
            partner,
            doc.TryGetProperty("burstCapable", out var capability) && capability.ValueKind == JsonValueKind.True);
    }

    public async Task DuelEndAsync(string session, CancellationToken ct)
    {
        await PostAsync(new { action = "duelEnd", session }, ct);
    }

    public void Dispose() => http.Dispose();

    private async Task<JsonElement> PostAsync(object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "pair");
        request.Headers.TryAddWithoutValidation("apikey", PublishableKey);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + PublishableKey);
        request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, ct);
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        if (doc.ValueKind != JsonValueKind.Object || (!response.IsSuccessStatusCode && !doc.TryGetProperty("error", out _)))
            throw new HttpRequestException("Pairing server refused the request.");
        return doc;
    }

    private static string Text(JsonElement doc, string field)
    {
        return doc.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? ""
            : "";
    }

    private static int Number(JsonElement doc, string field)
    {
        return doc.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
    }

    private static string Error(JsonElement doc, string fallback)
    {
        var text = Text(doc, "error");
        return text.Length == 0 ? fallback : text;
    }
}
