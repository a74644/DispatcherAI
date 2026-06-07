using DispatchAgent.Data;

namespace DispatchAgent.Tools;

public static class RouteTool
{
    public static string GetTravelTime(string guardId, string siteId)
    {
        var guard = SeedData.Guards.FirstOrDefault(g => g.Id == guardId);
        var site  = SeedData.Sites.FirstOrDefault(s => s.Id == siteId);

        if (guard == null) return $"ERROR:GUARD_NOT_FOUND:{guardId}";
        if (site == null)  return $"ERROR:SITE_NOT_FOUND:{siteId}";

        var matrix = SeedData.TravelMatrix;
        var key1 = (guard.BaseLocation, site.Location);
        var key2 = (site.Location, guard.BaseLocation);

        if (matrix.TryGetValue(key1, out var mins) || matrix.TryGetValue(key2, out mins))
            return $"GUARD:{guardId} BASE:{guard.BaseLocation} SITE:{siteId} " +
                   $"LOCATION:{site.Location} TRAVEL_MINUTES:{mins}";

        // Log the miss so we can see exactly which key is missing
        return $"GUARD:{guardId} BASE:{guard.BaseLocation} SITE:{siteId} " +
               $"LOCATION:{site.Location} TRAVEL_MINUTES:30 " +
               $"NOTE:key_not_found_in_matrix({guard.BaseLocation}↔{site.Location})_using_default";
    }
}