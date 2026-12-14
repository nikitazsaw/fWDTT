using System;
using System.Collections.Generic;
using System.Linq;

namespace Fwdtt.Core;

public sealed class PingSample
{
    public long TimestampUtc { get; init; }
    public double Milliseconds { get; init; }
    public string Status { get; init; } = ""; // ok, timeout, error, unavailable
    public string Route { get; init; } = ""; // vpn, proxy
}

public sealed class PingMonitoringService
{
    private const int MaxSamples = 1000;
    private readonly object gate = new();
    private readonly List<PingSample> samples = [];

    public void AddSample(long timestampUtc, double milliseconds, string status, string route)
    {
        if (!double.IsFinite(milliseconds) || milliseconds < 0) return;

        lock (gate)
        {
            samples.Add(new PingSample { TimestampUtc = timestampUtc, Milliseconds = milliseconds, Status = status, Route = route });
            if (samples.Count > MaxSamples) samples.RemoveRange(0, samples.Count - MaxSamples);
        }
    }

    public void AddFailure(long timestampUtc, string status, string route)
    {
        lock (gate)
        {
            samples.Add(new PingSample { TimestampUtc = timestampUtc, Milliseconds = -1, Status = status, Route = route });
            if (samples.Count > MaxSamples) samples.RemoveRange(0, samples.Count - MaxSamples);
        }
    }

    public PingSample[] GetSamples(int minutes)
    {
        lock (gate)
        {
            if (samples.Count == 0) return [];
            long cutoff = DateTimeOffset.UtcNow.AddMinutes(-minutes).ToUnixTimeMilliseconds();
            return samples.Where(x => x.TimestampUtc >= cutoff).ToArray();
        }
    }

    public (double min, double max, double avg, double packetLoss, int total, int successful) GetStats(int minutes)
    {
        var samples = GetSamples(minutes);
        if (samples.Length == 0) return (0, 0, 0, 0, 0, 0);

        var successful = samples.Where(x => x.Milliseconds >= 0).ToArray();
        var total = samples.Length;
        var packetLoss = total > 0 ? (double)(total - successful.Length) / total * 100 : 0;

        if (successful.Length == 0) return (0, 0, 0, packetLoss, total, 0);

        return (
            successful.Min(x => x.Milliseconds),
            successful.Max(x => x.Milliseconds),
            successful.Average(x => x.Milliseconds),
            packetLoss,
            total,
            successful.Length
        );
    }

    public double? GetLatestSuccessful()
    {
        lock (gate)
        {
            return samples.LastOrDefault(x => x.Milliseconds >= 0)?.Milliseconds;
        }
    }

    public void Clear()
    {
        lock (gate) samples.Clear();
    }
}

public sealed class ConnectionQualityService
{
    // Evaluates connection quality based on real measurements.
    public enum QualityLevel { Excellent, Good, Fair, Poor, NoConnection }

    public static QualityLevel Evaluate(double? pingMs, double packetLossPercent, bool isConnected, int errorCount)
    {
        if (!isConnected || errorCount > 5) return QualityLevel.NoConnection;
        if (pingMs == null) return QualityLevel.NoConnection;

        var ms = pingMs.Value;
        if (packetLossPercent > 10 || ms > 500) return QualityLevel.Poor;
        if (packetLossPercent > 3 || ms > 250) return QualityLevel.Fair;
        if (packetLossPercent > 1 || ms > 120) return QualityLevel.Good;
        return QualityLevel.Excellent;
    }

    public static string QualityLabel(QualityLevel level) => level switch
    {
        QualityLevel.Excellent => "Отличное",
        QualityLevel.Good => "Хорошее",
        QualityLevel.Fair => "Среднее",
        QualityLevel.Poor => "Низкое",
        QualityLevel.NoConnection => "Нет соединения",
        _ => "Нет соединения"
    };

    public static string QualityBrushKey(QualityLevel level) => level switch
    {
        QualityLevel.Excellent => "QwdttSuccessBrush",
        QualityLevel.Good => "QwdttSuccessBrush",
        QualityLevel.Fair => "QwdttWarningBrush",
        QualityLevel.Poor => "QwdttErrorBrush",
        QualityLevel.NoConnection => "QwdttTextSecondaryBrush",
        _ => "QwdttTextSecondaryBrush"
    };
}
