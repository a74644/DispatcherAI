using DispatchAgent.Data;

namespace DispatchAgent.Tools;

public static class ConflictTool
{
    /// <summary>
    /// Checks if assigning a guard to a shift would create a conflict.
    /// Returns CLEAR or CONFLICT with reason.
    /// </summary>
    public static string CheckConflict(string guardId, string shiftStart, string shiftEnd)
    {
        // ConflictTool.cs — same replacement
        var start = DateTime.Parse(shiftStart, null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
        var end   = DateTime.Parse(shiftEnd,   null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();

        var conflict = SeedData.ActiveBookings
            .FirstOrDefault(b => b.GuardId == guardId
                              && b.ShiftStart < end
                              && b.ShiftEnd > start);

        if (conflict == null)
            return $"CLEAR: {guardId} has no conflicts in {shiftStart}-{shiftEnd}";

        return $"CONFLICT: {guardId} is booked at {conflict.SiteId} " +
               $"from {conflict.ShiftStart:HH:mm} to {conflict.ShiftEnd:HH:mm}";
    }
}