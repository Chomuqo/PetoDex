#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PetoDex.V1;

public sealed class Companion : IDisposable
{
    private readonly bool demo;
    private readonly HttpClient http;
    public Companion(bool localDemo = false)
    {
        demo = localDemo;
        http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = !localDemo })
        {
            BaseAddress = new Uri(demo ? "http://127.0.0.1:9471/" :
                "https://dpqttvspcwthxzeuoxnh.supabase.co/functions/v1/petodex-web/companion/v1/"),
            Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024
        };
    }

    public sealed class Grant
    {
        public string Token { get; init; } = "";
        public Guid DeviceId { get; init; }
        public DateTimeOffset ExpiresAt { get; init; }
        public override string ToString() => "PetoDex grant (redacted)";
    }
    public sealed record Summary(string Id, string DisplayName);
    public sealed record Directory(long Revision, List<Summary>? Cards, string? CacheTag);
    public sealed record Profile(long Revision, JsonElement Card, string? CacheTag);
    public sealed record RevisionState(int ApiVersion, long Revision, string? CacheTag);

    public async Task<Grant> PairAsync(string code, CancellationToken ct = default)
    {
        code = CleanCode(code);
        if (demo ? code != "DEMO-ONLY" : !Regex.IsMatch(code, @"\APD1-[A-Za-z0-9_-]{32}\z"))
            throw new ArgumentException("Check the pairing code or environment.");
        using var content = new StringContent(JsonSerializer.Serialize(new { code }), Encoding.UTF8, "application/json");
        using var response = await http.PostAsync("pair", content, ct);
        response.EnsureSuccessStatusCode();
        var grant = await response.Content.ReadFromJsonAsync<Grant>(cancellationToken: ct)
            ?? throw new JsonException();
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
        if (string.IsNullOrEmpty(token))
            return false;
        return demo ? token == "demo-only-token" : Regex.IsMatch(token, @"\Apdc1_[0-9a-f]{64}\z");
    }

    private void Validate(string token)
    {
        if (!AcceptsToken(token))
            throw new ArgumentException("Unexpected token for this environment.");
    }
    private async Task<T> GetAsync<T>(string path, string token, CancellationToken ct) where T : class
    {
        Validate(token);
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(req, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new JsonException();
    }
    public Task<Directory> ListAsync(string token, CancellationToken ct = default)
        => GetAsync<Directory>("cards", token, ct);
    public Task<RevisionState> RevisionAsync(string token, CancellationToken ct = default)
        => GetAsync<RevisionState>("revision", token, ct);
    public Task<Profile> GetCardAsync(string token, string id, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id) || id is "." or ".." || id.Contains('/') || id.Contains('\\'))
            throw new ArgumentException("Choose a returned card ID.");
        return GetAsync<Profile>("cards/" + Uri.EscapeDataString(id), token, ct);
    }
    public void Dispose() => http.Dispose();
}
