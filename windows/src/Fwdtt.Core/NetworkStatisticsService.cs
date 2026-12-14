using System;
using System.Collections.Generic;
using System.Linq;

namespace Fwdtt.Core;

// Real-time network speed samples collected from active VPN/proxy counters.
// Stores bounded history for graphs and aggregations.
public sealed class SpeedSample
{
    public long TimestampUtc { get; init; }
    public double DownloadBitsPerSecond { get; init; }
    public double UploadBitsPerSecond { get; init; }
}

public sealed class NetworkStatisticsService
{
    private const int MaxSamples = 1440; // 24 hours at 1-minute intervals
    private readonly object gate = new();
    private readonly List<SpeedSample> samples = [];

    public void AddSample(long timestampUtc, double downloadBps, double uploadBps)
    {
        if (!double.IsFinite(downloadBps) || downloadBps < 0 ||
            !double.IsFinite(uploadBps) || uploadBps < 0) return;

        lock (gate)
        {
            samples.Add(new SpeedSample { TimestampUtc = timestampUtc, DownloadBitsPerSecond = downloadBps, UploadBitsPerSecond = uploadBps });
            if (samples.Count > MaxSamples) samples.RemoveRange(0, samples.Count - MaxSamples);
        }
    }

    public SpeedSample[] GetSamples(int minutes)
    {
        lock (gate)
        {
            if (samples.Count == 0) return [];
            long cutoff = DateTimeOffset.UtcNow.AddMinutes(-minutes).ToUnixTimeMilliseconds();
            return samples.Where(x => x.TimestampUtc >= cutoff).ToArray();
        }
    }

    public (double maxDownload, double maxUpload, double avgDownload, double avgUpload) GetAggregates(int minutes)
    {
        var samples = GetSamples(minutes);
        if (samples.Length == 0) return (0, 0, 0, 0);
        return (
            samples.Max(x => x.DownloadBitsPerSecond),
            samples.Max(x => x.UploadBitsPerSecond),
            samples.Average(x => x.DownloadBitsPerSecond),
            samples.Average(x => x.UploadBitsPerSecond)
        );
    }

    public void Clear()
    {
        lock (gate) samples.Clear();
    }
}

// Traffic snapshot summary stored per session.
public sealed class TrafficSessionRecord
{
    public string SessionId { get; set; } = Guid.NewGuid().ToString("N");
    public long StartedAt { get; set; }
    public long? StoppedAt { get; set; }
    public long DownloadedBytes { get; set; }
    public long UploadedBytes { get; set; }
    public double PeakDownloadBps { get; set; }
    public double PeakUploadBps { get; set; }
    public string State { get; set; } = "";
}

public sealed class TrafficStatisticsService
{
    private const int MaxSessions = 500;
    private readonly object gate = new();
    private readonly List<TrafficSessionRecord> sessions = [];

    public void RecordSession(TrafficSessionRecord record)
    {
        lock (gate)
        {
            sessions.Add(record);
            if (sessions.Count > MaxSessions) sessions.RemoveRange(0, sessions.Count - MaxSessions);
        }
    }

    public TrafficSessionRecord[] GetSessions(int days)
    {
        lock (gate)
        {
            if (sessions.Count == 0) return [];
            long cutoff = DateTimeOffset.UtcNow.AddDays(-days).ToUnixTimeMilliseconds();
            return sessions.Where(x => x.StartedAt >= cutoff).OrderByDescending(x => x.StartedAt).ToArray();
        }
    }

    public (long totalDownloaded, long totalUploaded, int sessionCount) GetTotals(int days)
    {
        var sessions = GetSessions(days);
        return (
            sessions.Sum(x => x.DownloadedBytes),
            sessions.Sum(x => x.UploadedBytes),
            sessions.Length
        );
    }

    public void Clear()
    {
        lock (gate) sessions.Clear();
    }
}
