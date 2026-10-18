$ErrorActionPreference='Stop'
$app=New-Object -ComObject Excel.Application
Start-Sleep -Seconds 2
$book=$null
try {
 $app.Visible=$false
 $app.DisplayAlerts=$false
 $app.AutomationSecurity=3
 $testPath=Join-Path $env:TEMP ('selector-'+[guid]::NewGuid().ToString()+'.xlsx')
 Copy-Item (Join-Path $PSScriptRoot 'integral-all-successful-fixed.xlsx') $testPath
 $book=$app.Workbooks.Open($testPath,0,$true)
 if($null -eq $book){throw 'Normal open failed'}
 $sheet=$book.Worksheets.Item(3)
 $params=$book.Worksheets.Item(5)
 $calc=$book.Worksheets.Item(6)
 $book.Names.Add('MetricChoices',"='$($params.Name)'!`$B`$5:`$B`$11") | Out-Null
 $sheet.Range('B3').Validation.Delete()
 $sheet.Range('B3').Validation.Add(3,1,1,'=MetricChoices')
 $sheet.Range('B3').Validation.InCellDropdown=$true
 if($sheet.Range('B3').Validation.Type -ne 3 -or -not $sheet.Range('B3').Validation.InCellDropdown){throw 'Dropdown missing'}
 $original=$sheet.Range('B3').Value2
 foreach($row in @(5,6,7,8,9,10,11)) {
  $sheet.Range('B3').Value2=$params.Cells.Item($row,2).Value2
  $app.CalculateFullRebuild()
  $expected=$calc.Cells.Item(2,$row-3).Value2
  $actual=$sheet.Range('A78').Value2
  if([Math]::Abs($actual-$expected) -gt 0.0000001){throw "Selector mismatch row $row"}
  if($sheet.ChartObjects().Count -ne 6){throw 'Charts missing'}
 }
 $sheet.Range('B3').Value2=$original
 $app.CalculateFullRebuild()
 $book.SaveAs((Join-Path $PSScriptRoot 'integral-all-successful-selectable.xlsx'),51)
 Write-Output 'Normal Excel open passed; dropdown visible; all 7 choices correctly recalculate chart source; 6 charts preserved.'
}finally{
 try{if($book){$book.Close($false)}}catch{}
 try{$app.Quit()}catch{}
 [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)
}

