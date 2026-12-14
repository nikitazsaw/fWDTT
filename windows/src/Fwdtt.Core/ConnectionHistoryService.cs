using System;
using System.Collections.Generic;
using System.Linq;

namespace Fwdtt.Core;

public sealed class ConnectionSessionRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public long ConnectedAt { get; set; }
    public long? DisconnectedAt { get; set; }
    public TimeSpan Duration => DisconnectedAt.HasValue
        ? TimeSpan.FromMilliseconds(DisconnectedAt.Value - ConnectedAt)
        : TimeSpan.FromMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ConnectedAt);
    public int? Slot { get; set; }
    public string? ProfileName { get; set; }
    public string? Server { get; set; }
    public long DownloadedBytes { get; set; }
    public long UploadedBytes { get; set; }
    public string DisconnectReason { get; set; } = "";
    public string Status { get; set; } = ""; // completed, interrupted, active
}

public sealed class ConnectionHistoryService
{
    private const int MaxRecords = 1000;
    private readonly object gate = new();
    private readonly List<ConnectionSessionRecord> sessions = [];

    public void RecordSession(ConnectionSessionRecord record)
    {
        lock (gate)
        {
            sessions.Add(record);
            if (sessions.Count > MaxRecords) sessions.RemoveRange(0, sessions.Count - MaxRecords);
        }
    }

    public void UpdateActiveSession(string id, Action<ConnectionSessionRecord> update)
    {
        lock (gate)
        {
            var record = sessions.LastOrDefault(x => x.Id == id && x.Status == "active");
            if (record != null) update(record);
        }
    }

    public void CloseActiveSession(string id, string reason, string status = "completed")
    {
        lock (gate)
        {
            var record = sessions.LastOrDefault(x => x.Id == id && x.Status == "active");
            if (record != null)
            {
                record.DisconnectedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                record.DisconnectReason = reason;
                record.Status = status;
            }
        }
    }

    public ConnectionSessionRecord[] GetSessions(int days)
    {
        lock (gate)
        {
            if (sessions.Count == 0) return [];
            long cutoff = DateTimeOffset.UtcNow.AddDays(-days).ToUnixTimeMilliseconds();
            return sessions.Where(x => x.ConnectedAt >= cutoff).OrderByDescending(x => x.ConnectedAt).ToArray();
        }
    }

    public ConnectionSessionRecord? GetActiveSession()
    {
        lock (gate)
        {
            return sessions.LastOrDefault(x => x.Status == "active");
        }
    }

    public void Clear()
    {
        lock (gate) sessions.Clear();
    }
}
