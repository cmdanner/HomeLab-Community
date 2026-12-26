# Home Lab Community Edition 1.0 (Windows)

<img width="1840" height="1240" alt="HomeLab-Community-Preview" src="https://github.com/user-attachments/assets/cc924091-291a-4988-9849-a98f0ecc9863" />


A standalone, customizable, single-screen Windows home-lab dashboard. This release
starts with no service addresses, credentials, server names, weather coordinates,
or monitoring history. Connect only the services you use. No account with the
dashboard developer or ChatGPT is required to run it.

## Quick start
1. Extract this ZIP; do not run installers from inside the archive.
2. Run Installers\Install-HomeLab.exe to install to Program Files and create desktop
   and Start menu shortcuts. Alternatively run HomeLabCommunity.exe directly.
3. Click an unconfigured monitor or right-click a card to edit its connection.
   Enter your own base URL and service-specific credential; use Test connection
   and Save & check. For Plex and the secondary server, an optional display name
   is available. Each storage card has its own Connection settings.
4. Use Panels / Settings to select modules, reorder them, choose independent
   polling intervals, and configure alerts. F5 refreshes; F11 toggles fullscreen.
5. For weather, enter one to four display names and decimal latitude/longitude.
   Coordinates are sent to Open-Meteo only when weather is configured.
   Empty rows are ignored; clearing all rows disconnects weather.
6. See DEMO-SYNTHETIC.png for a layout example. All values there are test fixtures,
   not anyone's actual network, accounts, media library, or locations.

## Supported modules and configuration
- Pi-hole v6: base URL and Pi-hole app password. Use HTTPS where possible.
- pfSense: HTTPS base URL, compatible REST API v2 package and read-only API key.
  Optional local Basic authentication uses a dedicated account named homelabmonitor
  (create and restrict it yourself); API key is recommended. WAN interface needs
  to be identifiable as WAN in the API response.
- Plex: server URL (normally port 32400) and your Plex token. Viewer details,
  posters, progress, quality, bitrate, and direct/transcode indicators. Optional
  same-host LibreHardwareMonitor URL enables CPU temperature and hardware readings.
  Server stats depend on the API and hardware sensors actually available.
- UniFi Network: HTTPS console address and Network integration API key, optional site ID.
- SABnzbd: configured base URL and API key.
- Sonarr / Radarr: configured base URLs and API keys (typically 8989 / 7878).
  Recent downloads (72 hours), upcoming titles, and posters via the configured
  service; availability depends on its API and metadata.
- Secondary Windows server: LibreHardwareMonitor direct URL (no key), or optional
  secondary metrics collector URL and generated key (see below).
- Local weather: configure one to four places; forecasts from Open-Meteo.
- CyberPower UPS: configure the optional PowerPanel collector.
- Primary and secondary storage: configure a separate storage collector on each
  Windows machine. Each card includes physical disk health, performance,
  temperature, and volume capacity where supplied by Hard Disk Sentinel.

## Optional server installers
Install only what you need, on the correct Windows server. Windows PowerShell
5.1 and administrator approval are required for these installers. Server setup
prompts request your actual private LAN IPv4 addresses; no network addresses are
pre-filled. Use the dashboard computer's IP as the allowed client. Reserve a
stable IP for it. Keep generated keys and fingerprints private.

| Installer | Where / what it does |
|---|---|
| Install-LibreHardwareMonitor.exe | Windows server(s); downloads official LHM Windows ZIP with a SHA-256 digest check, if not installed. Launch elevated, install PawnIO if prompted, select Run on Windows Startup and Start Minimized if available, enable Remote Web Server port 8085. Hardware support varies. |
| Install-SecondaryMonitor.exe | Secondary Windows server; read-only metrics task at startup, TCP 8086 HTTP, generated API key and scoped firewall. Requires LHM web server locally on 8085 for hardware sensors. Enter the printed URL and key in Secondary server. |
| Install-PlexControl.exe | Windows Plex host, under the same logged-in account that runs Plex. Optional HTTPS agent on 8447. Set up Plex with its private IPv4 first, then open Recovery > Connection and enter the printed separate key and SHA-256 fingerprint. Manual start/restart/force restart and optional watchdog; never restarts Windows. Watchdog off by default, normal recovery only; force restart can interrupt viewers and risk data loss. |
| Install-UPSMonitor.exe | Windows host running CyberPower PowerPanel Personal, under the same interactive account. Opens read-only HTTPS 8448. Use printed URL/key; compare fingerprint when app prompts. PowerPanel must be running on Current Status with readable window; minimizing works on compatible builds. |
| Install-PowerPanelAutoMinimize.exe | Same UPS host, after UPS collector; creates a hidden logon task that opens/minimizes PowerPanel. Do not close/exit the PowerPanel application. |
| Install-StorageHealth.exe | Each Windows storage host, separately. Requires installed licensed Hard Disk Sentinel and current local XML report export (configure automatic XML report generation in Sentinel, verify it updates, and provide its full path at the prompt). HTTPS 8449; enter that host's IP, generated key and SHA-256 fingerprint on the corresponding dashboard storage card. |
| Install-LanAccess.exe | Optional Windows firewall helper for Sonarr, Radarr, SABnzbd HTTPS or primary LHM. Prompts for the service's actual listening port and allowed dashboard IPv4. Does not change other firewall rules. |

The installers create uniquely named Home Lab Community scheduled tasks and
ProgramData folders. The dashboard is separate from any other edition; however
the collectors use fixed ports and cannot share the same IP/port with another
collector. Do not install a second collector over a working original installation.
Read and review setup prompts before confirming. The setup console is intentional
during installation; background collectors use hidden or noninteractive tasks.
Plex and UPS collectors require the appropriate user to be logged on. Test
each service after install, after reboot and after updating third-party software.

## Security and privacy
- Credentials are entered locally, stored using Windows DPAPI CurrentUser
  encryption in %LOCALAPPDATA%\HomeLabCommunity. Do not share that directory.
  DPAPI is not protection against malware running as that user.
- Custom control/UPS/storage agents use HTTPS with generated keys and certificate
  fingerprint validation. Verify the displayed SHA-256 directly on the server.
  Never trust an unexpected certificate. The recovery API has fixed actions,
  not remote arbitrary commands.
- Collector firewall rules are restricted to the entered local and dashboard
  IPv4 addresses; agents also check incoming requests. Existing firewall rules
  may be broader; review them. Do not forward collector ports on your router.
- HTTP services (including LHM and secondary collector) are not encrypted.
  HTTP keys and data may be readable by someone who can observe network traffic.
  Prefer HTTPS for supported services, and keep HTTP on a trusted, segmented LAN.
- This software does not add its own cloud account, telemetry, or public endpoint.
  Weather is an external service; its API sees configured coordinates and the
  connection IP. Connected products may make their own network requests.
- Screenshots can reveal live viewer names, media titles, device details,
  and locations. Share only synthetic examples or redact sensitive information.
- This distribution includes unsigned executables, not a signed commercial
  release. Review Source and SHA256SUMS.txt; a hash verifies file integrity, not
  publisher identity. Do not bypass organizational security policies.

## Source and support
Source\Dashboard contains the dashboard C# and original generic icon.
Source\Installers contains the installer PowerShell, bootstrap C# and manifest.
No third-party applications, commercial media artwork, credentials or user's
configuration files are bundled. Third-party products must be acquired and
licensed independently. A license for the community source has not yet been
selected; do not assume OSI open-source licensing or unrestricted redistribution.

The dashboard was compiled and synthetic parser/layout checks passed at six
resolutions, including an initial blank-config poll (no requests). Installer
scripts were parsed and compiled into separate executables; installers have not
been run against a separate live server or tested against every third-party
version. Treat this as an initial community release; install only on your own
authorized systems and validate before relying on recovery or alerts.
