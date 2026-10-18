$ErrorActionPreference = 'Stop'
$app = New-Object -ComObject Excel.Application
Start-Sleep -Seconds 2
$workbook = $null
try {
    $app.Visible = $false
    $app.DisplayAlerts = $false
    $app.AutomationSecurity = 3
    $workbook = $app.Workbooks.Open((Join-Path $PSScriptRoot 'integral-all-successful-ordered.xlsx'), 0, $true)
    $app.CalculateFullRebuild()
    $result = $workbook.Worksheets.Item('Висновки').Range('D7').Value2
    if ([Math]::Abs($result-8.391170871875367) -gt 0.0000001) { throw 'Calculation mismatch' }
    $charts = $workbook.Worksheets.Item('Залежності').ChartObjects()
    if ($charts.Count -ne 7) { throw 'Missing charts' }
    $charts.Item(1).Chart.Export((Join-Path $PSScriptRoot 'ordered-native-scatter.png')) | Out-Null
    Write-Output 'Final file opened and recalculated in native Excel. Native chart exported for visual verification.'
}
finally {
    if ($workbook) { $workbook.Close($false) }
    $app.Quit()
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)
}

