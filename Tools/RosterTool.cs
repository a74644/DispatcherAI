using DispatchAgent.Data;

namespace DispatchAgent.Tools;

public static class RosterTool
{
    /// <summary>
    /// Returns role-matched guards who are not on leave.
    /// Does NOT filter by shift overlap — the agent must call check_conflict separately.
    /// </summary>
    public static string GetAvailableGuards(string requiredRole, string shiftStart, string shiftEnd)
    {
        // Only filter out guards marked IsAvailable=false (on leave / inactive)
        var candidates = SeedData.Guards
            .Where(g => g.IsAvailable && g.Role == requiredRole)
            .Select(g => $"ID:{g.Id} Name:{g.Name} Role:{g.Role} " +
                         $"Vehicle:{g.VehicleId ?? "NONE"} Base:{g.BaseLocation}")
            .ToList();

        return candidates.Count == 0
            ? $"NO_CANDIDATES for role {requiredRole}"
            : string.Join("\n", candidates);
    }
}