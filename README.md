# DNS Switcher

A native Windows 11 C# WPF utility for switching DNS profiles, enabling encrypted DNS-over-HTTPS (DoH), benchmarking resolver latency, and managing active network adapters from a dark-mode Fluent UI or the Windows system tray.

## Features

- **Native Windows 11 Fluent Dark Mode:** Built with `.NET 9` (`net9.0-windows`) and `WPF-UI` (`Mica` backdrop, rounded corners, AMOLED `#000000` custom title bar with macOS-style traffic-light controls, minimalist toggle-switch icon, and `780px` 2-column layout).
- **10 DNS Profiles:**
  - **AdGuard DNS:** Default (Ads & Malware Blocking), Family Protection (Ads + Adult + SafeSearch), Non-Filtering (No Blocking)
  - **Cloudflare DNS:** `1.1.1.1` (Unfiltered / Fast), `1.1.1.2` for Families (Malware Blocking), `1.1.1.3` for Families (Malware + Adult)
  - **Google Public DNS:** `8.8.8.8` / `8.8.4.4`
  - **Quad9 DNS:** `9.9.9.9` (Malware Blocking + DNSSEC)
  - **Custom DNS:** Auto-expanding inline panel with live IPv4 and optional IPv6 validation (rejects loopback, multicast, broadcast, and malformed addresses)
  - **Automatic (DHCP):** Resets adapter DNS back to router/ISP DHCP and clears custom DoH overrides
- **Windows 11 DNS-over-HTTPS (DoH):** Registers official provider `/dns-query` DoH templates and enforces strict encrypted DNS (`DohFlags=1`) when **Encrypted DNS (DoH)** is enabled.
- **Adapter Selector & All-Adapter Mode:** Switch between individual physical/tethering adapters (ordered by lowest route metric) or target `All Active Adapters` at once, with active VPN override warnings.
- **Live DNS Leak & Encryption Check:** `Check Leak` button probes `https://1.1.1.1/cdn-cgi/trace`, verifies DNS resolution, and confirms active Windows DoH encryption status.
- **Fast Round-Robin UDP Benchmark:** Sends a `1.1.1.1` Wi-Fi wake-up ping followed by 3 interleaved round-robin UDP port-53 rounds across all presets plus DHCP/custom DNS (`500ms` per-probe timeout, `4s` cap) with live UI updates.
- **Active DNS Pinning & Automatic Rollback:** Pins the active DNS profile to the top-left slot with an `ACTIVE` badge, flushes the Windows DNS resolver cache, verifies resolution + HTTPS reachability after applying changes, and restores previous DNS settings automatically on failure.
- **System Tray & Start with Windows:** Dark-themed tray quick-switcher, `Minimize to tray` toggle, and `Start with Windows` (`DnsSwitcher_AutoStart` Task Scheduler logon task running `--minimized` without UAC prompts).

## Requirements

- Windows 10 / Windows 11 (x64)
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/9.0) (`Microsoft.WindowsDesktop.App 9.0.x`)
- Administrator privileges (prompted automatically via `app.manifest`)

## Build & Publish

```powershell
dotnet publish DnsSwitcher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish
```
