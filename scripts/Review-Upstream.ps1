param([string]$Output = 'upstream-review.md')
$ErrorActionPreference = 'Stop'
$headers = @{ 'User-Agent' = 'WinXotic-upstream-review'; Accept = 'application/vnd.github+json' }
if ($env:GH_TOKEN) { $headers.Authorization = "Bearer $env:GH_TOKEN" }
$inventory = Get-Content (Join-Path (Split-Path -Parent $PSScriptRoot) 'upstream-components.json') -Raw | ConvertFrom-Json
$lines = @('# WinXotic upstream review', '', 'Source changes and release availability require review before integration.', '')
foreach ($item in $inventory) {
    $lines += "## $($item.name)"
    $lines += ''
    $lines += $item.policy
    if (!$item.repository) {
        $lines += "Official distribution: <$($item.releaseUrl)>"
        $lines += ''
        continue
    }
    if ($item.repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') { throw 'Invalid GitHub repository in inventory.' }
    $api = "https://api.github.com/repos/$($item.repository)"
    try {
        $project = Invoke-RestMethod $api -Headers $headers -TimeoutSec 15
        if ($project.full_name -ine $item.repository) { throw 'Repository identity changed. Review the inventory before using the new origin.' }
        $lines += "Repository: <$($project.html_url)>"
        $lines += "Declared license: $($project.license.spdx_id)"
        if ($item.license -and $project.license.spdx_id -ne $item.license) { $lines += 'License metadata differs from the inventory. Review LICENSE before merging.' }
        if ($item.reviewedCommit) {
            $head = Invoke-RestMethod "$api/commits/$([uri]::EscapeDataString($project.default_branch))" -Headers $headers -TimeoutSec 15
            $lines += "Reviewed commit: $($item.reviewedCommit)"
            $lines += "Current source head: $($head.sha)"
            if ($head.sha -ne $item.reviewedCommit) {
                $lines += "Compare: <$($project.html_url)/compare/$($item.reviewedCommit)...$($head.sha)>"
            }
        }
        try {
            $latest = Invoke-RestMethod "$api/releases/latest" -Headers $headers -TimeoutSec 15
            $lines += "Latest stable: $($latest.tag_name) <$($latest.html_url)>"
        } catch {
            if ($_.Exception.Response.StatusCode -ne 404) { throw }
            $lines += 'No stable GitHub release.'
        }
    } catch {
        $lines += "Review unavailable: $($_.Exception.Message)"
    }
    $lines += ''
}
$lines | Set-Content -LiteralPath $Output
