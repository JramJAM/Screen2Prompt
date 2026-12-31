#requires -Version 7.4
param(
    [ValidatePattern('^(dev|\d{8}|v?\d+\.\d+\.\d+)$')][string]$Label = 'dev',
    [switch]$StageOnly
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $root
try {
    $name = 'Screen to Bot Check'
    $stage = Join-Path $root "build/stage-$([guid]::NewGuid())"
    $bundle = Join-Path $stage $name
    $publish = Join-Path $root 'build/publish'
    $packages = Join-Path $root $(if ($StageOnly) { 'build/validated' } else { 'dist/packages' })
    $windows = if ($StageOnly) { $packages } else { Join-Path $root 'dist/windows' }
    $zip = Join-Path $packages "$name-Windows-$Label.zip"
    $out = Join-Path $windows $name
    $null = New-Item -ItemType Directory -Force -Path "$bundle/app","$bundle/docs/screenshots",$packages
    dotnet publish src/ScreenToBotCheck.csproj -c Release --no-restore -o $publish -warnaserror
    $assets = Get-Content src/obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable
    $runtime = $assets.project.frameworks.Values.downloadDependencies |
        Where-Object name -eq Microsoft.NETCore.App.Runtime.win-x64
    $version = ($runtime.version -split '[\[\], ]' | Where-Object { $_ })[0]
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Could not identify bundled .NET version.' }
    $nuget = $assets.project.restore.packagesPath
    $core = Join-Path $nuget "microsoft.netcore.app.runtime.win-x64/$version"
    $desktop = Join-Path $nuget "microsoft.windowsdesktop.app.runtime.win-x64/$version"

    # Explicit manifest. No settings, profile, diagnostic files or unreviewed images.
    $files = [ordered]@{
        "$name.exe" = "$publish/ScreenToBotCheck.exe"
        'LICENSE' = 'LICENSE'
        'README.md' = 'README.md'
        'docs/screenshots/setup.png' = 'docs/screenshots/setup.png'
        'docs/screenshots/linux-setup.png' = 'docs/screenshots/linux-setup.png'
        'docs/screenshots/wayland-setup.png' = 'docs/screenshots/wayland-setup.png'
        'app/WebView2-LICENSE.txt' = "$publish/app/WebView2-LICENSE.txt"
        'app/WebView2-NOTICE.txt' = "$publish/app/WebView2-NOTICE.txt"
        'app/dotnet-LICENSE.txt' = "$core/LICENSE.TXT"
        'app/dotnet-THIRD-PARTY-NOTICES.txt' = "$core/THIRD-PARTY-NOTICES.TXT"
        'app/WindowsDesktop-LICENSE.txt' = "$desktop/LICENSE"
    }
    foreach ($entry in $files.GetEnumerator()) {
        Copy-Item -LiteralPath $entry.Value -Destination (Join-Path $bundle $entry.Key)
    }
    $archive = Join-Path $stage 'bundle.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle, $archive, 'Fastest', $true)
    $temp = [IO.Directory]::CreateTempSubdirectory('ScreenToBotCheck-check-')
    try {
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $temp.FullName)
        $test = Join-Path $temp.FullName $name
        $actual = Get-ChildItem $test -Recurse -File | ForEach-Object {
            [IO.Path]::GetRelativePath($test, $_.FullName).Replace('\','/')
        }
        if (Compare-Object $files.Keys $actual -CaseSensitive) { throw 'Unexpected portable layout.' }
        foreach ($key in $files.Keys) {
            if ((Get-FileHash -LiteralPath "$test/$key").Hash -ne (Get-FileHash -LiteralPath $files[$key]).Hash) {
                throw "Package mismatch for $key"
            }
        }
        Push-Location $temp.FullName
        try {
            $process = Start-Process -FilePath "$test/$name.exe" -ArgumentList '--smoke' -PassThru -WindowStyle Hidden
            if (!$process.WaitForExit(60000) -or $process.ExitCode -ne 0) { throw 'Isolated app or license check failed.' }
        } finally { Pop-Location }
    } finally {
        if ($temp.Parent.FullName -eq (Get-Item ([IO.Path]::GetTempPath())).FullName.TrimEnd('\') -and
            $temp.Name.StartsWith('ScreenToBotCheck-check-')) { $temp.Delete($true) }
    }
    foreach ($key in $files.Keys) {
        $target = Join-Path $out $key
        $null = New-Item -ItemType Directory -Force -Path (Split-Path $target)
        Copy-Item -LiteralPath "$bundle/$key" -Destination $target -Force
    }
    Copy-Item -LiteralPath $archive -Destination $zip -Force
    if ($stage.StartsWith((Join-Path $root 'build/stage-'))) { [IO.Directory]::Delete($stage, $true) }
    Get-FileHash -LiteralPath $zip -Algorithm SHA256
} finally {
    Pop-Location
}
