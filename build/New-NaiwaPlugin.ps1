[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '1.0.1'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'contrib/Naiwa'
$pins = Get-Content -LiteralPath (Join-Path $source 'assets-manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($pins.version -ne '2.5.1' -or @($pins.files).Count -ne 18) {
    throw 'Unexpected Naiwa asset manifest.'
}

$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if ([IO.Path]::GetExtension($output) -ne '.gdplugin') { throw 'Output must use the .gdplugin extension.' }
$directory = Split-Path -Parent $output
[void][IO.Directory]::CreateDirectory($directory)
if ([IO.File]::Exists($output)) { throw "Output already exists: $output" }
$temporary = Join-Path $directory ('.naiwa-plugin-' + [Guid]::NewGuid().ToString('N') + '.tmp')

try {
    $file = [IO.File]::Open($temporary, [IO.FileMode]::CreateNew)
    try {
        $zip = [IO.Compression.ZipArchive]::new($file, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            $manifest = @{
                formatVersion = 1
                id = 'glassdesk.naiwa-recycle-bin'
                name = -join (0x5976, 0x5a03, 0x56de, 0x6536, 0x7ad9, 0xff08, 0x684c, 0x5ba0, 0xff09 | ForEach-Object { [char]$_ })
                version = $Version
                type = 'naiwa-recycle-bin'
            } | ConvertTo-Json -Compress
            $entry = $zip.CreateEntry('manifest.json').Open()
            try {
                $bytes = [Text.Encoding]::UTF8.GetBytes($manifest)
                $entry.Write($bytes, 0, $bytes.Length)
            }
            finally { $entry.Dispose() }

            foreach ($asset in $pins.files) {
                if ([IO.Path]::GetFileName($asset.name) -cne $asset.name -or $asset.name -notmatch '\.(nwp|mp3|wav)$') {
                    throw 'Unsafe Naiwa asset name.'
                }
                $entryName = 'assets-v2.5.1/' + $asset.name
                $assetPath = Join-Path $source $entryName
                if ((Get-Item -LiteralPath $assetPath).Length -ne $asset.length -or
                    (Get-FileHash -LiteralPath $assetPath -Algorithm SHA256).Hash -ne $asset.sha256) {
                    throw "Missing or modified pinned Naiwa asset: $($asset.name)"
                }
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $zip, $assetPath, $entryName, [IO.Compression.CompressionLevel]::NoCompression)
            }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $source 'LICENSE'), 'LICENSE.txt')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $source 'NOTICE.txt'), 'NOTICE.txt')
        }
        finally { $zip.Dispose() }
        $file.Flush($true)
    }
    finally { $file.Dispose() }
    [IO.File]::Move($temporary, $output)
}
finally {
    [IO.File]::Delete($temporary)
}
Get-Item -LiteralPath $output
