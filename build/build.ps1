# Builds the five apps into kit\ with the C# compiler that comes with Windows. The first run fetches WebView2 from NuGet.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $kit = "$root\kit"; $src = "$root\src\launcher"; $fix = "$root\src\fix"; $ico = "$kit\brand\default"
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"; $csc = "$fw\csc.exe"; $wpf = "$fw\WPF"; $md = "$env:windir\System32\WinMetadata"
$wv = "$PSScriptRoot\webview2"
if (-not (Test-Path "$wv\lib\net462")) {
  [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
  Invoke-WebRequest 'https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2/1.0.2792.45' -OutFile "$PSScriptRoot\wv.zip" -UseBasicParsing
  Expand-Archive "$PSScriptRoot\wv.zip" $wv -Force; Remove-Item "$PSScriptRoot\wv.zip"
}
Copy-Item "$wv\lib\net462\Microsoft.Web.WebView2.Core.dll", "$wv\lib\net462\Microsoft.Web.WebView2.WinForms.dll", "$wv\runtimes\win-x64\native\WebView2Loader.dll" $kit -Force

$base = @('/nologo', '/optimize+', '/platform:x64', '/target:winexe', "/lib:$fw", '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
          "/r:$kit\Microsoft.Web.WebView2.Core.dll", "/r:$kit\Microsoft.Web.WebView2.WinForms.dll")
$rt = @("/r:$fw\System.Runtime.dll", "/r:$fw\System.Runtime.WindowsRuntime.dll")
function Build-App($name, $icon, $manifest, $refs, $files) {
  & $csc @base @refs "/win32icon:$ico\$icon.ico" "/win32manifest:$src\$manifest.manifest" "/out:$kit\$name.exe" @files
  if ($LASTEXITCODE) { throw "$name failed to compile" }
  "built $name"
}
$app = @("$src\AppHost.cs", "$src\Perf.cs")
Build-App 'Recorder' 'rec' 'user' @('/r:Microsoft.VisualBasic.dll') ($app + "$src\Recorder.cs")
Build-App 'PDF' 'pdf' 'user' ($rt + ('Foundation', 'Media', 'Graphics', 'Storage', 'Globalization' | ForEach-Object { "/r:$md\Windows.$_.winmd" })) ($app + "$src\PdfApp.cs")
Build-App 'Passwords' 'pw' 'user' ($rt + @("/r:$md\Windows.Foundation.winmd", "/r:$md\Windows.Security.winmd", "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll", '/r:System.Security.dll', "/r:$wpf\UIAutomationClient.dll", "/r:$wpf\UIAutomationTypes.dll", "/r:$wpf\WindowsBase.dll")) ($app + "$src\PwCore.cs" + "$src\Passwords.cs")
Build-App 'Fix' 'fix' 'admin' @('/nowarn:0649', '/r:System.ServiceProcess.dll') ($app + ('Devices', 'Catalog', 'Printers', 'Engine', 'Fix' | ForEach-Object { "$fix\$_.cs" }))
Build-App 'Assist' 'assist' 'user' @('/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:System.Security.dll') @("$src\LinkCore.cs", "$src\AiCore.cs", "$src\Assist.cs", "$src\Perf.cs")
