<#
  Assist - local one-click tools. Runs as the signed-in user (no admin needed).
  Usage: tools.ps1 -Action <name> [-ArgB64 <base64 of UTF-8 json>] [-Arg '<json>']   -> prints one JSON object
#>
param([Parameter(Mandatory)] [string]$Action, [string]$Arg = '{}', [string]$ArgB64 = '', [string]$StateDir = '')
$ErrorActionPreference = 'Stop'
$state = $(if ($StateDir) { $StateDir } else { Join-Path $env:LOCALAPPDATA 'Assist' }); New-Item -ItemType Directory -Force $state | Out-Null
function Out-Json($o) { [Console]::Out.Write(($o | ConvertTo-Json -Depth 6 -Compress)) }
function MB($bytes) { [math]::Round($bytes / 1MB) }
function Get-FolderBytes($p) { if (Test-Path $p) { (Get-ChildItem $p -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum } else { 0 } }
function Get-RecycleBytes {   # this user's Recycle Bin on every fixed drive (the Shell API overflows on big files)
  $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value; $sum = 0
  foreach ($d in Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3') { $sum += Get-FolderBytes "$($d.DeviceID)\`$Recycle.Bin\$sid" }
  $sum
}

$categories = [ordered]@{
  'Documents'  = 'pdf', 'doc', 'docx', 'xls', 'xlsx', 'csv', 'ppt', 'pptx', 'txt', 'rtf', 'odt', 'ods', 'md'
  'Images'     = 'jpg', 'jpeg', 'png', 'gif', 'webp', 'bmp', 'heic', 'svg', 'tif', 'tiff', 'ico'
  'Videos'     = 'mp4', 'mov', 'avi', 'mkv', 'wmv', 'webm', 'm4v'
  'Music'      = 'mp3', 'wav', 'm4a', 'aac', 'flac', 'ogg'
  'Archives'   = 'zip', 'rar', '7z', 'tar', 'gz', 'iso'
  'Installers' = 'exe', 'msi', 'msix', 'appx'
}
# a JSON file holding a list; PowerShell 5.1 hands back a JSON array as ONE object, so assign first, then unroll
function Read-JsonList($file) {
  if (-not (Test-Path -LiteralPath $file)) { return }
  $raw = Get-Content -LiteralPath $file -Raw
  if (-not $raw -or -not $raw.Trim()) { return }
  $parsed = $raw | ConvertFrom-Json
  $out = New-Object System.Collections.ArrayList
  $stack = New-Object System.Collections.Stack; $stack.Push($parsed)
  while ($stack.Count) {   # also repairs files damaged by the old bug: nested arrays and {"value":[...],"Count":n}
    $x = $stack.Pop()
    if ($null -eq $x) { continue }
    if ($x -is [array]) { for ($i = $x.Count - 1; $i -ge 0; $i--) { $stack.Push($x[$i]) }; continue }
    $names = @($x.PSObject.Properties | ForEach-Object { $_.Name })
    if ($names.Count -eq 2 -and $names -contains 'value' -and $names -contains 'Count') { $stack.Push(@($x.value)); continue }
    [void]$out.Add($x)
  }
  $out.ToArray()
}
function Save-JsonList($file, $list) { ConvertTo-Json -InputObject @($list) -Depth 4 | Set-Content -LiteralPath $file -Encoding UTF8 }
# files a browser or download manager is still writing
$partial = '.crdownload', '.part', '.partial', '.tmp', '.download', '.opdownload'
function Get-Category($ext) { $e = $ext.TrimStart('.').ToLower(); foreach ($k in $categories.Keys) { if ($categories[$k] -contains $e) { return $k } }; 'Other files' }

try {
if ($ArgB64) { $Arg = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($ArgB64)) }
$a = $Arg | ConvertFrom-Json
switch ($Action) {

  'health' {
    $os = Get-CimInstance Win32_OperatingSystem
    $disks = @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object { @{ drive = $_.DeviceID; freeGB = [math]::Round($_.FreeSpace / 1GB, 1); totalGB = [math]::Round($_.Size / 1GB, 1) } })
    $totalGB = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1); $freeGB = [math]::Round($os.FreePhysicalMemory / 1MB, 1)
    $top = @(Get-Process | Where-Object { $_.SessionId -eq (Get-Process -Id $PID).SessionId -and $_.WorkingSet64 -gt 50MB } | Sort-Object WorkingSet64 -Descending | Select-Object -First 8 |
      ForEach-Object { @{ name = $(if ($_.MainWindowTitle) { "$($_.ProcessName) - $($_.MainWindowTitle)" } else { $_.ProcessName }); mb = MB $_.WorkingSet64; id = $_.Id; window = [bool]$_.MainWindowHandle.ToInt64() } })
    $startup = @(Get-CimInstance Win32_StartupCommand -ErrorAction SilentlyContinue).Count
    $reboot = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')
    $bat = Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1
    Out-Json @{ disks = $disks; ram = @{ totalGB = $totalGB; usedGB = [math]::Round($totalGB - $freeGB, 1); pct = [int](100 * ($totalGB - $freeGB) / $totalGB) }
      uptimeDays = [math]::Round(((Get-Date) - $os.LastBootUpTime).TotalDays, 1); topApps = $top; startupApps = $startup; rebootPending = $reboot
      battery = $(if ($bat) { [int]$bat.EstimatedChargeRemaining } else { $null }); tempMB = MB (Get-FolderBytes $env:TEMP) }
  }

  'cleanScan' { Out-Json @{ tempMB = MB (Get-FolderBytes $env:TEMP); recycleMB = MB (Get-RecycleBytes) } }

  'clean' {
    $before = (Get-FolderBytes $env:TEMP) + (Get-RecycleBytes)
    Get-ChildItem $env:TEMP -Force -ErrorAction SilentlyContinue | ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
    if ($a.recycle) { Clear-RecycleBin -Force -ErrorAction SilentlyContinue }
    $after = (Get-FolderBytes $env:TEMP) + (Get-RecycleBytes)
    Out-Json @{ freedMB = MB ([math]::Max(0, $before - $after)) }
  }

  'sortScan' {
    $dl = (New-Object -ComObject Shell.Application).Namespace('shell:Downloads').Self.Path
    $files = @(Get-ChildItem -LiteralPath $dl -File -ErrorAction SilentlyContinue | Where-Object { $partial -notcontains $_.Extension.ToLower() })
    $groups = $files | Group-Object { Get-Category $_.Extension } | ForEach-Object { @{ folder = $_.Name; count = $_.Count } }
    Out-Json @{ path = $dl; total = $files.Count; groups = @($groups) }
  }

  'sort' {
    $dl = (New-Object -ComObject Shell.Application).Namespace('shell:Downloads').Self.Path
    $moves = @()
    foreach ($f in Get-ChildItem -LiteralPath $dl -File -ErrorAction SilentlyContinue) {
      if ($partial -contains $f.Extension.ToLower()) { continue }   # still downloading
      $dest = Join-Path $dl (Get-Category $f.Extension); New-Item -ItemType Directory -Force -Path $dest | Out-Null
      $target = Join-Path $dest $f.Name; $n = 1
      while (Test-Path -LiteralPath $target) { $target = Join-Path $dest ("{0} ({1}){2}" -f $f.BaseName, $n++, $f.Extension) }
      try { Move-Item -LiteralPath $f.FullName -Destination $target -ErrorAction Stop; $moves += [pscustomobject]@{ from = $f.FullName; to = $target } } catch {}
    }
    Save-JsonList (Join-Path $state 'last-sort.json') $moves
    Out-Json @{ moved = $moves.Count; path = $dl }
  }

  'sortUndo' {
    $f = Join-Path $state 'last-sort.json'; $n = 0
    if (Test-Path -LiteralPath $f) {
      foreach ($m in (Read-JsonList $f)) {
        if (-not $m.to -or -not $m.from) { continue }
        if ((Test-Path -LiteralPath $m.to) -and -not (Test-Path -LiteralPath $m.from)) { try { Move-Item -LiteralPath $m.to -Destination $m.from -ErrorAction Stop; $n++ } catch {} }
      }
      Remove-Item -LiteralPath $f
    }
    Out-Json @{ restored = $n }
  }

  'closeApp' {
    $p = Get-Process -Id ([int]$a.id) -ErrorAction Stop
    $ok = $p.CloseMainWindow(); Start-Sleep -Milliseconds 1500
    Out-Json @{ closed = ($ok -and $p.HasExited); name = $p.ProcessName; asked = $ok }
  }

  'askIT' {   # hands a short message to the Link service on this PC, which sends it to IT with a fresh check
    $text = ([string]$a.text).Trim(); if ($text.Length -gt 500) { $text = $text.Substring(0, 500) }
    if (-not $text) { Out-Json @{ error = 'Type what is wrong first.' }; break }
    $pipe = New-Object IO.Pipes.NamedPipeClientStream '.', 'PCToolsLink', 'InOut', 'None', 'Identification'
    try {
      try { $pipe.Connect(2500) } catch { Out-Json @{ error = "This PC isn't connected to IT yet. Call or message IT instead." }; break }
      $b = [Text.Encoding]::UTF8.GetBytes($text); $pipe.Write($b, 0, $b.Length); $r = New-Object byte[] 64; $n = $pipe.Read($r, 0, 64); $said = [Text.Encoding]::UTF8.GetString($r, 0, $n)
    } finally { $pipe.Dispose() }
    if ($said -eq 'ok') { Out-Json @{ ok = $true } } elseif ($said -eq 'wait') { Out-Json @{ error = 'You just sent one. Wait a few seconds and send again.' } } else { Out-Json @{ error = "It wasn't sent. Try again." } }
  }

  'updates' {
    # asked on the side: a stuck Windows Update never answers
    $ask = [powershell]::Create().AddScript('foreach ($u in (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0").Updates) { [pscustomobject]@{ title = $u.Title; driver = ($u.Type -eq 2) } }')
    $wait = $ask.BeginInvoke()
    if (-not $wait.AsyncWaitHandle.WaitOne(1000 * $(if ($a.limit) { [int]$a.limit } else { 240 }))) { [Console]::Out.WriteLine('{"error":"Windows Update isn''t answering. Restart the PC and try again."}'); [Console]::Out.Flush(); [Environment]::Exit(0) }
    $list = @($ask.EndInvoke($wait))
    Out-Json @{ count = $list.Count; updates = $list }
  }

  'remindAdd' {
    $id = 'r' + [DateTime]::Now.ToString('yyyyMMddHHmmss')
    $when = [DateTime]::Parse([string]$a.at)
    $file = Join-Path $state 'reminders.json'
    $list = @(Read-JsonList $file)
    $list += [pscustomobject]@{ id = $id; text = [string]$a.text; at = $when.ToString('s') }
    Save-JsonList $file $list
    if ($env:PT_ASSIST_NO_TASKS -eq '1') { Out-Json @{ id = $id; at = $when.ToString('s') }; break }   # tests: no scheduled task
    $exe = Join-Path (Split-Path $PSScriptRoot) 'PTWelcome.exe'
    if (-not (Test-Path $exe)) { $exe = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'PTWelcome.exe' }
    $act = New-ScheduledTaskAction -Execute $exe -Argument "--remind $id"
    $trg = New-ScheduledTaskTrigger -Once -At $when
    $prn = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive
    Register-ScheduledTask -TaskName "Assist reminder $id" -Action $act -Trigger $trg -Principal $prn -Settings (New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries) | Out-Null
    Out-Json @{ id = $id; at = $when.ToString('s') }
  }

  'remindList' {
    $file = Join-Path $state 'reminders.json'; $list = @(Read-JsonList $file)
    $now = Get-Date; $keep = @($list | Where-Object { $_.at -and [DateTime]::Parse([string]$_.at) -gt $now.AddHours(-12) })
    $damaged = (Test-Path -LiteralPath $file) -and ((Get-Content -LiteralPath $file -Raw) -match '"value"\s*:')
    if ($keep.Count -ne $list.Count -or $damaged) { Save-JsonList $file $keep }
    Out-Json @{ reminders = @($keep | Sort-Object at) }
  }

  'remindDelete' {
    $file = Join-Path $state 'reminders.json'; $list = @(Read-JsonList $file)
    Save-JsonList $file @($list | Where-Object { $_.id -ne $a.id })
    if ($env:PT_ASSIST_NO_TASKS -ne '1') { Unregister-ScheduledTask -TaskName "Assist reminder $($a.id)" -Confirm:$false -ErrorAction SilentlyContinue }
    Out-Json @{ ok = $true }
  }

  'drivers' {   # devices without drivers + download links (Drivers in report mode)
    $drv = Join-Path (Split-Path $PSScriptRoot) 'agent\drivers.ps1'
    [Console]::Out.Write((& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $drv -ReportOnly | Out-String).Trim())
  }

  # what is wrong with this PC, and the fixes staff may run (the ones for IT answer needAdmin)
  { $_ -in 'doctor', 'doctorFix' } {
    $doc = Join-Path (Split-Path $PSScriptRoot) 'agent\doctor.ps1'
    $o = if ($Action -eq 'doctor') { & $doc -Action scan -Areas "$($a.areas)" } else { & $doc -Action fix -Id "$($a.id)" -Arg "$($a.arg)" }
    [Console]::Out.Write(($o | Out-String).Trim())
  }

  default { Out-Json @{ error = "Unknown action $Action" } }
}
} catch { Out-Json @{ error = $_.Exception.Message } }
