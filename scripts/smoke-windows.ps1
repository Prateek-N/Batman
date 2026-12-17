[CmdletBinding()]
param([string]$AppPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'out\Batman.exe'))
$ErrorActionPreference = 'Stop'
if (Get-Process -Name Batman -ErrorAction SilentlyContinue) {
    throw 'Close the running Batman instance before the packaged smoke test.'
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
if (-not ('Batman.CalculatorWindow' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\CalculatorWindow.cs')
}
if (-not ('BatmanSmoke.Window' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace BatmanSmoke {
    public static class Window {
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, string text,
            uint flags, uint timeout, out IntPtr result);
        public static void Submit(int hwnd, uint message, string text) {
            IntPtr result;
            if (SendMessageTimeout(new IntPtr(hwnd), message, IntPtr.Zero, text, 2, 3000, out result) == IntPtr.Zero)
                throw new InvalidOperationException("The test control did not respond.");
        }
    }
}
'@
}
$app = Start-Process -FilePath $AppPath -WindowStyle Hidden -PassThru
$calculatorBefore = @(Get-Process -Name CalculatorApp,Calculator -ErrorAction SilentlyContinue | ForEach-Object Id)
function Wait-For([scriptblock]$Probe, [string]$Description) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $result = & $Probe
        if ($result) { return $result }
        Start-Sleep -Milliseconds 100
    } while ($timer.Elapsed.TotalSeconds -lt 12)
    throw "Timed out waiting for $Description"
}
try {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $children = [System.Windows.Automation.TreeScope]::Children
    $desc = [System.Windows.Automation.TreeScope]::Descendants
    $byPid = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
    $null = $app.WaitForInputIdle(5000)
    # The ordinary second launch brings the first window forward.
    $again = Start-Process -FilePath $AppPath -WindowStyle Hidden -PassThru
    if (!$again.WaitForExit(5000)) { throw 'Second launch failed to signal the running instance.' }
    $bar = Wait-For { $root.FindFirst($children, $byPid) } 'the command bar'
    function Control-Named([string]$Name) {
        $match = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
        $bar.FindFirst($desc, $match)
    }
    $entry = Wait-For {
        $bar.FindAll($desc, [System.Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.ClassName -like 'WindowsForms*.EDIT.*' } | Select-Object -First 1
    } 'the typed entry point'
    [BatmanSmoke.Window]::Submit($entry.Current.NativeWindowHandle, 0x000C, 'open calculator')
    [BatmanSmoke.Window]::Submit((Control-Named 'Run').Current.NativeWindowHandle, 0x00F5, $null)
    $null = Wait-For {
        Control-Named 'Calculator is open.'
    } 'a successful launch receipt'
    $null = Wait-For {
        Get-Process -Name CalculatorApp,Calculator -ErrorAction SilentlyContinue |
            Where-Object { [Batman.CalculatorWindow]::Find($_) -ne [IntPtr]::Zero }
    } 'a visible Calculator window'
    $stop = Start-Process -FilePath $AppPath -ArgumentList '--stop' -WindowStyle Hidden -PassThru
    if (!$stop.WaitForExit(5000)) { throw 'Stop-only launch did not return.' }
    $null = Wait-For {
        Control-Named 'Stopped.'
    } 'the stop receipt'
    Write-Host 'PASS packaged command bar, single-instance activation, Calculator window, and external Stop'
}
finally {
    if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
    $app.Dispose()
    Get-Process -Name CalculatorApp,Calculator -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $calculatorBefore } |
        ForEach-Object {
            $window = [Batman.CalculatorWindow]::Find($_)
            if ($window -ne [IntPtr]::Zero) { [BatmanSmoke.Window]::Submit($window.ToInt32(), 0x0010, $null) }
        }
}
