#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PetoDex.V2;

public sealed class CompanionV2 : IDisposable
{
    private readonly HttpClient http;

    public CompanionV2()
    {
        http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri("https://dpqttvspcwthxzeuoxnh.supabase.co/functions/v1/petodex-web/companion/v2/"),
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 4 * 1024 * 1024,
        };
    }

    public sealed record Summary(string Id, string DisplayName);
    public sealed record Stamp(string Id, string Profile, string Portrait, string? Thumbnail);
    public sealed record Directory(long Revision, string CacheTag, Stamp[] Cards);
    public sealed record RevisionState(int ApiVersion, long Revision, string? CacheTag);
    public sealed record Items(string CacheTag, JsonElement[] Entries);

    public sealed class Grant
    {
        public string Token { get; init; } = "";
        public DateTimeOffset ExpiresAt { get; init; }
        public override string ToString() => "PetoDex grant (redacted)";
    }

    public async Task<Grant> PairAsync(string code, CancellationToken ct = default)
    {
        code = CleanCode(code);
        if (!Regex.IsMatch(code, @"\APD1-[A-Za-z0-9_-]{32}\z"))
            throw new ArgumentException("Check the pairing code.");

        using var content = new StringContent(JsonSerializer.Serialize(new { code }), Encoding.UTF8, "application/json");
        using var response = await http.PostAsync("pair", content, ct);
        response.EnsureSuccessStatusCode();
        var grant = await response.Content.ReadFromJsonAsync<Grant>(cancellationToken: ct) ?? throw new JsonException();
        Validate(grant.Token);
        return grant;
    }

    public static string CleanCode(string code)
    {
        var cleaned = new StringBuilder(code.Length);
        foreach (var ch in code)
        {
            if (char.IsWhiteSpace(ch) || ch is '\u200B' or '\u200C' or '\u200D' or '\uFEFF' or '\u00A0')
                continue;
            cleaned.Append(ch is '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' ? '-' : ch);
        }

        var text = cleaned.ToString();
        var match = Regex.Match(text, @"PD1-[A-Za-z0-9_-]{32}");
        return match.Success ? match.Value : text;
    }

    public bool AcceptsToken(string? token)
    {
        return !string.IsNullOrEmpty(token) && Regex.IsMatch(token, @"\Apdc1_[0-9a-f]{64}\z");
    }

    public async Task<Directory?> ChangesAsync(string token, string? previousTag, CancellationToken ct = default)
    {
        using var response = await SendAsync(token, HttpMethod.Get, "changes", previousTag, null, ct);
        if (response.StatusCode == HttpStatusCode.NotModified)
            return null;

        response.EnsureSuccessStatusCode();
        var directory = await response.Content.ReadFromJsonAsync<Directory>(cancellationToken: ct) ?? throw new JsonException();
        if (string.IsNullOrWhiteSpace(directory.CacheTag))
            throw new JsonException();
        return directory with { Cards = directory.Cards ?? [] };
    }

    public async Task<RevisionState?> RevisionAsync(string token, string? previousTag, CancellationToken ct = default)
    {
        using var response = await SendAsync(token, HttpMethod.Get, "revision", previousTag, null, ct);
        if (response.StatusCode == HttpStatusCode.NotModified)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RevisionState>(cancellationToken: ct) ?? throw new JsonException();
    }

    public Task<Items> ProfilesAsync(string token, IReadOnlyList<string> ids, string cacheTag, CancellationToken ct = default)
    {
        return FetchAsync(token, "cards/batch", ids, 4, cacheTag, ct);
    }

    public Task<Items> ThumbnailsAsync(string token, IReadOnlyList<string> ids, string cacheTag, CancellationToken ct = default)
    {
        return FetchAsync(token, "thumbnails/batch", ids, 16, cacheTag, ct);
    }

    public async Task<Items> PortraitAsync(string token, string id, string cacheTag, CancellationToken ct = default)
    {
        CheckId(id);
        using var response = await SendAsync(token, HttpMethod.Get, "portraits/" + Uri.EscapeDataString(id), null, null, ct);
        response.EnsureSuccessStatusCode();
        return await ReadItems(response, cacheTag, ct);
    }

    public async Task DisconnectAsync(string token, CancellationToken ct = default)
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await SendAsync(token, HttpMethod.Post, "disconnect", null, content, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
            response.EnsureSuccessStatusCode();
    }

    public void Dispose() => http.Dispose();

    private async Task<Items> FetchAsync(string token, string path, IReadOnlyList<string> ids, int limit, string cacheTag, CancellationToken ct)
    {
        if (ids.Count < 1 || ids.Count > limit)
            throw new ArgumentException("Choose a returned card ID.");

        var clean = new List<string>(ids.Count);
        foreach (var id in ids)
        {
            CheckId(id);
            if (!clean.Contains(id))
                clean.Add(id);
        }

        using var content = new StringContent(JsonSerializer.Serialize(new { ids = clean }), Encoding.UTF8, "application/json");
        using var response = await SendAsync(token, HttpMethod.Post, path, null, content, ct);
        response.EnsureSuccessStatusCode();
        return await ReadItems(response, cacheTag, ct);
    }

    private static async Task<Items> ReadItems(HttpResponseMessage response, string expected, CancellationToken ct)
    {
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        var tag = ReadTag(doc);
        if (!string.Equals(tag, expected, StringComparison.Ordinal))
            throw new InvalidOperationException("Refresh the directory.");

        var entries = new List<JsonElement>();
        if (doc.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
                entries.Add(item.Clone());
        }
        else if (doc.ValueKind == JsonValueKind.Object && (doc.TryGetProperty("id", out _) || doc.TryGetProperty("portrait", out _) || doc.TryGetProperty("displayName", out _)))
        {
            entries.Add(doc.Clone());
        }
        else
        {
            throw new JsonException();
        }

        return new Items(tag, entries.ToArray());
    }

    private static string ReadTag(JsonElement doc)
    {
        if (!doc.TryGetProperty("cacheTag", out var tagValue))
            return "";
        return tagValue.ValueKind switch
        {
            JsonValueKind.String => tagValue.GetString() ?? "",
            JsonValueKind.Number => tagValue.GetRawText(),
            _ => "",
        };
    }

    private async Task<HttpResponseMessage> SendAsync(string token, HttpMethod method, string path, string? previousTag, HttpContent? content, CancellationToken ct)
    {
        Validate(token);
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(previousTag) && previousTag.IndexOf('"') < 0)
            request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"" + previousTag + "\""));
        if (content != null)
            request.Content = content;

        var response = await http.SendAsync(request, ct);
        request.Content = null;
        return response;
    }

    private void Validate(string token)
    {
        if (!AcceptsToken(token))
            throw new ArgumentException("Unexpected token.");
    }

    private static void CheckId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id is "." or ".." || id.Contains('/') || id.Contains('\\'))
            throw new ArgumentException("Choose a returned card ID.");
    }
}
