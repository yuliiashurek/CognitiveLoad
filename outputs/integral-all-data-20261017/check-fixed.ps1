$ErrorActionPreference='Stop'
$app=New-Object -ComObject Excel.Application
Start-Sleep -Seconds 2
$book=$null
try {
 $app.Visible=$false
 $app.DisplayAlerts=$false
 $app.AutomationSecurity=3
 $book=$app.Workbooks.Open((Join-Path $PSScriptRoot 'integral-all-successful-fixed.xlsx'),0,$true)
 if($null -eq $book){throw 'Excel did not open workbook normally'}
 $app.CalculateFullRebuild()
 $v=$book.Worksheets.Item(7).Range('D7').Value2
 if([Math]::Abs($v-8.391170871875367) -gt 0.0000001){throw 'Calculation mismatch'}
 $count=0
 foreach($sheet in $book.Worksheets){$count+=$sheet.ChartObjects().Count}
 if($count -ne 15){throw 'Chart count mismatch'}
 $book.Worksheets.Item(2).ChartObjects().Item(1).Chart.Export((Join-Path $PSScriptRoot 'fixed-native-chart.png')) | Out-Null
 Write-Output "NORMAL OPEN succeeded; sheets=$($book.Worksheets.Count); charts=$count; recalculated MAE=$v"
} catch {Write-Output $_;throw}
finally {
 try{if($book){$book.Close($false)}}catch{}
 try{$app.Quit()}catch{}
 [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)
}
