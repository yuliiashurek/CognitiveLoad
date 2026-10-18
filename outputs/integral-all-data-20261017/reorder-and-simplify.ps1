$ErrorActionPreference = 'Stop'
$inputPath = Join-Path $PSScriptRoot 'integral-all-successful.xlsx'
$outputPath = Join-Path $PSScriptRoot 'integral-all-successful-ordered.xlsx'
$workingPath=Join-Path $PSScriptRoot ('edit-'+[guid]::NewGuid().ToString()+'.xlsx')
Copy-Item -LiteralPath $inputPath -Destination $workingPath
$app = New-Object -ComObject Excel.Application
Start-Sleep -Seconds 2
$book = $null
try {
    $app.Visible = $false
    $app.DisplayAlerts = $false
    $app.AutomationSecurity = 3
    $book = $app.Workbooks.Open($workingPath,0,$true)
    Start-Sleep -Seconds 3
    $raw = $book.Worksheets.Item('Усі проходження')
    $calc = $book.Worksheets.Item('Розрахунок')
    $par = $book.Worksheets.Item('Параметри')
    $plots = $book.Worksheets.Item('Залежності')
    $sub = $book.Worksheets.Item('Підшкали TLX')
    $summary = $book.Worksheets.Item('Висновки')
    $cor = $book.Worksheets.Item('Кореляції')
    $data = Get-Content (Join-Path $PSScriptRoot 'analysis.json') -Encoding UTF8 -Raw | ConvertFrom-Json
    $provenance = $book.Worksheets.Add()
    $provenance.Name = 'Походження'
    $headers=@('Код проходження','ID виконання','Походження','Група джерела')
    for($i=0;$i -lt 4;$i++){$provenance.Cells.Item(1,$i+1).Value2=$headers[$i]}
    $matrix = New-Object 'object[,]' $data.rows.Count,4
    for ($i=0;$i -lt $data.rows.Count;$i++) {
        $matrix[$i,0]=[string]$data.rows[$i].AnonymousCode
        $matrix[$i,1]=[string]$data.rows[$i].SessionTaskExecutionId
        $matrix[$i,2]=[string]$data.rows[$i].DataOrigin
        $matrix[$i,3]=[string]$data.rows[$i].SourceGroup
    }
    $provenance.Range('A2:D60').Value2=$matrix
    $provenance.Range('A63').Value2='16 спостережень та 43 змодельовані записи. Походження не змінює вимірів чи розрахованих ваг.'
    $provenance.Range('A65').Value2='Відомі похідні записи перевірялися разом із джерелом. Така перевірка не замінює незалежних проходжень нових людей.'
    $provenance.Range('A67').Value2='Неуспіх дорівнював нулю в усій вибірці. Його стовпці та нульовий доданок вилучено без зміни прогнозів.'
    for ($r=2;$r -le 60;$r++) {
        $calc.Range("Y$r").Formula = '=IF(COUNT(R'+$r+':W'+$r+')=6,MAX(0,MIN(100,''Параметри''!$F$15+R'+$r+'*''Параметри''!F5+S'+$r+'*''Параметри''!F6+T'+$r+'*''Параметри''!F7+U'+$r+'*''Параметри''!F8+V'+$r+'*''Параметри''!F9+W'+$r+'*''Параметри''!F10)),"")'
        $calc.Range("AS$r").Formula = '=IF(COUNT(AK'+$r+':AP'+$r+',AR'+$r+')=7,MAX(0,MIN(100,''Параметри''!$J$15+AK'+$r+'*''Параметри''!J5+AL'+$r+'*''Параметри''!J6+AM'+$r+'*''Параметри''!J7+AN'+$r+'*''Параметри''!J8+AO'+$r+'*''Параметри''!J9+AP'+$r+'*''Параметри''!J10+AR'+$r+'*''Параметри''!J12)),"")'
    }
    for ($r=78;$r -le 136;$r++) {
        $cell=$sub.Range("A$r")
        $cell.Formula=$cell.Formula.Replace('>=7','>=6')
    }
    $plots.ChartObjects().Item(7).Delete()
    $plots.Range('G95:G154').Delete(-4159) | Out-Null
    foreach ($col in @(43,35,24,17,8)) { $calc.Columns.Item($col).Delete() | Out-Null }
    $par.Rows.Item(11).Delete() | Out-Null
    $cor.Range('H16:H24').Delete(-4159) | Out-Null
    $cor.Rows.Item(23).Delete() | Out-Null
    $cor.Rows.Item(11).Delete() | Out-Null
    $keep = @('AnonymousCode','InterfaceCondition','StartedAt','FinishedAt','ParticipantAge','TaskCompletionTime','WeightedErrorRate','InteractionOverhead','InactivityRatio','RelativeMousePathLength','RevisitRate','QuadrantGazeDwellDuration','RawNasaTlxScore','NasaMentalDemand','NasaPhysicalDemand','NasaTemporalDemand','NasaPerformance','NasaEffort','NasaFrustration')
    $removed = @()
    for ($col=$raw.UsedRange.Columns.Count;$col -ge 1;$col--) {
        $name=[string]$raw.Cells.Item(1,$col).Value2
        if ($keep -notcontains $name) { $removed += $name; $raw.Columns.Item($col).Delete() | Out-Null }
    }
    $raw.Range('A63:S65').ClearContents()
    $raw.Range('A63').Value2='Час початку та завершення подано в UTC. Тривалість завдання та погляду збережено у мілісекундах.'
    $summary.Range('A17:J20').ClearContents()
    $summary.Range('B21').Value2='Залежності містять сім змінних метрик. На аркуші Підшкали TLX виберіть показник у B3.'
    $summary.Range('B23').Value2='Сталі та невикористані технічні колонки вилучено. Формули та результати збережено.'
    $raw.Name='Дані'
    $par.Name='Масштаби та ваги'
    $order=@('Дані','Залежності','Підшкали TLX','Кореляції','Масштаби та ваги','Розрахунок','Висновки','Походження')
    for ($i=$order.Count-1;$i -ge 0;$i--) { $book.Worksheets.Item($order[$i]).Move($book.Worksheets.Item(1)) }
    foreach ($sheet in $book.Worksheets) {
        $sheet.UsedRange.UnMerge()
        foreach ($table in $sheet.ListObjects) {
            $table.TableStyle=''
            $table.ShowTableStyleRowStripes=$false
            $table.ShowTableStyleColumnStripes=$false
        }
        $sheet.UsedRange.FormatConditions.Delete()
        $sheet.UsedRange.ClearFormats()
        $sheet.UsedRange.Style = $book.Styles.Item(1).Name
        $sheet.Tab.ColorIndex=-4142
        $sheet.Activate()
        $app.ActiveWindow.DisplayGridlines=$true
        $app.ActiveWindow.Zoom=100
    }
    foreach ($name in @('Дані','Розрахунок','Походження')) { $book.Worksheets.Item($name).Rows.Item(1).Font.Bold=$true }
    $plots.Range('A95:H95').Font.Bold=$true
    $sub.Range('A77:G77').Font.Bold=$true
    $cor.Range('A4:J4').Font.Bold=$true
    $cor.Range('A15:H15').Font.Bold=$true
    $par.Range('A4:J4').Font.Bold=$true
    $par.Range('A23:D23').Font.Bold=$true
    $summary.Range('A6:F6').Font.Bold=$true
    $raw.Range('C2:D60').NumberFormat='dd.mm.yyyy hh:mm'
    $raw.Range('A1:S60').Columns.AutoFit() | Out-Null
    $provenance.Range('A1:D60').Columns.AutoFit() | Out-Null
    $par.Range('A1:J17').Columns.AutoFit() | Out-Null
    $calc.Rows.Item(1).AutoFit() | Out-Null
    $book.Worksheets.Item('Дані').Activate()
    $app.CalculateFullRebuild()
    $predictionCol=0
    for($i=1;$i -le $calc.UsedRange.Columns.Count;$i++){if($calc.Cells.Item(1,$i).Value2 -eq 'I7 навчальний'){$predictionCol=$i}}
    $predictionById=@{}
    foreach($v in $data.results.seven.predictions){$predictionById[$v.id]=$v.fitted}
    for($i=0;$i -lt $data.rows.Count;$i++){
        $id=[string]$data.rows[$i].SessionTaskExecutionId
        if($predictionById.ContainsKey($id) -and [Math]::Abs($calc.Cells.Item($i+2,$predictionCol).Value2-$predictionById[$id]) -gt 0.0000001){throw 'Prediction changed after removing constant columns'}
    }
    if([Math]::Abs($summary.Range('D7').Value2-8.391170871875367) -gt 0.0000001){throw 'Validation result changed'}
    $chartCount=0
    foreach($sheet in $book.Worksheets){$chartCount+=$sheet.ChartObjects().Count}
    if($chartCount -ne 15){throw "Chart count $chartCount"}
    $book.SaveAs($outputPath,51)
    $plots.ChartObjects().Item(1).Chart.Export((Join-Path $PSScriptRoot 'ordered-native-chart.png')) | Out-Null
    Write-Output "Saved edited workbook, removed $($removed.Count) source columns, retained $($keep.Count), preserved 15 charts."
}
catch { Write-Output $_.ScriptStackTrace; Write-Output $_; throw }
finally {
    try {if($book){$book.Close($false)}} catch {}
    try {$app.Quit()} catch {}
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)
}




