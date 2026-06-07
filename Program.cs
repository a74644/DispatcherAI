using System.Text.Json;
using DispatchAgent.Agent;
using DispatchAgent.Models;

var projectEndpoint = Environment.GetEnvironmentVariable("FOUNDRY_ENDPOINT")
    ?? throw new Exception("Set FOUNDRY_ENDPOINT environment variable");
var modelName = Environment.GetEnvironmentVariable("FOUNDRY_MODEL") ?? "gpt-4.1-mini";

var scenarios = new[]
{
    // Scenario 1: HIGH priority, triggers conflict detection + full staffing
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

    // Scenario 2: PATROL role, LOW priority, tight availability
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-002",
        SiteId:         "S005",
        SiteName:       "Dmart Naini",
        Location:       "Naini",
        ShiftStart:     new DateTime(2026, 6, 7, 0, 30, 0, DateTimeKind.Utc),  // 06:00 IST
        ShiftEnd:       new DateTime(2026, 6, 7, 8, 30, 0, DateTimeKind.Utc),  // 14:00 IST
        RequiredRole:   "PATROL",
        GuardsRequired: 1,
        Priority:       "LOW"
    ),

    // Scenario 3: HIGH priority site, impossible to fully staff (shows PARTIAL gracefully)
    new DispatchRequest(
        RequestId:      "REQ-2026-0607-003",
        SiteId:         "S002",
        SiteName:       "Prayagraj Railway Station",
        Location:       "Civil Lines",
        ShiftStart:     new DateTime(2026, 6, 7, 0, 30, 0, DateTimeKind.Utc),  // 06:00 IST
        ShiftEnd:       new DateTime(2026, 6, 7, 8, 30, 0, DateTimeKind.Utc),  // 14:00 IST
        RequiredRole:   "CCTV",
        GuardsRequired: 3,
        Priority:       "HIGH"
    ),
};

var agent = new DispatchAgentRunner(projectEndpoint, modelName);

foreach (var request in scenarios)
{
    static string HdrRow(string content)
    {
        const int W = 53;
        if (content.Length > W) content = content[..W];
        return $"║{content.PadRight(W)}║";
    }
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("\n╔══════════════════════════════════════════════════════╗");
    Console.WriteLine(HdrRow($"  Scenario: {request.RequestId}"));
    Console.WriteLine(HdrRow($"  Site:     {request.SiteName}"));
    Console.WriteLine(HdrRow($"  Role:     {request.RequiredRole}"));
    Console.WriteLine(HdrRow($"  Priority: {request.Priority}"));
    Console.WriteLine("╚══════════════════════════════════════════════════════╝");
    Console.ResetColor();

    var json = JsonSerializer.Serialize(request, new JsonSerializerOptions { WriteIndented = true });
    Console.WriteLine(json);
    Console.WriteLine(new string('─', 54));

    var plan = await agent.RunDispatchAsync(json, request);

    PrintDispatchBoard(plan, request);

    Console.WriteLine("\n" + new string('═', 54) + "\n");
    await Task.Delay(2000); // avoid rate limiting between calls
}

static void PrintDispatchBoard(DispatchPlan plan, DispatchRequest request)
{
    // Box inner width = 53 chars. PadRight on strings with Unicode symbols is unreliable
    // (multi-byte chars count as 1 in Length but display as 2). Use ASCII-safe alternatives.
    const int W = 53;
    static string Row(string content)
    {
        if (content.Length > W) content = content[..W];
        return $"║{content.PadRight(W)}║";
    }
    static void Divider() => Console.WriteLine("╠══════════════════════════════════════════════════════╣");

    var statusColor = plan.Status switch
    {
        "FULLY_STAFFED" => ConsoleColor.Green,
        "PARTIAL"       => ConsoleColor.Yellow,
        _               => ConsoleColor.Red,
    };

    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("\n╔══════════════════════════════════════════════════════╗");
    Console.WriteLine(Row("              DISPATCH BOARD"));
    Divider();
    Console.ResetColor();

    Console.WriteLine(Row($"  Request : {plan.RequestId}"));
    Console.WriteLine(Row($"  Site    : {request.SiteName}"));
    Console.WriteLine(Row($"  Shift   : {request.ShiftStart:HH:mm} - {request.ShiftEnd:HH:mm} UTC"));
    Console.WriteLine(Row($"  Role    : {request.RequiredRole}"));
    Console.WriteLine(Row($"  Required: {request.GuardsRequired} guard(s)"));

    Console.ForegroundColor = ConsoleColor.Magenta;
    Divider();
    Console.ResetColor();

    if (plan.Assignments.Count > 0)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine(Row("  ASSIGNMENTS"));
        foreach (var a in plan.Assignments)
        {
            var vehicle = a.VehicleId == "NONE" ? "no vehicle" : a.VehicleId;
            Console.WriteLine(Row($"  + {a.Name} ({a.GuardId}) - {a.TravelMinutes}min - {vehicle}"));
        }
        Console.ResetColor();
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine(Row("  ASSIGNMENTS: none"));
        Console.ResetColor();
    }

    if (plan.Conflicts.Count > 0)
    {
        Console.ForegroundColor = ConsoleColor.Magenta;
        Divider();
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine(Row("  CONFLICTS DETECTED"));
        foreach (var c in plan.Conflicts)
            Console.WriteLine(Row($"  x {c}"));
        Console.ResetColor();
    }

    Console.ForegroundColor = ConsoleColor.Magenta;
    Divider();
    Console.ForegroundColor = statusColor;
    Console.WriteLine(Row($"  STATUS: {plan.Status}"));
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine("╚══════════════════════════════════════════════════════╝");
    Console.ResetColor();
}
