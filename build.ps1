[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Requires 64-bit Windows and .NET Framework 4.8 with csc.exe.'
}
Push-Location -LiteralPath $PSScriptRoot
try {
    if (-not (Test-Path -LiteralPath 'bin')) {
        New-Item -ItemType Directory -Path 'bin' | Out-Null
    }
    $options = @(
        '/nologo', '/optimize+', '/platform:x64', '/codepage:65001',
        '/r:System.Web.Extensions.dll', '/r:System.Xaml.dll',
        "/r:$framework\WPF\WindowsBase.dll",
        "/r:$framework\WPF\PresentationCore.dll",
        "/r:$framework\WPF\PresentationFramework.dll",
        '/resource:src\Main.xaml,Main.xaml',
        'src\Main.cs', 'src\Project.cs', 'src\Codec.cs', 'src\Export.cs'
    )
    & $compiler /target:winexe /main:Wallpaper.App /win32icon:src\art.ico /out:bin\Wallpaper2iPad.exe @options
    if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
    Write-Output 'Built bin\Wallpaper2iPad.exe'
    if ($Test) {
        & $compiler /target:exe /main:Tests /out:bin\Tests.exe @options tests\Tests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & .\bin\Tests.exe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
} finally {
    Pop-Location
}
