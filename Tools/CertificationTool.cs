namespace DispatchAgent.Tools;

public static class CertificationTool
{
    private const int ExpiringThresholdDays = 21;

    // Days offset from UtcNow — negative = already expired
    private static readonly Dictionary<string, int> ExpiryOffsets = new()
    {
        { "G006_SIA_DOOR",  -5  },  // CERT_EXPIRED
        { "G009_SIA_DOOR",   3  },  // CERT_EXPIRING
        { "G011_SIA_DOOR",  10  },  // CERT_EXPIRING
        { "G001_SIA_DOOR", 365  },
        { "G010_SIA_DOOR", 365  },
        { "G002_PATROL",   365  },
        { "G005_PATROL",   365  },
        { "G008_PATROL",   365  },
        { "G004_CCTV",     365  },
        { "G007_CCTV",     365  },
    };

    public static string CheckCertification(string guardId, string requiredCertification)
    {
        var key = $"{guardId}_{requiredCertification}";
        if (!ExpiryOffsets.TryGetValue(key, out var offsetDays))
            return $"CERT_NOT_FOUND: {guardId} has no {requiredCertification} record";

        var daysLeft = offsetDays; // offset IS daysLeft — computed relative to now

        if (daysLeft < 0)
            return $"CERT_EXPIRED: {guardId} {requiredCertification} expired {-daysLeft} days ago — REJECT";

        if (daysLeft <= ExpiringThresholdDays)
            return $"CERT_EXPIRING: {guardId} {requiredCertification} expires in {daysLeft} days — WARN supervisor";

        return $"CERT_VALID: {guardId} {requiredCertification} valid for {daysLeft} more days";
    }
}
