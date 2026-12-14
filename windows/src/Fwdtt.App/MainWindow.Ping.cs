using System.Diagnostics;
using System.Net;
using System.Net.Http;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Fwdtt.Core;
using Fwdtt.Platform;
using Fwdtt.Protocol;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    private readonly TextBlock pingValue = new() { Text = "—", FontSize = 32, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock pingQuality = Paragraph("");
    private readonly TextBlock pingHint = Paragraph("");
    private readonly Sparkline pingGraph = new();
    private readonly DispatcherTimer pingTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private HttpClient? pingHttp;
    private ProxyAccessDetails? pingProxyDetails;
    private string pingHttpKey = "", pingConnectionKey = "";
    private bool pingBusy;
    private double? pingLastValue;
    private DateTimeOffset pingLastAt;

    private void InitializePing()
    {
        pingTimer.Tick += async (_, _) => await MeasurePingAsync();
        pingTimer.Start();
        Closed += (_, _) => { pingTimer.Stop(); pingHttp?.Dispose(); pingHttp = null; };
    }

    private static bool SameRuntime(ServiceSnapshot? current, ServiceSnapshot expected) =>
        current != null && current.InstanceId == expected.InstanceId && current.Generation == expected.Generation &&
        current.Slot == expected.Slot && current.TransportEpoch == expected.TransportEpoch &&
        current.State == expected.State && current.State is "vpn_ready" or "proxy_ready";

    private void RefreshPingPresentation()
    {
        string key = snapshot is { State: "vpn_ready" or "proxy_ready" } value
            ? $"{value.InstanceId}|{value.Generation}|{value.Slot}|{value.TransportEpoch}|{value.State}|{value.Mode}|{value.ProxyPort}"
            : "";
        if (key != pingConnectionKey)
        {
            pingConnectionKey = key;
            pingHttp?.Dispose(); pingHttp = null; pingHttpKey = "";
            pingProxyDetails = null; pingLastValue = null; pingGraph.Reset();
            if (key.Length == 0)
            {
                pingValue.Text = "—";
                pingQuality.Text = "Нет подключения";
                pingQuality.Foreground = Brush("QwdttTextSecondaryBrush");
                pingHint.Text = "Пинг измеряется через активное подключение FWDTT.";
            }
            else
            {
                pingValue.Text = "…";
                pingQuality.Text = "Измеряем";
                pingQuality.Foreground = Brush("QwdttTextSecondaryBrush");
                pingHint.Text = "Задержка до контрольного узла Cloudflare.";
            }
        }
        if (pingLastValue is double last && pingConnectionKey.Length > 0)
            pingHint.Text = $"Cloudflare через {(snapshot?.State == "proxy_ready" ? "локальный прокси" : "VPN")} · {pingLastAt:HH:mm:ss}";
    }

    private async Task MeasurePingAsync()
    {
        if (closing || exitPending || pingBusy || !uiServiceAvailable) return;
        var current = snapshot;
        if (current is not { State: "vpn_ready" or "proxy_ready" } ready) { RefreshPingPresentation(); return; }
        if (ready.State == "vpn_ready" && ready.VpnInterfaceIndex == 0)
        {
            ApplyPing(null, "Интерфейс VPN ещё не готов.");
            return;
        }
        pingBusy = true;
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            string key = $"{ready.InstanceId}|{ready.Generation}|{ready.TransportEpoch}|{ready.State}|{ready.ProxyPort}|{ready.Mode}";
            if (pingHttp == null || pingHttpKey != key)
            {
                pingHttp?.Dispose(); pingHttp = null;
                var client = await CreatePingClientAsync(ready, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                if (closing || exitPending) return;
                pingHttp = client.Client; pingHttpKey = key;
            }
            string target = ready.State == "vpn_ready"
                ? $"https://{ConnectionSpeedTest.Host}/__down?bytes=0"
                : ProxyDiagnostics.Target;
            using var request = new HttpRequestMessage(HttpMethod.Get, target) { Version = HttpVersion.Version11, VersionPolicy = HttpVersionPolicy.RequestVersionExact };
            request.Headers.UserAgent.ParseAdd("Fwdtt/" + RuntimeContract.Version);
            var clock = Stopwatch.StartNew();
            using var response = await pingHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel.Token);
            clock.Stop();
            if (closing || exitPending || !SameRuntime(snapshot, ready)) return;
            ApplyPing(clock.Elapsed.TotalMilliseconds, ready.State == "proxy_ready" ? "локальный прокси" : "VPN");
        }
        catch (OperationCanceledException) when (!closing && !exitPending)
        {
            if (SameRuntime(snapshot, ready))
            {
                pingMonitor.AddFailure(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "timeout", snapshot?.State == "proxy_ready" ? "proxy" : "vpn");
                ApplyPing(null, "Контрольный узел не ответил вовремя.");
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or System.Net.Sockets.SocketException)
        {
            if (SameRuntime(snapshot, ready))
            {
                pingMonitor.AddFailure(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "error", snapshot?.State == "proxy_ready" ? "proxy" : "vpn");
                ApplyPing(null, NetworkFailure.Detail(NetworkFailure.Code(error)) ?? "Контрольный узел недоступен.");
            }
        }
        catch (Exception) { /* A poll failure is informational; do not spam the log. */ }
        finally { pingBusy = false; }
    }

    private async Task<(HttpClient Client, string Target)> CreatePingClientAsync(ServiceSnapshot current, CancellationToken token)
    {
        HttpMessageHandler handler;
        if (current.State == "proxy_ready")
        {
            if (pingProxyDetails == null)
            {
                var details = await client.CallAsync(new() { Operation = "proxy_details", ExpectedRuntime = new(current.InstanceId, current.Generation) }, token);
                if (!details.Ok || details.Proxy is not { } access || access.InstanceId != current.InstanceId || access.Generation != current.Generation)
                    throw new IOException("Proxy credentials are not available.");
                pingProxyDetails = access;
            }
            string host = ProxyNetworking.IncludesDevice(current.ProxyAccess) ? "127.0.0.1" : current.ProxyLanAddress;
            handler = ProxyDiagnostics.CreateMeasurementHandler(current.ProxyPort, current.Mode, current.ProxyAuthentication,
                pingProxyDetails.Username, pingProxyDetails.Password, host);
        }
        else
        {
            handler = SpeedTestNetwork.CreateVpnHandler(current.VpnInterfaceIndex);
        }
        var value = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        return (value, current.State == "vpn_ready" ? $"https://{ConnectionSpeedTest.Host}/__down?bytes=0" : ProxyDiagnostics.Target);
    }

    private void ApplyPing(double? milliseconds, string note)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var route = snapshot?.State == "proxy_ready" ? "proxy" : "vpn";

        if (milliseconds is double ms && ms > 0)
        {
            pingMonitor.AddSample(now, ms, "ok", route);
            pingLastValue = ms; pingLastAt = DateTimeOffset.Now;
            pingValue.Text = $"{ms:0} мс";
            var (text, brush) = ms switch
            {
                <= 60 => ("Отличное", "QwdttSuccessBrush"),
                <= 120 => ("Хорошее", "QwdttSuccessBrush"),
                <= 250 => ("Высокое", "QwdttWarningBrush"),
                _ => ("Медленное", "QwdttErrorBrush")
            };
            pingQuality.Text = text;
            pingQuality.Foreground = Brush(brush);
            pingGraph.Add(ms, 60);
            pingHint.Text = $"Cloudflare через {note} · {pingLastAt:HH:mm:ss}";
            return;
        }
        pingValue.Text = "Н/Д";
        pingQuality.Text = "Нет ответа";
        pingQuality.Foreground = Brush("QwdttErrorBrush");
        pingHint.Text = note;
        pingMonitor.AddFailure(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "unavailable", route);
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
