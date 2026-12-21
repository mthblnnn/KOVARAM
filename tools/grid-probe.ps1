param(
    [string]$Arguments = "-demo -tab filedetails",
    [int]$WaitMs = 3000
)

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$exe = 'C:\Users\mathe\Downloads\RAMMap\Kovaram\bin\Debug\net11.0-windows\Kovaram.exe'
$proc = if ([string]::IsNullOrWhiteSpace($Arguments)) {
    Start-Process -FilePath $exe -PassThru
} else {
    Start-Process -FilePath $exe -ArgumentList $Arguments -PassThru
}
try {
    $deadline = (Get-Date).AddMilliseconds($WaitMs + 8000)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 250
        $proc.Refresh()
        if ($proc.HasExited) { throw "processus terminé" }
        if ($proc.MainWindowHandle -ne 0) { break }
    }
    Start-Sleep -Milliseconds $WaitMs

    # Fenêtre d'analyse (la fenêtre principale peut avoir la même apparence).
    $desktop = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $root = $null
    foreach ($w in $desktop.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)) {
        if ($w.Current.Name -like '*analyse*' -or $w.Current.Name -like '*analysis*') { $root = $w; break }
    }
    if (-not $root) { "fenêtre d'analyse introuvable"; return }

    $gridCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::DataGrid)
    $grid = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $gridCondition)
    if (-not $grid) { "aucune grille trouvée"; return }

    # Fils directs uniquement (évite l'énumération massive des cellules virtualisées).
    $pattern = $grid.GetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern)
    "grille lignes=$($pattern.Current.RowCount) colonnes=$($pattern.Current.ColumnCount)"
    for ($r = 0; $r -lt [Math]::Min(3, $pattern.Current.RowCount); $r++) {
        $cells = @()
        for ($c = 0; $c -lt $pattern.Current.ColumnCount; $c++) {
            $cells += $pattern.GetItem($r, $c).Current.Name
        }
        "  ligne $r : " + ($cells -join ' | ')
    }
}
finally {
    if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 500 }
    if (-not $proc.HasExited) { $proc.Kill() }
}
