using DispatchAgent.Data;

namespace DispatchAgent.Tools;

public static class ValidateTool
{
    public static string ValidateRequest(
        string requestId, string siteId, string requiredRole,
        string shiftStart, string shiftEnd)
    {
        var errors = new List<string>();

        if (!SeedData.Sites.Any(s => s.Id == siteId))
            errors.Add($"INVALID_SITE:{siteId} not found in roster");

        var validRoles = new[] { "SIA_DOOR", "PATROL", "CCTV" };
        if (!validRoles.Contains(requiredRole))
            errors.Add($"INVALID_ROLE:{requiredRole} — valid: {string.Join(", ", validRoles)}");

        var start = DateTime.Parse(shiftStart, null,
            System.Globalization.DateTimeStyles.RoundtripKind);
        var end = DateTime.Parse(shiftEnd, null,
            System.Globalization.DateTimeStyles.RoundtripKind);

        if (end <= start)
            errors.Add("INVALID_WINDOW:ShiftEnd must be after ShiftStart");
        else if ((end - start).TotalHours > 12)
            errors.Add("INVALID_WINDOW:Shift exceeds 12-hour maximum");

        return errors.Count == 0 ? "VALID" : string.Join("; ", errors);
    }
}
