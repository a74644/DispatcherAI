using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;

namespace DispatchAgent.Tools;

// Foundry IQ integration: uses the Responses API with file_search to retrieve
// grounded, cited policy answers from the KnowledgeBase vector store.
// Falls back to local markdown search if Foundry is unavailable.
public static class FoundryKnowledgeTool
{
    private static string? _resolvedStoreId;
    private static readonly HttpClient _http = new();
    private static string? _cachedToken;
    private static DateTimeOffset _tokenExpiry = DateTimeOffset.MinValue;
    private static readonly SemaphoreSlim _initLock = new(1, 1);

    /// <summary>
    /// Called at startup to verify Foundry IQ is reachable and returns true if live.
    /// </summary>
    public static async Task<bool> ProbeAsync(string projectEndpoint)
    {
        try
        {
            var storeId = await ResolveStoreAsync(projectEndpoint);
            if (storeId is null) return false;
            var result = await SearchViaResponsesAsync(projectEndpoint, storeId, "fatigue limit hours guard");
            return result is not null;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<string> LookupPolicyAsync(string projectEndpoint, string query)
    {
        try
        {
            var storeId = await ResolveStoreAsync(projectEndpoint);
            if (storeId is not null)
            {
                var result = await SearchViaResponsesAsync(projectEndpoint, storeId, query);
                if (result is not null) return result;
            }
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.WriteLine($"\n  [FoundryIQ] Unavailable: {ex.Message[..Math.Min(80, ex.Message.Length)]} — using local KB");
            Console.ResetColor();
        }

        return SearchLocalKnowledgeBase(query);
    }

    // ── Store resolution ──────────────────────────────────────────────────────

    private static async Task<string?> ResolveStoreAsync(string projectEndpoint)
    {
        if (_resolvedStoreId is not null) return _resolvedStoreId;

        await _initLock.WaitAsync();
        try
        {
            if (_resolvedStoreId is not null) return _resolvedStoreId;

            // 1. Env var (highest priority — CI/CD override)
            var envId = Environment.GetEnvironmentVariable("FOUNDRY_VECTOR_STORE_ID");
            if (!string.IsNullOrWhiteSpace(envId))
            {
                _resolvedStoreId = envId;
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"  [FoundryIQ] Using vector store (env): {envId}");
                Console.ResetColor();
                return _resolvedStoreId;
            }

            // 2. Local cache file (check current directory first, then build directory)
            var pathsToCheck = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), ".foundry-vs-id"),
                Path.Combine(AppContext.BaseDirectory, ".foundry-vs-id")
            };

            foreach (var path in pathsToCheck)
            {
                if (File.Exists(path))
                {
                    var cached = (await File.ReadAllTextAsync(path)).Trim();
                    if (!string.IsNullOrWhiteSpace(cached))
                    {
                        _resolvedStoreId = cached;
                        Console.ForegroundColor = ConsoleColor.Cyan;
                        Console.WriteLine($"  [FoundryIQ] Using vector store (cached): {cached}");
                        Console.ResetColor();
                        return _resolvedStoreId;
                    }
                }
            }

            // 3. No vector store configured or cached
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.WriteLine("  [FoundryIQ] No vector store ID provided (env/cached) — using local KnowledgeBase fallback");
            Console.ResetColor();
            return null;
        }
        finally
        {
            _initLock.Release();
        }
    }

    // ── Foundry IQ: Responses API with file_search ────────────────────────────

    private static async Task<string?> SearchViaResponsesAsync(
        string projectEndpoint, string vsId, string query)
    {
        var token = await GetTokenAsync();
        var baseUrl = projectEndpoint.TrimEnd('/');
        var model = Environment.GetEnvironmentVariable("FOUNDRY_MODEL") ?? "gpt-4.1-mini";

        var requestPayload = new
        {
            model,
            input = query,
            tools = new[] { new { type = "file_search", vector_store_ids = new[] { vsId } } },
            include = new[] { "file_search_call.results" }
        };

        using var req = new HttpRequestMessage(
            HttpMethod.Post, $"{baseUrl}/openai/v1/responses")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(requestPayload), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var resp = await _http.SendAsync(req);
        var json = await resp.Content.ReadAsStringAsync();

        if (!resp.IsSuccessStatusCode)
        {
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.WriteLine($"  [FoundryIQ] Responses API HTTP {(int)resp.StatusCode}");
            Console.ResetColor();
            return null;
        }

        using var doc = JsonDocument.Parse(json);

        // Extract grounded answer text and citations from output
        string? answerText = null;
        var citations = new List<string>();

        if (!doc.RootElement.TryGetProperty("output", out var output)) return null;

        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("type", out var typeProp)) continue;

            if (typeProp.GetString() == "message" &&
                item.TryGetProperty("content", out var content))
            {
                foreach (var block in content.EnumerateArray())
                {
                    if (block.TryGetProperty("text", out var textProp))
                        answerText = textProp.GetString();

                    if (block.TryGetProperty("annotations", out var annotations))
                    {
                        foreach (var ann in annotations.EnumerateArray())
                        {
                            if (ann.TryGetProperty("filename", out var fn))
                            {
                                var fname = fn.GetString() ?? "";
                                if (!string.IsNullOrEmpty(fname) && !citations.Contains(fname))
                                    citations.Add(fname);
                            }
                        }
                    }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(answerText)) return null;

        var truncated = answerText.Length > 600 ? answerText[..600] + "..." : answerText;
        var sources = citations.Count > 0 ? $" (sources: {string.Join(", ", citations)})" : "";
        return $"POLICY_GROUNDED[FoundryIQ]{sources}: {truncated}";
    }

    // ── Local KB fallback ─────────────────────────────────────────────────────

    private static string SearchLocalKnowledgeBase(string query)
    {
        var kbDir = Path.Combine(AppContext.BaseDirectory, "KnowledgeBase");
        if (!Directory.Exists(kbDir))
            return $"POLICY_NOT_FOUND: KnowledgeBase directory missing for query: {query}";

        var terms = query.ToLowerInvariant()
                         .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                         .Where(w => w.Length > 3)
                         .ToArray();

        var hits = new List<(int score, string line, string source)>();

        foreach (var file in Directory.GetFiles(kbDir, "*.md"))
        {
            var source = Path.GetFileNameWithoutExtension(file);
            foreach (var line in File.ReadAllLines(file))
            {
                var lower = line.ToLowerInvariant();
                var score = terms.Count(t => lower.Contains(t));
                if (score > 0)
                    hits.Add((score, line.Trim(), source));
            }
        }

        if (hits.Count == 0)
            return $"POLICY_NOT_FOUND: No policy matched query: {query}";

        var top = hits.OrderByDescending(h => h.score)
                      .Take(4)
                      .Select(h => $"[{h.source}] {h.line}");

        var excerpt = string.Join(" | ", top);
        return "POLICY_GROUNDED[local-kb]: " + (excerpt.Length > 600 ? excerpt[..600] + "..." : excerpt);
    }

    // ── Auth ──────────────────────────────────────────────────────────────────

    private static async Task<string> GetTokenAsync()
    {
        if (_cachedToken is not null && DateTimeOffset.UtcNow < _tokenExpiry.AddMinutes(-5))
            return _cachedToken;

        var credential = new DefaultAzureCredential();
        var tokenResult = await credential.GetTokenAsync(
            new TokenRequestContext(["https://ai.azure.com/.default"]));

        _cachedToken = tokenResult.Token;
        _tokenExpiry = tokenResult.ExpiresOn;
        return _cachedToken;
    }
}
