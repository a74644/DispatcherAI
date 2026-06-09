using System.Text;
using System.Text.Json;
using DispatchAgent.Agent;
using DispatchAgent.Models;
using DispatchAgent.Tools;

const int W = 53; // inner content width for all box rows

// ── Config ────────────────────────────────────────────────────────────────────
var projectEndpoint = Environment.GetEnvironmentVariable("FOUNDRY_ENDPOINT")
    ?? throw new Exception("Set FOUNDRY_ENDPOINT environment variable");
var modelName = Environment.GetEnvironmentVariable("FOUNDRY_MODEL") ?? "gpt-4.1-mini";

// ── Banner ────────────────────────────────────────────────────────────────────
Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine();
Console.WriteLine("╔══════════════════════════════════════════════════════╗");
Console.WriteLine($"║{"  DispatcherAI — Field Operations AI".PadRight(W)}║");
Console.WriteLine($"║{"  Microsoft Foundry · Agents League 2026".PadRight(W)}║");
Console.WriteLine("╚══════════════════════════════════════════════════════╝");
Console.ResetColor();
Console.WriteLine();

// ── Foundry IQ probe ──────────────────────────────────────────────────────────
Console.ForegroundColor = ConsoleColor.DarkGray;
Console.WriteLine("  Connecting to Foundry IQ...");
Console.ResetColor();

var iqLive = await FoundryKnowledgeTool.ProbeAsync(projectEndpoint);

Console.ForegroundColor = iqLive ? ConsoleColor.Green : ConsoleColor.Yellow;
Console.WriteLine(iqLive
    ? "  [FoundryIQ] LIVE — policy grounded via Foundry vector store"
    : "  [FoundryIQ] OFFLINE — falling back to local KnowledgeBase");
Console.ResetColor();
Console.WriteLine();

// ── Load scenarios ────────────────────────────────────────────────────────────
var scenariosPath = Path.Combine(AppContext.BaseDirectory, "scenarios.json");
var jsonOpts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
var allScenarios = JsonSerializer
    .Deserialize<ScenarioFile>(await File.ReadAllTextAsync(scenariosPath), jsonOpts)!
    .Scenarios;

// ── Orchestrator ──────────────────────────────────────────────────────────────
var orchestrator = new AgentOrchestrator(projectEndpoint, modelName);

// ── Main loop ─────────────────────────────────────────────────────────────────
while (true)
{
    var selected = ShowMenu(allScenarios);
    if (selected is null) break;

    foreach (var scenario in selected)
    {
        if (!ShowBriefing(scenario, selected.Count > 1)) continue;
        await orchestrator.RunAllAsync(new[] { ToRequest(scenario) });
    }

    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.Write("  Press Enter to return to the menu, or Q to quit: ");
    Console.ResetColor();
    if (Console.ReadLine()?.Trim().Equals("Q", StringComparison.OrdinalIgnoreCase) == true)
        break;
}

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("\n  Thanks for trying DispatcherAI. Goodbye.\n");
Console.ResetColor();

// ── Menu ──────────────────────────────────────────────────────────────────────
List<ScenarioConfig>? ShowMenu(List<ScenarioConfig> scenarios)
{
    while (true)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("╔══════════════════════════════════════════════════════╗");
        Console.WriteLine($"║{"  SELECT A SCENARIO".PadRight(W)}║");
        Console.WriteLine("╠══════════════════════════════════════════════════════╣");

        for (int i = 0; i < scenarios.Count; i++)
        {
            var s = scenarios[i];
            var outcomeColor = s.ExpectedOutcome.StartsWith("FULLY")   ? ConsoleColor.Green
                             : s.ExpectedOutcome.StartsWith("PARTIAL")  ? ConsoleColor.Yellow
                             : ConsoleColor.Red;

            // Title row
            Console.ForegroundColor = ConsoleColor.White;
            var numLabel = $"  {i + 1}  ";
            Console.WriteLine($"║{numLabel}{Fit(s.Title, W - numLabel.Length)}║");

            // Role · Priority · Expected outcome (coloured)
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write($"║     ");
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.Write(Fit($"{s.RequiredRole} · {s.Priority}", 22));
            Console.ForegroundColor = outcomeColor;
            Console.Write(Fit($"→ {s.ExpectedOutcome}", W - 5 - 22));
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("║");

            // One-line hint
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"║     {Fit(s.MenuHint, W - 5)}║");

            // Blank row between scenarios
            if (i < scenarios.Count - 1)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"║{"".PadRight(W)}║");
            }
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("╠══════════════════════════════════════════════════════╣");
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"║{"  A  Run all scenarios in sequence".PadRight(W)}║");
        Console.WriteLine($"║{"  Q  Quit".PadRight(W)}║");
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("╚══════════════════════════════════════════════════════╝");
        Console.ResetColor();

        Console.Write($"\n  Choose (1–{scenarios.Count} / A / Q): ");
        var input = Console.ReadLine()?.Trim().ToUpperInvariant();

        if (input == "Q") return null;
        if (input == "A") return scenarios;
        if (int.TryParse(input, out var n) && n >= 1 && n <= scenarios.Count)
            return [scenarios[n - 1]];

        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\n  '{input}' is not a valid choice. Enter 1–{scenarios.Count}, A, or Q.\n");
        Console.ResetColor();
    }
}

// ── Briefing card ─────────────────────────────────────────────────────────────
bool ShowBriefing(ScenarioConfig s, bool runningAll)
{
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("╔══════════════════════════════════════════════════════╗");
    Console.WriteLine($"║{"  SCENARIO BRIEFING".PadRight(W)}║");
    Console.WriteLine("╠══════════════════════════════════════════════════════╣");
    Console.ForegroundColor = ConsoleColor.White;
    Console.WriteLine($"║  {Fit(s.Title, W - 2)}║");
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("╠══════════════════════════════════════════════════════╣");
    Console.ResetColor();

    var start = DateTime.Parse(s.ShiftStart, null, System.Globalization.DateTimeStyles.RoundtripKind)
                        .ToString("HH:mm");
    var end   = DateTime.Parse(s.ShiftEnd, null, System.Globalization.DateTimeStyles.RoundtripKind)
                        .ToString("HH:mm");

    Console.WriteLine($"║  Site     : {Fit(s.SiteName + " (" + s.SiteId + ")", W - 13)}║");
    Console.WriteLine($"║  Role     : {Fit(s.RequiredRole, W - 13)}║");
    Console.WriteLine($"║  Guards   : {Fit(s.GuardsRequired + " required", W - 13)}║");
    Console.WriteLine($"║  Priority : {Fit(s.Priority, W - 13)}║");
    Console.WriteLine($"║  Shift    : {Fit($"{start}–{end} UTC", W - 13)}║");

    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("╠══════════════════════════════════════════════════════╣");
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine($"║{"  What to watch:".PadRight(W)}║");
    Console.ResetColor();

    foreach (var line in WordWrap(s.WhatToWatch, W - 4))
        Console.WriteLine($"║  {line.PadRight(W - 2)}║");

    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("╠══════════════════════════════════════════════════════╣");

    Console.ForegroundColor = ConsoleColor.DarkCyan;
    Console.WriteLine($"║  {Fit(string.Join(" · ", s.Tags), W - 2)}║");

    var outcomeColor = s.ExpectedOutcome.StartsWith("FULLY")  ? ConsoleColor.Green
                     : s.ExpectedOutcome.StartsWith("PARTIAL") ? ConsoleColor.Yellow
                     : ConsoleColor.Red;
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.Write($"║  Expected : ");
    Console.ForegroundColor = outcomeColor;
    Console.Write(Fit(s.ExpectedOutcome, W - 13));
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("║");
    Console.WriteLine("╚══════════════════════════════════════════════════════╝");
    Console.ResetColor();

    var prompt = runningAll
        ? "\n  Press Enter to run this scenario, or S to skip: "
        : "\n  Press Enter to run, or B to go back to the menu: ";
    Console.Write(prompt);

    var key = Console.ReadLine()?.Trim().ToUpperInvariant();
    return runningAll ? key != "S" : key != "B";
}

// ── Helpers ───────────────────────────────────────────────────────────────────
static DispatchRequest ToRequest(ScenarioConfig s) => new(
    RequestId:      s.Id,
    SiteId:         s.SiteId,
    SiteName:       s.SiteName,
    Location:       s.Location,
    ShiftStart:     DateTime.Parse(s.ShiftStart, null, System.Globalization.DateTimeStyles.RoundtripKind),
    ShiftEnd:       DateTime.Parse(s.ShiftEnd,   null, System.Globalization.DateTimeStyles.RoundtripKind),
    RequiredRole:   s.RequiredRole,
    GuardsRequired: s.GuardsRequired,
    Priority:       s.Priority
);

static string Fit(string text, int width)
{
    if (text.Length > width) text = text[..(width - 1)] + "…";
    return text.PadRight(width);
}

static IEnumerable<string> WordWrap(string text, int width)
{
    var sb = new StringBuilder();
    foreach (var word in text.Split(' '))
    {
        if (sb.Length > 0 && sb.Length + 1 + word.Length > width)
        {
            yield return sb.ToString();
            sb.Clear();
        }
        if (sb.Length > 0) sb.Append(' ');
        sb.Append(word);
    }
    if (sb.Length > 0) yield return sb.ToString();
}
