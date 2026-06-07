using DispatchAgent.Models;

namespace DispatchAgent.Infrastructure;

public static class SupervisorGate
{
    public static bool ApproveRequest(DispatchRequest request)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("\n╔══════════════════════════════════════════════════════╗");
        Console.WriteLine("║           [SUPERVISOR] REQUEST REVIEW                ║");
        Console.WriteLine("╠══════════════════════════════════════════════════════╣");
        Console.WriteLine(Row($"  ID       : {request.RequestId}"));
        Console.WriteLine(Row($"  Site     : {request.SiteName}"));
        Console.WriteLine(Row($"  Role     : {request.RequiredRole}"));
        Console.WriteLine(Row($"  Priority : {request.Priority}"));
        Console.WriteLine(Row($"  Guards   : {request.GuardsRequired}"));
        Console.WriteLine(Row($"  Shift    : {request.ShiftStart:HH:mm} - {request.ShiftEnd:HH:mm} UTC"));
        Console.WriteLine("╚══════════════════════════════════════════════════════╝");
        Console.ResetColor();

        Console.Write("\nApprove this request? (yes/no): ");
        var input = Console.ReadLine()?.Trim().ToLowerInvariant();
        return input == "yes";
    }

    public static bool ApprovePlan(DispatchPlan plan, DispatchRequest request)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("\n╔══════════════════════════════════════════════════════╗");
        Console.WriteLine("║           [SUPERVISOR] PLAN REVIEW                   ║");
        Console.WriteLine("╠══════════════════════════════════════════════════════╣");
        Console.WriteLine(Row($"  Request  : {plan.RequestId}"));
        Console.WriteLine(Row($"  Site     : {request.SiteName}"));
        Console.WriteLine(Row($"  Status   : {plan.Status}"));
        Console.WriteLine(Row($"  Assigned : {plan.Assignments.Count} guard(s)"));

        foreach (var a in plan.Assignments)
            Console.WriteLine(Row($"    + {a.Name} ({a.GuardId}) — {a.TravelMinutes}min travel"));

        if (plan.Conflicts.Count > 0)
        {
            Console.WriteLine(Row($"  Conflicts: {plan.Conflicts.Count} detected"));
            foreach (var c in plan.Conflicts)
                Console.WriteLine(Row($"    x {c[..Math.Min(c.Length, 46)]}"));
        }

        Console.WriteLine("╚══════════════════════════════════════════════════════╝");
        Console.ResetColor();

        Console.Write("\nApprove dispatch plan? (yes/no): ");
        var input = Console.ReadLine()?.Trim().ToLowerInvariant();
        return input == "yes";
    }

    private static string Row(string content)
    {
        const int W = 53;
        if (content.Length > W) content = content[..W];
        return $"║{content.PadRight(W)}║";
    }
}
