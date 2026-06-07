namespace DispatchAgent.Models;

public record AssignedGuard(
    string GuardId,
    string Name,
    string Role,
    string VehicleId,
    int TravelMinutes
);

public record DispatchPlan(
    string RequestId,
    string SiteId,
    List<AssignedGuard> Assignments,
    List<string> Conflicts,
    List<string> ReasoningSteps,
    string Status               // "FULLY_STAFFED", "PARTIAL", "FAILED"
);
