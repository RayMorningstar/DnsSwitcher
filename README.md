# DNS Switcher

A native Windows 11 C# WPF utility for switching DNS profiles, benchmarking resolver latency, and managing active network adapters from a dark-mode Fluent UI or the Windows system tray.

## Features

- **Native Windows 11 Fluent Dark Mode:** Built with `.NET 9` (`net9.0-windows`) and `WPF-UI` (`Mica` backdrop, rounded corners, custom title bar, and compact `780px` 2-column layout).
- **10 DNS Profiles:**
  - **AdGuard DNS:** Default (Ads & Malware Blocking), Family Protection (Ads + Adult + SafeSearch), Non-Filtering (No Blocking)
  - **Cloudflare DNS:** `1.1.1.1` (Unfiltered / Fast), `1.1.1.2` for Families (Malware Blocking), `1.1.1.3` for Families (Malware + Adult)
  - **Google Public DNS:** `8.8.8.8` / `8.8.4.4`
  - **Quad9 DNS:** `9.9.9.9` (Malware Blocking + DNSSEC)
  - **Custom DNS:** Expandable inline panel with live IPv4 and optional IPv6 validation (rejects loopback, multicast, broadcast, and malformed addresses)
  - **Automatic (DHCP):** Resets adapter DNS back to router/ISP DHCP
- **Fast Round-Robin UDP Benchmark:** Sends a Wi-Fi wake-up ping to `1.1.1.1` followed by 3 interleaved round-robin UDP port-53 rounds across all presets plus DHCP/custom DNS (`500ms` per-probe timeout, `4s` cap) with progressive UI badge updates.
- **Active DNS Pinning:** Automatically pins the currently applied DNS profile to the top-left slot with an `ACTIVE` badge.
- **Adapter & VPN Detection:** Uses WMI route metrics and `NetworkInterface` APIs to select the primary active adapter and display an amber warning when an active VPN tunnel may override physical DNS.
- **Verification & Automatic Rollback:** Flushes the Windows DNS cache (`DnsFlushResolverCache` / `ipconfig /flushdns`), verifies DNS resolution and HTTPS reachability after applying changes, and restores the previous DNS configuration automatically if verification fails.
- **System Tray Quick-Switcher:** Dark-themed tray menu displaying active DNS status, quick-switch presets, `Reset to DHCP`, `Open DNS Switcher`, and a `Minimize to tray` toggle.

## Requirements

- Windows 10 / Windows 11 (x64)
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/9.0) (`Microsoft.WindowsDesktop.App 9.0.x`)
- Administrator privileges (prompted automatically via `app.manifest`)

## Build & Publish

```powershell
dotnet publish DnsSwitcher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish
```
