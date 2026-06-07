using Azure.AI.OpenAI;
using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using DispatchAgent.Tools;
using DispatchAgent.Models;

namespace DispatchAgent.Agent;

public class DispatchAgentRunner
{
    private readonly ChatClientAgent _agent;

    public DispatchAgentRunner(string projectEndpoint, string modelName)
    {
        try
        {
            var projectClient = new AIProjectClient(
                new Uri(projectEndpoint),
                new DefaultAzureCredential());

            var connection = projectClient.GetConnection(typeof(AzureOpenAIClient).FullName);
            if (!connection.TryGetLocatorAsUri(out Uri? uri) || uri is null)
                throw new InvalidOperationException("Azure OpenAI connection URI not found in Foundry project.");

            var azureOpenAIClient = new AzureOpenAIClient(
                new Uri($"https://{uri.Host}"),
                new DefaultAzureCredential());

            var chatClient = azureOpenAIClient
                .GetChatClient(modelName)
                .AsIChatClient();

            var tools = new[]
            {
                AIFunctionFactory.Create(
                    RosterTool.GetAvailableGuards,
                    name: "get_available_guards",
                    description: "Returns guards available for a given role and shift window. " +
                                 "Always call this first before conflict checks."),

                AIFunctionFactory.Create(
                    RouteTool.GetTravelTime,
                    name: "get_travel_time",
                    description: "Returns travel time in minutes from a guard's base to a site. " +
                                 "Use to rank candidates by proximity."),

                AIFunctionFactory.Create(
                    ConflictTool.CheckConflict,
                    name: "check_conflict",
                    description: "Verifies a guard has no overlapping assignments for the window. " +
                                 "Must be called before finalising any assignment."),

                AIFunctionFactory.Create(
                    PriorityTool.GetSitePriority,
                    name: "get_site_priority",
                    description: "Returns site priority score and buffer recommendation. " +
                                 "Use to decide if extra guards are needed."),

                AIFunctionFactory.Create(
                    CertificationTool.CheckCertification,
                    name: "check_certification",
                    description: "Checks guard SIA certification validity. " +
                                 "Call after check_conflict, before finalising assignment. " +
                                 "CERT_EXPIRED guards must not be assigned."),

                AIFunctionFactory.Create(
                    FatigueTool.CheckFatigueLimit,
                    name: "check_fatigue_limit",
                    description: "Checks guard hasn't exceeded 10-hour daily limit. " +
                                 "Call after check_certification, before finalising assignment."),
            };

            _agent = chatClient.AsAIAgent(
                instructions: """
                    You are DispatcherAI, an expert field operations dispatch agent for a
                    security company operating across India.

                    Your job: given an operation request, produce a complete, conflict-free
                    dispatch plan by reasoning through availability, travel time, conflicts,
                    certifications, fatigue, and site priority step by step.

                    MANDATORY REASONING PROCESS — follow this order every time:
                    0. Call validate_request to confirm the request is valid before anything else
                    1. Call get_site_priority to understand site risk and buffer needs
                    2. Call get_available_guards to get role-matched candidates
                    3. For EVERY candidate returned, call get_travel_time — no exceptions
                    4. Sort all candidates by travel time, shortest first
                    5. For EVERY candidate (not just top N), call check_conflict and record result
                    5a. For every conflict-CLEAR candidate, call check_certification —
                        CERT_EXPIRED guards must be excluded (treat as conflict)
                    5b. For every cert-passing candidate, call check_fatigue_limit —
                        FATIGUE_LIMIT_REACHED guards must be excluded
                    6. From eligible candidates, assign the closest ones first
                    7. List every guard you intend to assign in your final plan summary.
                       Notifications are handled by the supervisor after plan approval — do NOT
                       call send_dispatch_notification yourself.
                    8. In your final plan, explicitly list ALL conflict/cert/fatigue checks
                       performed, including which guards were rejected and why.

                    RULES:
                    - Never assign a guard who has a conflict, expired cert, or fatigue limit
                    - Always check conflicts, certs, and fatigue for ALL candidates
                    - HIGH priority sites always get one extra guard if possible
                    - If you cannot fully staff, report PARTIAL with explanation
                    - Show your reasoning explicitly at each step
                    """,
                name: "DispatcherAI",
                description: "Dispatch planning agent for security operations",
                tools: tools);
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("\n[ERROR] Cannot connect to Azure AI Foundry.");
            Console.WriteLine($"  Endpoint  : {projectEndpoint}");
            Console.WriteLine($"  Credential: DefaultAzureCredential");
            Console.WriteLine($"  Hint      : Run 'az login' or set AZURE_CLIENT_ID / AZURE_CLIENT_SECRET env vars.");
            Console.WriteLine($"  Detail    : {ex.Message}");
            Console.ResetColor();
            throw;
        }
    }

    public async Task<DispatchPlan> RunDispatchAsync(string requestJson, DispatchRequest request)
    {
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine("\n[AGENT] Starting dispatch reasoning...\n");
        Console.ResetColor();

        var conflicts    = new List<string>();
        var assignments  = new List<AssignedGuard>();
        var reasoning    = new List<string>();
        string sitePriority = request.Priority;
        int    siteBuffer   = 0;

        await foreach (var update in _agent.RunStreamingAsync(
            $"Process this operation request and produce a dispatch plan:\n\n{requestJson}",
            session: null))
        {
            // Stream reasoning text with default color
            var text = update.Text ?? string.Empty;
            if (!string.IsNullOrEmpty(text))
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(text);
                Console.ResetColor();
            }

            // Intercept tool calls and results from the Contents list
            if (update.Contents is null) continue;

            foreach (var content in update.Contents)
            {
                if (content is FunctionCallContent call)
                {
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    var args = call.Arguments is not null
                        ? string.Join(", ", call.Arguments.Select(kv => $"{kv.Key}={kv.Value}"))
                        : "";
                    Console.WriteLine($"\n  [TOOL →] {call.Name}({args})");
                    Console.ResetColor();
                }
                else if (content is FunctionResultContent result)
                {
                    var resultStr = result.Result?.ToString() ?? "";

                    // Color-code by result type
                    if (resultStr.StartsWith("CONFLICT"))
                        Console.ForegroundColor = ConsoleColor.Red;
                    else if (resultStr.StartsWith("CLEAR") || resultStr.StartsWith("NOTIFIED"))
                        Console.ForegroundColor = ConsoleColor.Green;
                    else
                        Console.ForegroundColor = ConsoleColor.Yellow;

                    Console.WriteLine($"  [TOOL ←] {resultStr}");
                    Console.ResetColor();

                    // Populate DispatchPlan from tool results
                    InterceptToolResult(resultStr, request, conflicts, assignments, reasoning,
                        ref sitePriority, ref siteBuffer);
                }
            }
        }

        Console.WriteLine();

        // Fallback: if agent skipped send_dispatch_notification (can happen in PARTIAL cases),
        // reconstruct assignments from CLEAR conflict checks that weren't rejected.
        if (assignments.Count == 0)
        {
            var conflictedGuards = conflicts
                .Select(c => Extract(c, "CONFLICT:").TrimStart().Split(' ').FirstOrDefault() ?? "")
                .Where(id => !string.IsNullOrEmpty(id))
                .ToHashSet();

            var clearedGuards = reasoning
                .Where(r => r.StartsWith("CLEAR:"))
                .Select(r => Extract(r, "CLEAR:").TrimStart().Split(' ').FirstOrDefault() ?? "")
                .Where(id => !string.IsNullOrEmpty(id) && !conflictedGuards.Contains(id))
                .ToList();

            // Only take as many as required (+ buffer for HIGH)
            int needed2 = request.GuardsRequired + siteBuffer;
            foreach (var guardId in clearedGuards.Take(needed2))
            {
                var guard = Data.SeedData.Guards.FirstOrDefault(g => g.Id == guardId);
                if (guard is null) continue;
                var travelEntry = reasoning.FirstOrDefault(r =>
                    r.Contains($"GUARD:{guardId}") && r.Contains("TRAVEL_MINUTES:"));
                int.TryParse(Extract(travelEntry ?? "", "TRAVEL_MINUTES:"), out var travel); // travel=0 on parse failure is acceptable
                assignments.Add(new AssignedGuard(guard.Id, guard.Name, guard.Role,
                    guard.VehicleId ?? "NONE", travel));
            }

            if (assignments.Count > 0)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  [BOARD] Assignments reconstructed from conflict-check results (agent skipped notifications).");
                Console.ResetColor();
            }
        }

        // Determine final status
        string status;
        int needed = request.GuardsRequired + (sitePriority == "HIGH" ? siteBuffer : 0);
        if (assignments.Count == 0)
            status = "FAILED";
        else if (assignments.Count < needed)
            status = "PARTIAL";
        else
            status = "FULLY_STAFFED";

        return new DispatchPlan(
            RequestId:      request.RequestId,
            SiteId:         request.SiteId,
            Assignments:    assignments,
            Conflicts:      conflicts,
            ReasoningSteps: reasoning,
            Status:         status
        );
    }

    private static void InterceptToolResult(
        string result,
        DispatchRequest request,
        List<string> conflicts,
        List<AssignedGuard> assignments,
        List<string> reasoning,
        ref string sitePriority,
        ref int siteBuffer)
    {
        // get_site_priority → extract priority and buffer
        if (result.StartsWith("SITE:") && result.Contains("PRIORITY:"))
        {
            var priority = Extract(result, "PRIORITY:");
            var buffer   = Extract(result, "BUFFER:");
            if (!string.IsNullOrEmpty(priority)) sitePriority = priority;
            if (int.TryParse(buffer, out var b))  siteBuffer   = b;
            reasoning.Add($"Site priority: {priority}, buffer: {buffer}");
        }

        // check_conflict → CONFLICT or CLEAR
        else if (result.StartsWith("CONFLICT:"))
        {
            conflicts.Add(result);
            reasoning.Add(result);
        }
        else if (result.StartsWith("CLEAR:"))
        {
            reasoning.Add(result);
        }

        // send_dispatch_notification → build AssignedGuard
        // Format: NOTIFIED: Guard {guardId} → Site {siteId} | ID:{notifId}
        else if (result.StartsWith("NOTIFIED:"))
        {
            var guardId = ExtractBetween(result, "Guard ", " →");
            if (string.IsNullOrEmpty(guardId)) return;

            var guard = Data.SeedData.Guards.FirstOrDefault(g => g.Id == guardId);
            if (guard is null) return;

            // Look up travel time from reasoning steps (best effort)
            var travelEntry = reasoning.FirstOrDefault(r =>
                r.Contains($"GUARD:{guardId}") && r.Contains("TRAVEL_MINUTES:"));
            int travel = 0;
            if (travelEntry is not null)
                int.TryParse(Extract(travelEntry, "TRAVEL_MINUTES:"), out travel);

            assignments.Add(new AssignedGuard(
                GuardId:       guard.Id,
                Name:          guard.Name,
                Role:          guard.Role,
                VehicleId:     guard.VehicleId ?? "NONE",
                TravelMinutes: travel
            ));
            reasoning.Add($"Assigned: {guard.Name} ({guard.Id}) → {request.SiteId}");
        }

        // get_travel_time → store for later assignment lookup
        else if (result.Contains("TRAVEL_MINUTES:"))
        {
            reasoning.Add(result);
        }
    }

    // Extract a value that follows a key token up to the next space
    private static string Extract(string text, string key)
    {
        var idx = text.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0) return "";
        var start = idx + key.Length;
        var end   = text.IndexOf(' ', start);
        return end < 0 ? text[start..] : text[start..end];
    }

    private static string ExtractBetween(string text, string after, string before)
    {
        var a = text.IndexOf(after, StringComparison.Ordinal);
        if (a < 0) return "";
        a += after.Length;
        var b = text.IndexOf(before, a, StringComparison.Ordinal);
        return b < 0 ? "" : text[a..b].Trim();
    }
}
