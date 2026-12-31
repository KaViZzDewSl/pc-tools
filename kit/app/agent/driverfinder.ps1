<#
  Driver finder - the Drivers page in IT Center.
    -Action list                 every device that matters: maker, driver version, date, working or not   (changes nothing)
    -Action search               asks Windows Update for newer or missing drivers for this PC              (changes nothing)
    -Action install -Ids a,b     makes a restore point, then downloads and installs the picked ones       (administrator)
  The last line is one JSON object. Lines before it start with @@ and say what is going on right now.
#>
param([ValidateSet('list', 'search', 'install')] [string]$Action = 'list', [string]$Ids, [int]$Limit = 480)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
function Say($text, $done, $total) { [Console]::Out.WriteLine('@@' + (@{ text = $text; done = $done; total = $total } | ConvertTo-Json -Compress)); [Console]::Out.Flush() }
function Finish($o) { $o | ConvertTo-Json -Depth 5 -Compress; exit 0 }

function Search-Drivers {
  $mu = '7971f918-a847-4430-9279-4a52d1efe18d'   # Microsoft Update, the service that carries drivers
  $sm = New-Object -ComObject Microsoft.Update.ServiceManager
  if (-not ($sm.Services | Where-Object ServiceID -eq $mu)) { try { $null = $sm.AddService2($mu, 7, '') } catch {} }
  $script:session = New-Object -ComObject Microsoft.Update.Session; $session.ClientApplicationID = 'PC Tools'
  $s = $session.CreateUpdateSearcher(); if ($sm.Services | Where-Object ServiceID -eq $mu) { $s.ServerSelection = 3; $s.ServiceID = $mu }
  $r = $s.Search("IsInstalled=0 and Type='Driver' and IsHidden=0"); for ($i = 0; $i -lt $r.Updates.Count; $i++) { $r.Updates.Item($i) }
}

try {
  if ($Action -eq 'list') {
    Say 'Reading the devices'
    $cls = @{ DISPLAY = 'Graphics'; NET = 'Network'; MEDIA = 'Sound'; AUDIOENDPOINT = 'Sound'; CAMERA = 'Camera'; IMAGE = 'Camera'; BLUETOOTH = 'Bluetooth'; PRINTER = 'Printer'; HDC = 'Storage'; SCSIADAPTER = 'Storage'
      USB = 'USB'; SYSTEM = 'Chipset'; FIRMWARE = 'Firmware'; BIOMETRIC = 'Fingerprint and face'; KEYBOARD = 'Keyboard and mouse'; MOUSE = 'Keyboard and mouse'; HIDCLASS = 'Keyboard and mouse'; MONITOR = 'Monitor' }
    $bad = @{}
    foreach ($d in Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode<>0' -Property DeviceID, Name, ConfigManagerErrorCode, HardwareID, CompatibleID, Manufacturer) { if ($d.ConfigManagerErrorCode -in 1, 10, 18, 22, 28, 31, 39, 43) { $bad[$d.DeviceID] = $d } }
    $drv = @(Get-CimInstance Win32_PnPSignedDriver -Property DeviceID, DeviceName, DeviceClass, DriverVersion, DriverDate, DriverProviderName, Manufacturer, HardWareID)
    $why = @{ 22 = 'Turned off'; 28 = 'No driver installed'; 43 = 'The device reported a fault'; 10 = 'The device didn''t start' }
    $seen = @{}; $out = New-Object Collections.Generic.List[object]
    foreach ($b in $bad.Values) {
      $hw = @($b.HardwareID)[0]; $short = if ($hw -match '(VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|VID_[0-9A-F]{4}&PID_[0-9A-F]{4})') { $Matches[1] } else { "$hw" }
      $code = [int]$b.ConfigManagerErrorCode; $r = $drv | Where-Object DeviceID -eq $b.DeviceID | Select-Object -First 1
      $kind = $(if ($r.DeviceClass -and $cls["$($r.DeviceClass)".ToUpper()]) { $cls["$($r.DeviceClass)".ToUpper()] } else { 'Other' })
      $out.Add([ordered]@{ name = $(if ($b.Name) { $b.Name } else { 'Unknown device' }); kind = $kind; state = $(if ($code -eq 22) { 'off' } else { 'bad' }); why = $(if ($why[$code]) { $why[$code] } else { "The driver has a problem (code $code)" })
          ids = @(@($b.HardwareID) + @($b.CompatibleID) | Where-Object { $_ }); maker = $b.Manufacturer; version = $r.DriverVersion; date = $(if ($r.DriverDate) { $r.DriverDate.ToString('yyyy-MM-dd') }); catalog = 'https://www.catalog.update.microsoft.com/Search.aspx?q=' + [uri]::EscapeDataString($short) })
    }
    # the built-in Microsoft drivers (hubs, ports, virtual devices) never need anybody's attention, so they stay off the list
    foreach ($r in $drv) {
      $c = $cls["$($r.DeviceClass)".ToUpper()]; if (-not $c -or -not $r.DeviceName -or $bad.ContainsKey($r.DeviceID)) { continue }
      if ($r.DriverProviderName -eq 'Microsoft' -and $c -notin 'Printer', 'Bluetooth', 'Camera') { continue }
      if ($r.DeviceID -like 'SWD\*' -and $c -ne 'Printer') { continue }
      $k = "$($r.DeviceName)|$($r.DriverVersion)"; if ($seen[$k]) { continue }; $seen[$k] = 1
      $out.Add([ordered]@{ name = $r.DeviceName; kind = $c; state = 'ok'; maker = $(if ($r.DriverProviderName) { $r.DriverProviderName } else { $r.Manufacturer }); version = $r.DriverVersion; date = $(if ($r.DriverDate) { $r.DriverDate.ToString('yyyy-MM-dd') }) })
    }
    $cs = Get-CimInstance Win32_ComputerSystem; $sn = (Get-CimInstance Win32_BIOS).SerialNumber
    $url = switch -Regex ($cs.Manufacturer) {
      'Dell' { "https://www.dell.com/support/home/en-us/product-support/servicetag/$sn/drivers"; break }  'HP|Hewlett' { 'https://support.hp.com/us-en/drivers'; break }
      'Lenovo' { "https://pcsupport.lenovo.com/products/$sn/downloads/driver-list"; break }              'ASUS' { 'https://www.asus.com/support/download-center/'; break }
      'Acer' { "https://www.acer.com/us-en/support/drivers-and-manuals?search=$sn"; break }              'MSI|Micro-Star' { 'https://www.msi.com/support/download'; break }
      default { 'https://www.google.com/search?q=' + [uri]::EscapeDataString("$($cs.Manufacturer) $($cs.Model) drivers") } }
    Finish @{ devices = $out.ToArray(); maker = $cs.Manufacturer; page = $url }
  }

  if ($Action -eq 'search') {
    Say 'Asking Windows Update. This can take a few minutes'
    # Windows Update sometimes never answers, so the question is asked on the side, with a time limit
    $ps = [powershell]::Create(); $null = $ps.AddScript("function Search-Drivers {" + ${function:Search-Drivers} + "}" + @'

$ErrorActionPreference = 'Stop'
Search-Drivers | ForEach-Object { [pscustomobject]@{ id = $_.Identity.UpdateID; title = $_.Title; device = $_.DriverModel; kind = $_.DriverClass; hw = $_.DriverHardwareID; maker = $_.DriverProvider; date = $(if ($_.DriverVerDate) { ([datetime]$_.DriverVerDate).ToString('yyyy-MM-dd') }); mb = [math]::Round($_.MaxDownloadSize / 1MB, 1) } }
'@)
    $t = [Diagnostics.Stopwatch]::StartNew(); $h = $ps.BeginInvoke(); $next = 30
    while (-not $h.AsyncWaitHandle.WaitOne(500)) {
      if ($t.Elapsed.TotalSeconds -gt $Limit) { @{ error = "Windows Update hasn't answered in $([math]::Round($Limit / 60)) minutes. Restart the PC and try again, or use the maker's driver page." } | ConvertTo-Json -Compress; [Console]::Out.Flush(); [Environment]::Exit(0) }
      if ($t.Elapsed.TotalSeconds -gt $next) { $next += 30; Say "Still waiting for Windows Update ($([int]$t.Elapsed.TotalMinutes) min)" }
    }
    $list = @($ps.EndInvoke($h))
    Finish @{ updates = $list }
  }

  if ($Action -eq 'install') {
    $want = @($Ids -split ',' | Where-Object { $_ -match '^[0-9a-fA-F-]{36}$' }); if (-not $want.Count) { Finish @{ error = 'Pick at least one driver.' } }
    if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { Finish @{ error = 'Installing drivers needs an administrator.' } }
    Say 'Making a restore point' 0 $want.Count; $point = $false
    try { Checkpoint-Computer -Description 'Before drivers (IT Center)' -RestorePointType DEVICE_DRIVER_INSTALL -WarningVariable w -WarningAction SilentlyContinue; $point = -not $w } catch {}   # off on some PCs, and Windows makes one a day at most
    Say 'Finding the drivers again' 0 $want.Count
    $picked = @(Search-Drivers | Where-Object { $_.Identity.UpdateID -in $want }); $n = 0; $restart = $false; $results = @()
    foreach ($u in $picked) {
      $c = New-Object -ComObject Microsoft.Update.UpdateColl; if (-not $u.EulaAccepted) { $u.AcceptEula() }; $null = $c.Add($u); $ok = $false; $msg = ''
      try {
        Say "Downloading $($u.Title)" $n $picked.Count; $d = $session.CreateUpdateDownloader(); $d.Updates = $c; $null = $d.Download()
        Say "Installing $($u.Title)" $n $picked.Count; $i = $session.CreateUpdateInstaller(); $i.Updates = $c; $r = $i.Install(); $ok = $r.ResultCode -in 2, 3; if ($r.RebootRequired) { $restart = $true }
        if (-not $ok) { $msg = 'Windows gave error 0x{0:X8}' -f $r.GetUpdateResult(0).HResult }
      } catch { $msg = $_.Exception.Message }
      $n++; $results += [ordered]@{ id = $u.Identity.UpdateID; title = $u.Title; ok = $ok; message = $msg }
    }
    Finish @{ results = @($results); restart = $restart; restorePoint = $point }
  }
} catch {
  $x = $_.Exception; while ($x.InnerException) { $x = $x.InnerException }; $m = $x.Message; $code = '{0:X8}' -f $x.HResult
  if ($m -match '8024402C|80072EE|80072EFD|8024401' -or $code -match '^(8024402C|80072EE|80072EFD|8024401)') { $m = 'Windows Update can''t be reached. Check the internet and try again.' }
  Finish @{ error = $m }
}
