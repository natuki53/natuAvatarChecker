$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$manifest = git show HEAD:package.json | ConvertFrom-Json
if ($manifest.name -cne 'com.natuki.natuavatarchecker' -or
    $manifest.version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$' -or
    $manifest.license -ne 'MIT') { throw 'Invalid package metadata' }

$roots = @('package.json', 'README.md', 'CHANGELOG.md', 'CONTRIBUTING.md', 'LICENSE.md',
           'THIRD_PARTY_NOTICES.md', 'Editor', 'Tests', 'docs')
$paths = $roots + @($roots | ForEach-Object { "$_.meta" })
$files = git ls-tree -r --name-only HEAD -- $paths
if ('docs/index.md' -cnotin $files) { throw 'Missing usage guide' }
$changelog = git show HEAD:CHANGELOG.md
if ("## $($manifest.version)" -cnotin $changelog) { throw 'Missing changelog entry for package version' }
foreach ($root in $roots) {
    if ("$root.meta" -cnotin $files) { throw "Missing metadata for $root" }
}
$guids = @{}
foreach ($file in $files) {
    if ($file.EndsWith('.meta')) {
        $asset = $file.Substring(0, $file.Length - 5)
        if ($asset -cnotin $files -and !($files -clike "$asset/*")) { throw "Orphan $file" }
        $line = git show "HEAD:$file" | Select-String '^guid: ([0-9a-f]{32})$'
        if (!$line -or $guids.ContainsKey($line.Line)) { throw "Missing or duplicate GUID in $file" }
        $guids[$line.Line] = $file
    } else {
        $previewClip = $file -cmatch '^Editor/Lab/Motions/Studio_[a-z0-9_]+\.anim$'
        if (!$previewClip -and $file -cne 'docs/index.md' -and $file -cnotin $roots -and $file -cnotmatch '^(Editor|Tests)/[a-zA-Z0-9_./-]+\.(cs|asmdef)$') {
            throw "Unexpected package file $file"
        }
        if ("$file.meta" -cnotin $files) { throw "Missing metadata for $file" }
        if ($file.EndsWith('.asmdef')) { git show "HEAD:$file" | ConvertFrom-Json | Out-Null }
    }
}
$zip = "$($manifest.name)-$($manifest.version).zip"
git archive --format=zip --output=$zip HEAD -- $paths
if ($LASTEXITCODE) { throw 'git archive failed' }
Get-FileHash $zip -Algorithm SHA256
