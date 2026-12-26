using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PetoDex;

// Optional transport. No new addresses, tokens, credentials or database privileges.
internal sealed partial class PairingClient
{
    internal const int BurstFrames = 8;
    private const int MaxFrameBytes = 1 << 20;
    private const string StreamType = "application/x-ndjson";
    internal enum ReadMode { Completed, SingleReply, Stopped }

    // A null table means a verified repeat, never a missing or expired session.
    internal async Task<ReadMode> BurstAsync(string session,
        Func<DuelTable?, int, Task<bool>> apply, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "pair");
        request.Headers.TryAddWithoutValidation("apikey", PublishableKey);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + PublishableKey);
        request.Headers.TryAddWithoutValidation("Accept", StreamType + ", application/json");
        request.Content = JsonContent.Create(new { action = "duelState", session, burst = BurstFrames });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // Buffered gateways and stalled readers fall back to ordinary polling.
        timeout.CancelAfter(2200);
        var token = timeout.Token;
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, StreamType, StringComparison.OrdinalIgnoreCase))
        {
            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode && (!doc.TryGetProperty("error", out var err) ||
                err.ValueKind != JsonValueKind.String || err.GetString() != "Pair again."))
                throw new HttpRequestException("Burst unavailable.");
            await apply(ParseTable(doc), 0).ConfigureAwait(false);
            return ReadMode.SingleReply;
        }
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await ReadFramesAsync(stream, apply, timeout).ConfigureAwait(false);
    }

    internal static async Task<ReadMode> ReadFramesAsync(Stream stream,
        Func<DuelTable?, int, Task<bool>> apply, CancellationTokenSource watchdog)
    {
        var token = watchdog.Token;
        var buffer = ArrayPool<byte>.Shared.Rent(8192);
        var line = new ArrayBufferWriter<byte>(2048);
        var count = 0;
        try
        {
            while (count < BurstFrames)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, 8192), token).ConfigureAwait(false);
                if (read == 0) throw new EndOfStreamException("Incomplete duel reply.");
                int start = 0;
                while (start < read)
                {
                    int split = Array.IndexOf(buffer, (byte)'\n', start, read - start);
                    int end = split < 0 ? read : split;
                    if (line.WrittenCount + end - start > MaxFrameBytes)
                        throw new InvalidDataException("Duel reply too large.");
                    line.Write(buffer.AsSpan(start, end - start));
                    if (split < 0) break;
                    token.ThrowIfCancellationRequested();
                    DuelTable? table = DecodeFrame(line.WrittenMemory, count);
                    line.Clear();
                    watchdog.CancelAfter(2200);
                    if (!await apply(table, count++).ConfigureAwait(false) ||
                        (table != null && (!table.Paired || table.Status != "active")))
                        return ReadMode.Stopped;
                    if (count == BurstFrames) return ReadMode.Completed;
                    start = split + 1;
                }
            }
            return ReadMode.Completed;
        }
        finally
        {
            line.Clear();
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static DuelTable? DecodeFrame(ReadOnlyMemory<byte> bytes, int count)
    {
        using var doc = JsonDocument.Parse(bytes);
        var o = doc.RootElement;
        if (o.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a duel state.");
        if (o.TryGetProperty("unchanged", out var same))
        {
            if (count == 0 || same.ValueKind != JsonValueKind.True || o.GetPropertyCount() != 1)
                throw new JsonException("Invalid repeat marker.");
            return null;
        }
        return ParseTable(o);
    }
}
