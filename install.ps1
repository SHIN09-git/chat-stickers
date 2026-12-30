#requires -Version 7.0
# Close the existing tray app before updating.
$ErrorActionPreference = 'Stop'
$homePath = $env:CODEX_HOME
if (-not $homePath) { $homePath = [Environment]::GetEnvironmentVariable('CODEX_HOME','User') }
if (-not $homePath) { $homePath = Join-Path $HOME '.codex' }
$destination = Join-Path $homePath 'skills/chat-stickers'
$exe = Join-Path $destination 'panel/ChatStickers.exe'
$project = Join-Path $PSScriptRoot 'skill/chat-stickers'
if (Get-Process -Name ChatStickers -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq [IO.Path]::GetFullPath($exe) }) {
    throw '请先从托盘菜单退出表情库。'
}
$panel=Join-Path $destination 'panel'
$knownInstall = (Test-Path -LiteralPath (Join-Path $panel 'ChatStickers.runtimeconfig.json')) -or
    ((Test-Path -LiteralPath $exe -PathType Leaf) -and
     (Test-Path -LiteralPath (Join-Path $panel 'tag-schema.json') -PathType Leaf) -and
     (Test-Path -LiteralPath (Join-Path $destination 'SKILL.md') -PathType Leaf))
if ((Test-Path -LiteralPath $destination) -and -not $knownInstall) {
    throw '目录中已有其他文件，请先检查安装位置。'
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:PYTHONUTF8='1'
$publish = Join-Path $PSScriptRoot 'bin'
if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'Panel/ChatStickers.csproj') -PathType Leaf) {
    $dotnet = (Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    $localSDK = Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet-10-x64/dotnet.exe'
    $sdkMajor = if ($dotnet) { [int]((& $dotnet --version) -split '\.')[0] }
    if ($sdkMajor -ge 10 -and $dotnet -ne $localSDK -and
        ((& $dotnet --list-runtimes) -match '^Microsoft\.WindowsDesktop\.App 10\.0\.')) {
        $publish = Join-Path $PSScriptRoot 'Panel/bin/install-net10'
        $options = @('--no-self-contained')
    } elseif (Test-Path -LiteralPath $localSDK -PathType Leaf) {
        # A per-user SDK may be invisible to an app opened from the desktop.
        $dotnet = $localSDK
        $publish = Join-Path $PSScriptRoot 'Panel/bin/install-net10-local'
        $options = @('--self-contained', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
    } else {
        throw '需要 Windows x64 版 .NET 10 SDK 和桌面运行时。安装方法见 INSTALL.md。'
    }
    & $dotnet publish (Join-Path $PSScriptRoot 'Panel/ChatStickers.csproj') -c Release @options -o $publish -v q
    if ($LASTEXITCODE) { throw '编译失败。' }
} elseif (!(Test-Path -LiteralPath (Join-Path $publish 'ChatStickers.exe') -PathType Leaf)) {
    throw '缺少程序文件，请完整解压 Windows 安装包。'
}
python -B (Join-Path $PSScriptRoot 'tests/test_pick.py')
if ($LASTEXITCODE) { throw '选图测试失败。' }
[void][IO.Directory]::CreateDirectory($panel)
Get-ChildItem -LiteralPath $publish -File | Where-Object Extension -ne ".pdb" | Copy-Item -Destination $panel -Force
foreach ($relative in 'SKILL.md','agents/openai.yaml','scripts/pick.py','assets/synonyms.txt','assets/sticker.png') {
    $target=Join-Path $destination $relative
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    Copy-Item -LiteralPath (Join-Path $project $relative) -Destination $target -Force
}
$shortcutPath=Join-Path ([Environment]::GetFolderPath("DesktopDirectory")) '表情库.lnk'
$shell=New-Object -ComObject WScript.Shell
$shortcut=$shell.CreateShortcut($shortcutPath)
if (!$shortcut.TargetPath -or $shortcut.TargetPath -eq [IO.Path]::GetFullPath($exe)){
    $shortcut.TargetPath=[IO.Path]::GetFullPath($exe)
    $shortcut.WorkingDirectory=[IO.Path]::GetFullPath($panel)
    $shortcut.IconLocation=$shortcut.TargetPath+',0'
    $shortcut.Description='表情库'
    $shortcut.Save()
}
$process=Start-Process -FilePath $exe -ArgumentList '--tray' -WindowStyle Hidden -PassThru
$session=Join-Path $env:LOCALAPPDATA 'ChatStickers/session.txt'
for($i=0; $i -lt 60;$i++){
    Start-Sleep -Milliseconds 150
    if(Test-Path -LiteralPath $session) {
        $state = Get-Content -LiteralPath $session -Encoding UTF8
        if($state[0] -eq $process.Id -and $state[1]){
            "表情库已启动。$($state[1])  PID $($process.Id)"
            return
        }
    }
}
throw '未确认程序启动，请查看本机 ChatStickers 目录的运行记录。'
