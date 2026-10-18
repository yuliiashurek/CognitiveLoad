$ErrorActionPreference='Stop'
$app=[Runtime.InteropServices.Marshal]::GetActiveObject('Excel.Application')
$path=Join-Path $PSScriptRoot 'integral-excel-dynamic.xlsx'
$book=$app.Workbooks.Open($path,0,$true)
if($book.Worksheets.Count -ne 8){throw 'Normal open failed'}
$app.Calculation=-4105
$s=$book.Worksheets.Item(3);$p=$book.Worksheets.Item(5);$c=$book.Worksheets.Item(6)
$s.Activate()
if($s.Range('B3').Validation.Type -ne 3 -or -not $s.Range('B3').Validation.InCellDropdown){throw 'Dropdown missing'}
$last=@{};$results=@()
foreach($row in 5..11){
 $s.Range('B3').Value2=$p.Cells.Item($row,2).Value2
 $app.Calculate()
 Start-Sleep -Milliseconds 700
 for($j=1;$j -le 6;$j++){
  $ch=$s.ChartObjects().Item($j).Chart
  $ch.Refresh()
  $x=@($ch.SeriesCollection(1).XValues)
  $expected=$c.Cells.Item(2,$row-3).Value2
  if([Math]::Abs([double]$x[0]-$expected)>0.0000001){throw "Mismatch choice=$row chart=$j expected=$expected actual=$($x[0])"}
  $sig=ConvertTo-Json -InputObject $x -Compress
  if($last.ContainsKey($j) -and $last[$j] -eq $sig){throw 'Chart unchanged'}
  $last[$j]=$sig
  $results+=@{choice=$row;chart=$j;firstX=$x[0];points=$x.Count}
 }
 Write-Output "Choice $row passed all 6 charts"
}
$s.Range('B3').Value2=$p.Range('B5').Value2
$app.Calculate()
$s.Range('B3').Select()
$out=Join-Path $PSScriptRoot 'integral-excel-tested.xlsx'
$book.SaveCopyAs($out)
$r=$app.Workbooks.Open($out,0,$true)
if($r.Worksheets.Count -ne 8){throw 'Normal reopen failed'}
$results | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $PSScriptRoot 'excel-verification.json') -Encoding UTF8
Write-Output 'PASS normal open, dropdown, 42 chart changes, normal reopen'
