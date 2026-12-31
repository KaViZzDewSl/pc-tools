<#
  PC Doctor - finds what is wrong with this PC and fixes it. Everything runs on the PC itself: no internet service,
  no AI model to load, nothing left running afterwards. Used by IT Center (administrator) and Assist (staff).
    doctor.ps1 -Action scan [-Areas memory,network]     -> JSON: { score, issues, passed, admin }
    doctor.ps1 -Action fix -Id <fix> [-Arg <value>]     -> JSON: { ok, message, needAdmin, restart }
  A check never changes anything. A fix does only what its button says.
#>
param([ValidateSet('scan', 'fix')] [string]$Action = 'scan', [string]$Areas, [string]$Id, [string]$Arg, [string]$ArgB64, [switch]$Progress)
$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if ($ArgB64) { $Arg = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($ArgB64)) }
# IT often opens this with their own administrator account: look at the settings of the person signed in to Windows
$cu = 'HKCU:'; $profileDir = $env:USERPROFILE; $me = [Security.Principal.WindowsIdentity]::GetCurrent().Name
if ($admin) {
  $who = (Get-CimInstance Win32_ComputerSystem -Property UserName).UserName
  if ($who -and $who -ne $me) { try { $sid = (New-Object Security.Principal.NTAccount $who).Translate([Security.Principal.SecurityIdentifier]).Value
      if (Test-Path "Registry::HKEY_USERS\$sid\Software") { $cu = "Registry::HKEY_USERS\$sid"; $profileDir = (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$sid").ProfileImagePath } } catch {} }
}

# ================================================================ fixes
if ($Action -eq 'fix') {
  function Done($ok, $msg, $extra = @{}) { (@{ ok = $ok; message = $msg } + $extra) | ConvertTo-Json -Compress; exit 0 }
  $needAdmin = 'services', 'spooler', 'network', 'defender', 'firewall', 'signatures', 'repair', 'diskcheck', 'time', 'service-start'
  if ($Id -in $needAdmin -and -not $admin) { Done $false 'This one needs an administrator. Ask IT, or open IT Center.' @{ needAdmin = $true } }
  switch ($Id) {
    'clean' {   # temporary files older than a day, and downloaded Windows updates that are already installed
      $freed = 0; $cut = (Get-Date).AddDays(-1); $dirs = @("$profileDir\AppData\Local\Temp", "$profileDir\AppData\Local\CrashDumps"); if ($admin) { $dirs += "$env:windir\Temp" }
      # never through a link: it could lead out of the temporary folder
      function Files($d) { foreach ($x in Get-ChildItem -LiteralPath $d -Force) { if ($x.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }; if ($x.PSIsContainer) { Files $x.FullName } else { $x } } }
      foreach ($d in $dirs) { foreach ($f in Files $d | Where-Object { $_.LastWriteTime -lt $cut }) { $n = $f.Length; Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue; if (-not (Test-Path -LiteralPath $f.FullName)) { $freed += $n } } }
      if ($admin) { $freed += (Get-ChildItem "$env:windir\SoftwareDistribution\DeliveryOptimization" -Recurse -File -Force | Measure-Object Length -Sum).Sum; Delete-DeliveryOptimizationCache -Force }
      Done $true ('Removed {0:N0} MB of temporary files.' -f ($freed / 1MB))
    }
    'startup' {   # same switch as Task Manager > Startup apps: the app stays installed and can be turned back on there
      $where, $name = $Arg -split '\|', 2
      $path = if ($where -eq 'folder') { "$cu\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder" } else { "$cu\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" }
      if (-not $name) { Done $false 'No app was picked.' }
      if (-not (Test-Path $path)) { New-Item $path -Force | Out-Null }
      Set-ItemProperty $path $name ([byte[]](3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) -Type Binary
      if ((Get-ItemProperty $path).$name) { Done $true "$name won't start with Windows any more. Turn it back on in Task Manager > Startup apps." } else { Done $false "Couldn't change $name." }
    }
    'proxy' { Set-ItemProperty "$cu\Software\Microsoft\Windows\CurrentVersion\Internet Settings" ProxyEnable 0; Done $true 'The proxy is off. Close and open the browser.' }
    'dns' { ipconfig /flushdns | Out-Null; Done $true 'Cleared the saved website addresses.' }
    'network' {
      ipconfig /flushdns | Out-Null
      foreach ($a in Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' }) { ipconfig /release $a.Name | Out-Null; ipconfig /renew $a.Name | Out-Null }
      if (Test-Connection 1.1.1.1 -Count 2 -Quiet) { Done $true 'Got a fresh connection. The internet is working.' } else { Done $false 'Asked for a fresh connection, but the internet still doesn''t answer. Check the router or the cable.' }
    }
    'spooler' {
      Stop-Service Spooler -Force; Start-Sleep -Milliseconds 800
      Remove-Item "$env:windir\System32\spool\PRINTERS\*" -Force
      Set-Service Spooler -StartupType Automatic; Start-Service Spooler
      if ((Get-Service Spooler).Status -eq 'Running') { Done $true 'Cleared the stuck print jobs and restarted printing. Print again.' } else { Done $false 'The print service didn''t start.' }
    }
    'service-start' {
      $allowed = 'wuauserv', 'BITS', 'Audiosrv', 'AudioEndpointBuilder', 'Spooler', 'WlanSvc', 'Dhcp', 'Dnscache', 'W32Time', 'bthserv'
      if ($Arg -notin $allowed) { Done $false 'That service isn''t on the list PC Doctor may start.' }
      $auto = $Arg -in 'Audiosrv', 'AudioEndpointBuilder', 'Spooler', 'WlanSvc', 'Dhcp', 'Dnscache'
      Set-Service $Arg -StartupType $(if ($auto) { 'Automatic' } else { 'Manual' }); Start-Service $Arg
      $s = Get-Service $Arg; if ($s.Status -eq 'Running' -or -not $auto) { Done $true "$($s.DisplayName) is on again." } else { Done $false "$($s.DisplayName) didn't start." }
    }
    'defender' { Set-MpPreference -DisableRealtimeMonitoring $false; Start-Sleep 2; if ((Get-MpComputerStatus).RealTimeProtectionEnabled) { Done $true 'Virus protection is on.' } else { Done $false 'Windows didn''t let it turn on. Open Windows Security and check Tamper Protection or another antivirus.' } }
    'signatures' { Update-MpSignature; $d = (Get-MpComputerStatus).AntivirusSignatureAge; if ($d -le 1) { Done $true 'Virus definitions are up to date.' } else { Done $false 'The update didn''t finish. Check the internet and try again.' } }
    'firewall' { Set-NetFirewallProfile -Profile Domain, Private, Public -Enabled True; if (@(Get-NetFirewallProfile | Where-Object { -not $_.Enabled }).Count) { Done $false 'The firewall didn''t turn on.' } else { Done $true 'The firewall is on.' } }
    'time' { Set-Service W32Time -StartupType Manual; Start-Service W32Time; w32tm /resync /force 2>&1 | Out-Null; if ($LASTEXITCODE -eq 0) { Done $true 'The clock is set from the internet.' } else { Done $false 'The time server didn''t answer. Check the internet and try again.' } }
    'power' { powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e; if ($LASTEXITCODE -eq 0) { Done $true 'Power mode is set to Balanced.' } else { Done $false 'Couldn''t change the power mode.' } }
    'diskcheck' { $o = (chkdsk $env:SystemDrive /scan) -join ' '; if ($LASTEXITCODE -eq 0) { Done $true 'No problems found on the disk.' } else { Done $false 'The disk has errors. Back up the files, then ask IT to repair or change the disk.' } }
    'repair' {   # 5-20 minutes
      dism /Online /Cleanup-Image /RestoreHealth | Out-Null; $a = $LASTEXITCODE; sfc /scannow | Out-Null; $b = $LASTEXITCODE
      if ($a -eq 0 -and $b -eq 0) { Done $true 'Windows files are checked and repaired.' @{ restart = $true } } else { Done $false "Windows couldn't repair everything (codes $a / $b). Setting the PC up again is the sure way." }
    }
    default { Done $false 'Unknown fix.' }
  }
}

# ================================================================ checks
$want = @($Areas -split ',' | Where-Object { $_ })
$issues = New-Object Collections.Generic.List[object]; $passed = New-Object Collections.Generic.List[object]
# -Progress prints '@@area' as each check starts, so the window can show what it is doing
function Want($a) { $yes = -not $want.Count -or $a -in $want; if ($yes -and $Progress -and $a -ne $script:said) { $script:said = $a; [Console]::Out.WriteLine("@@$a"); [Console]::Out.Flush() }; $yes }
# sev: fail = broken, warn = worth fixing, info = good to know
function Issue($area, $sev, $title, $detail, $steps, $fix, $fixLabel, $arg, $list) { $issues.Add([ordered]@{ area = $area; sev = $sev; title = $title; detail = $detail; steps = @($steps | Where-Object { $_ }); fix = $fix; fixLabel = $fixLabel; arg = $arg; list = @($list | Where-Object { $_ }) }) }
function Pass($area, $title) { $passed.Add([ordered]@{ area = $area; title = $title }) }
function Count-Events($log, $prov, $ids, $days) { $h = @{ LogName = $log; Id = $ids; StartTime = (Get-Date).AddDays(-$days) }; if ($prov) { $h.ProviderName = $prov }; @(Get-WinEvent -FilterHashtable $h -MaxEvents 60) }
$os = Get-CimInstance Win32_OperatingSystem

if ((Want 'memory') -or (Want 'cpu')) {
  $procs = Get-Process | Where-Object { $_.Id -gt 4 }
  $byName = $procs | Group-Object ProcessName | ForEach-Object { [pscustomobject]@{ name = $_.Name; mb = [int](($_.Group | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB); n = $_.Count } } | Sort-Object mb -Descending
}
if (Want 'memory') {
  $total = $os.TotalVisibleMemorySize / 1MB; $free = $os.FreePhysicalMemory / 1MB; $used = [int](100 * (1 - $free / $total))
  $top = @($byName | Select-Object -First 5 | ForEach-Object { '{0}: {1:N1} GB' -f $_.name, ($_.mb / 1024) })
  if ($used -ge 90) { Issue 'memory' 'fail' "Memory is almost full ($used%)" ('{0:N1} GB free of {1:N0} GB. Windows moves data to the disk when this fills up, and everything slows down.' -f $free, $total) @("Close $($byName[0].name) if you aren't using it.", 'Close browser tabs you don''t need.', $(if ($total -lt 9) { 'This PC has little memory for its work. More RAM would help the most.' })) 'open:taskmgr' 'Open Task Manager' $null $top }
  elseif ($used -ge 80) { Issue 'memory' 'warn' "Memory is $used% full" ('{0:N1} GB free of {1:N0} GB.' -f $free, $total) @('Close the big apps when you aren''t using them.') 'open:taskmgr' 'Open Task Manager' $null $top }
  else { Pass 'memory' "Memory is fine ($used% used)" }
}
if (Want 'cpu') {
  $a = @{}; foreach ($p in $procs) { if ($null -ne $p.CPU) { $a[$p.Id] = $p.CPU } }; $t0 = Get-Date; Start-Sleep -Milliseconds 1500; $cores = [Environment]::ProcessorCount
  $now = Get-Process; $sec = ((Get-Date) - $t0).TotalSeconds
  $use = $now | Where-Object { $a.ContainsKey($_.Id) } | Group-Object ProcessName | ForEach-Object { $s = 0; foreach ($p in $_.Group) { $s += $p.CPU - $a[$p.Id] }; [pscustomobject]@{ name = $_.Name; pct = [int](100 * $s / $sec / $cores) } } | Sort-Object pct -Descending
  $sum = [math]::Min(100, [int](($use | Measure-Object pct -Sum).Sum)); $top = @($use | Where-Object { $_.pct -ge 3 } | Select-Object -First 5 | ForEach-Object { "$($_.name): $($_.pct)%" })
  if ($sum -ge 85) { Issue 'cpu' 'warn' "The processor is busy ($sum%)" "Mostly $($use[0].name). If this goes on for more than a few minutes, the app may be stuck." @("Save your work, close $($use[0].name) and open it again.", 'If it''s a Windows update or a virus scan, let it finish.') 'open:taskmgr' 'Open Task Manager' $null $top }
  else { Pass 'cpu' "The processor has room ($sum% used)" }
}
if (Want 'storage') {
  $c = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'"; $gb = $c.FreeSpace / 1GB; $pct = 100 * $c.FreeSpace / $c.Size
  if ($gb -lt 8) { Issue 'storage' 'fail' ('Drive C is almost full ({0:N1} GB left)' -f $gb) 'Windows needs free space for updates and memory. Below 8 GB apps start to fail.' @('Remove temporary files with the button.', 'Move big videos and old downloads to the company drive.', 'Uninstall programs nobody uses.') 'clean' 'Remove temporary files' }
  elseif ($pct -lt 12) { Issue 'storage' 'warn' ('Drive C is getting full ({0:N0} GB left)' -f $gb) 'Keep about 15% free so updates and apps run well.' @('Remove temporary files with the button.', 'Look through Downloads for big files.') 'clean' 'Remove temporary files' }
  else { Pass 'storage' ('{0:N0} GB free on drive C' -f $gb) }
  $bad = @(Get-CimInstance -Namespace root\Microsoft\Windows\Storage MSFT_PhysicalDisk | Where-Object { $_.HealthStatus -in 1, 2 })
  $derr = @(Count-Events 'System' $null 7, 51, 153 14 | Where-Object { $_.ProviderName -in 'disk', 'Microsoft-Windows-Disk' })
  if ($bad.Count) { Issue 'storage' 'fail' 'The disk is failing' "$($bad[0].FriendlyName) reports: $(if ($bad[0].HealthStatus -eq 2) { 'unhealthy' } else { 'warning' })." @('Copy the important files somewhere safe today.', 'Ask IT to change the disk.') 'diskcheck' 'Check the disk' }
  elseif ($derr.Count -ge 3) { Issue 'storage' 'warn' "$($derr.Count) disk errors in 14 days" 'Can be a USB drive that was pulled out, a loose cable or a disk that is wearing out.' @('Remove USB drives with "Safely Remove Hardware".', 'If no USB drive was used, check the disk.') 'diskcheck' 'Check the disk' }
  else { Pass 'storage' 'The disk is healthy' }
}
if (Want 'startup') {
  $items = New-Object Collections.Generic.List[object]
  $ok = Get-ItemProperty "$cu\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; $run = Get-ItemProperty "$cu\Software\Microsoft\Windows\CurrentVersion\Run"
  foreach ($p in $run.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }) { if (-not $ok.($p.Name) -or ($ok.($p.Name)[0] -band 1) -eq 0) { $items.Add(@{ name = $p.Name; arg = "run|$($p.Name)" }) } }
  $okf = Get-ItemProperty "$cu\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"
  foreach ($f in Get-ChildItem "$profileDir\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup" -File | Where-Object { $_.Name -ne 'desktop.ini' }) { if (-not $okf.($f.Name) -or ($okf.($f.Name)[0] -band 1) -eq 0) { $items.Add(@{ name = $f.BaseName; arg = "folder|$($f.Name)" }) } }
  if ($items.Count -gt 5) { Issue 'startup' 'warn' "$($items.Count) apps start with Windows" 'Each one uses memory all day and makes sign-in slower.' @('Turn off the ones you don''t need the moment you sign in. They still open normally from the Start menu.') $null $null $null $null; $issues[$issues.Count - 1].choices = @($items | Select-Object -First 12) }
  else { Pass 'startup' "$($items.Count) apps start with Windows" }
}
if (Want 'uptime') {
  $days = ((Get-Date) - $os.LastBootUpTime).TotalDays
  if ($days -ge 10) { Issue 'uptime' 'warn' ('Not restarted for {0:N0} days' -f $days) 'Shut down doesn''t fully restart Windows. A real restart clears stuck apps and finishes updates.' @('Save your work, then Start > Power > Restart.') 'restart' 'Restart now' } else { Pass 'uptime' 'Restarted recently' }
}
if (Want 'updates') {
  $pend = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')
  $wu = Get-Service wuauserv; $fails = @(Count-Events 'System' 'Microsoft-Windows-WindowsUpdateClient' 20 14 | Where-Object { $_.Message -notmatch ': 9[A-Z0-9]{11}-' -and $_.Message -notmatch '0x80073D02' })   # Store apps that were open at the time don't count
  if ($wu.StartType -eq 'Disabled') { Issue 'updates' 'fail' 'Windows Update is turned off' 'The PC gets no security fixes and no drivers.' @('Turn it back on, then check for updates.') 'service-start' 'Turn it on' 'wuauserv' }
  elseif ($pend) { Issue 'updates' 'warn' 'Updates are waiting for a restart' 'Windows finishes them the next time it restarts.' @('Save your work and restart today.') 'restart' 'Restart now' }
  elseif ($fails.Count -ge 3) { Issue 'updates' 'warn' "$($fails.Count) updates failed in 14 days" (($fails[0].Message -split "`n")[0]) @('Open Windows Update and select Retry.', 'If it keeps failing, repair the Windows files (takes 5 to 20 minutes).') 'repair' 'Repair Windows files' }
  else { Pass 'updates' 'Windows updates are working' }
}
if (Want 'drivers') {
  $dev = @(Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode<>0' | Where-Object { $_.ConfigManagerErrorCode -in 1, 10, 18, 28, 31, 39, 43 })
  $names = @($dev | ForEach-Object { if ($_.Name) { $_.Name } else { 'Unknown device' } })
  if ($dev.Count) { Issue 'drivers' 'fail' "$($dev.Count) device$(if ($dev.Count -gt 1) { 's' }) without a working driver" ($names -join ', ') @('Let Drivers find and install the right one.') 'open:drivers' 'Find drivers' $null $names } else { Pass 'drivers' 'Every device has a working driver' }
}
if (Want 'network') {
  $up = @(Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' }); $wlan = Get-Service WlanSvc
  $cfg = @(Get-CimInstance Win32_NetworkAdapterConfiguration -Filter 'IPEnabled=true')
  $gw = @($cfg | Where-Object { $_.DefaultIPGateway } | ForEach-Object { $_.DefaultIPGateway[0] })[0]
  $inet = Get-ItemProperty "$cu\Software\Microsoft\Windows\CurrentVersion\Internet Settings"
  $ping = New-Object Net.NetworkInformation.Ping
  function P($h) { $t = @(); foreach ($i in 1..3) { try { $r = $ping.Send($h, 1200); if ($r.Status -eq 'Success') { $t += $r.RoundtripTime } } catch {} }; $t }
  function Tcp($h) { $c = New-Object Net.Sockets.TcpClient; try { $c.ConnectAsync($h, 443).Wait(2500) -and $c.Connected } catch { $false } finally { $c.Close() } }
  if (-not $up.Count) {
    if ($wlan -and $wlan.Status -ne 'Running') { Issue 'network' 'fail' 'Wi-Fi is turned off in Windows' 'The Wi-Fi service isn''t running.' @('Turn it on with the button.') 'service-start' 'Turn it on' 'WlanSvc' }
    else { Issue 'network' 'fail' 'Not connected to a network' 'No Wi-Fi or cable connection.' @('Check that airplane mode is off.', 'Pick the office Wi-Fi from the taskbar.', 'With a cable, try the other end or another port.') 'open:network' 'Network settings' }
  } elseif (@($cfg | Where-Object { $_.IPAddress -like '169.254.*' }).Count -and -not $gw) { Issue 'network' 'fail' 'Connected, but the router gave no address' 'The PC has a 169.254 address, so it can''t reach anything.' @('Get a fresh address with the button.', 'If it comes back, restart the router.') 'network' 'Get a fresh connection' }
  else {
    $near = if ($gw) { P $gw } else { @() }; $net = (Tcp '1.1.1.1') -or (Tcp '8.8.8.8'); $dns = $false; try { $dns = [bool][Net.Dns]::GetHostAddresses('www.google.com') } catch {}
    $avg = if ($near.Count) { ($near | Measure-Object -Average).Average }
    if ($inet.ProxyEnable -eq 1 -and $inet.ProxyServer) { Issue 'network' 'warn' 'A proxy is turned on' "Browsers go through $($inet.ProxyServer). If nobody in IT set this, it can stop websites or read them." @('Turn it off, then try the website again.') 'proxy' 'Turn off the proxy' }
    if ($net -and $dns) { if ($avg -gt 80 -or ($gw -and $near.Count -in 1, 2)) { Issue 'network' 'warn' 'The Wi-Fi signal is weak' ('The router answers in {0:N0} ms and misses some calls. Calls and meetings will break up.' -f $avg) @('Move closer to the router, or use a cable.', 'Use the 5 GHz network if there is one.') } else { Pass 'network' 'The internet is working' } }
    elseif ($net) { Issue 'network' 'fail' 'Websites can''t be found (DNS)' 'The internet answers, but names like google.com don''t.' @('Clear the saved addresses with the button.', 'If it stays, restart the router.') 'dns' 'Clear saved addresses' }
    else { Issue 'network' 'fail' 'Connected, but no internet' $(if ($near.Count) { 'The router answers, the internet behind it doesn''t.' } else { 'The router doesn''t answer.' }) @('Check another device on the same Wi-Fi.', 'If they all fail, it''s the router or the provider.', 'If only this PC fails, get a fresh connection.') 'network' 'Get a fresh connection' }
  }
}
if (Want 'printer') {
  $sp = Get-Service Spooler; $jobs = @(Get-CimInstance Win32_PrintJob); $prn = @(Get-CimInstance Win32_Printer | Where-Object { $_.Name -notmatch 'PDF|XPS|OneNote|Fax' }); $def = $prn | Where-Object Default | Select-Object -First 1
  if ($sp.Status -ne 'Running') { Issue 'printer' 'fail' 'Printing is turned off' 'The Windows print service isn''t running.' @('Start it with the button.') 'service-start' 'Turn it on' 'Spooler' }
  elseif (@($jobs | Where-Object { $_.Status -match 'Error' -or $_.JobStatus -match 'Error|Blocked|Offline' }).Count -or $jobs.Count -gt 4) { Issue 'printer' 'fail' "$($jobs.Count) print job$(if ($jobs.Count -gt 1) { 's' }) stuck" 'One stuck job blocks everything behind it.' @('Check paper and that the printer is on.', 'Clear the queue, then print again.') 'spooler' 'Clear the print queue' }
  elseif ($def -and $def.WorkOffline) { Issue 'printer' 'warn' "$($def.Name) is offline" 'It''s the default printer, so prints wait there.' @('Check that it''s on and on the same network.', 'Turn the printer off, wait 10 seconds, turn it on.') 'spooler' 'Restart printing' }
  else { Pass 'printer' $(if ($prn.Count) { 'Printing is working' } else { 'No printer is set up' }) }
}
if (Want 'sound') {
  $sv = @(Get-Service AudioEndpointBuilder, Audiosrv | Where-Object { $_.Status -ne 'Running' })
  if ($sv.Count) { Issue 'sound' 'fail' 'Windows Audio isn''t running' 'No sound and no microphone until it runs.' @('Start it with the button.') 'service-start' 'Turn it on' $sv[0].Name } else { Pass 'sound' 'Windows Audio is running' }
  foreach ($cap in @(@('microphone', 'mic', 'Microphone'), @('webcam', 'camera', 'Camera'))) {
    $k = "SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\$($cap[0])"
    if ((Get-ItemProperty "HKLM:\$k").Value -eq 'Deny' -or (Get-ItemProperty "$cu\$k").Value -eq 'Deny' -or (Get-ItemProperty "$cu\$k\NonPackaged").Value -eq 'Deny') { Issue 'sound' 'warn' "$($cap[2]) access is turned off" 'Apps like Zoom, Teams and Chrome can''t use it.' @("Settings > Privacy & security > $($cap[2]).") "check:$($cap[1])" 'Check it' }
  }
}
if (Want 'security') {
  $mp = Get-MpComputerStatus; $av = @(Get-CimInstance -Namespace root\SecurityCenter2 AntiVirusProduct | Where-Object { $_.displayName -notmatch 'Defender' })
  if ($mp -and -not $mp.RealTimeProtectionEnabled -and -not $av.Count) { Issue 'security' 'fail' 'Virus protection is off' 'Nothing is watching the files and downloads on this PC.' @('Turn it on now.') 'defender' 'Turn it on' }
  elseif ($mp -and $mp.AntivirusSignatureAge -gt 7 -and -not $av.Count) { Issue 'security' 'warn' "Virus definitions are $($mp.AntivirusSignatureAge) days old" 'New viruses aren''t recognised until this updates.' @('Update with the button. Needs the internet.') 'signatures' 'Update' }
  else { Pass 'security' $(if ($av.Count) { "$($av[0].displayName) is protecting this PC" } else { 'Virus protection is on' }) }
  $threat = @(Get-MpThreat | Where-Object IsActive); if ($threat.Count) { Issue 'security' 'fail' 'A threat needs attention' ($threat[0].ThreatName) @('Open Windows Security and choose Remove.', 'Tell IT what was opened or downloaded.') 'open:security' 'Windows Security' }
  $fw = @(Get-NetFirewallProfile | Where-Object { -not $_.Enabled }); if ($fw.Count) { Issue 'security' 'warn' "The firewall is off ($(($fw.Name) -join ', '))" 'Other devices on the network can reach this PC.' @('Turn it on with the button.') 'firewall' 'Turn it on' } else { Pass 'security' 'The firewall is on' }
}
if (Want 'crashes') {
  $bs = @(Count-Events 'System' 'Microsoft-Windows-WER-SystemErrorReporting' 1001 30); $kp = @(Count-Events 'System' 'Microsoft-Windows-Kernel-Power' 41 14)
  if ($bs.Count) { Issue 'crashes' 'fail' "Blue screen $($bs.Count) time$(if ($bs.Count -gt 1) { 's' }) in 30 days" "Last one $($bs[0].TimeCreated.ToString('d MMM, HH:mm')). Usually a driver, sometimes memory or the disk." @('Update the drivers first.', 'Then repair the Windows files.', 'If it goes on, test the memory (Start > Windows Memory Diagnostic).') 'open:drivers' 'Find drivers' }
  if ($kp.Count -ge 2) { Issue 'crashes' 'warn' "Turned off without shutting down, $($kp.Count) times in 14 days" "Last one $($kp[0].TimeCreated.ToString('d MMM, HH:mm')). Power cuts, an empty battery, heat, or holding the power button." @('Charge before the battery is empty.', 'If it happens while plugged in, check the charger and the fan.') }
  $cr = @(Count-Events 'Application' 'Application Error' 1000 7 | ForEach-Object { [string]$_.Properties[0].Value } | Group-Object | Sort-Object Count -Descending)
  if ($cr.Count -and $cr[0].Count -ge 3) { Issue 'crashes' 'warn' "$($cr[0].Name) crashed $($cr[0].Count) times this week" 'An app that keeps crashing usually needs an update or a clean install.' @("Update $($cr[0].Name), or remove it and install it again.", 'If several apps crash, repair the Windows files.') 'repair' 'Repair Windows files' $null @($cr | Select-Object -First 5 | ForEach-Object { "$($_.Name): $($_.Count)" }) }
  if (-not $bs.Count -and $kp.Count -lt 2 -and -not ($cr.Count -and $cr[0].Count -ge 3)) { Pass 'crashes' 'No blue screens or repeated crashes' }
}
if (Want 'power') {
  $plan = powercfg /getactivescheme; if ($plan -match 'a1841308') { Issue 'power' 'warn' 'Power saver is on' 'The PC runs slower on purpose to save battery.' @('Use Balanced for normal work.') 'power' 'Use Balanced' }
  $bf = Get-CimInstance -Namespace root\wmi BatteryFullChargedCapacity | Select-Object -First 1; $bd = Get-CimInstance -Namespace root\wmi BatteryStaticData | Select-Object -First 1
  if ($bf.FullChargedCapacity -and $bd.DesignedCapacity) { $h = [math]::Min(100, [int](100 * $bf.FullChargedCapacity / $bd.DesignedCapacity)); if ($h -lt 50) { Issue 'power' 'warn' "The battery is worn ($h% of new)" 'It runs out about twice as fast as when it was new.' @('Keep the charger with you.', 'Ask IT about a new battery.') } else { Pass 'power' "The battery holds $h% of its original charge" } }
}
if (Want 'time') {
  $tz = (Get-TimeZone).Id; if ($tz -ne 'Sri Lanka Standard Time') { Issue 'time' 'info' "The time zone is $tz" 'Meetings and emails show the wrong time if you are in Sri Lanka.' @('Settings > Time & language > Date & time > Time zone.') 'open:time' 'Date & time' }
  try { $q = [Net.HttpWebRequest]::Create('http://www.msftconnecttest.com/connecttest.txt'); $q.Timeout = 2500; $rs = $q.GetResponse(); $web = [DateTime]::Parse($rs.Headers['Date']); $rs.Close(); $off = [math]::Abs(((Get-Date) - $web).TotalSeconds)
      if ($off -gt 120) { Issue 'time' 'fail' ('The clock is wrong by {0:N0} minutes' -f ($off / 60)) 'Websites and sign-ins fail when the time is wrong.' @('Set it from the internet with the button.') 'time' 'Set the clock' } else { Pass 'time' 'The clock is right' } } catch {}
}

$rank = @{ fail = 0; warn = 1; info = 2 }
$sorted = @($issues | Sort-Object { $rank[$_.sev] })
$score = 100; foreach ($i in $issues) { $score -= @{ fail = 18; warn = 7; info = 0 }[$i.sev] }
[ordered]@{ score = [math]::Max(5, $score); admin = $admin; pc = $env:COMPUTERNAME; issues = $sorted; passed = $passed } | ConvertTo-Json -Depth 6 -Compress
