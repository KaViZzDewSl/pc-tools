<#
  PDF - conversions with the Microsoft Office installed on this PC (runs hidden, as the signed-in user).
    PDF  -> Word    : Word opens the PDF ("PDF Reflow") and saves it as .docx
    Word / Excel / PowerPoint -> PDF : the matching Office app exports it
  convert.ps1 -In <file> -Out <file>      exit 0 = done, 1 = failed (message on stdout)
#>
param([Parameter(Mandatory)] [string]$In, [Parameter(Mandatory)] [string]$Out)
$ErrorActionPreference = 'Stop'
$ext = [IO.Path]::GetExtension($In).ToLowerInvariant()
$to  = [IO.Path]::GetExtension($Out).ToLowerInvariant()
function Release($o) { if ($o) { try { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($o) } catch {} } }
try {
  if ($ext -in '.pdf', '.doc', '.docx', '.rtf', '.odt', '.txt') {
    try { $word = New-Object -ComObject Word.Application } catch { throw 'Microsoft Word is not installed on this PC, so this conversion is not available.' }
    $word.Visible = $false; $word.DisplayAlerts = 0
    if ($ext -eq '.pdf') { try { New-Item 'HKCU:\Software\Microsoft\Office\16.0\Word\Options' -Force -ErrorAction Stop | Out-Null } catch {}; Set-ItemProperty 'HKCU:\Software\Microsoft\Office\16.0\Word\Options' 'DisableConvertPdfWarning' 1 -Type DWord -ErrorAction SilentlyContinue }
    try {
      # Open(FileName, ConfirmConversions, ReadOnly, AddToRecentFiles)
      $doc = $word.Documents.Open($In, $false, $true, $false)
      if ($to -eq '.docx') { $doc.SaveAs2([ref]$Out, [ref]16) }                 # wdFormatDocumentDefault
      else { $doc.ExportAsFixedFormat($Out, 17) }                                # wdExportFormatPDF
      $doc.Close([ref]0)
    } finally { $word.Quit(); Release $word }
  }
  elseif ($ext -in '.xls', '.xlsx', '.xlsm', '.csv', '.ods') {
    try { $xl = New-Object -ComObject Excel.Application } catch { throw 'Microsoft Excel is not installed on this PC.' }
    $xl.Visible = $false; $xl.DisplayAlerts = $false
    try { $wb = $xl.Workbooks.Open($In, 0, $true); $wb.ExportAsFixedFormat(0, $Out); $wb.Close($false) } finally { $xl.Quit(); Release $xl }
  }
  elseif ($ext -in '.ppt', '.pptx', '.odp') {
    try { $pp = New-Object -ComObject PowerPoint.Application } catch { throw 'Microsoft PowerPoint is not installed on this PC.' }
    try { $pres = $pp.Presentations.Open($In, -1, 0, 0); $pres.SaveAs($Out, 32); $pres.Close() } finally { $pp.Quit(); Release $pp }   # ppSaveAsPDF
  }
  else { throw "Can't convert $ext files." }
  if (-not (Test-Path $Out)) { throw 'Office did not create the file.' }
  [GC]::Collect(); exit 0
}
catch { [Console]::Out.Write($_.Exception.Message); exit 1 }
