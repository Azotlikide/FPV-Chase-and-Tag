using System.IO;
using System.Windows;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Transport;
using Microsoft.Win32;

namespace FPVChaseAndTag.NetworkTest;

public partial class MainWindow : Window, IDisposable
{
    private CancellationTokenSource? _testCancellation;
    private InternetNetworkTestHost? _host;
    private NetworkTestReport? _report;
    public MainWindow()
    {
        InitializeComponent();
        ApplyLanguage();
        Closed += WindowClosed;
    }

    private async void HostClick(object sender, RoutedEventArgs e)
    {
        if (!TryGetSecureEndpoint(out var endpoint) || CreationKeyBox.Password.Length < 32)
        {
            ShowStatus("input-invalid");
            return;
        }

        BeginTest();
        try
        {
            _host = await InternetNetworkTestHost.CreateAsync(
                endpoint!,
                CreationKeyBox.Password,
                AssistedTransportOptions.InternetDirectOnly,
                progress: CreateProgress(),
                cancellationToken: _testCancellation!.Token);
            CreationKeyBox.Clear();
            InvitationCodeBox.Text = _host.InvitationCode;
            InvitationLinkBox.Text = _host.InvitationLink;
            CopyCodeButton.IsEnabled = true;
            CopyLinkButton.IsEnabled = true;
            _report = await _host.RunAsync(_testCancellation.Token);
            FinishTest();
        }
        catch (OperationCanceledException)
        {
            ShowStatus("cancelled");
            FinishTest();
        }
        catch (Exception)
        {
            CreationKeyBox.Clear();
            ShowStatus("connection-setup-failed");
            FinishTest();
        }
    }

    private async void JoinClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(InvitationInputBox.Text))
        {
            ShowStatus("input-invalid");
            return;
        }

        BeginTest();
        try
        {
            _report = await InternetNetworkTestClient.RunAsync(
                InvitationInputBox.Text,
                progress: CreateProgress(),
                cancellationToken: _testCancellation!.Token);
            InvitationInputBox.Clear();
            FinishTest();
        }
        catch (OperationCanceledException)
        {
            ShowStatus("cancelled");
            FinishTest();
        }
        catch (Exception)
        {
            InvitationInputBox.Clear();
            ShowStatus("connection-setup-failed");
            FinishTest();
        }
    }

    private void BeginTest()
    {
        _report = null;
        _testCancellation?.Dispose();
        _testCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        HostButton.IsEnabled = false;
        JoinButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        ExportButton.IsEnabled = false;
        ProgressList.Items.Clear();
        ShowStatus("starting");
    }

    private void FinishTest()
    {
        HostButton.IsEnabled = true;
        JoinButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        ExportButton.IsEnabled = _report is not null;
        if (_report is not null)
        {
            ShowStatus(_report.Outcome == "passed" ? "all-tests-passed" : _report.FailureCode);
            LossValue.Text = $"{T("Loss")}: {_report.UnreliableRoundTripLossPercent:F1} %";
            RttValue.Text = $"RTT: {_report.NativeRttMilliseconds} ms / p95 {_report.ApplicationRttP95Milliseconds:F1} ms";
            JitterValue.Text = $"{T("Jitter")}: {_report.MaximumJitterMilliseconds:F1} ms";
        }
    }

    private Progress<NetworkTestProgress> CreateProgress() => new(progress =>
    {
        ShowStatus(progress.Detail);
        ProgressList.Items.Add($"{DateTime.Now:HH:mm:ss}  {LocalizeStatus(progress.Detail)}");
        ProgressList.ScrollIntoView(ProgressList.Items[^1]);
        if (progress.Diagnostics is { } diagnostics)
        {
            PathValue.Text = $"{T("Path")}: {LocalizePath(diagnostics.Path)}";
            SecurityValue.Text = $"{T("Security")}: {(diagnostics.Connected ? T("Verified") : T("Pending"))}";
            RttValue.Text = $"RTT: {diagnostics.RoundTripMilliseconds} ms";
            LossValue.Text = $"{T("Loss")}: {100 - diagnostics.LocalQualityPercent:F1} %";
            JitterValue.Text = $"{T("Jitter")}: {diagnostics.MaximumJitterMicroseconds / 1000d:F1} ms";
            TrafficValue.Text = $"{T("Traffic")}: ↑ {diagnostics.Traffic.OutBytesPerSecond:F0} B/s  ↓ {diagnostics.Traffic.InBytesPerSecond:F0} B/s";
        }
    });

    private void StopClick(object sender, RoutedEventArgs e) => _testCancellation?.Cancel();

    private void CopyCodeClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(InvitationCodeBox.Text))
        {
            Clipboard.SetText(InvitationCodeBox.Text);
        }
    }

    private void CopyLinkClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(InvitationLinkBox.Text))
        {
            Clipboard.SetText(InvitationLinkBox.Text);
        }
    }

    private async void ExportClick(object sender, RoutedEventArgs e)
    {
        if (_report is null)
        {
            return;
        }
        var dialog = new SaveFileDialog
        {
            FileName = $"FPVChaseAndTag-NetworkTest-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json",
            DefaultExt = ".json",
            Filter = "JSON (*.json)|*.json",
            AddExtension = true,
        };
        if (dialog.ShowDialog(this) == true)
        {
            await File.WriteAllTextAsync(dialog.FileName, _report.ToJson());
            ShowStatus("report-exported");
        }
    }

    private void ApplyLanguage()
    {
        SubtitleText.Text = T("Subtitle");
        SafetyText.Text = T("Safety");
        HostTitle.Text = T("Host");
        EndpointLabel.Text = T("Endpoint");
        CreationKeyLabel.Text = T("CreationKey");
        HostButton.Content = T("HostButton");
        JoinTitle.Text = T("Join");
        InvitationInputLabel.Text = T("InvitationInput");
        JoinButton.Content = T("JoinButton");
        ShareTitle.Text = T("Share");
        CodeLabel.Text = T("Code");
        LinkLabel.Text = T("Link");
        CopyCodeButton.Content = T("CopyCode");
        CopyLinkButton.Content = T("CopyLink");
        StatusTitle.Text = T("Status");
        StopButton.Content = T("Stop");
        ExportButton.Content = T("Export");
        LogTitle.Text = T("AutomaticTest");
        PrivacyText.Text = T("Privacy");
    }

    private bool TryGetSecureEndpoint(out Uri? endpoint)
    {
        endpoint = null;
        return Uri.TryCreate(EndpointBox.Text.Trim(), UriKind.Absolute, out endpoint) &&
            endpoint.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(endpoint.UserInfo) && string.IsNullOrEmpty(endpoint.Query) &&
            string.IsNullOrEmpty(endpoint.Fragment);
    }

    private void ShowStatus(string code) => StatusValue.Text = LocalizeStatus(code);

    private static string LocalizeStatus(string code) => code switch
    {
        "starting" => "Starting test…",
        "creating-secure-room" => "Creating secure room…",
        "invitation-ready" => "Invitation ready — waiting for your friend",
        "connecting-ice" => "Negotiating direct ICE…",
        "secure-peer-connected" => "Peer authenticated and connection encrypted",
        "clock-synchronized" => "Clocks synchronized",
        "reliable-probes-passed" => "Reliable messages passed",
        "unreliable-probes-complete" => "Unreliable messages measured",
        "capture-role-change-verified" => "Synthetic test capture and role change passed",
        "preparing-fresh-invitation" => "Preparing reconnection…",
        "old-connection-closed" => "Old connection closed cleanly",
        "reconnection-verified" => "Authenticated reconnection passed",
        "all-tests-passed" => "All automatic tests passed",
        "report-exported" => "Redacted report exported",
        "input-invalid" => "Invalid endpoint, key, or invitation",
        "connection-setup-failed" => "Connection setup failed",
        "ice-direct-timeout-no-turn" => "Direct ICE failed: no TURN relay is configured",
        "ice-direct-failed-no-turn" => "Direct ICE path unavailable; no TURN relay is configured",
        "cancelled" => "Test cancelled",
        _ => code,
    };

    private static string LocalizePath(ConnectionPath path) => path switch
    {
        ConnectionPath.DirectLocal => "Direct local",
        ConnectionPath.DirectLan => "Direct LAN",
        ConnectionPath.DirectInternet => "Direct Internet",
        ConnectionPath.Relay => "TURN relay",
        _ => "Failed / unknown",
    };

    private static string T(string key) => key switch
    {
        "Subtitle" => "Portable Internet P2P test — Windows x64",
        "Safety" => "This test sends synthetic traffic between peers. It never launches or modifies Uncrashed. Each peer can see the other’s network address. Direct connections offer no DDoS protection. Signaling carries no test traffic. Without a TURN relay, some networks cannot connect.",
        "Host" => "Host a session",
        "Endpoint" => "Public HTTPS/WSS signaling endpoint",
        "CreationKey" => "Organizer key (32 characters minimum, never shared)",
        "HostButton" => "Host and start test",
        "Join" => "Join a session",
        "InvitationInput" => "Temporary invitation code or link",
        "JoinButton" => "Join and test",
        "Share" => "Invitation to send",
        "Code" => "Code",
        "Link" => "Link",
        "CopyCode" => "Copy code",
        "CopyLink" => "Copy link",
        "Status" => "Connection status",
        "Stop" => "Stop",
        "Export" => "Export report",
        "AutomaticTest" => "Automatic network exchange test",
        "Privacy" => "The report contains no secret, GNS identity, complete IP address, user name, or personal path.",
        "Path" => "Path",
        "Security" => "Security",
        "Verified" => "authentication and encryption verified",
        "Pending" => "pending",
        "Loss" => "Estimated loss",
        "Jitter" => "Max jitter",
        "Traffic" => "Traffic",
        _ => key,
    };

    private async void WindowClosed(object? sender, EventArgs e)
    {
        _testCancellation?.Cancel();
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
        Dispose();
    }

    public void Dispose()
    {
        _testCancellation?.Cancel();
        _testCancellation?.Dispose();
        _testCancellation = null;
        GC.SuppressFinalize(this);
    }
}
