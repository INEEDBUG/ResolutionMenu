param([switch]$Test)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path 'bin' | Out-Null
    $options=@('/nologo','/utf8output','/warnaserror+','/codepage:65001','/platform:anycpu','/optimize+','/win32manifest:app.manifest','/win32icon:Screen.ico',
        '/resource:Settings.xaml,Settings.xaml','/resource:Screen.ico,Screen.ico','/resource:LICENSE,LICENSE','/r:System.Xaml.dll',
        "/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",
        'Program.cs','Settings.cs','MenuStore.cs','ClassicMenu.cs','Display.cs','ExplorerRestart.cs','InstalledCopy.cs')
    & "$fx\csc.exe" /target:winexe /out:bin\ResolutionMenu.exe @options
    if($LASTEXITCODE -ne 0){throw 'Application build failed'}
    if($Test){
        & "$fx\csc.exe" /target:exe /out:bin\Tests.exe /main:ResolutionMenu.Tests @options Tests.cs UiTests.cs ShellTest.cs ClassicTests.cs RestartTests.cs
        if($LASTEXITCODE -ne 0){throw 'Test build failed'}
        & '.\bin\Tests.exe'
        if($LASTEXITCODE -ne 0){throw 'Tests failed'}
    }
} finally {Pop-Location}