namespace DispatchAgent.Tools;

public static class NotifyTool
{
    /// <summary>
    /// Simulates sending a dispatch notification.
    /// In production this would fire Firebase FCM or write to SFTP.
    /// </summary>
    public static string SendDispatchNotification(string guardId, string siteId,
        string shiftStart, string shiftEnd)
    {
        // Simulated — would be Firebase Admin SDK call in production
        var notificationId = Guid.NewGuid().ToString("N")[..8].ToUpper();
        Console.WriteLine($"\n  [NOTIFY] → Guard {guardId} assigned to {siteId} " +
                          $"({shiftStart} - {shiftEnd}) | NotifID: {notificationId}");
        return $"NOTIFIED: Guard {guardId} → Site {siteId} | ID:{notificationId}";
    }
}