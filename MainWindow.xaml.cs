using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace NCORP.SetupAssistant;

public partial class MainWindow : Window
{
    private sealed record AppPackage(string Name, string Id, CheckBox CheckBox);

    private List<AppPackage> Packages => new()
    {
        new("Google Chrome", "Google.Chrome", ChromeCheck),
        new("Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", AdobeCheck),
        new("WinRAR", "RARLab.WinRAR", WinRARCheck),
        new("VLC Media Player", "VideoLAN.VLC", VlcCheck),
        new("Notepad++", "Notepad++.Notepad++", NotepadCheck),
        new("AnyDesk", "AnyDeskSoftwareGmbH.AnyDesk", AnyDeskCheck)
    };

    public MainWindow()
    {
        InitializeComponent();
        WriteLog("NCORP Setup Assistant started.");
        WriteLog("Use an authorized administrator account for system-level tasks.");
        RefreshNetworkData();
        RefreshPrinterData();
        CheckWinget();
    }

    private void WriteLog(string message)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        LogBox.ScrollToEnd();
    }

    private void CheckWinget()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget", "--version")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true });
            if (p is null) throw new InvalidOperationException();
            var version = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            WriteLog(p.ExitCode == 0 ? $"winget detected: {version}" : "winget unavailable. Update App Installer.");
        }
        catch { WriteLog("winget not found. Install/update App Installer from Microsoft Store."); }
    }

    private void SetSelection(bool chrome, bool adobe, bool winrar, bool vlc, bool notepad, bool anydesk)
    {
        ChromeCheck.IsChecked = chrome; AdobeCheck.IsChecked = adobe; WinRARCheck.IsChecked = winrar;
        VlcCheck.IsChecked = vlc; NotepadCheck.IsChecked = notepad; AnyDeskCheck.IsChecked = anydesk;
    }
    private void OfficeProfile_Click(object sender, RoutedEventArgs e) => SetSelection(true, true, true, false, false, false);
    private void FullProfile_Click(object sender, RoutedEventArgs e) => SetSelection(true, true, true, true, true, true);
    private void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var p in Packages) p.CheckBox.IsChecked = true; }
    private void Clear_Click(object sender, RoutedEventArgs e) { foreach (var p in Packages) p.CheckBox.IsChecked = false; }
    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogBox.Clear();

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = Packages.Where(p => p.CheckBox.IsChecked == true).ToList();
        if (selected.Count == 0) { MessageBox.Show("Select at least one application."); return; }
        if (MessageBox.Show($"Install {selected.Count} selected application(s) using winget?",
            "Confirm deployment", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        InstallButton.IsEnabled = false; InstallProgress.Value = 0;
        int ok = 0, failed = 0;
        try
        {
            foreach (var item in selected)
            {
                StatusText.Text = $"Installing {item.Name}…";
                WriteLog($"Starting {item.Name} ({item.Id})");
                bool result = await InstallPackageAsync(item);
                if (result) ok++; else failed++;
                InstallProgress.Value = (double)(ok + failed) / selected.Count * 100;
            }
        }
        finally
        {
            InstallButton.IsEnabled = true;
            StatusText.Text = $"Finished • {ok} successful • {failed} failed";
            WriteLog($"Application deployment complete. Successful: {ok}; failed: {failed}.");
        }
    }

    private async Task<bool> InstallPackageAsync(AppPackage package)
    {
        try
        {
            var psi = new ProcessStartInfo("winget") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var arg in new[] { "install", "--id", package.Id, "--exact", "--silent", "--accept-package-agreements", "--accept-source-agreements" })
                psi.ArgumentList.Add(arg);
            using var p = new Process { StartInfo = psi };
            p.OutputDataReceived += (_, a) => { if (!string.IsNullOrWhiteSpace(a.Data)) Dispatcher.Invoke(() => WriteLog(a.Data)); };
            p.ErrorDataReceived += (_, a) => { if (!string.IsNullOrWhiteSpace(a.Data)) Dispatcher.Invoke(() => WriteLog("ERROR: " + a.Data)); };
            if (!p.Start()) return false;
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            await p.WaitForExitAsync();
            WriteLog(p.ExitCode == 0 ? $"SUCCESS: {package.Name}" : $"FAILED: {package.Name}, exit code {p.ExitCode}");
            return p.ExitCode == 0;
        }
        catch (Exception ex) { WriteLog($"FAILED: {package.Name}: {ex.Message}"); return false; }
    }

    private async void CheckDomain_Click(object sender, RoutedEventArgs e)
    {
        string domain = DomainBox.Text.Trim();
        if (!IsValidDomain(domain)) { MessageBox.Show("Enter a valid domain name, such as corp.example.com."); return; }
        WriteLog($"Checking Active Directory DNS records for {domain}…");
        try
        {
            var records = await Dns.GetHostEntryAsync($"_ldap._tcp.dc._msdcs.{domain}");
            WriteLog($"DNS lookup returned: {records.HostName}");
            MessageBox.Show("A DNS lookup succeeded. This is a basic check only; it does not guarantee that domain joining will succeed.",
                "Domain readiness", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            WriteLog($"Domain DNS check failed: {ex.Message}");
            MessageBox.Show("Could not resolve the domain controller locator record. Check that the PC uses your organization's domain DNS servers and is connected to the network.",
                "Domain readiness", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void JoinDomain_Click(object sender, RoutedEventArgs e)
    {
        string domain = DomainBox.Text.Trim();
        string computerName = ComputerNameBox.Text.Trim();
        if (!IsValidDomain(domain)) { MessageBox.Show("Enter a valid domain FQDN first."); return; }
        if (!string.IsNullOrWhiteSpace(computerName) &&
            (computerName.Length > 15 || computerName.Any(c => !(char.IsLetterOrDigit(c) || c == '-'))))
        { MessageBox.Show("Computer name must be 1–15 letters, numbers or hyphens."); return; }

        string safeDomain = domain.Replace("'", "''");
        string command = string.IsNullOrWhiteSpace(computerName)
            ? $"Add-Computer -DomainName '{safeDomain}' -Credential (Get-Credential) -Force"
            : $"Add-Computer -DomainName '{safeDomain}' -NewName '{computerName}' -Credential (Get-Credential) -Force";
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
        var confirm = MessageBox.Show(
            $"This will attempt to join this PC to {domain}" +
            (string.IsNullOrWhiteSpace(computerName) ? "." : $" and rename it to {computerName}.") +
            "\n\nWindows will request authorized domain credentials in a separate elevated PowerShell window. The app will not save the password. A restart may be required.",
            "Confirm domain join", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Normal };
            Process.Start(psi);
            WriteLog($"Launched elevated domain-join operation for {domain}. Check the PowerShell window for its result.");
        }
        catch (Exception ex)
        {
            WriteLog($"Could not launch domain join: {ex.Message}");
            MessageBox.Show($"Could not launch elevated PowerShell: {ex.Message}");
        }
    }

    private static bool IsValidDomain(string domain) =>
        domain.Length <= 253 && domain.Contains('.') &&
        domain.Split('.').All(label => label.Length is > 0 and <= 63 &&
            label[0] != '-' && label[^1] != '-' &&
            label.All(c => char.IsLetterOrDigit(c) || c == '-'));

    private void RefreshNetwork_Click(object sender, RoutedEventArgs e) => RefreshNetworkData();
    private void RefreshNetworkData()
    {
        var sb = new StringBuilder();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
        {
            sb.AppendLine(nic.Name);
            sb.AppendLine($"  Type: {nic.NetworkInterfaceType}");
            var props = nic.GetIPProperties();
            foreach (var ip in props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
                sb.AppendLine($"  IPv4: {ip.Address}");
            foreach (var gw in props.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                sb.AppendLine($"  Gateway: {gw.Address}");
            foreach (var dns in props.DnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork))
                sb.AppendLine($"  DNS: {dns}");
            sb.AppendLine();
        }
        NetworkInfoBox.Text = sb.Length == 0 ? "No active network adapters found." : sb.ToString();
    }

    private void AddPrinter_Click(object sender, RoutedEventArgs e)
    {
        string name = PrinterNameBox.Text.Trim();
        string ip = PrinterIpBox.Text.Trim();
        string driver = PrinterDriverBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(driver) ||
            !IPAddress.TryParse(ip, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        { MessageBox.Show("Enter a printer name, valid IPv4 address, and exact installed driver name."); return; }

        string safeName = name.Replace("'", "''");
        string safeIp = ip;
        string safeDriver = driver.Replace("'", "''");
        string ps = $"$port='IP_{safeIp}'; if (-not (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue)) {{ Add-PrinterPort -Name $port -PrinterHostAddress '{safeIp}' }}; Add-Printer -Name '{safeName}' -DriverName '{safeDriver}' -PortName $port";
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
        if (MessageBox.Show($"Add printer '{name}' at {ip}?\nThe driver must already be installed. Administrator rights may be required.",
            "Confirm printer setup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Normal });
            WriteLog($"Launched printer setup for {name} at {ip}. Check the PowerShell window for the result.");
        }
        catch (Exception ex) { WriteLog($"Could not launch printer setup: {ex.Message}"); }
    }

    private void RefreshPrinters_Click(object sender, RoutedEventArgs e) => RefreshPrinterData();
    private void RefreshPrinterData()
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Get-Printer | Select-Object -ExpandProperty Name\"")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using var p = Process.Start(psi);
            if (p is null) return;
            string output = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            PrinterList.ItemsSource = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        }
        catch (Exception ex) { PrinterList.ItemsSource = new[] { $"Unable to list printers: {ex.Message}" }; }
    }
}
