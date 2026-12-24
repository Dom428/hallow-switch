# Builds HallowSwitch.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.
#   .\build.ps1          the app (+ HallowSwitch.exe.config, both also copied into package\)
#   .\build.ps1 -Tests   also tests\SwitchTests.exe (window filtering on made-up desktops, MRU order, fuzzy search, the Alt+Tab hook's
#                        decisions on injected fake key events, the fallback, bringing to front on recorded actions, thumbnail
#                        maths, hotkeys, pipe / status contents; 1.6: several marked windows moved at once - recorded, never a game; 1.5: the preview, the search highlight and Esc / Backspace, marking several
#                        windows (close - asks first, minimise - recorded, never a game), reordering pins, per-game exceptions; 1.4: same-app cycling, close all of an app (asks first,
#                        WM_CLOSE only - recorded), display maths and recorded moves; 1.3: hidden apps, pins after a restart (exe names only);
#                        1.2: group by app, pins, recently closed (reopening is only
#                        recorded) - no hotkey is registered and no real window is switched, closed or started)
# app.manifest: per-monitor DPI aware v2 (embedded); app.config -> HallowSwitch.exe.config: WPF's per-monitor DPI switch
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowSwitch.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll",
    "$fw\System.Web.Extensions.dll"
$common = @('/nologo', '/optimize+', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest", "/resource:$src\Theme.xaml,HallowSwitch.Theme.xaml", "/resource:$src\hallow.ico,HallowSwitch.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowSwitch.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Copy-Item (Join-Path $src 'app.config') "$out.config" -Force
$pkg = Join-Path $PSScriptRoot 'package'
if (Test-Path $pkg) { Copy-Item $out $pkg -Force; Copy-Item "$out.config" $pkg -Force }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB) + HallowSwitch.exe.config"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\SwitchTests.exe'
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowSwitch.Tests.Run') + $files + (Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName))
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    Copy-Item (Join-Path $src 'app.config') "$t.config" -Force
    "Built $t"
}
