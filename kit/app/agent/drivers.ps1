<#
  Drivers - finds devices without a working driver (printers, Wi-Fi, chipset...) and installs drivers.
    1. drivers kept in the kit / on the PC   (PC Tools\drivers\...  *.inf)
    2. Windows Update driver catalogue        (needs internet)
  Modes:
    (no switch)  window for IT: shows what it finds and does   (Start menu > "Drivers (IT)", asks for admin)
    -Auto        silent, as SYSTEM: scheduled every 2 hours + at sign-in, so a newly plugged-in
                 printer gets its driver even when a standard user plugs it in
    -Setup       silent, during PC Tools setup (progress lines for the setup screen)
#>
param([switch]$Auto, [switch]$Setup, [switch]$ReportOnly, [string]$DriverDir)
$ErrorActionPreference = 'Continue'
# opened from the Start menu by a non-admin: ask for an administrator and run again elevated
if (-not ($Auto -or $Setup -or $ReportOnly)) {
  $me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
  if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $again = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($DriverDir) { $again += " -DriverDir `"$DriverDir`"" }
    try { Start-Process powershell.exe -Verb RunAs -ArgumentList $again -ErrorAction Stop }
    catch { Write-Host '  Drivers needs an administrator password to install drivers.' -ForegroundColor Yellow; Start-Sleep 4 }
    exit
  }
}
$base = Split-Path $PSScriptRoot                     # C:\ProgramData\PC Tools  (or the kit's app folder)
$log  = Join-Path $base 'logs\drivers.log'
New-Item -ItemType Directory -Force (Split-Path $log) -ErrorAction SilentlyContinue | Out-Null
$quiet = $Auto -or $Setup -or $ReportOnly

function Out-Line($msg, $color = 'Gray') {
  Add-Content $log ("{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $msg) -ErrorAction SilentlyContinue
  if ($Setup) { [Console]::Out.WriteLine('@@' + (@{ type = 'log'; msg = $msg } | ConvertTo-Json -Compress)) }
  elseif (-not $quiet) { Write-Host "  $msg" -ForegroundColor $color }
}

# links for a device: Microsoft Update Catalog search for its exact hardware ID + the maker's driver search
function Get-DriverLinks($d) {
  $hw = @($d.HardwareID) | Select-Object -First 1
  $short = if ($hw -match '(VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|VID_[0-9A-F]{4}&PID_[0-9A-F]{4})') { $Matches[1] } elseif ($hw) { $hw } else { $d.DeviceID }
  $name = if ($d.Name) { $d.Name } else { 'Unknown device' }
  [ordered]@{
    name = $name; hardwareId = $hw; manufacturer = $d.Manufacturer
    catalog = 'https://www.catalog.update.microsoft.com/Search.aspx?q=' + [uri]::EscapeDataString($short)
    search  = 'https://www.google.com/search?q=' + [uri]::EscapeDataString("$name driver download $short")
  }
}
# this PC's own driver page at the maker (by serial number where the maker supports it)
function Get-PcDriverPage {
  $cs = Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue; $sn = (Get-CimInstance Win32_BIOS -ErrorAction SilentlyContinue).SerialNumber
  $mk = "$($cs.Manufacturer)"; $model = "$($cs.Model)"
  $url = switch -Regex ($mk) {
    'Dell'    { "https://www.dell.com/support/home/en-us/product-support/servicetag/$sn/drivers"; break }
    'HP|Hewlett' { "https://support.hp.com/us-en/drivers"; break }
    'Lenovo'  { "https://pcsupport.lenovo.com/products/$sn/downloads/driver-list"; break }
    'ASUS'    { 'https://www.asus.com/support/download-center/'; break }
    'Acer'    { "https://www.acer.com/us-en/support/drivers-and-manuals?search=$sn"; break }
    'MSI|Micro-Star' { 'https://www.msi.com/support/download'; break }
    default   { 'https://www.google.com/search?q=' + [uri]::EscapeDataString("$mk $model drivers") }
  }
  @{ maker = $mk; model = $model; serial = $sn; url = $url }
}
function Write-DriverReport($devices, [string]$path) {
  $pc = Get-PcDriverPage
  $rows = foreach ($d in $devices) { $l = Get-DriverLinks $d
    "<tr><td><b>$([Net.WebUtility]::HtmlEncode($l.name))</b><br><small>$([Net.WebUtility]::HtmlEncode($l.hardwareId))</small></td><td><a href='$($l.catalog)'>Microsoft Update Catalog</a><br><a href='$($l.search)'>Search the web</a></td></tr>" }
  $html = @"
<!doctype html><html><head><meta charset='utf-8'><title>Drivers - missing drivers</title><style>
body{font-family:'Segoe UI',sans-serif;margin:0;background:#F5F8FD;color:#0F1B2D}header{background:linear-gradient(135deg,#1F4FAE,#0E2A5A);color:#fff;padding:26px 36px}
h1{margin:0;font-size:24px}header p{margin:6px 0 0;opacity:.8}main{padding:24px 36px;max-width:1000px}.pc{background:#fff;border:1px solid #E3E8F1;border-radius:12px;padding:16px 20px;margin-bottom:18px}
table{width:100%;border-collapse:collapse;background:#fff;border:1px solid #E3E8F1;border-radius:12px;overflow:hidden}td{padding:12px 16px;border-bottom:1px solid #E3E8F1;vertical-align:top}
small{color:#7A869B;font-family:Consolas,monospace}a{color:#2C6FD0;font-weight:600;text-decoration:none;line-height:1.8}a:hover{text-decoration:underline}.how{color:#4A5870;font-size:14px;line-height:1.6}
</style></head><body><header><h1>Devices that need a driver</h1><p>$($devices.Count) device(s) on $env:COMPUTERNAME - Drivers</p></header><main>
<div class='pc'><b>This PC:</b> $([Net.WebUtility]::HtmlEncode("$($pc.maker) $($pc.model)")) &nbsp; <small>serial $($pc.serial)</small><br><a href='$($pc.url)'>Open this PC's driver page at $([Net.WebUtility]::HtmlEncode($pc.maker))</a></div>
<table>$($rows -join '')</table>
<p class='how'><b>How to install:</b> In the Microsoft Update Catalog, download the newest entry, open the .cab and extract it to a folder, then put that folder in the kit's <b>drivers</b> folder (or right-click the .inf &gt; Install) and run Drivers again. For printers, the maker's site usually has a full installer.</p>
</main></body></html>
"@
  [IO.File]::WriteAllText($path, $html, (New-Object Text.UTF8Encoding $false))
}

function Get-ProblemDevices {
  # ConfigManagerErrorCode 28 = no driver installed; 1/10/18/31 = driver problems
  @(Get-CimInstance Win32_PnPEntity -ErrorAction SilentlyContinue | Where-Object { $_.ConfigManagerErrorCode -in 1, 10, 18, 28, 31 })
}

if (-not $quiet) {
  $Host.UI.RawUI.WindowTitle = 'Drivers'
  Clear-Host
  Write-Host ''
  Write-Host '  Drivers  -  find and install missing drivers' -ForegroundColor Cyan
  Write-Host '  Yuwan Kavindu' -ForegroundColor DarkGray
  Write-Host ''
}

$before = Get-ProblemDevices
if ($ReportOnly) {   # Assist: list devices + links, change nothing (works without admin)
  $rep = $null
  if ($before.Count) { $rep = Join-Path $env:TEMP 'pt-drivers-report.html'; Write-DriverReport $before $rep }
  [Console]::Out.Write((@{ count = $before.Count; devices = @($before | ForEach-Object { if ($_.Name) { $_.Name } else { 'Unknown device' } }); report = $rep; pc = (Get-PcDriverPage) } | ConvertTo-Json -Depth 4 -Compress))
  exit 0
}
if (-not $before.Count -and $Auto) { exit 0 }      # nothing to do - the common case, stays quick and quiet
if ($before.Count) {
  Out-Line "$($before.Count) device(s) need a driver:" 'Yellow'
  foreach ($d in $before) { Out-Line ("  - {0}" -f $(if ($d.Name) { $d.Name } else { $d.DeviceID })) 'Yellow' }
} else { Out-Line 'All devices have drivers. Checking Windows Update for newer ones...' 'Green' }

# ---------- 1. local driver folders (drivers you keep in the kit for printers / offline PCs) ----------
$dirs = @($DriverDir, (Join-Path $base 'drivers'), (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'drivers')) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique
foreach ($dir in $dirs) {
  if (-not (Get-ChildItem $dir -Recurse -Filter *.inf -ErrorAction SilentlyContinue | Select-Object -First 1)) { continue }
  Out-Line "Adding drivers from $dir"
  pnputil.exe /add-driver "$dir\*.inf" /subdirs /install 2>&1 | Out-Null
}
pnputil.exe /scan-devices 2>&1 | Out-Null

# ---------- 2. Windows Update driver catalogue ----------
$online = Test-Connection -ComputerName 'www.msftconnecttest.com' -Count 1 -Quiet -ErrorAction SilentlyContinue
if (-not $online) { Out-Line 'No internet - skipped Windows Update. Connect to the internet and run again.' 'Yellow' }
else {
  try {
    Out-Line 'Searching Windows Update for drivers...'
    # a stuck Windows Update never answers, and a setup must not wait for it: ask on the side first, for 12 minutes at most
    $ask = [powershell]::Create().AddScript('$null = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search("IsInstalled=0 and Type=''Driver'' and IsHidden=0")')
    if (-not $ask.BeginInvoke().AsyncWaitHandle.WaitOne(720000)) { throw 'no answer after 12 minutes, so the drivers were skipped. Try again later from IT Center > Drivers.' }
    $mu = '7971f918-a847-4430-9279-4a52d1efe18d'                       # Microsoft Update service (includes drivers)
    $sm = New-Object -ComObject Microsoft.Update.ServiceManager
    if (-not ($sm.Services | Where-Object ServiceID -eq $mu)) { $null = $sm.AddService2($mu, 7, '') }
    $session = New-Object -ComObject Microsoft.Update.Session
    $searcher = $session.CreateUpdateSearcher(); $searcher.ServiceID = $mu; $searcher.ServerSelection = 3
    $found = $searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0").Updates
    if ($found.Count -eq 0) { Out-Line 'Windows Update has no new drivers for this PC.' 'Green' }
    else {
      $list = New-Object -ComObject Microsoft.Update.UpdateColl
      foreach ($u in $found) { if (-not $u.EulaAccepted) { $u.AcceptEula() }; $null = $list.Add($u); Out-Line "  + $($u.Title)" }
      Out-Line "Downloading $($list.Count) driver(s)..."
      $dl = $session.CreateUpdateDownloader(); $dl.Updates = $list; $null = $dl.Download()
      Out-Line 'Installing...'
      $inst = $session.CreateUpdateInstaller(); $inst.Updates = $list; $res = $inst.Install()
      Out-Line ("Installed. Result code {0}{1}" -f $res.ResultCode, $(if ($res.RebootRequired) { ' - restart needed' } else { '' })) 'Green'
    }
  } catch { Out-Line "Windows Update: $($_.Exception.Message)" 'Red' }
}

# ---------- result ----------
pnputil.exe /scan-devices 2>&1 | Out-Null
$after = Get-ProblemDevices
if ($after.Count) {
  Out-Line "$($after.Count) device(s) still without a driver - get it from the maker's website and put it in the kit's drivers folder:" 'Yellow'
  foreach ($d in $after) { Out-Line ("  - {0}  [{1}]" -f $(if ($d.Name) { $d.Name } else { 'Unknown device' }), (@($d.HardwareID) | Select-Object -First 1)) 'Yellow' }
  $report = if ($quiet) { Join-Path (Split-Path $log) 'drivers-report.html' } else { Join-Path $env:TEMP 'pt-drivers-report.html' }
  Write-DriverReport $after $report
  Out-Line "Driver links: $report" 'Cyan'
  if (-not $quiet) { Start-Process $report }
} else { Out-Line 'All devices have working drivers.' 'Green' }

if (-not $quiet) { Write-Host ''; Write-Host '  Press any key to close' -ForegroundColor DarkGray; $null = $Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown') }
