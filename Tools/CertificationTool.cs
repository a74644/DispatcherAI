namespace DispatchAgent.Tools;

public static class CertificationTool
{
    private static readonly Dictionary<string, DateTime> ExpiryDates = new()
    {
        // G006 SIA — CERT_EXPIRED (5 days ago)
        { "G006_SIA", DateTime.UtcNow.AddDays(-5) },
        // G009 SIA — CERT_EXPIRING (3 days)
        { "G009_SIA", DateTime.UtcNow.AddDays(3) },
        // G011 SIA — CERT_EXPIRING (10 days)
        { "G011_SIA", DateTime.UtcNow.AddDays(10) },
        // All other SIA guards — CERT_VALID (1 year)
        { "G001_SIA", DateTime.UtcNow.AddDays(365) },
        { "G010_SIA", DateTime.UtcNow.AddDays(365) },
        { "G002_PATROL", DateTime.UtcNow.AddDays(365) },
        { "G005_PATROL", DateTime.UtcNow.AddDays(365) },
        { "G008_PATROL", DateTime.UtcNow.AddDays(365) },
        { "G004_CCTV",   DateTime.UtcNow.AddDays(365) },
        { "G007_CCTV",   DateTime.UtcNow.AddDays(365) },
    };

    public static string CheckCertification(string guardId, string requiredCertification)
    {
        var key = $"{guardId}_{requiredCertification}";
        if (!ExpiryDates.TryGetValue(key, out var expiry))
            return $"CERT_NOT_FOUND: {guardId} has no {requiredCertification} record";

        var daysLeft = (int)(expiry - DateTime.UtcNow).TotalDays;

        if (daysLeft < 0)
            return $"CERT_EXPIRED: {guardId} {requiredCertification} expired {-daysLeft} days ago — REJECT";

        if (daysLeft <= 21)
            return $"CERT_EXPIRING: {guardId} {requiredCertification} expires in {daysLeft} days — WARN supervisor";

        return $"CERT_VALID: {guardId} {requiredCertification} valid for {daysLeft} more days";
    }
}
