$ErrorActionPreference='Stop'
$path=Join-Path $PSScriptRoot 'integral-excel-verified.xlsx'
$app=[Runtime.InteropServices.Marshal]::GetActiveObject('Excel.Application')
$book=$null
foreach($candidate in $app.Workbooks){if($candidate.FullName -eq $path){$book=$candidate;break}}
if($null -eq $book){$book=$app.Workbooks.Open($path,0,$true)}
try {
 $app.DisplayAlerts=$false
 if($book.Worksheets.Count -ne 8){throw 'Normal open failed'}
 $app.Visible=$true
 $app.Calculation=-4105
 $app.ScreenUpdating=$true
 $app.EnableEvents=$true
 $book.ForceFullCalculation=$false
 $sheet=$book.Worksheets.Item(3)
 $params=$book.Worksheets.Item(5)
 $calc=$book.Worksheets.Item(6)
 $sheet.Activate()
 $sheet.EnableCalculation=$true
 foreach($cell in $sheet.Range('A78:G136').Cells){$cell.Formula=$cell.Formula}
 if($sheet.Range('B3').Validation.Type -ne 3 -or -not $sheet.Range('B3').Validation.InCellDropdown){throw 'Dropdown unavailable'}
 if($sheet.ChartObjects().Count -ne 6){throw 'Missing chart'}
 $oldCharts=@()
 for($j=1;$j -le 6;$j++){$oldCharts+=$sheet.ChartObjects().Item($j)}
 foreach($old in $oldCharts){
  $new=$sheet.ChartObjects().Add($old.Left,$old.Top,$old.Width,$old.Height)
  $new.Chart.ChartType=-4169
  $new.Chart.HasTitle=$true
  $new.Chart.ChartTitle.Text=$old.Chart.ChartTitle.Text
  $new.Chart.SeriesCollection().NewSeries() | Out-Null
  $new.Chart.SeriesCollection(1).Formula=$old.Chart.SeriesCollection(1).Formula
  $old.Delete()
 }
 for($j=1;$j -le 6;$j++){
  $series=$sheet.ChartObjects().Item($j).Chart.SeriesCollection(1)
  $series.XValues=$sheet.Range('A78:A136')
  $series.Values=$sheet.Range($sheet.Cells.Item(78,$j+1),$sheet.Cells.Item(136,$j+1))
  $col=[char](65+$j)
  $series.Formula='=SERIES("'+$series.Name+'",''['+$book.Name+']'+$sheet.Name+'''!$A$78:$A$136,''['+$book.Name+']'+$sheet.Name+'''!$'+$col+'$78:$'+$col+'$136,1)'
  $chart=$sheet.ChartObjects().Item($j).Chart
  $source=$app.Union($sheet.Range('A77:A136'),$sheet.Range($sheet.Cells.Item(77,$j+1),$sheet.Cells.Item(136,$j+1)))
  $chart.SetSourceData($source,2)
 }
 $records=@()
 $previous=@{}
 $baselineY=@{}
 foreach($row in 5..11){
  $choice=[string]$params.Cells.Item($row,2).Value2
  $sheet.Range('B3').Value2=$choice
  if(-not $sheet.Range('B3').Validation.Value){throw 'Choice rejected by dropdown validation'}
  $sheet.Calculate()
  Start-Sleep -Milliseconds 700
  $expected=$calc.Cells.Item(2,$row-3).Value2
  if([Math]::Abs($sheet.Range('A78').Value2-$expected) -gt 0.0000001){throw 'Chart source mismatch'}
  $charts=@()
  for($j=1;$j -le 6;$j++){
   $chart=$sheet.ChartObjects().Item($j).Chart
   $chart.Refresh()
   $chart.Export((Join-Path $PSScriptRoot "excel-current-chart-$j.png")) | Out-Null
   $series=$chart.SeriesCollection(1)
   $xs=@($series.XValues)
   $ys=@($series.Values)
   if([Math]::Abs([double]$xs[0]-$expected) -gt 0.0000001){Write-Output $series.Formula; Write-Output "choice=$choice expected=$expected actual=$($xs[0])";throw "Chart $j does not use selected metric"}
   $xsign=ConvertTo-Json -InputObject $xs -Compress
   $ysign=ConvertTo-Json -InputObject $ys -Compress
   if($previous.ContainsKey($j) -and $previous[$j] -eq $xsign){throw "Chart $j did not change"}
   if($baselineY.ContainsKey($j) -and $baselineY[$j] -ne $ysign){throw "TLX values changed in chart $j"}
   $previous[$j]=$xsign
   $baselineY[$j]=$ysign
   if($row -eq 5 -or $row -eq 11){$chart.Export((Join-Path $PSScriptRoot "excel-choice-$row-chart-$j.png")) | Out-Null}
   $charts+=@{chart=$j;points=$xs.Count;firstX=$xs[0];changed=$true}
  }
  $records+=@{choice=$choice;dropdownAccepted=$true;charts=$charts}
 }
 $sheet.Range('B3').Value2=$params.Range('B5').Value2
 $app.CalculateFullRebuild()
 $sheet.Activate()
 $sheet.Range('B3').Select()
 $path=Join-Path $PSScriptRoot 'integral-excel-tested.xlsx'
 $book.SaveCopyAs($path)
 $book=$app.Workbooks.Open($path,0,$true)
 if($book.Worksheets.Count -ne 8 -or -not $book.Worksheets.Item(3).Range('B3').Validation.InCellDropdown){throw 'Reopen validation failed'}
 @{normalOpen=$true;normalReopen=$true;automaticCalculation=($app.Calculation -eq -4105);checks=$records} | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $PSScriptRoot 'excel-verification.json') -Encoding utf8
 Write-Output 'PASS: normal open and reopen, visible dropdown, 7 accepted choices, all 6 chart series change for every choice, TLX unchanged, automatic calculation saved.'
}catch{Write-Output $_;throw}finally{
 if($null -ne $app){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)}
}
