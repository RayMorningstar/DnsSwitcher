<# : choose_dns
@echo off
set "SCRIPT_PATH=%~f0"

:: Self-elevate using the standard Windows UAC prompt with no extra pause window
fltmc >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath $env:SCRIPT_PATH -Verb RunAs" >nul 2>&1
    exit /b
)

:: Execute the PowerShell section directly without relying on working directory or Invoke-Expression
powershell -NoProfile -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Get-Content -LiteralPath $env:SCRIPT_PATH -Raw -Encoding UTF8)))"
exit /b %errorlevel%
#>

# --- NATIVE POWERSHELL LOGIC ---

# Ensure TLS 1.2 is enabled in Windows PowerShell 5.1 for HTTPS connectivity checks
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
} catch {}

# Enable 24-bit ANSI RGB colors (native in Windows Terminal; enabled via SetConsoleMode on legacy conhost)
$script:SupportsAnsiRgb = $false
if ($env:WT_SESSION -or $env:ConEmuANSI -eq 'ON' -or $env:TERM_PROGRAM -eq 'vscode') {
    $script:SupportsAnsiRgb = $true
} else {
    try {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ConsoleVtHelper {
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr GetStdHandle(int nStdHandle);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
}
'@ -ErrorAction Stop
        $stdOut = [ConsoleVtHelper]::GetStdHandle(-11)
        if ($stdOut -ne [IntPtr]::Zero -and $stdOut -ne [IntPtr]::new(-1)) {
            $mode = [uint32]0
            if ([ConsoleVtHelper]::GetConsoleMode($stdOut, [ref]$mode)) {
                if ([ConsoleVtHelper]::SetConsoleMode($stdOut, ($mode -bor 4))) {
                    $script:SupportsAnsiRgb = $true
                }
            }
        }
    } catch {}
}

function Write-ColoredText {
    param(
        [string]$Text,
        [int[]]$Rgb,
        [ConsoleColor]$FallbackColor = [ConsoleColor]::Gray,
        [switch]$NoNewline
    )
    if ($script:SupportsAnsiRgb -and $Rgb -and $Rgb.Count -eq 3) {
        $esc = [char]27
        $formatted = "{0}[38;2;{1};{2};{3}m{4}{0}[0m" -f $esc, $Rgb[0], $Rgb[1], $Rgb[2], $Text
        Write-Host $formatted -NoNewline:$NoNewline
    } else {
        Write-Host $Text -ForegroundColor $FallbackColor -NoNewline:$NoNewline
    }
}

# Official static anycast public DNS presets
$DnsModes = [ordered]@{
    '1' = @{
        Name  = 'AdGuard DNS - Default (Ads & Malware Blocking)'
        Color = 'Green'
        Rgb   = @(134, 239, 172)
        IPv4  = @('94.140.14.14', '94.140.15.15')
        IPv6  = @('2a10:50c0::ad1:ff', '2a10:50c0::ad2:ff')
    }
    '2' = @{
        Name  = 'AdGuard DNS - Family Protection (Ads + Adult + SafeSearch)'
        Color = 'Green'
        Rgb   = @(34, 197, 94)
        IPv4  = @('94.140.14.15', '94.140.15.16')
        IPv6  = @('2a10:50c0::bad1:ff', '2a10:50c0::bad2:ff')
    }
    '3' = @{
        Name  = 'AdGuard DNS - Non-Filtering (No Blocking)'
        Color = 'DarkGreen'
        Rgb   = @(22, 163, 74)
        IPv4  = @('94.140.14.140', '94.140.14.141')
        IPv6  = @('2a10:50c0::1:ff', '2a10:50c0::2:ff')
    }
    '4' = @{
        Name  = 'Cloudflare DNS - 1.1.1.1 (Unfiltered / Fast)'
        Color = 'Magenta'
        Rgb   = @(216, 180, 254)
        IPv4  = @('1.1.1.1', '1.0.0.1')
        IPv6  = @('2606:4700:4700::1111', '2606:4700:4700::1001')
    }
    '5' = @{
        Name  = 'Cloudflare DNS - 1.1.1.2 for Families (Malware Blocking)'
        Color = 'Magenta'
        Rgb   = @(192, 132, 252)
        IPv4  = @('1.1.1.2', '1.0.0.2')
        IPv6  = @('2606:4700:4700::1112', '2606:4700:4700::1002')
    }
    '6' = @{
        Name  = 'Cloudflare DNS - 1.1.1.3 for Families (Malware + Adult)'
        Color = 'DarkMagenta'
        Rgb   = @(168, 85, 247)
        IPv4  = @('1.1.1.3', '1.0.0.3')
        IPv6  = @('2606:4700:4700::1113', '2606:4700:4700::1003')
    }
    '7' = @{
        Name  = 'Google Public DNS (8.8.8.8 / 8.8.4.4)'
        Color = 'Yellow'
        Rgb   = @(253, 224, 71)
        IPv4  = @('8.8.8.8', '8.8.4.4')
        IPv6  = @('2001:4860:4860::8888', '2001:4860:4860::8844')
    }
    '8' = @{
        Name  = 'Quad9 DNS (9.9.9.9 - Malware Blocking + DNSSEC)'
        Color = 'DarkYellow'
        Rgb   = @(245, 158, 11)
        IPv4  = @('9.9.9.9', '149.112.112.112')
        IPv6  = @('2620:fe::fe', '2620:fe::9')
    }
}

# Batch layout with 3-step gradient colors per group
$MenuGroups = @(
    @{
        Title = '[AdGuard DNS]'
        HeaderColor = 'Green'
        HeaderRgb   = @(134, 239, 172)
        Items = @('1', '2', '3')
    },
    @{
        Title = '[Cloudflare DNS]'
        HeaderColor = 'Magenta'
        HeaderRgb   = @(216, 180, 254)
        Items = @('4', '5', '6')
    },
    @{
        Title = '[Google & Quad9 DNS]'
        HeaderColor = 'Yellow'
        HeaderRgb   = @(253, 224, 71)
        Items = @('7', '8')
    }
)

function ConvertTo-NormalizedIp {
    param([string]$Address)
    if ([string]::IsNullOrWhiteSpace($Address)) { return $null }
    $parsed = $null
    if ([ipaddress]::TryParse($Address.Trim(), [ref]$parsed)) {
        return $parsed.IPAddressToString
    }
    return $Address.Trim()
}

function Test-ValidIpAddress {
    param(
        [string]$Address,
        [ValidateSet('IPv4', 'IPv6')][string]$Family
    )
    if ([string]::IsNullOrWhiteSpace($Address)) { return $false }
    $parsed = $null
    if (-not [ipaddress]::TryParse($Address.Trim(), [ref]$parsed)) { return $false }
    $expectedFamily = if ($Family -eq 'IPv4') {
        [System.Net.Sockets.AddressFamily]::InterNetwork
    } else {
        [System.Net.Sockets.AddressFamily]::InterNetworkV6
    }
    return ($parsed.AddressFamily -eq $expectedFamily)
}

function Get-ActiveAdapterReport {
    <#
    .SYNOPSIS
    Finds active physical adapters prioritized by default route metric and detects active VPN routes.
    #>
    $routesV4 = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue)
    $routesV6 = @(Get-NetRoute -AddressFamily IPv6 -DestinationPrefix '::/0' -ErrorAction SilentlyContinue)

    $routeScoreByIf = @{}
    foreach ($r in ($routesV4 + $routesV6)) {
        $score = [int]$r.RouteMetric + [int]$r.InterfaceMetric
        if (-not $routeScoreByIf.ContainsKey($r.InterfaceIndex) -or $score -lt $routeScoreByIf[$r.InterfaceIndex]) {
            $routeScoreByIf[$r.InterfaceIndex] = $score
        }
    }

    $physicalUp = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' })
    if ($physicalUp.Count -eq 0) {
        # Fallback in case an active tethered/mobile adapter is not flagged as -Physical
        $physicalUp = @(Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object {
            $_.Status -eq 'Up' -and -not $_.Virtual -and $_.InterfaceDescription -notmatch 'Loopback'
        })
    }

    $ordered = @($physicalUp | Sort-Object `
        @{ Expression = { if ($routeScoreByIf.ContainsKey($_.InterfaceIndex)) { 0 } else { 1 } } },
        @{ Expression = { if ($routeScoreByIf.ContainsKey($_.InterfaceIndex)) { $routeScoreByIf[$_.InterfaceIndex] } else { 999999 } } },
        @{ Expression = { $_.InterfaceIndex } }
    )

    $vpnWarning = $null
    $bestVirtual = Get-NetAdapter -ErrorAction SilentlyContinue |
        Where-Object { $_.Status -eq 'Up' -and $_.Virtual -and $routeScoreByIf.ContainsKey($_.InterfaceIndex) } |
        Sort-Object { $routeScoreByIf[$_.InterfaceIndex] } |
        Select-Object -First 1

    if ($bestVirtual) {
        $bestPhysicalScore = if ($ordered.Count -gt 0 -and $routeScoreByIf.ContainsKey($ordered[0].InterfaceIndex)) {
            $routeScoreByIf[$ordered[0].InterfaceIndex]
        } else {
            [int]::MaxValue
        }
        if ($routeScoreByIf[$bestVirtual.InterfaceIndex] -le $bestPhysicalScore) {
            $vpnWarning = "Virtual/VPN adapter '$($bestVirtual.Name)' is active and may override physical adapter DNS."
        }
    }

    return @{
        Adapters   = $ordered
        VpnWarning = $vpnWarning
        HasRoute   = $routeScoreByIf
    }
}

function Get-AdapterDnsState {
    param([Parameter(Mandatory)]$Adapter)

    $v4 = @((Get-DnsClientServerAddress -InterfaceIndex $Adapter.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses)
    $v6 = @((Get-DnsClientServerAddress -InterfaceIndex $Adapter.InterfaceIndex -AddressFamily IPv6 -ErrorAction SilentlyContinue).ServerAddresses)

    $ipv6Binding = Get-NetAdapterBinding -InterfaceIndex $Adapter.InterfaceIndex -ComponentID 'ms_tcpip6' -ErrorAction SilentlyContinue
    $ipv6Enabled = ($null -ne $ipv6Binding) -and [bool]$ipv6Binding.Enabled

    $isStaticV4 = $false
    try {
        $regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$($Adapter.InterfaceGuid)"
        $ns = (Get-ItemProperty -Path $regPath -Name 'NameServer' -ErrorAction Stop).NameServer
        if (-not [string]::IsNullOrWhiteSpace($ns)) {
            $isStaticV4 = $true
        }
    } catch {}

    $allNormalized = @()
    foreach ($ip in ($v4 + $v6)) {
        $norm = ConvertTo-NormalizedIp $ip
        if ($norm) { $allNormalized += $norm }
    }

    return @{
        IPv4        = $v4
        IPv6        = $v6
        AllNorm     = $allNormalized
        IPv6Enabled = $ipv6Enabled
        IsStaticV4  = $isStaticV4
    }
}

function Get-ReadableMode {
    param([Parameter(Mandatory)]$DnsState)

    foreach ($key in $DnsModes.Keys) {
        $mode = $DnsModes[$key]
        $expectedNorm = @($mode.IPv4 + $mode.IPv6 | ForEach-Object { ConvertTo-NormalizedIp $_ })
        foreach ($dns in $DnsState.AllNorm) {
            if ($expectedNorm -contains $dns) {
                return @{
                    Text    = $mode.Name
                    Color   = $mode.Color
                    Rgb     = $mode.Rgb
                    ModeKey = $key
                }
            }
        }
    }

    if ($DnsState.IsStaticV4) {
        return @{
            Text    = 'Custom Static DNS'
            Color   = 'Cyan'
            Rgb     = @(165, 243, 252)
            ModeKey = 'custom'
        }
    }

    return @{
        Text    = 'Automatic DHCP / ISP Default'
        Color   = 'DarkCyan'
        Rgb     = @(34, 211, 238)
        ModeKey = 'dhcp'
    }
}

function Test-InternetAndDns {
    param([switch]$CheckDns)

    if ($CheckDns) {
        $dnsOk = $false
        foreach ($domain in @('microsoft.com', 'cloudflare.com')) {
            try {
                $null = Resolve-DnsName -Name $domain -Type A -DnsOnly -NoHostsFile -QuickTimeout -ErrorAction Stop
                $dnsOk = $true
                break
            } catch {}
        }
        if (-not $dnsOk) { return $false }
    }

    $endpoints = @(
        'https://www.google.com/generate_204',
        'https://www.cloudflare.com/cdn-cgi/trace'
    )
    foreach ($uri in $endpoints) {
        try {
            $resp = Invoke-WebRequest -Uri $uri -TimeoutSec 5 -UseBasicParsing -ErrorAction Stop
            if ($resp.StatusCode -eq 200 -or $resp.StatusCode -eq 204) {
                return $true
            }
        } catch {}
    }

    return $false
}

function Get-DhcpDefaultDnsV4 {
    param(
        [Parameter(Mandatory)]$Adapter,
        [Parameter(Mandatory)]$DnsState
    )
    try {
        $regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$($Adapter.InterfaceGuid)"
        $rawDhcp = (Get-ItemProperty -Path $regPath -Name 'DhcpNameServer' -ErrorAction Stop).DhcpNameServer
        if (-not [string]::IsNullOrWhiteSpace($rawDhcp)) {
            foreach ($token in ($rawDhcp -split '[\s,;]+')) {
                if (Test-ValidIpAddress -Address $token -Family IPv4) {
                    return (ConvertTo-NormalizedIp $token)
                }
            }
        }
    } catch {}

    if (-not $DnsState.IsStaticV4 -and $DnsState.IPv4.Count -gt 0) {
        foreach ($ip in $DnsState.IPv4) {
            if (Test-ValidIpAddress -Address $ip -Family IPv4) {
                return (ConvertTo-NormalizedIp $ip)
            }
        }
    }
    return $null
}

function Test-AllDnsServers {
    param(
        [Parameter(Mandatory)]$Adapter,
        [Parameter(Mandatory)]$DnsState,
        [Parameter(Mandatory)]$ModeData
    )

    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host "          LIVE DNS REACHABILITY & SPEED TEST                  " -ForegroundColor Cyan
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Testing direct DNS resolution on '$($Adapter.Name)' (microsoft.com)..." -ForegroundColor Yellow
    Write-Host ""

    $targets = @()
    foreach ($key in $DnsModes.Keys) {
        $mode = $DnsModes[$key]
        $targets += @{
            Tag      = "[$key]"
            Label    = $mode.Name
            ServerIp = $mode.IPv4[0]
        }
    }

    if ($ModeData.ModeKey -eq 'custom' -and $DnsState.IPv4.Count -gt 0) {
        $targets += @{
            Tag      = '[9]'
            Label    = "Custom Static DNS ($($DnsState.IPv4[0]))"
            ServerIp = $DnsState.IPv4[0]
        }
    }

    $dhcpIp = Get-DhcpDefaultDnsV4 -Adapter $Adapter -DnsState $DnsState
    if ($dhcpIp) {
        $targets += @{
            Tag      = '[10]'
            Label    = "Default / Automatic DHCP ($dhcpIp)"
            ServerIp = $dhcpIp
        }
    } else {
        $targets += @{
            Tag      = '[10]'
            Label    = 'Default / Automatic DHCP'
            ServerIp = $null
        }
    }

    $fastestName = $null
    $fastestMs = [int]::MaxValue

    foreach ($t in $targets) {
        Write-Host ("{0,-4} {1,-59} " -f $t.Tag, $t.Label) -NoNewline -ForegroundColor Gray
        if (-not $t.ServerIp) {
            Write-Host "N/A (No DHCP DNS)" -ForegroundColor DarkGray
            continue
        }

        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $ok = $false
        try {
            $null = Resolve-DnsName -Name 'microsoft.com' -Type A -Server $t.ServerIp -DnsOnly -NoHostsFile -QuickTimeout -ErrorAction Stop
            $ok = $true
        } catch {}
        $sw.Stop()
        $ms = [int]$sw.ElapsedMilliseconds

        if ($ok) {
            Write-Host ("OK ({0} ms)" -f $ms) -ForegroundColor Green
            if ($ms -lt $fastestMs) {
                $fastestMs = $ms
                $fastestName = "$($t.Tag) $($t.Label)"
            }
        } else {
            Write-Host "FAILED / BLOCKED" -ForegroundColor Red
        }
    }

    Write-Host ""
    if ($fastestName) {
        Write-Host ("Fastest working DNS: {0} ({1} ms)" -f $fastestName, $fastestMs) -ForegroundColor Cyan
    } else {
        Write-Host "No tested DNS servers responded. Check your internet connection or firewall." -ForegroundColor Red
    }
    Write-Host "`nPress any key to return to the menu..." -ForegroundColor Yellow
    [void][System.Console]::ReadKey($true)
}

function Read-CustomDnsInput {
    param([bool]$IPv6Enabled)

    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host "                   CUSTOM DNS CONFIGURATION                   " -ForegroundColor Cyan
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Leave blank on Primary IPv4 to cancel and return to the menu." -ForegroundColor DarkGray
    Write-Host ""

    while ($true) {
        $p4 = (Read-Host "Primary IPv4 DNS (e.g. 208.67.222.222)").Trim()
        if ([string]::IsNullOrWhiteSpace($p4)) { return $null }
        if (Test-ValidIpAddress -Address $p4 -Family IPv4) {
            $p4 = ConvertTo-NormalizedIp $p4
            break
        }
        Write-Host "Invalid IPv4 address. Please try again." -ForegroundColor Red
    }

    $v4List = @($p4)
    while ($true) {
        $s4 = (Read-Host "Secondary IPv4 DNS (optional, press ENTER to skip)").Trim()
        if ([string]::IsNullOrWhiteSpace($s4)) { break }
        if (Test-ValidIpAddress -Address $s4 -Family IPv4) {
            $s4Norm = ConvertTo-NormalizedIp $s4
            if ($s4Norm -ne $p4) { $v4List += $s4Norm }
            break
        }
        Write-Host "Invalid IPv4 address. Please try again." -ForegroundColor Red
    }

    $v6List = @()
    if ($IPv6Enabled) {
        while ($true) {
            $p6 = (Read-Host "Primary IPv6 DNS (optional, press ENTER to skip)").Trim()
            if ([string]::IsNullOrWhiteSpace($p6)) { break }
            if (Test-ValidIpAddress -Address $p6 -Family IPv6) {
                $p6Norm = ConvertTo-NormalizedIp $p6
                $v6List += $p6Norm
                while ($true) {
                    $s6 = (Read-Host "Secondary IPv6 DNS (optional, press ENTER to skip)").Trim()
                    if ([string]::IsNullOrWhiteSpace($s6)) { break }
                    if (Test-ValidIpAddress -Address $s6 -Family IPv6) {
                        $s6Norm = ConvertTo-NormalizedIp $s6
                        if ($s6Norm -ne $p6Norm) { $v6List += $s6Norm }
                        break
                    }
                    Write-Host "Invalid IPv6 address. Please try again." -ForegroundColor Red
                }
                break
            }
            Write-Host "Invalid IPv6 address. Please try again." -ForegroundColor Red
        }
    }

    return @{
        Name  = 'Custom Static DNS'
        Color = 'Cyan'
        Rgb   = @(165, 243, 252)
        IPv4  = $v4List
        IPv6  = $v6List
    }
}

function Select-AdapterInteractive {
    param(
        [Parameter(Mandatory)]$Adapters,
        [Parameter(Mandatory)]$HasRoute
    )

    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host "               SELECT ACTIVE NETWORK ADAPTER                  " -ForegroundColor Cyan
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host ""

    for ($i = 0; $i -lt $Adapters.Count; $i++) {
        $a = $Adapters[$i]
        $routeTag = if ($HasRoute.ContainsKey($a.InterfaceIndex)) { "[Default Route]" } else { "[No Default Route]" }
        Write-Host ("{0}. {1} - {2} {3}" -f ($i + 1), $a.Name, $a.InterfaceDescription, $routeTag) -ForegroundColor White
    }
    Write-Host ""
    $pick = (Read-Host ("Enter adapter number (1-{0}, or press ENTER to cancel)" -f $Adapters.Count)).Trim()
    if ([string]::IsNullOrWhiteSpace($pick)) { return $null }

    $idx = 0
    if ([int]::TryParse($pick, [ref]$idx) -and $idx -ge 1 -and $idx -le $Adapters.Count) {
        return $Adapters[$idx - 1]
    }
    Write-Host "Invalid selection." -ForegroundColor Red
    Start-Sleep -Seconds 1
    return $null
}

function Restore-AutomaticDns {
    param([Parameter(Mandatory)]$Adapter)
    try {
        Set-DnsClientServerAddress -InterfaceIndex $Adapter.InterfaceIndex -ResetServerAddresses -ErrorAction Stop
    } catch {}
    Clear-DnsClientCache -ErrorAction SilentlyContinue
}

# --- STEP 1: WAIT FOR AN ACTIVE NETWORK ADAPTER ---
$selectedAdapter = $null
while ($true) {
    $report = Get-ActiveAdapterReport
    if ($report.Adapters.Count -gt 0) {
        $selectedAdapter = $report.Adapters[0]
        break
    }

    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Red
    Write-Host "              NO ACTIVE NETWORK ADAPTER FOUND                 " -ForegroundColor Red
    Write-Host "==============================================================" -ForegroundColor Red
    Write-Host ""
    Write-Host "No active Wi-Fi, Ethernet, or tethered adapter is currently Up." -ForegroundColor White
    Write-Host "Please connect to your Wi-Fi / Hotspot network now." -ForegroundColor Yellow
    Write-Host ""
    Write-Host "Press [R] to retry detection, or [Q] to quit..." -ForegroundColor Cyan
    $key = [System.Console]::ReadKey($true)
    if ($key.Key -eq [ConsoleKey]::Q) { exit 0 }
}

# --- STEP 2: INITIAL CONNECTIVITY CHECK (NON-BLOCKING ESCAPE TO MENU) ---
while ($true) {
    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host "                  WINDOWS DNS CONFIGURATOR                    " -ForegroundColor Cyan
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Checking internet connection on '$($selectedAdapter.Name)'..." -ForegroundColor Yellow

    if (Test-InternetAndDns) {
        break
    }

    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Red
    Write-Host "             WARNING: INTERNET CHECK FAILED                   " -ForegroundColor Red
    Write-Host "==============================================================" -ForegroundColor Red
    Write-Host ""
    Write-Host "Adapter '$($selectedAdapter.Name)' is Up, but web connectivity failed." -ForegroundColor White
    Write-Host "This can happen if you are offline OR if your current DNS is broken." -ForegroundColor Yellow
    Write-Host ""
    Write-Host "Press [R] to retry check, [C] to continue to menu anyway, or [Q] to quit..." -ForegroundColor Cyan
    $key = [System.Console]::ReadKey($true)
    if ($key.Key -eq [ConsoleKey]::Q) { exit 0 }
    if ($key.Key -eq [ConsoleKey]::C) { break }
}

# --- STEP 3: MAIN INTERACTIVE MENU LOOP ---
while ($true) {
    $report = Get-ActiveAdapterReport
    if ($report.Adapters.Count -eq 0) {
        Clear-Host
        Write-Host "Network adapter disconnected. Please reconnect and press any key..." -ForegroundColor Red
        [void][System.Console]::ReadKey($true)
        continue
    }

    # Keep user's chosen adapter if it is still Up; otherwise pick the best active one
    $stillUp = $report.Adapters | Where-Object { $_.InterfaceIndex -eq $selectedAdapter.InterfaceIndex } | Select-Object -First 1
    if ($stillUp) {
        $selectedAdapter = $stillUp
    } else {
        $selectedAdapter = $report.Adapters[0]
    }

    $dnsState = Get-AdapterDnsState -Adapter $selectedAdapter
    $modeData = Get-ReadableMode -DnsState $dnsState
    $isOnlineNow = Test-InternetAndDns

    Clear-Host
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host "                  WINDOWS DNS CONFIGURATOR                    " -ForegroundColor Cyan
    Write-Host "==============================================================" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Active Adapter            : " -NoNewline -ForegroundColor Gray
    Write-Host ("{0} ({1})" -f $selectedAdapter.Name, $selectedAdapter.InterfaceDescription) -ForegroundColor Green

    Write-Host "Current DNS Configuration : " -NoNewline -ForegroundColor Gray
    Write-ColoredText -Text $modeData.Text -Rgb $modeData.Rgb -FallbackColor $modeData.Color

    $v4Display = if ($dnsState.IPv4.Count -gt 0) { $dnsState.IPv4 -join ', ' } else { 'None' }
    $v6Display = if (-not $dnsState.IPv6Enabled) { 'IPv6 Disabled on Adapter' } elseif ($dnsState.IPv6.Count -gt 0) { $dnsState.IPv6 -join ', ' } else { 'None / Automatic' }
    Write-Host "Configured IPv4 DNS       : " -NoNewline -ForegroundColor Gray
    Write-Host $v4Display -ForegroundColor White
    Write-Host "Configured IPv6 DNS       : " -NoNewline -ForegroundColor Gray
    Write-Host $v6Display -ForegroundColor DarkGray

    Write-Host "Internet Connection State : " -NoNewline -ForegroundColor Gray
    if ($isOnlineNow) {
        Write-Host "CONNECTED (Internet Access Active)" -ForegroundColor Green
    } else {
        Write-Host "OFFLINE OR DNS UNREACHABLE" -ForegroundColor Red
    }

    if ($report.VpnWarning) {
        Write-Host "Notice                    : $($report.VpnWarning)" -ForegroundColor Yellow
    }

    Write-Host "--------------------------------------------------------------" -ForegroundColor Gray
    Write-Host ""

    foreach ($group in $MenuGroups) {
        Write-ColoredText -Text ("  {0}" -f $group.Title) -Rgb $group.HeaderRgb -FallbackColor $group.HeaderColor
        foreach ($itemKey in $group.Items) {
            $m = $DnsModes[$itemKey]
            Write-ColoredText -Text ("  {0,2}.  {1}" -f $itemKey, $m.Name) -Rgb $m.Rgb -FallbackColor $m.Color
        }
        Write-Host ""
    }

    Write-ColoredText -Text "  [Custom & System]" -Rgb @(165, 243, 252) -FallbackColor Cyan
    Write-ColoredText -Text "   9.  Custom DNS (Enter IPv4 / IPv6 Manually)" -Rgb @(165, 243, 252) -FallbackColor Cyan
    Write-ColoredText -Text "  10.  Reset to Default (Automatic DHCP / ISP DNS)" -Rgb @(34, 211, 238) -FallbackColor DarkCyan
    Write-Host ""

    Write-ColoredText -Text "  11.  Exit Script" -Rgb @(248, 250, 252) -FallbackColor White
    Write-Host ""

    if ($report.Adapters.Count -gt 1) {
        Write-Host "  [A] Switch Adapter ($($report.Adapters.Count) active)   [T] Test All DNS Speed   [R] Refresh" -ForegroundColor DarkGray
    } else {
        Write-Host "  [T] Test All DNS Speed   [R] Refresh" -ForegroundColor DarkGray
    }
    Write-Host ""

    $choice = (Read-Host "Enter your choice (1-11, A, T, or R)").Trim()

    if ($choice -eq '11') {
        Write-Host "`nExiting configurator. Have a nice day!" -ForegroundColor Cyan
        Start-Sleep -Seconds 1
        exit 0
    }
    if ($choice -match '^(?i)R$') { continue }
    if ($choice -match '^(?i)T$') {
        Test-AllDnsServers -Adapter $selectedAdapter -DnsState $dnsState -ModeData $modeData
        continue
    }
    if ($choice -match '^(?i)A$') {
        $picked = Select-AdapterInteractive -Adapters $report.Adapters -HasRoute $report.HasRoute
        if ($picked) { $selectedAdapter = $picked }
        continue
    }

    $isReset = ($choice -eq '10')
    $targetMode = $null

    if ($choice -eq '9') {
        $targetMode = Read-CustomDnsInput -IPv6Enabled $dnsState.IPv6Enabled
        if (-not $targetMode) { continue }
    } elseif ($DnsModes.Contains($choice)) {
        $targetMode = $DnsModes[$choice]
    } elseif (-not $isReset) {
        Write-Host "`nInvalid choice. Please enter 1-11, A, T, or R." -ForegroundColor Red
        Start-Sleep -Seconds 2
        continue
    }

    # --- APPLY DNS CHANGE ---
    $applyError = $null
    $usedIPv4OnlyFallback = $false

    try {
        if ($isReset) {
            Set-DnsClientServerAddress -InterfaceIndex $selectedAdapter.InterfaceIndex -ResetServerAddresses -ErrorAction Stop
        } else {
            $hasV6Targets = ($targetMode.IPv6.Count -gt 0)
            if ($dnsState.IPv6Enabled -and $hasV6Targets) {
                try {
                    $combined = @($targetMode.IPv4) + @($targetMode.IPv6)
                    Set-DnsClientServerAddress -InterfaceIndex $selectedAdapter.InterfaceIndex -ServerAddresses $combined -ErrorAction Stop
                } catch {
                    # Fall back to IPv4-only if IPv6 DNS assignment fails on this adapter
                    Set-DnsClientServerAddress -InterfaceIndex $selectedAdapter.InterfaceIndex -ServerAddresses @($targetMode.IPv4) -ErrorAction Stop
                    $usedIPv4OnlyFallback = $true
                }
            } else {
                Set-DnsClientServerAddress -InterfaceIndex $selectedAdapter.InterfaceIndex -ServerAddresses @($targetMode.IPv4) -ErrorAction Stop
            }
        }
    } catch {
        $applyError = $_.Exception.Message
    }

    if ($applyError) {
        Write-Host "`n--------------------------------------------------------------" -ForegroundColor Red
        Write-Host "ERROR: Failed to apply DNS configuration!" -ForegroundColor Red
        Write-Host "Details: $applyError" -ForegroundColor Yellow
        if (-not $isReset) {
            Write-Host "Restoring Automatic DHCP DNS to keep your connection safe..." -ForegroundColor White
            Restore-AutomaticDns -Adapter $selectedAdapter
        }
        Write-Host "`nPress any key to return to the menu..." -ForegroundColor Yellow
        Write-Host "--------------------------------------------------------------" -ForegroundColor Red
        [void][System.Console]::ReadKey($true)
        continue
    }

    Write-Host "`nFlushing local DNS cache..." -ForegroundColor Gray
    Clear-DnsClientCache -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 800

    # --- VERIFY APPLIED DNS + CONNECTIVITY ---
    $updatedState = Get-AdapterDnsState -Adapter $selectedAdapter
    $verificationData = Get-ReadableMode -DnsState $updatedState

    $dnsAppliedCorrectly = $true
    if (-not $isReset) {
        $expectedPrimary = ConvertTo-NormalizedIp ($targetMode.IPv4[0])
        $actualNormV4 = @($updatedState.IPv4 | ForEach-Object { ConvertTo-NormalizedIp $_ })
        if ($actualNormV4 -notcontains $expectedPrimary) {
            $dnsAppliedCorrectly = $false
        }
    }

    $connectivityOk = Test-InternetAndDns -CheckDns

    if ($dnsAppliedCorrectly -and $connectivityOk) {
        Write-Host "`n--------------------------------------------------------------" -ForegroundColor Gray
        Write-Host "VERIFICATION CHECK:" -ForegroundColor White
        Write-Host " -> Mode   : " -NoNewline -ForegroundColor Gray
        Write-ColoredText -Text $verificationData.Text -Rgb $verificationData.Rgb -FallbackColor $verificationData.Color
        Write-Host (" -> IPv4   : {0}" -f $(if ($updatedState.IPv4.Count -gt 0) { $updatedState.IPv4 -join ', ' } else { 'Automatic (DHCP)' })) -ForegroundColor White
        if ($updatedState.IPv6.Count -gt 0) {
            Write-Host (" -> IPv6   : {0}" -f ($updatedState.IPv6 -join ', ')) -ForegroundColor DarkGray
        }
        if ($usedIPv4OnlyFallback) {
            Write-Host " -> Note   : IPv6 DNS could not be set; applied IPv4 DNS only." -ForegroundColor Yellow
        }
        Write-Host " -> Status : CONNECTED (DNS Resolution + HTTPS Verified)" -ForegroundColor Green
        Write-Host "`nTip: If Chrome/Edge/Firefox has 'Use secure DNS (DoH)' enabled, browser settings override Windows DNS." -ForegroundColor DarkGray
        Write-Host "--------------------------------------------------------------" -ForegroundColor Gray

        Write-Host "`nConfiguration successful! Press [M] to return to menu, or any other key to exit..." -ForegroundColor Yellow
        $afterKey = [System.Console]::ReadKey($true)
        if ($afterKey.Key -eq [ConsoleKey]::M) {
            continue
        }
        break
    } else {
        Write-Host "`n--------------------------------------------------------------" -ForegroundColor Red
        if ($isReset) {
            Write-Host "DNS RESET COMPLETED, BUT INTERNET CHECK FAILED!" -ForegroundColor Red
            Write-Host "Your adapter has been reset to Automatic (DHCP / ISP DNS), but this network currently has no internet or DNS access." -ForegroundColor Yellow
        } else {
            Write-Host "VERIFICATION CHECK: CONNECTION OR DNS APPLY FAILED!" -ForegroundColor Red
            Write-Host "The selected DNS mode failed to apply or could not resolve/reach the web." -ForegroundColor Yellow
            Write-Host "Reverting to Automatic DHCP DNS to avoid internet loss..." -ForegroundColor White
            Restore-AutomaticDns -Adapter $selectedAdapter
        }
        Write-Host "`nPress any key to return to the menu..." -ForegroundColor Yellow
        Write-Host "--------------------------------------------------------------" -ForegroundColor Red
        [void][System.Console]::ReadKey($true)
    }
}
