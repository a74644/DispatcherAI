using DispatchAgent.Data;

namespace DispatchAgent.Tools;

public static class PriorityTool
{
    /// <summary>
    /// Returns priority score and recommended staffing buffer for a site.
    /// HIGH sites get +1 guard buffer recommendation.
    /// </summary>
    public static string GetSitePriority(string siteId)
    {
        var site = SeedData.Sites.FirstOrDefault(s => s.Id == siteId);
        if (site == null) return $"SITE_NOT_FOUND:{siteId}";

        var (score, buffer, note) = site.DefaultPriority switch
        {
            "HIGH"   => (100, 1, "Critical site — always staff buffer guard"),
            "MEDIUM" => (60,  0, "Standard staffing sufficient"),
            "LOW"    => (30,  0, "Minimum staffing acceptable"),
            _        => (50,  0, "Unknown priority — treat as MEDIUM")
        };

        return $"SITE:{siteId} NAME:{site.Name} PRIORITY:{site.DefaultPriority} " +
               $"SCORE:{score} BUFFER:{buffer} NOTE:{note}";
    }
}