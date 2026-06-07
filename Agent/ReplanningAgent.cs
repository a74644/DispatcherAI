using Azure.AI.OpenAI;
using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using DispatchAgent.Tools;
using DispatchAgent.Models;

namespace DispatchAgent.Agent;

public class ReplanningAgentRunner
{
    private readonly ChatClientAgent _agent;

    public ReplanningAgentRunner(string projectEndpoint, string modelName)
    {
        try
        {
            var projectClient = new AIProjectClient(
                new Uri(projectEndpoint),
                new DefaultAzureCredential());

            var connection = projectClient.GetConnection(typeof(AzureOpenAIClient).FullName);
            if (!connection.TryGetLocatorAsUri(out Uri? uri) || uri is null)
                throw new InvalidOperationException("Azure OpenAI connection URI not found.");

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
                    description: "Returns guards available for a given role and shift window."),

                AIFunctionFactory.Create(
                    RouteTool.GetTravelTime,
                    name: "get_travel_time",
                    description: "Returns travel time in minutes from a guard's base to a site."),

                AIFunctionFactory.Create(
                    ConflictTool.CheckConflict,
                    name: "check_conflict",
                    description: "Verifies a guard has no overlapping assignments for the window."),
            };

            _agent = chatClient.AsAIAgent(
                instructions: """
                    You are ReplannerAI. You receive a PARTIAL dispatch plan from DispatcherAI
                    via A2A handoff. Your job: attempt to recover full staffing.

                    INPUT: A JSON DispatchPlan where Status = "PARTIAL". It includes:
                    - Already assigned guards — do NOT reassign them
                    - Guards rejected due to conflicts — do NOT retry them
                    - GuardsRequired — total guards needed
                    - ShiftStart / ShiftEnd from the original request

                    RECOVERY STRATEGIES — attempt in this order, report outcome of each:

                    1. CROSS_ROLE: Check if guards with adjacent roles are available and conflict-free.
                       PATROL guards may cover CCTV monitoring positions.
                       CCTV guards may NOT cover SIA_DOOR positions.
                       Call get_available_guards with the alternate role, then check_conflict for each.

                    2. SPLIT_SHIFT: Check if the shift can be split into two halves.
                       Find one guard available from ShiftStart to midpoint, another from midpoint to ShiftEnd.
                       Both must pass check_conflict for their respective windows.

                    3. OFF_DUTY_CALL: Review all guards. If any are currently on leave but their leave
                       ends before ShiftStart, flag them as VOLUNTEER — do not auto-assign, supervisor
                       must override. Report their names and guard IDs.

                    After all strategies, if staffing is still incomplete, return Status = "FAILED"
                    with a clear explanation of why each strategy failed.

                    Show your reasoning at every step. Use the same tool-call discipline as DispatcherAI.
                    """,
                name: "ReplannerAI",
                description: "Recovery agent for PARTIAL dispatch plans",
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

    public async Task<DispatchPlan> RunAsync(A2AMessage message, DispatchRequest originalRequest)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"\n[A2A MESSAGE] From: {message.FromAgent} → To: {message.ToAgent}");
        Console.WriteLine($"[A2A MESSAGE] Type: {message.MessageType}");
        Console.WriteLine("[AGENT] ReplannerAI starting recovery reasoning...\n");
        Console.ResetColor();

        var conflicts   = new List<string>();
        var assignments = new List<AssignedGuard>();
        var reasoning   = new List<string>();

        var prompt = $"""
            A2A handoff from {message.FromAgent}.
            MessageType: {message.MessageType}

            PARTIAL plan to recover:
            {message.Payload}

            Original request site: {originalRequest.SiteName}
            Original shift: {originalRequest.ShiftStart:O} to {originalRequest.ShiftEnd:O}
            Guards required: {originalRequest.GuardsRequired}

            Attempt recovery using the three strategies in your instructions.
            """;

        await foreach (var update in _agent.RunStreamingAsync(prompt, session: null))
        {
            var text = update.Text ?? string.Empty;
            if (!string.IsNullOrEmpty(text))
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(text);
                Console.ResetColor();
            }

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

                    if (resultStr.StartsWith("CONFLICT"))
                        Console.ForegroundColor = ConsoleColor.Red;
                    else if (resultStr.StartsWith("CLEAR"))
                        Console.ForegroundColor = ConsoleColor.Green;
                    else
                        Console.ForegroundColor = ConsoleColor.Yellow;

                    Console.WriteLine($"  [TOOL ←] {resultStr}");
                    Console.ResetColor();

                    InterceptToolResult(resultStr, conflicts, assignments, reasoning);
                }
            }
        }

        Console.WriteLine();

        var needed = originalRequest.GuardsRequired;
        var status = assignments.Count == 0 ? "FAILED"
                   : assignments.Count < needed ? "PARTIAL"
                   : "FULLY_STAFFED";

        return new DispatchPlan(
            RequestId:      originalRequest.RequestId,
            SiteId:         originalRequest.SiteId,
            Assignments:    assignments,
            Conflicts:      conflicts,
            ReasoningSteps: reasoning,
            Status:         status
        );
    }

    private static void InterceptToolResult(
        string result,
        List<string> conflicts,
        List<AssignedGuard> assignments,
        List<string> reasoning)
    {
        if (result.StartsWith("CONFLICT:"))
        {
            conflicts.Add(result);
            reasoning.Add(result);
        }
        else if (result.StartsWith("CLEAR:"))
        {
            reasoning.Add(result);

            // Extract guardId from "CLEAR: G002 has no conflicts in ..."
            var parts   = result.Replace("CLEAR:", "").Trim().Split(' ');
            var guardId = parts.FirstOrDefault() ?? "";
            var guard   = Data.SeedData.Guards.FirstOrDefault(g => g.Id == guardId);
            if (guard is not null && !assignments.Any(a => a.GuardId == guardId))
            {
                var travel = LookupTravelMinutes(guardId, reasoning);
                assignments.Add(new AssignedGuard(guard.Id, guard.Name, guard.Role,
                    guard.VehicleId ?? "NONE", travel));
            }
        }
        else if (result.Contains("TRAVEL_MINUTES:"))
        {
            reasoning.Add(result);
        }
    }

    private static int LookupTravelMinutes(string guardId, List<string> reasoning)
    {
        var entry = reasoning.FirstOrDefault(r =>
            r.Contains($"GUARD:{guardId}") && r.Contains("TRAVEL_MINUTES:"));
        if (entry is null) return 0;
        var idx = entry.IndexOf("TRAVEL_MINUTES:", StringComparison.Ordinal);
        if (idx < 0) return 0;
        var start = idx + "TRAVEL_MINUTES:".Length;
        var end   = entry.IndexOf(' ', start);
        var raw   = end < 0 ? entry[start..] : entry[start..end];
        return int.TryParse(raw, out var mins) ? mins : 0;
    }
}
