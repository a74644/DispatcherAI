using DispatchAgent.Agent;
using DispatchAgent.Models;
using DispatchAgent.Tools;

var projectEndpoint = Environment.GetEnvironmentVariable("FOUNDRY_ENDPOINT")
    ?? throw new Exception("Set FOUNDRY_ENDPOINT environment variable");
var modelName = Environment.GetEnvironmentVariable("FOUNDRY_MODEL") ?? "gpt-4.1-mini";

// ── Foundry IQ probe ──────────────────────────────────────────────────────────
Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("\n╔══════════════════════════════════════════════════════╗");
Console.WriteLine("║           DispatcherAI — Foundry IQ Check           ║");
Console.WriteLine("╚══════════════════════════════════════════════════════╝");
Console.ResetColor();

var iqLive = await FoundryKnowledgeTool.ProbeAsync(projectEndpoint);

Console.ForegroundColor = iqLive ? ConsoleColor.Green : ConsoleColor.Yellow;
Console.WriteLine(iqLive
    ? "  [FoundryIQ] LIVE — policy lookups grounded via Foundry vector store"
    : "  [FoundryIQ] OFFLINE — policy lookups using local KnowledgeBase fallback");
Console.ResetColor();
Console.WriteLine();

var scenarios = new[]
{
    // Scenario 1: HIGH priority — conflict detection, buffer guard, cert/fatigue checks
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-001",
        SiteId:         "S001",
        SiteName:       "HCL Tech Park",
        Location:       "Naini Industrial Area",
        ShiftStart:     new DateTime(2026, 6, 7, 8, 30, 0, DateTimeKind.Utc),
        ShiftEnd:       new DateTime(2026, 6, 7, 16, 30, 0, DateTimeKind.Utc),
        RequiredRole:   "SIA_DOOR",
        GuardsRequired: 2,
        Priority:       "HIGH"
    ),

    // Scenario 2: LOW priority, PATROL, tight availability
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-002",
        SiteId:         "S005",
        SiteName:       "Dmart Naini",
        Location:       "Naini",
        ShiftStart:     new DateTime(2026, 6, 7, 0, 30, 0, DateTimeKind.Utc),
        ShiftEnd:       new DateTime(2026, 6, 7, 8, 30, 0, DateTimeKind.Utc),
        RequiredRole:   "PATROL",
        GuardsRequired: 1,
        Priority:       "LOW"
    ),

    // Scenario 3: HIGH priority, CCTV — triggers PARTIAL → A2A → ReplannerAI
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-003",
        SiteId:         "S002",
        SiteName:       "Prayagraj Railway Station",
        Location:       "Civil Lines",
        ShiftStart:     new DateTime(2026, 6, 7, 0, 30, 0, DateTimeKind.Utc),
        ShiftEnd:       new DateTime(2026, 6, 7, 8, 30, 0, DateTimeKind.Utc),
        RequiredRole:   "CCTV",
        GuardsRequired: 3,
        Priority:       "HIGH"
    ),

    // Scenario 4: INVALID — bad site, invalid role, end before start → VALIDATION_FAILED
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-004",
        SiteId:         "S999",
        SiteName:       "Unknown Site",
        Location:       "Unknown",
        ShiftStart:     new DateTime(2026, 6, 7, 10, 0, 0, DateTimeKind.Utc),
        ShiftEnd:       new DateTime(2026, 6, 7, 9, 0, 0, DateTimeKind.Utc),
        RequiredRole:   "ARMED_RESPONSE",
        GuardsRequired: 1,
        Priority:       "HIGH"
    ),

    // Scenario 5: EDGE — exactly 12h shift (boundary valid), G011 CERT_EXPIRING warning
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-005",
        SiteId:         "S003",
        SiteName:       "Phoenix Mall",
        Location:       "George Town",
        ShiftStart:     new DateTime(2026, 6, 7, 6, 0, 0, DateTimeKind.Utc),
        ShiftEnd:       new DateTime(2026, 6, 7, 18, 0, 0, DateTimeKind.Utc),
        RequiredRole:   "SIA_DOOR",
        GuardsRequired: 1,
        Priority:       "MEDIUM"
    ),
};

var orchestrator = new AgentOrchestrator(projectEndpoint, modelName);
await orchestrator.RunAllAsync(scenarios);
