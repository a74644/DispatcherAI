using System.Text.Json;
using DispatchAgent.Infrastructure;
using DispatchAgent.Models;
using DispatchAgent.Tools;

namespace DispatchAgent.Agent;

public class AgentOrchestrator
{
    private readonly DispatchAgentRunner  _dispatcher;
    private readonly ReplanningAgentRunner _replanner;

    private static readonly JsonSerializerOptions JsonOpts =
        new() { WriteIndented = true };

    public AgentOrchestrator(string projectEndpoint, string modelName)
    {
        _dispatcher = new DispatchAgentRunner(projectEndpoint, modelName);
        _replanner  = new ReplanningAgentRunner(projectEndpoint, modelName);
    }

    public async Task RunAllAsync(IEnumerable<DispatchRequest> scenarios)
    {
        foreach (var request in scenarios)
        {
            PrintScenarioHeader(request);

            // ── Orchestrator-level validation (agent never runs if invalid) ───
            var validationResult = ValidateTool.ValidateRequest(
                request.RequestId, request.SiteId, request.RequiredRole,
                request.ShiftStart.ToString("O"), request.ShiftEnd.ToString("O"));

            if (validationResult != "VALID")
            {
                Console.ForegroundColor = ConsoleColor.Red;
                var errList = validationResult.Split(';', StringSplitOptions.TrimEntries);
                Console.WriteLine($"\n[VALIDATION FAILED] {errList.Length} error(s) detected:");
                foreach (var e in errList)
                    Console.WriteLine($"  x {e}");
                Console.ResetColor();

                var failedPlan = EmptyPlan(request, "VALIDATION_FAILED");
                await AuditLogger.WriteAsync(failedPlan, request, "system", "VALIDATION_FAILED");
                PrintSeparator();
                continue;
            }

            // ── Gate 1: supervisor approves the request ───────────────────────
            if (!SupervisorGate.ApproveRequest(request))
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[DISPATCH CANCELLED] — Supervisor rejected request.");
                Console.ResetColor();

                var cancelledPlan = EmptyPlan(request, "CANCELLED");
                await AuditLogger.WriteAsync(cancelledPlan, request, "supervisor", "CANCELLED");
                PrintSeparator();
                continue;
            }

            // ── Dispatch agent reasoning ──────────────────────────────────────
            var json = JsonSerializer.Serialize(request, JsonOpts);
            Console.WriteLine(json);
            Console.WriteLine(new string('─', 54));

            var plan = await _dispatcher.RunDispatchAsync(json, request);

            // ── A2A handoff if PARTIAL ────────────────────────────────────────
            if (plan.Status == "PARTIAL")
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("\n[A2A] PARTIAL plan detected — handing off to ReplannerAI...");
                Console.ResetColor();

                var a2aMessage = new A2AMessage(
                    FromAgent:   "DispatcherAI",
                    ToAgent:     "ReplannerAI",
                    MessageType: "PARTIAL_PLAN_RECOVERY_REQUEST",
                    Payload:     JsonSerializer.Serialize(plan));

                var recovered = await _replanner.RunAsync(a2aMessage, request);

                plan = plan with
                {
                    Assignments = plan.Assignments
                        .Concat(recovered.Assignments)
                        .DistinctBy(a => a.GuardId)
                        .ToList(),
                    Status = recovered.Status,
                };

                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"[A2A] ReplannerAI returned: {plan.Status}");
                Console.ResetColor();
            }

            // ── Gate 2: supervisor approves the plan ──────────────────────────
            PrintDispatchBoard(plan, request);

            if (!SupervisorGate.ApprovePlan(plan, request))
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[DISPATCH REJECTED] — Supervisor rejected plan.");
                Console.ResetColor();

                await AuditLogger.WriteAsync(plan, request, "supervisor", "REJECTED");
                PrintSeparator();
                continue;
            }

            // ── Fire notifications ────────────────────────────────────────────
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("\n[NOTIFICATIONS] Firing approved assignments...");
            Console.ResetColor();

            foreach (var assignment in plan.Assignments)
            {
                NotifyTool.SendDispatchNotification(
                    assignment.GuardId,
                    request.SiteId,
                    request.ShiftStart.ToString("O"),
                    request.ShiftEnd.ToString("O"));
            }

            // ── Audit ─────────────────────────────────────────────────────────
            await AuditLogger.WriteAsync(plan, request, "supervisor", plan.Status);

            PrintSeparator();
            await Task.Delay(2000);
        }
    }

    private static DispatchPlan EmptyPlan(DispatchRequest request, string status) =>
        new(request.RequestId, request.SiteId,
            new List<AssignedGuard>(), new List<string>(), new List<string>(), status);

    private static void PrintScenarioHeader(DispatchRequest request)
    {
        const int W = 53;
        static string HdrRow(string content)
        {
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
    }

    private static void PrintDispatchBoard(DispatchPlan plan, DispatchRequest request)
    {
        const int W = 53;
        static string Row(string content)
        {
            if (content.Length > W) content = content[..W];
            return $"║{content.PadRight(W)}║";
        }
        static void Divider() =>
            Console.WriteLine("╠══════════════════════════════════════════════════════╣");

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

    private static void PrintSeparator() =>
        Console.WriteLine("\n" + new string('═', 54) + "\n");
}
