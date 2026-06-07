namespace DispatchAgent.Models;

public record DispatchRequest(
    string RequestId,
    string SiteId,
    string SiteName,
    string Location,
    DateTime ShiftStart,
    DateTime ShiftEnd,
    string RequiredRole,       // e.g. "SIA_DOOR", "PATROL", "CCTV"
    int GuardsRequired,
    string Priority            // "HIGH", "MEDIUM", "LOW"
);