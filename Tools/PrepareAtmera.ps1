param([Parameter(Mandatory)][string]$OutputFile)
$ErrorActionPreference = 'Stop'
$OutputDirectory = Split-Path -Parent $OutputFile
$version = '0.1.4'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$cache = Join-Path $root ".packages/ATMERA/$version"
$archiveName = "atmera-sdk-$version-win-x64.zip"
$archive = Join-Path $cache $archiveName
$expanded = Join-Path $cache 'expanded'
if (-not (Test-Path -LiteralPath (Join-Path $expanded 'bin/ATMERA.D3D11.dll'))) {
    New-Item -ItemType Directory -Force -Path $cache | Out-Null
    gh release download "v$version" --repo FUREQ-DEVELOP/RenderingLibrary --dir $cache --pattern "$archiveName*" --clobber
    if ($LASTEXITCODE -ne 0) { throw 'ATMERA base SDK download failed.' }
    $expected = (Get-Content -LiteralPath "$archive.sha256" -Raw).Trim()
    $sha = [Security.Cryptography.SHA256]::Create()
    $inputStream = [IO.File]::OpenRead($archive)
    try { $archiveHash = [BitConverter]::ToString($sha.ComputeHash($inputStream)).Replace('-', '') }
    finally { $inputStream.Dispose(); $sha.Dispose() }
    if ($expected -notmatch '^[0-9a-fA-F]{64}$' -or $archiveHash -cne $expected.ToUpperInvariant()) {
        throw 'ATMERA base SDK checksum mismatch.'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $entries = @($zip.Entries | Where-Object { $_.Name })
        $sum = 0L
        foreach ($entry in $entries) {
            if ($entry.FullName -match '(^/|\\|:|(^|/)\.\.(/|$))') { throw 'Unsafe ATMERA archive path.' }
            $sum += $entry.Length
            if ($sum -gt 256MB) { throw 'ATMERA archive exceeds size limit.' }
        }
        $manifestEntry = $zip.GetEntry('manifest.json')
        if (-not $manifestEntry -or $manifestEntry.Length -gt 64KB) { throw 'ATMERA manifest is missing.' }
        $reader = [IO.StreamReader]::new($manifestEntry.Open())
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($manifest.component -cne 'Base' -or $manifest.version -cne $version -or
            $manifest.platform -cne 'win-x64' -or -not $zip.GetEntry('LICENSE')) {
            throw 'ATMERA package identity is invalid.'
        }
        $listed = @{}
        foreach ($file in $manifest.files) {
            if ($listed.ContainsKey($file.path) -or $file.path -eq 'manifest.json') { throw 'Duplicate manifest entry.' }
            $listed[$file.path] = $true
            $entry = $zip.GetEntry($file.path)
            if (-not $entry) { throw "Missing ATMERA file: $($file.path)" }
            $stream = $entry.Open()
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $digest = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
            finally { $stream.Dispose(); $sha.Dispose() }
            if ($digest -cne $file.sha256.ToUpperInvariant()) { throw "ATMERA file checksum mismatch: $($file.path)" }
        }
        if ($listed.Count -ne $entries.Count - 1) { throw 'Unlisted ATMERA archive file.' }
    } finally { $zip.Dispose() }
    Expand-Archive -LiteralPath $archive -DestinationPath $expanded -Force
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
Copy-Item -LiteralPath (Join-Path $expanded 'bin/ATMERA.D3D11.dll') -Destination $OutputDirectory -Force
Copy-Item -LiteralPath (Join-Path $expanded 'bin/ATMERA.D3D12.dll') -Destination $OutputDirectory -Force
$licenses = Join-Path $OutputDirectory 'Licenses'
New-Item -ItemType Directory -Force -Path $licenses | Out-Null
Copy-Item -LiteralPath (Join-Path $expanded 'LICENSE') -Destination (Join-Path $licenses 'ATMERA-LICENSE') -Force
