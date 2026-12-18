param(
    [string]$Version = "1.0.0",
    [string]$Runtime = "win-x64",
    [switch]$SkipFrontendBuild,
    [switch]$SkipZip
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$WebDir = Join-Path $RepoRoot "src\TabularStudio.Web"
$DesktopProj = Join-Path $RepoRoot "src\TabularStudio.Desktop\TabularStudio.Desktop.csproj"
$UpdaterProj = Join-Path $RepoRoot "src\TabularStudio.Updater\TabularStudio.Updater.csproj"
$DistRoot = Join-Path $RepoRoot "dist"
$AppDir = Join-Path $DistRoot "TabularStudio-$Runtime"
$ZipPath = Join-Path $DistRoot "TabularStudio-v$Version-$Runtime-portable.zip"

Write-Host "=== [1/4] Building Frontend (React + Vite) ===" -ForegroundColor Cyan
if (-not $SkipFrontendBuild) {
    Push-Location $WebDir
    try {
        npm run build
        if ($LASTEXITCODE -ne 0) { throw "Frontend build failed with exit code $LASTEXITCODE" }
    } finally {
        Pop-Location
    }
}

Write-Host "=== [2/4] Publishing Self-Contained Desktop Application ($Runtime) ===" -ForegroundColor Cyan
if (Test-Path $AppDir) {
    Remove-Item -Path $AppDir -Recurse -Force
}
New-Item -ItemType Directory -Path $AppDir -Force | Out-Null

$NumericVersion = ($Version -split '-')[0]
dotnet publish $DesktopProj `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -p:Version=$Version `
    -p:FileVersion="$NumericVersion.0" `
    -p:AssemblyVersion="$NumericVersion.0" `
    -p:PublishSingleFile=false `
    -o $AppDir

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Write-Host "=== [2.5/4] Building Standalone Portable Updater (TabularStudio.Updater.exe) ===" -ForegroundColor Cyan
dotnet build $UpdaterProj -c Release -p:Version=$Version -p:FileVersion="$NumericVersion.0" -p:AssemblyVersion="$NumericVersion.0" --nologo
if ($LASTEXITCODE -ne 0) { throw "TabularStudio.Updater build failed with exit code $LASTEXITCODE" }
$updaterOutDir = Join-Path $RepoRoot "src\TabularStudio.Updater\bin\Release\net48"
Copy-Item -Path (Join-Path $updaterOutDir "TabularStudio.Updater.exe") -Destination $AppDir -Force
$updaterCfg = Join-Path $updaterOutDir "TabularStudio.Updater.exe.config"
if (Test-Path $updaterCfg) {
    Copy-Item -Path $updaterCfg -Destination $AppDir -Force
}

# Clean up unnecessary debug symbols, XML IntelliSense docs, and redundant server apphost exe
Get-ChildItem -Path $AppDir -Filter "*.pdb" -File | Remove-Item -Force -ErrorAction SilentlyContinue
Get-ChildItem -Path $AppDir -Filter "Microsoft.Web.WebView2.*.xml" -File | Remove-Item -Force -ErrorAction SilentlyContinue
foreach ($extra in @("TabularStudio.Server.exe", "TabularStudio.Server.runtimeconfig.json", "TabularStudio.Server.deps.json")) {
    $ep = Join-Path $AppDir $extra
    if (Test-Path $ep) { Remove-Item -Path $ep -Force }
}

# Verify critical files exist in output
$exePath = Join-Path $AppDir "TabularStudio.exe"
$updaterExePath = Join-Path $AppDir "TabularStudio.Updater.exe"
$indexHtml = Join-Path $AppDir "wwwroot\index.html"
if (-not (Test-Path $exePath)) { throw "Missing executable: $exePath" }
if (-not (Test-Path $updaterExePath)) { throw "Missing updater executable: $updaterExePath" }
if (-not (Test-Path $indexHtml)) { throw "Missing frontend bundle: $indexHtml" }

Write-Host "=== [3/4] Generating Power BI External Tool Manifest & Quick-Start Guide ===" -ForegroundColor Cyan
$iconPngPath = Join-Path $AppDir "Assets\icon-64.png"
$iconDataUri = ""
if (Test-Path $iconPngPath) {
    $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($iconPngPath))
    $iconDataUri = "image/png;base64,$b64"
}

$pbiToolObj = [ordered]@{
    version     = $Version
    name        = "TabularStudio"
    description = "TabularStudio Semantic Model IDE (SSAS / Power BI / Fabric) with DAX Editor, VTable Pivot, Diagram, BPA & MCP"
    path        = "%INSTALL_DIR%\TabularStudio.exe"
    arguments   = "`"%server%`" `"%database%`""
    iconData    = $iconDataUri
}
$pbiToolJson = $pbiToolObj | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText((Join-Path $AppDir "TabularStudio.pbitool.json"), $pbiToolJson, [System.Text.UTF8Encoding]::new($false))

$registerScript = @'
# Registers TabularStudio as a Power BI Desktop External Tool (run as Administrator if writing to Program Files\Common Files)
$ErrorActionPreference = "Stop"
$appDir = $PSScriptRoot
$exePath = Join-Path $appDir "TabularStudio.exe"
if (-not (Test-Path $exePath)) { throw "TabularStudio.exe not found in $appDir" }

$targetDir = Join-Path $env:CommonProgramFiles "Microsoft Shared\Power BI Desktop\External Tools"
if (-not (Test-Path $targetDir)) {
    New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
}

$templatePath = Join-Path $appDir "TabularStudio.pbitool.json"
$json = Get-Content -Path $templatePath -Raw -Encoding UTF8
$escapedDir = $appDir.Replace("\", "\\")
$finalJson = $json.Replace("%INSTALL_DIR%", $escapedDir)
$outFile = Join-Path $targetDir "TabularStudio.pbitool.json"
[System.IO.File]::WriteAllText($outFile, $finalJson, [System.Text.UTF8Encoding]::new($false))
Write-Host "Registered Power BI Desktop External Tool at: $outFile" -ForegroundColor Green
Write-Host "Restart Power BI Desktop to see TabularStudio in the External Tools ribbon." -ForegroundColor Cyan
'@
[System.IO.File]::WriteAllText((Join-Path $AppDir "Register-PowerBI-ExternalTool.ps1"), $registerScript, [System.Text.UTF8Encoding]::new($false))

$readmeText = @"
TabularStudio v$Version ($Runtime) — Semantic Model IDE
======================================================

【快速启动 / Quick Start】
1. 双击运行 TabularStudio.exe 即可直接打开桌面版语义模型 IDE（内置独立 .NET 10 运行时，无需预装 .NET）。
   Double-click TabularStudio.exe to launch the native Windows WebView2 IDE (self-contained .NET 10 runtime included).

2. 命令行打开模型或连接服务器 / CLI & External Tool Usage:
   - 打开本地 .bim / TMDL 文件夹 / .pbip：
     TabularStudio.exe "D:\models\MyModel\model.bim"
   - 直接连接本地 SSAS / Power BI Desktop 实例：
     TabularStudio.exe "localhost" "TabularStudio_E2E_Retail"

3. 集成到 Power BI Desktop「外部工具」功能区 / Power BI External Tool:
   - 以管理员身份右键运行 Register-PowerBI-ExternalTool.ps1 即可注册到 Power BI Desktop 外部工具栏。

4. AI 与 MCP 服务 / AI & MCP Server:
   - 启动后内置本地 HTTP 服务（默认 http://127.0.0.1:5280，端口占用时自动顺延），
     MCP 协议端点位于 /mcp，可在右侧「MCP 与治理」面板查看 55 个工具目录与接入指南。

5. 运行环境要求 / Prerequisites:
   - Windows 10 / 11 (x64) + Microsoft Edge WebView2 Runtime（Windows 10/11 默认已内置；若缺失会自动提示在默认浏览器中打开）。
"@
[System.IO.File]::WriteAllText((Join-Path $AppDir "README.txt"), $readmeText, [System.Text.UTF8Encoding]::new($false))

if (-not $SkipZip) {
    Write-Host "=== [4/4] Creating Portable ZIP Archive & SHA256 Checksums ===" -ForegroundColor Cyan
    if (Test-Path $ZipPath) { Remove-Item -Path $ZipPath -Force }
    Compress-Archive -Path "$AppDir\*" -DestinationPath $ZipPath -CompressionLevel Optimal

    $zipHash = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $zipName = Split-Path -Leaf $ZipPath
    $shaLine = "$zipHash  $zipName"
    $shaFile = "$ZipPath.sha256"
    $sumsFile = Join-Path $DistRoot "SHA256SUMS.txt"
    [System.IO.File]::WriteAllText($shaFile, "$shaLine`n", [System.Text.UTF8Encoding]::new($false))
    [System.IO.File]::WriteAllText($sumsFile, "$shaLine`n", [System.Text.UTF8Encoding]::new($false))
}

$exeSizeMB = [Math]::Round((Get-Item $exePath).Length / 1MB, 2)
$dirSizeMB = [Math]::Round(((Get-ChildItem $AppDir -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB, 1)
Write-Host ""
Write-Host "Packaging completed successfully!" -ForegroundColor Green
Write-Host "  App Folder : $AppDir ($dirSizeMB MB)"
Write-Host "  Executable : $exePath ($exeSizeMB MB)"
if (Test-Path $ZipPath) {
    $zipSizeMB = [Math]::Round((Get-Item $ZipPath).Length / 1MB, 1)
    Write-Host "  PortableZip: $ZipPath ($zipSizeMB MB)"
    Write-Host "  SHA256     : $zipHash"
}
