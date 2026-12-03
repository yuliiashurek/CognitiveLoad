$ErrorActionPreference = 'Stop'
$targetFile = (Resolve-Path (Join-Path $PSScriptRoot 'integral-all-successful.xlsx')).Path
$excelInstance = $null
$book = $null
function Invoke-ExcelAction([scriptblock] $Action) {
    for ($attempt=0; $attempt -lt 15; $attempt++) {
        try { return (& $Action) }
        catch {
            if ($attempt -eq 14) { throw }
            Start-Sleep -Milliseconds 200
        }
    }
}
try {
    $excelInstance = New-Object -ComObject Excel.Application
    $excelInstance.Visible = $false
    $excelInstance.DisplayAlerts = $false
    $excelInstance.AskToUpdateLinks = $false
    $excelInstance.AutomationSecurity = 3
    $book = $excelInstance.Workbooks.Open($targetFile, 0, $false)
    Write-Output 'Opened in_registry workbook.'
    Start-Sleep -Milliseconds 500
    $excelInstance.Calculation = -4135
    $areas = Get-Content (Join-Path $PSScriptRoot 'chart-formulas.json') -Raw | ConvertFrom-Json
    foreach ($area in $areas) {
        $range = $book.Worksheets.Item($area.sheet).Range($area.range)
        $formulaMatrix = New-Object 'object[,]' $area.formulas.Count,$area.formulas[0].Count
        for ($r=0; $r -lt $area.formulas.Count; $r++) {
            for ($c=0; $c -lt $area.formulas[0].Count; $c++) {
                $formulaMatrix[$r,$c]=$area.formulas[$r][$c].Replace(',""', ',NA()')
            }
        }
        Invoke-ExcelAction { $range.Formula = $formulaMatrix }
        Write-Output ('Updated chart data ' + $area.sheet)
    }
    $excelInstance.CalculateFullRebuild()
    $summarySheet = $book.Worksheets.Item('Висновки')
    $mae = $summarySheet.Range('D7').Value2
    if ([Math]::Abs($mae - 8.391170871875367) -gt 0.0000001) { throw "Excel calculation differs from independent result" }
    $subscaleSheet = $book.Worksheets.Item('Підшкали TLX')
    $subscaleSheet.Range('B3').Value2 = 'Погляд, мс'
    $excelInstance.CalculateFullRebuild()
    if ([Math]::Abs($subscaleSheet.Range('A78').Value2 - $book.Worksheets.Item('Розрахунок').Range('I2').Value2) -gt 0.0000001) { throw 'Chart selector failed in Excel' }
    $subscaleSheet.Range('B3').Value2 = 'Час, с'
    $excelInstance.CalculateFullRebuild()
    $chartCount = 0
    foreach ($sheet in $book.Worksheets) {
        $chartCount += $sheet.ChartObjects().Count
        foreach ($object in $sheet.ChartObjects()) {
            Invoke-ExcelAction { $object.Chart.ChartType = -4169 }
            foreach ($series in $object.Chart.SeriesCollection()) {
                Invoke-ExcelAction { $series.Format.Line.Visible = 0; $series.MarkerStyle = 8; $series.MarkerSize = 5 }
            }
        }
    }
    if ($chartCount -ne 16) { throw "Unexpected chart count $chartCount" }
    $excelInstance.Calculation = -4105
    Invoke-ExcelAction { $book.Save() }
    Write-Output "Native Excel verified MAE $mae, chart selector, and $chartCount editable charts."
}
catch { Write-Output ('Primary Excel error ' + $_.ToString()); throw }
finally {
    if ($book) { try { Invoke-ExcelAction { $book.Close($false) } } catch { Write-Output 'Close was rejected.' }; [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($book) }
    if ($excelInstance) { try { Invoke-ExcelAction { $excelInstance.Quit() } } catch { Write-Output 'Quit was rejected.' }; [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($excelInstance) }
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
}
