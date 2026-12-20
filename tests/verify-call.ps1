$ErrorActionPreference="Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
function Find-Control($id){
$w.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
}
function Invoke-Control($element){$element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()}
Set-Location (Split-Path $PSScriptRoot -Parent)
$p=$null
$build=Resolve-Path './src/Aldebaran.Desktop/bin/Release/net10.0-windows10.0.19041.0/win-x64'
$dir=Join-Path (Split-Path $build -Parent) ("replay-"+[guid]::NewGuid())
Copy-Item -LiteralPath $build -Destination $dir -Recurse
$script=Join-Path $dir 'voice.py'
if((Get-FileHash $script).Hash -ne (Get-FileHash 'src/Aldebaran.Desktop/voice.py').Hash){throw 'Cópia de build divergente'}
try{
Copy-Item 'tests/replay_ui.py' $script
$p=Start-Process -FilePath (Join-Path $dir 'Aldebaran.Desktop.exe') -ArgumentList '--voz' -PassThru
Start-Sleep -Seconds 3
$p.Refresh()
$w=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$last='';$mute=0;$sawFirst=$false;$sawFinal=$false
for($i=0;$i -lt 90;$i++){
$state=($('Heard','CallState','LiveResult','Status','Result') | ForEach-Object {(Find-Control $_).Current.Name}) -join ' | '
if($state -match '52\+90 = 142'){$sawFirst=$true}
if($state -match '142\*2 = 284'){$sawFinal=$true}
if($mute -eq 0 -and $state -match 'Microfone ativo'){Invoke-Control (Find-Control 'Mute');$mute=1}
elseif($mute -eq 1 -and $state -match 'Microfone pausado' -and (Find-Control 'Mute').Current.IsEnabled){Invoke-Control (Find-Control 'Mute');$mute=2}
if($state -ne $last){$state;$last=$state}
if(!(Find-Control 'Stop').Current.IsEnabled){break}
Start-Sleep -Milliseconds 420
}
if(!$sawFirst -or !$sawFinal -or $mute -ne 2 -or (Find-Control 'Stop').Current.IsEnabled){throw "Ensaio incompleto"}
Write-Output "OK pausa, retomada, duas contas e encerramento"
}finally{
if($p -and !$p.HasExited){$p.CloseMainWindow()}
if($p){[void]$p.WaitForExit(4000)}
if((Split-Path $dir -Parent) -eq (Split-Path $build -Parent) -and (Split-Path $dir -Leaf) -match '^replay-[0-9a-f-]{36}$'){Remove-Item -LiteralPath $dir -Recurse -Force}
}
