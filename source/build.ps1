$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$appRoot = Split-Path -Parent $root
$outExe = Join-Path $appRoot "短剧广告弹窗.exe"
$tmpBuild = Join-Path $env:TEMP ("drama_ad_popup_build_" + [Guid]::NewGuid().ToString("N"))

New-Item -ItemType Directory -Force -Path $tmpBuild | Out-Null

try {
    Write-Host "[1/3] Generating icon..."
    & $csc /nologo /utf8output /target:exe /out:"$tmpBuild\GenIcon.exe" `
        /reference:System.Drawing.dll `
        "$root\tools\GenIcon.cs"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & "$tmpBuild\GenIcon.exe" "$tmpBuild\app.ico"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "[2/3] Running unit tests..."
    & $csc /nologo /utf8output /target:exe /out:"$tmpBuild\CropMathTests.exe" `
        /reference:System.Web.Extensions.dll `
        "$root\src\Models.cs" `
        "$root\src\CropMath.cs" `
        "$root\src\MuMuBridge.cs" `
        "$root\tests\CropMathTests.cs"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & "$tmpBuild\CropMathTests.exe"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "[3/3] Building 短剧广告弹窗.exe..."
    & $csc /nologo /utf8output /target:winexe /out:"$outExe" `
        /win32icon:"$tmpBuild\app.ico" `
        /win32manifest:"$root\app.manifest" `
        /reference:"$wpfDir\PresentationCore.dll" `
        /reference:"$wpfDir\PresentationFramework.dll" `
        /reference:"$wpfDir\WindowsBase.dll" `
        /reference:System.Drawing.dll `
        /reference:System.Windows.Forms.dll `
        /reference:System.Xaml.dll `
        /reference:System.Web.Extensions.dll `
        "$root\src\AssemblyInfo.cs" `
        "$root\src\Models.cs" `
        "$root\src\CropMath.cs" `
        "$root\src\MuMuBridge.cs" `
        "$root\src\NativeMethods.cs" `
        "$root\src\VideoOverlayWindow.cs" `
        "$root\src\WindowPickerDialog.cs" `
        "$root\src\PopupSettingsDialog.cs" `
        "$root\src\PopupWindow.cs" `
        "$root\src\App.cs"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "Build succeeded: $outExe"
}
finally {
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $tmpBuild
}
