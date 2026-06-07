using DispatchAgent.Data;

namespace DispatchAgent.Tools;

public static class FatigueTool
{
    private const double MaxDailyHours = 10.0;

    public static string CheckFatigueLimit(string guardId)
    {
        var today = DateTime.UtcNow.Date;

        var hoursWorked = SeedData.ActiveBookings
            .Where(b => b.GuardId == guardId && b.ShiftStart.Date == today)
            .Sum(b => (b.ShiftEnd - b.ShiftStart).TotalHours);

        var remaining = MaxDailyHours - hoursWorked;

        return remaining <= 0
            ? $"FATIGUE_LIMIT_REACHED: {guardId} has worked {hoursWorked:F1}h today — cannot assign"
            : $"FATIGUE_OK: {guardId} has worked {hoursWorked:F1}h today, {remaining:F1}h remaining";
    }
}
