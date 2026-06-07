using System.Text.Json;
using DispatchAgent.Models;

namespace DispatchAgent.Infrastructure;

public static class AuditLogger
{
    private static readonly JsonSerializerOptions JsonOpts =
        new() { WriteIndented = true };

    public static async Task WriteAsync(
        DispatchPlan plan,
        DispatchRequest request,
        string approvedBy,
        string status,
        string reasoningLog = "")
    {
        var now = DateTime.UtcNow;
        var record = new
        {
            plan.RequestId,
            Timestamp  = now.ToString("O"),
            Site       = request.SiteName,
            request.Priority,
            Status     = status,
            ApprovedBy = approvedBy,
            Assigned   = plan.Assignments.Select(a => a.GuardId).ToArray(),
            Conflicts  = plan.Conflicts.Select(c =>
            {
                // Format: "CONFLICT: G006 is booked at S004 from 12:30 to 17:30"
                var parts = c.Replace("CONFLICT:", "").Trim().Split(' ');
                return new { GuardId = parts.FirstOrDefault("?"), Reason = c };
            }).ToArray(),
            CertWarnings = plan.ReasoningSteps
                .Where(r => r.Contains("CERT_EXPIRING"))
                .ToArray(),
            ReasoningLog = reasoningLog,
        };

        var json     = JsonSerializer.Serialize(record, JsonOpts);
        var fileName = $"dispatch_{plan.RequestId}_{now:yyyyMMddHHmmss}.json";
        var path     = Path.Combine("logs", fileName);

        Directory.CreateDirectory("logs");
        await File.WriteAllTextAsync(path, json);

        Console.ForegroundColor = ConsoleColor.DarkYellow;
        Console.WriteLine($"\n[AUDIT] Written → {path}");
        Console.ResetColor();

        await UploadToBlobAsync(json, fileName);
    }

    private static async Task UploadToBlobAsync(string json, string blobName)
    {
        // TODO: wire up Azure.Storage.Blobs for production
        // var connStr  = Environment.GetEnvironmentVariable("AZURE_STORAGE_CONN");
        // var client   = new BlobServiceClient(connStr);
        // var container = client.GetBlobContainerClient("dispatches");
        // await container.UploadBlobAsync(blobName, BinaryData.FromString(json));
        await Task.CompletedTask;
    }
}
