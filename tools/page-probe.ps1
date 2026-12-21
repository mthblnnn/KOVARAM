param(
    [string]$Arguments = '',
    [int]$WaitMs = 3500,
    [string]$Title = ''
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
    Start-Sleep -Milliseconds $WaitMs
    $proc.Refresh()
    if ($proc.HasExited) { throw "processus terminé" }

    # Fenêtre de premier niveau du processus (splash, page principale ou analyse).
    $desktop = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $windows = $desktop.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
    $root = $null
    foreach ($w in $windows) {
        if (-not $w.Current.Name) { continue }
        if ([string]::IsNullOrEmpty($Title) -or $w.Current.Name -like "*$Title*") { $root = $w; break }
    }
    if (-not $root) { throw "fenêtre '$Title' introuvable (trouvées : $($windows.Count))" }

    "fenêtre: $($root.Current.Name)  bounds=$($root.Current.BoundingRectangle)"

    $types = @(
        [System.Windows.Automation.ControlType]::Text,
        [System.Windows.Automation.ControlType]::Button,
        [System.Windows.Automation.ControlType]::MenuItem,
        [System.Windows.Automation.ControlType]::TabItem,
        [System.Windows.Automation.ControlType]::DataGrid
    )
    foreach ($type in $types) {
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $type)
        $elements = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
        foreach ($el in $elements) {
            $name = $el.Current.Name
            if (-not $name) { continue }
            $r = $el.Current.BoundingRectangle
            "{0,-8} [{1,4},{2,4} {3,4}x{4,4}] {5}" -f $type.ProgrammaticName.Replace('ControlType.',''), [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, $name
        }
    }
}
finally {
    if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 500 }
    if (-not $proc.HasExited) { $proc.Kill() }
}
