[CmdletBinding()]
param([switch]$Test,[switch]$Preview,[switch]$CameraCheck)
$ErrorActionPreference='Stop'
if (-not [Environment]::Is64BitProcess) { throw 'Use 64-bit Windows PowerShell.' }
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $fx 'csc.exe'
$refs=@('/r:System.Management.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
foreach($name in 'System.Threading.Tasks','System.Collections','System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime'){
    $refs+="/r:$fx\$name.dll"
}
foreach($name in 'Foundation','Media','Devices','Graphics','Storage','System','UI','ApplicationModel','Security'){
    $refs+="/r:$env:WINDIR\System32\WinMetadata\Windows.$name.winmd"
}
function Build-LightEaseTarget([string[]]$Options){
    & $compiler /nologo /codepage:65001 @refs @Options
    if($LASTEXITCODE -ne 0){ throw "Compilation failed ($LASTEXITCODE)" }
}
function Invoke-LightEaseCheck([string]$Name,[string[]]$Options){
    & ".\build\$Name.exe" @Options
    if($LASTEXITCODE -ne 0){throw "$Name failed or was skipped ($LASTEXITCODE)"}
}
$dest=Join-Path $env:LOCALAPPDATA 'LightEaseDev\10.8'
$job=Join-Path $dest ([Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($job) | Out-Null
Push-Location -LiteralPath $job
try{
    foreach($part in 'src','tests','tools'){
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $part) -Destination $job -Recurse
    }
    New-Item -ItemType Directory -Path build -Force | Out-Null
    Build-LightEaseTarget @('/target:winexe','/win32manifest:src\dpi.manifest','/win32icon:src\sun.ico','/resource:src\sun.ico,sun.ico','/out:build\LightEase.exe','src\app.cs','src\Matrix.cs','src\Dashboard.cs')
    Write-Host 'Compiled LightEase.exe'
    if($Test){
        Build-LightEaseTarget @('/main:Test107','/out:build\MeterTests.exe','src\app.cs','src\Matrix.cs','src\Dashboard.cs','tests\MeterTests.cs')
        Build-LightEaseTarget @('/out:build\ProfileTests.exe','tests\ProfileTests.cs')
        Build-LightEaseTarget @('/out:build\CurveTests.exe','tests\CurveTests.cs')
        Build-LightEaseTarget @('/main:MatrixTests','/out:build\MatrixTests.exe','src\app.cs','src\Matrix.cs','src\Dashboard.cs','tests\MatrixTests.cs')
        Invoke-LightEaseCheck 'MatrixTests'
        Invoke-LightEaseCheck 'MeterTests'
        Invoke-LightEaseCheck 'CurveTests' @('build\LightEase.exe')
        Invoke-LightEaseCheck 'ProfileTests'
        Write-Host 'Offline tests passed.'
    }
    if($Preview){
        Build-LightEaseTarget @('/win32manifest:src\dpi.manifest','/out:build\Preview.exe','tools\Preview.cs')
        Invoke-LightEaseCheck 'Preview'
    }
    if($CameraCheck){
        Write-Host 'Live camera check. This can activate the camera.'
        Build-LightEaseTarget @('/out:build\CameraCheck.exe','tests\CameraCheck.cs')
        Invoke-LightEaseCheck 'CameraCheck'
    }
    Copy-Item -LiteralPath 'build\LightEase.exe' -Destination $dest -Force
    if($Preview){Copy-Item -LiteralPath 'build\preview.png' -Destination $dest -Force}
    Write-Host "Output: $dest\LightEase.exe"
}finally{
    Pop-Location
    $resolved=(Resolve-Path -LiteralPath $job).ProviderPath
    if((Split-Path -LiteralPath $resolved) -eq [IO.Path]::GetFullPath($dest) -and [IO.Path]::GetFileName($resolved) -match '^[0-9a-f]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}



