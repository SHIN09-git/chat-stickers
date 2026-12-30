#requires -Version 7.0
param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'Panel/ChatStickers.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
$out = [IO.Directory]::CreateDirectory((Join-Path $root 'dist')).FullName
$name = "ChatStickers-v$version-win-x64"
$zip = Join-Path $out "$name.zip"
$publish = Join-Path $root 'Panel/bin/release-win-x64'
$env:PYTHONUTF8='1'
python -B (Join-Path $root 'tests/test_pick.py')
if ($LASTEXITCODE) { throw '选图测试失败。' }
& $Dotnet publish $project -c Release -r win-x64 --self-contained -o $publish -warnaserror `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:NuGetAuditMode=all
if ($LASTEXITCODE) { throw '发布构建失败。' }

# Only these specific files belong in the public Windows package.
$files = [ordered]@{}
foreach ($file in 'LICENSE','README.md','INSTALL.md','install.ps1','tests/test_pick.py',
         'skill/chat-stickers/SKILL.md','skill/chat-stickers/scripts/pick.py',
         'skill/chat-stickers/agents/openai.yaml','skill/chat-stickers/assets/synonyms.txt',
         'skill/chat-stickers/assets/sticker.png') {
    $files[$file] = Join-Path $root $file
}
foreach ($file in 'ChatStickers.exe','tag-schema.json','tag-prompt.txt','LICENSE',
         'dotnet-LICENSE.txt','dotnet-NOTICES.txt','WindowsDesktop-LICENSE.txt',
         'SkiaSharp-LICENSE.txt','SkiaSharp-NOTICES.txt') {
    $files["bin/$file"] = Join-Path $publish $file
}
$stream = [IO.File]::Create("$zip.tmp")
try {
    $archive = [IO.Compression.ZipArchive]::new($stream, 'Create')
    try {
        foreach ($item in $files.GetEnumerator()) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $item.Value, "$name/$($item.Key)", [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose() }
} finally { $stream.Dispose() }
[IO.File]::Move("$zip.tmp",$zip,$true)
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $name.zip" | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
Get-Item -LiteralPath $zip
