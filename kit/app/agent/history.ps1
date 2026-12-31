<#
  PC Tools - PC history for IT. Runs as SYSTEM every 15 minutes, at start-up and at sign-in (scheduled task).
    1. Takes a snapshot of the settings that matter (mic/camera privacy, sound devices, devices disabled in
       Device Manager, sound/Wi-Fi/print services, network adapters, installed and start-up apps, power plan,
       Defender, firewall, administrators, USB block, free disk space) and records what changed since last time.
    2. Copies Windows' own records since the last run: app crashes and freezes, blue screens, sudden power-offs,
       new drivers, Windows updates, disk errors, services that crashed, threats Defender found.
  Records settings and system events only - nothing people type, browse or say.
  history\history.jsonl (one change per line) is readable by administrators only. Kept 90 days.
  history.ps1 [-Root <folder>] [-Quiet] [-Now]
#>
param([string]$Root, [switch]$Quiet, [switch]$Now)
$ErrorActionPreference = 'SilentlyContinue'
if (-not $Now) { try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch {} }   # -Now: a report is waiting for this
if (-not $Root) { $Root = Join-Path (Split-Path $PSScriptRoot) 'history' }
$stateFile = Join-Path $Root 'state.json'; $histFile = Join-Path $Root 'history.jsonl'
if (-not (Test-Path $Root)) { New-Item -ItemType Directory -Force $Root | Out-Null }
# administrators and SYSTEM only (on the folder; files inherit). Re-applied if something reset it (e.g. setting the PC up again).
$me = [Security.Principal.WindowsIdentity]::GetCurrent()
if (($me.IsSystem -or (New-Object Security.Principal.WindowsPrincipal $me).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) -and -not (Get-Acl $Root).AreAccessRulesProtected) {
  icacls $Root /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' 2>&1 | Out-Null
}

# ---------------- who is signed in ----------------
$console = (Get-CimInstance Win32_ComputerSystem).UserName
$who = if ($console) { ($console -split '\\')[-1] } else { '' }
$userHives = @{}   # SID -> user name, for accounts that are signed in (their registry is loaded)
foreach ($k in Get-ChildItem 'Registry::HKEY_USERS' | Where-Object { $_.PSChildName -match '^S-1-5-21-[\d-]+$' }) {
  $sid = $k.PSChildName
  try { $userHives[$sid] = ((New-Object Security.Principal.SecurityIdentifier $sid).Translate([Security.Principal.NTAccount]).Value -split '\\')[-1] } catch { $userHives[$sid] = $sid }
}

# ---------------- snapshot: key -> @{ v = value; c = category; l = label } ----------------
$snap = [ordered]@{}
function Put($key, $value, $cat, $label) { $snap[$key] = @{ v = [string]$value; c = $cat; l = $label } }
function OnOff($v) { if ($v -eq 'Deny') { 'Off' } elseif ($v -eq 'Allow') { 'On' } elseif ($v) { $v } else { 'On (not set)' } }

# privacy: microphone / camera, for the PC and for each signed-in person (and for desktop apps)
foreach ($cap in @(@('microphone', 'Microphone'), @('webcam', 'Camera'))) {
  $n = $cap[0]; $lbl = $cap[1]; $cat = if ($n -eq 'microphone') { 'mic' } else { 'camera' }
  $base = "SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\$n"
  Put "privacy.$n.pc" (OnOff (Get-ItemProperty "HKLM:\$base").Value) $cat "$lbl access for this PC (Windows privacy)"
  $pol = (Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy').$(if ($n -eq 'microphone') { 'LetAppsAccessMicrophone' } else { 'LetAppsAccessCamera' })
  Put "privacy.$n.policy" $(switch ($pol) { 1 { 'Forced on' } 2 { 'Forced off' } default { 'Not set' } }) $cat "$lbl access (company policy)"
  foreach ($sid in $userHives.Keys) {
    $u = $userHives[$sid]
    Put "privacy.$n.user.$u" (OnOff (Get-ItemProperty "Registry::HKEY_USERS\$sid\$base").Value) $cat "$lbl access for $u"
    Put "privacy.$n.desktop.$u" (OnOff (Get-ItemProperty "Registry::HKEY_USERS\$sid\$base\NonPackaged").Value) $cat "$lbl access for desktop apps ($u)"
  }
}

# sound devices (Sound settings): active / disabled / unplugged / not present
$states = @{ 1 = 'Working'; 2 = 'Disabled'; 4 = 'Not present'; 8 = 'Unplugged' }
foreach ($kind in 'Capture', 'Render') {
  foreach ($d in Get-ChildItem "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\$kind") {
    $p = Get-ItemProperty (Join-Path $d.PSPath 'Properties')
    $name = $p.'{a45c254e-df1c-4efd-8020-67d146a850e0},2'; $dev = $p.'{b3f8fa53-0004-438e-9003-51a46e139bfc},6'
    if (-not $name) { continue }
    $st = [int](Get-ItemProperty $d.PSPath).DeviceState -band 0xF
    if ($st -eq 4) { continue }   # old devices that are gone: ignore
    $full = if ($dev) { "$name ($dev)" } else { $name }
    Put "audio.$($kind.ToLower()).$($d.PSChildName)" $states[$st] $(if ($kind -eq 'Capture') { 'mic' } else { 'sound' }) $(if ($kind -eq 'Capture') { "Microphone: $full" } else { "Speaker/headphones: $full" })
  }
}

# hardware disabled or failing in Device Manager (sound, camera, Bluetooth, network, USB controllers)
foreach ($d in Get-PnpDevice -PresentOnly -Class MEDIA, Camera, Image, Bluetooth, Net, AudioEndpoint) {
  if ($d.Class -eq 'Net' -and $d.InstanceId -notmatch '^(PCI|USB)\\') { continue }   # physical adapters only
  $val = if ($d.Status -eq 'OK') { 'Working' } elseif ($d.ConfigManagerErrorCode -eq 22) { 'Disabled in Device Manager' } else { "Problem (code $($d.ConfigManagerErrorCode))" }
  $cat = switch ($d.Class) { 'MEDIA' { 'sound' } 'AudioEndpoint' { if ($d.FriendlyName -match 'mic|input|array') { 'mic' } else { 'sound' } } 'Camera' { 'camera' } 'Image' { 'camera' } default { 'devices' } }
  Put "device.$($d.InstanceId)" $val $cat "$($d.FriendlyName) ($($d.Class))"
}

# services that commonly break sound, Wi-Fi, printing, updates and security
foreach ($s in Get-Service Audiosrv, AudioEndpointBuilder, WlanSvc, Spooler, wuauserv, WinDefend, mpssvc, Dhcp, Dnscache, BthServ) {
  $cat = switch ($s.Name) { { $_ -in 'Audiosrv', 'AudioEndpointBuilder' } { 'sound' } { $_ -in 'WlanSvc', 'Dhcp', 'Dnscache' } { 'network' } 'Spooler' { 'devices' } default { 'security' } }
  Put "service.$($s.Name)" ("$($s.StartType)" + $(if ($s.Name -in 'Audiosrv', 'AudioEndpointBuilder', 'Spooler', 'WlanSvc') { ", $($s.Status)" })) $cat "$($s.DisplayName) service"
}

# network adapters switched on/off (not plugged/unplugged, that changes all day)
# (asked straight from Windows: the Get-Net... commands cost ten times the processor time)
foreach ($a in Get-CimInstance Win32_NetworkAdapter -Filter 'PhysicalAdapter=TRUE' -Property Name, NetConnectionID, PNPDeviceID, ConfigManagerErrorCode | Where-Object { $_.PNPDeviceID -match '^(PCI|USB)\\' }) { Put "net.$($a.Name)" $(if ($a.ConfigManagerErrorCode -eq 22) { 'Turned off' } else { 'On' }) 'network' "Network adapter: $($a.NetConnectionID)" }

# installed apps (all users + signed-in users)
$uninst = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*') + @($userHives.Keys | ForEach-Object { "Registry::HKEY_USERS\$_\Software\Microsoft\Windows\CurrentVersion\Uninstall\*" })
foreach ($a in Get-ItemProperty $uninst | Where-Object { $_.DisplayName -and -not $_.SystemComponent -and -not $_.ParentKeyName -and $_.DisplayName -notmatch '^(Update for|Security Update|Hotfix)' }) {
  Put "app.$($a.DisplayName)" $(if ($a.DisplayVersion) { $a.DisplayVersion } else { 'installed' }) 'apps' "App: $($a.DisplayName)"
}

# apps that start with Windows
$run = @(@('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'all users'), @('HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run', 'all users')) + @($userHives.Keys | ForEach-Object { , @("Registry::HKEY_USERS\$_\Software\Microsoft\Windows\CurrentVersion\Run", $userHives[$_]) })
foreach ($r in $run) { $p = Get-ItemProperty $r[0]; if ($p) { foreach ($n in $p.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }) { Put "startup.$($r[1]).$($n.Name)" 'On' 'apps' "Starts with Windows ($($r[1])): $($n.Name)" } } }

# power, security, accounts, storage
$plan = (powercfg /getactivescheme 2>$null) -replace '^.*\((.*)\)\s*$', '$1'; Put 'power.plan' $plan 'power' 'Power plan'
$mp = Get-CimInstance -Namespace root/Microsoft/Windows/Defender -ClassName MSFT_MpComputerStatus -Property RealTimeProtectionEnabled
if ($mp) { Put 'security.av' $(if ($mp.RealTimeProtectionEnabled) { 'On' } else { 'Off' }) 'security' 'Microsoft Defender real-time protection' }
foreach ($fp in @(@('Domain', 'DomainProfile'), @('Private', 'StandardProfile'), @('Public', 'PublicProfile'))) {
  $on = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\$($fp[1])").EnableFirewall
  Put "security.firewall.$($fp[0])" $(if ($on -eq 0) { 'Off' } else { 'On' }) 'security' "Firewall ($($fp[0]) networks)"
}
$grp = ((New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544').Translate([Security.Principal.NTAccount]).Value -split '\\')[-1]
$admins = (@(([ADSI]"WinNT://./$grp,group").Invoke('Members')) | ForEach-Object { $_.GetType().InvokeMember('Name', 'GetProperty', $null, $_, $null) } | Sort-Object) -join ', '
if ($admins) { Put 'security.admins' $admins 'security' 'Administrators on this PC' }
$usb = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\USBSTOR').Start
Put 'security.usb' $(if ($usb -eq 4) { 'Blocked' } else { 'Allowed' }) 'security' 'USB drives'
foreach ($v in Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3') {
  if ($v.Size -gt 0) { $pct = $v.FreeSpace / $v.Size; Put "disk.$($v.DeviceID)" $(if ($pct -lt 0.05) { 'Almost full (under 5% free)' } elseif ($pct -lt 0.10) { 'Low (under 10% free)' } else { 'OK' }) 'storage' "Free space on $($v.DeviceID)" }
}
Put 'time.zone' (Get-TimeZone).Id 'settings' 'Time zone'

# ---------------- compare with last time ----------------
$now = Get-Date
$state = if (Test-Path $stateFile) { Get-Content $stateFile -Raw -Encoding UTF8 | ConvertFrom-Json } else { $null }
$out = New-Object System.Collections.Generic.List[object]
function Rec($time, $cat, $sev, $title, $detail, $user) {
  $out.Add([ordered]@{ t = $time.ToString('s'); c = $cat; s = $sev; title = $title; detail = $detail; who = $user; n = 1 })
}
$noisy = 'disk\.|^device\.'   # these only matter when they get worse, not when they recover
if ($state -and $state.snap) {
  $old = @{}; foreach ($p in $state.snap.PSObject.Properties) { $old[$p.Name] = $p.Value }
  foreach ($k in $snap.Keys) {
    $n = $snap[$k]
    if (-not $old.ContainsKey($k)) {
      if ($k -like 'app.*') { Rec $now 'apps' 'info' "Installed: $($n.l -replace '^App: ')" "Version $($n.v)" $who }
      elseif ($k -like 'startup.*') { Rec $now 'apps' 'info' "Now starts with Windows: $(($n.l -split ': ', 2)[-1])" $n.l $who }
      elseif ($k -like 'audio.*' -or $k -like 'device.*') { Rec $now $n.c 'info' "New device: $($n.l)" $n.v $who }
      elseif ($k -like 'security.firewall*' -or $k -like 'privacy.*user*' -or $k -like 'privacy.*desktop*') { }   # someone signed in for the first time: not a change
      else { Rec $now $n.c 'info' "$($n.l): $($n.v)" '' $who }
      continue
    }
    $o = $old[$k]
    if ($o.v -ne $n.v) {
      $bad = $n.v -match 'Off|Disabled|Problem|Turned off|Forced off|Blocked|Almost full|Low|Stopped|Unplugged'
      if ($k -match $noisy -and -not $bad) { continue }
      $sev = if ($bad -and $n.c -in 'mic', 'camera', 'sound', 'security', 'storage', 'network') { 'warn' } else { 'info' }
      $title = if ($k -like 'app.*') { "Updated: $($n.l -replace '^App: ')" } else { $n.l }
      Rec $now $n.c $sev $title "$($o.v) -> $($n.v)" $who
    }
  }
  foreach ($k in $old.Keys) {
    if ($snap.Contains($k)) { continue }
    $o = $old[$k]
    if ($k -like 'app.*') { Rec $now 'apps' 'info' "Removed: $($o.l -replace '^App: ')" "Was version $($o.v)" $who }
    elseif ($k -like 'startup.*') { Rec $now 'apps' 'info' "No longer starts with Windows: $(($o.l -split ': ', 2)[-1])" $o.l $who }
    elseif ($k -like 'audio.*' -or $k -like 'device.*') { Rec $now $o.c 'info' "Device removed: $($o.l)" '' $who }
  }
} else { Rec $now 'settings' 'info' 'History started on this PC' "Signed in: $who" $who }

# ---------------- Windows' own records since the last run ----------------
$since = if ($state -and $state.last) { [datetime]$state.last } else { $now.AddDays(-14) }
function Ev($log, $ids, $provider) {
  $f = @{ LogName = $log; StartTime = $since; Id = $ids }; if ($provider) { $f.ProviderName = $provider }
  Get-WinEvent -FilterHashtable $f -MaxEvents 300 -ErrorAction SilentlyContinue
}
foreach ($e in Ev 'Application' 1000 'Application Error') { $app = $e.Properties[0].Value; if ($app) { Rec $e.TimeCreated 'crash' 'warn' "$app crashed" "Version $($e.Properties[1].Value), module $($e.Properties[3].Value)" '' } }
foreach ($e in Ev 'Application' 1002 'Application Hang') { $app = $e.Properties[0].Value; if ($app) { Rec $e.TimeCreated 'crash' 'warn' "$app stopped responding and was closed" '' '' } }
foreach ($e in Ev 'System' 1001 'Microsoft-Windows-WER-SystemErrorReporting') { Rec $e.TimeCreated 'crash' 'error' 'Blue screen (Windows stopped with an error)' (($e.Message -split "`n")[0]) '' }
foreach ($e in Ev 'System' 41 'Microsoft-Windows-Kernel-Power') { Rec $e.TimeCreated 'power' 'error' 'PC turned off without shutting down' 'Power cut, battery ran out, held the power button, or froze' '' }
foreach ($e in Ev 'System' 20001 'Microsoft-Windows-UserPnp') { $dev = $e.Properties[2].Value; Rec $e.TimeCreated 'devices' 'info' "Driver installed$(if ($dev) { ": $dev" })" "$($e.Properties[4].Value)" '' }
foreach ($e in Ev 'System' 19 'Microsoft-Windows-WindowsUpdateClient' | Where-Object { "$($_.Properties[0].Value)" -notmatch 'Security Intelligence Update|Defender Antivirus antimalware platform' }) { Rec $e.TimeCreated 'updates' 'info' "Windows update installed" "$($e.Properties[0].Value)" '' }
foreach ($e in Ev 'System' 20 'Microsoft-Windows-WindowsUpdateClient') { Rec $e.TimeCreated 'updates' 'warn' "Windows update failed" "$($e.Properties[1].Value)" '' }
foreach ($e in Ev 'System' (7, 51, 153) 'disk') { Rec $e.TimeCreated 'storage' 'error' 'Disk error' (($e.Message -split "`n")[0]) '' }
foreach ($e in Ev 'System' 55 'Ntfs') { Rec $e.TimeCreated 'storage' 'error' 'File system error on a disk' (($e.Message -split "`n")[0]) '' }
foreach ($e in Ev 'System' (7031, 7034) 'Service Control Manager') { Rec $e.TimeCreated 'crash' 'warn' "Service stopped unexpectedly: $($e.Properties[0].Value)" '' '' }
$watched = 'Windows Audio|Audio Endpoint Builder|WLAN AutoConfig|Print Spooler|Windows Defender Firewall|Microsoft Defender|Bluetooth Support|Windows Search|DHCP Client|DNS Client|Windows Time'   # Windows flips its own update services all day: ignore those
foreach ($e in Ev 'System' 7040 'Service Control Manager' | Where-Object { "$($_.Properties[0].Value)" -match $watched }) { Rec $e.TimeCreated 'settings' 'info' "Service start-up changed: $($e.Properties[0].Value)" "$($e.Properties[1].Value) -> $($e.Properties[2].Value)" '' }
foreach ($e in Ev 'Microsoft-Windows-Windows Defender/Operational' (1116, 1117)) { Rec $e.TimeCreated 'security' 'error' $(if ($e.Id -eq 1116) { 'Threat found by Microsoft Defender' } else { 'Microsoft Defender removed a threat' }) "$($e.Properties[7].Value)" '' }

# ---------------- save ----------------
$store = [ordered]@{}; foreach ($k in $snap.Keys) { $store[$k] = $snap[$k] }
@{ last = $now.ToString('s'); snap = $store } | ConvertTo-Json -Depth 4 -Compress | Set-Content $stateFile -Encoding UTF8
# the same thing several times within 10 minutes (e.g. 7 disk errors in one second) becomes one line with a count
$lines = New-Object System.Collections.Generic.List[string]; $seen = @{}
foreach ($r in $out | Sort-Object { $_.t }) {
  $key = $r.title + '|' + $r.detail + '|' + $r.t.Substring(0, 15)
  if ($seen.ContainsKey($key)) { $seen[$key].n++ } else { $seen[$key] = $r }
}
foreach ($r in $seen.Values | Sort-Object { $_.t }) { if ($r.n -le 1) { $r.Remove('n') }; $lines.Add(($r | ConvertTo-Json -Compress)) }
if ($lines.Count) { [IO.File]::AppendAllLines($histFile, $lines, (New-Object Text.UTF8Encoding $false)) }
# keep 90 days
if ((Test-Path $histFile) -and (Get-Item $histFile).Length -gt 3MB) {
  $cut = $now.AddDays(-90).ToString('s')
  $keep = Get-Content $histFile -Encoding UTF8 | Where-Object { $_ -match '"t":"([^"]+)"' -and $Matches[1] -ge $cut }
  [IO.File]::WriteAllLines($histFile, [string[]]$keep, (New-Object Text.UTF8Encoding $false))
}
if (-not $Quiet) { "{0} settings checked, {1} new history entries" -f $snap.Count, $lines.Count }
