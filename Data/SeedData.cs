namespace DispatchAgent.Data;

public static class SeedData
{
    public static List<Guard> Guards => new()
    {
        new("G001", "Rahul Verma",   "SIA_DOOR", true,  "V01", "Prayagraj Central"),
        new("G002", "Priya Singh",   "PATROL",   true,  "V02", "Civil Lines"),
        new("G003", "Amit Sharma",   "SIA_DOOR", false, "V03", "Allahabad Junction"),  // on leave
        new("G004", "Neha Gupta",    "CCTV",     true,  null,  "George Town"),
        new("G005", "Suresh Yadav",  "PATROL",   true,  "V04", "Naini"),
        new("G006", "Deepak Mishra", "SIA_DOOR", true,  "V05", "Mumfordganj"),
        new("G007", "Kavita Joshi",  "CCTV",     true,  null,  "Colonelganj"),
        new("G008", "Vijay Tiwari",  "PATROL",   true,  "V06", "Prayagraj Central"),
        new("G009", "Ravi Shankar",   "SIA_DOOR", true,  "V07", "Naini"),
        new("G010", "Sunita Patel",   "SIA_DOOR", true,  "V08", "Civil Lines"),
        new("G011", "Manoj Kumar",    "SIA_DOOR", true,  "V09", "George Town"),
    };

    public static List<Site> Sites => new()
    {
        new("S001", "HCL Tech Park",         "Naini Industrial Area",   "HIGH"),
        new("S002", "Prayagraj Railway Stn",  "Civil Lines",             "HIGH"),
        new("S003", "Phoenix Mall",           "George Town",             "MEDIUM"),
        new("S004", "District Collectorate",  "Civil Lines",             "HIGH"),
        new("S005", "Dmart Naini",            "Naini",                   "LOW"),
        
    };

    public static List<ShiftBooking> ActiveBookings => new()
    {
        // G001 booked 08:00-13:00 IST = 02:30-07:30 UTC
        new("G001", "S002",
            new DateTime(2026, 6, 7, 2, 30, 0, DateTimeKind.Utc),
            new DateTime(2026, 6, 7, 7, 30, 0, DateTimeKind.Utc)),

        // G005 booked 06:00-14:00 IST = 00:30-08:30 UTC
        new("G005", "S003",
            new DateTime(2026, 6, 7, 0, 30, 0, DateTimeKind.Utc),
            new DateTime(2026, 6, 7, 8, 30, 0, DateTimeKind.Utc)),

        // G006 booked 18:00-23:00 IST = 12:30-17:30 UTC  ← overlaps our 14:00-22:00 IST shift
        new("G006", "S004",
            new DateTime(2026, 6, 7, 12, 30, 0, DateTimeKind.Utc),
            new DateTime(2026, 6, 7, 17, 30, 0, DateTimeKind.Utc)),
    };

    // Travel time matrix in minutes between location areas (direction-agnostic — RouteTool checks both keys)
    public static Dictionary<(string, string), int> TravelMatrix => new()
    {
        // Prayagraj Central (G001, G008)
        { ("Prayagraj Central", "Naini Industrial Area"),  25 },
        { ("Prayagraj Central", "Civil Lines"),             10 },
        { ("Prayagraj Central", "George Town"),             15 },
        { ("Prayagraj Central", "Naini"),                   22 },
        { ("Prayagraj Central", "Colonelganj"),             20 },

        // Civil Lines (G002, G010)
        { ("Civil Lines",       "Naini Industrial Area"),  30 },
        { ("Civil Lines",       "George Town"),             12 },
        { ("Civil Lines",       "Colonelganj"),             18 },
        { ("Civil Lines",       "Naini"),                   28 },

        // Naini (G005, G009)
        { ("Naini",             "Naini"),                    0 },  // same area
        { ("Naini",             "Naini Industrial Area"),    8 },
        { ("Naini",             "George Town"),             20 },
        { ("Naini",             "Colonelganj"),             25 },

        // George Town (G004, G011)
        { ("George Town",       "Naini Industrial Area"),  28 },
        { ("George Town",       "Colonelganj"),             10 },

        // Mumfordganj (G006)
        { ("Mumfordganj",       "Naini Industrial Area"),  32 },
        { ("Mumfordganj",       "Civil Lines"),             20 },
        { ("Mumfordganj",       "George Town"),             15 },
        { ("Mumfordganj",       "Naini"),                   30 },
        { ("Mumfordganj",       "Colonelganj"),             22 },

        // Colonelganj (G007)
        { ("Colonelganj",       "Naini Industrial Area"),  35 },

        // Allahabad Junction (G003 — on leave, but complete for data integrity)
        { ("Allahabad Junction", "Naini Industrial Area"), 20 },
        { ("Allahabad Junction", "Civil Lines"),            15 },
        { ("Allahabad Junction", "George Town"),            18 },
        { ("Allahabad Junction", "Naini"),                  22 },
        { ("Allahabad Junction", "Colonelganj"),            25 },
    };
}

public record Guard(
    string Id, string Name, string Role,
    bool IsAvailable, string? VehicleId, string BaseLocation
);

public record Site(
    string Id, string Name, string Location, string DefaultPriority
);

public record ShiftBooking(
    string GuardId, string SiteId,
    DateTime ShiftStart, DateTime ShiftEnd
);