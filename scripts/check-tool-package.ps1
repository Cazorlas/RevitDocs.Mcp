param(
    [string]$ExpectedVersion
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$projectDir = Join-Path $repositoryRoot 'src\Paper.RevitDocs.Mcp'
$projectPath = Join-Path $projectDir 'Paper.RevitDocs.Mcp.csproj'
$serverJsonPath = Join-Path $projectDir '.mcp\server.json'
$readmePath = Join-Path $projectDir 'README.md'
$licensePath = Join-Path $repositoryRoot 'LICENSE'
$testProject = Join-Path $repositoryRoot 'tests\Paper.RevitDocs.Mcp.Tests\Paper.RevitDocs.Mcp.Tests.csproj'

if (-not (Test-Path -LiteralPath $projectPath)) { throw "Missing project file: $projectPath" }
if (-not (Test-Path -LiteralPath $serverJsonPath)) { throw "Missing MCP manifest: $serverJsonPath" }
if (-not (Test-Path -LiteralPath $readmePath)) { throw "Missing package README: $readmePath" }

# 1. Validate metadata agreement across csproj, .mcp/server.json, README.md, and -ExpectedVersion
[xml]$projectXml = Get-Content -LiteralPath $projectPath -Raw
$versionNodes = @($projectXml.SelectNodes('/Project/PropertyGroup/Version'))
$packageIdNodes = @($projectXml.SelectNodes('/Project/PropertyGroup/PackageId'))
$packAsToolNodes = @($projectXml.SelectNodes('/Project/PropertyGroup/PackAsTool'))
$packageTypeNodes = @($projectXml.SelectNodes('/Project/PropertyGroup/PackageType'))

if ($versionNodes.Count -ne 1 -or [string]::IsNullOrWhiteSpace($versionNodes[0].InnerText)) {
    throw "Project file must declare a single non-empty <Version>: $projectPath"
}
if ($packageIdNodes.Count -ne 1 -or [string]::IsNullOrWhiteSpace($packageIdNodes[0].InnerText)) {
    throw "Project file must declare a single non-empty <PackageId>: $projectPath"
}
if ($packAsToolNodes.Count -ne 1 -or ($packAsToolNodes[0].InnerText.Trim() -ne 'true')) {
    throw "Project file must set <PackAsTool>true</PackAsTool>: $projectPath"
}
if ($packageTypeNodes.Count -ne 1 -or ($packageTypeNodes[0].InnerText.Trim() -cne 'McpServer')) {
    throw "Project file must set <PackageType>McpServer</PackageType>: $projectPath"
}

$csprojVersion = $versionNodes[0].InnerText.Trim()
$csprojPackageId = $packageIdNodes[0].InnerText.Trim()

$serverJson = Get-Content -LiteralPath $serverJsonPath -Raw | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($serverJson.name)) {
    throw "server.json is missing 'name'."
}
if ([string]::IsNullOrWhiteSpace($serverJson.description)) {
    throw "server.json is missing 'description'."
}
if ($serverJson.description.Length -gt 100) {
    throw "server.json description is $($serverJson.description.Length) characters (maximum is 100)."
}
if ([string]::IsNullOrWhiteSpace($serverJson.version)) {
    throw "server.json is missing 'version'."
}

$packages = @($serverJson.packages)
if ($packages.Count -ne 1) {
    throw "server.json must declare exactly one package entry; found $($packages.Count)."
}
$packageEntry = $packages[0]
if ([string]::IsNullOrWhiteSpace($packageEntry.identifier)) {
    throw "server.json packages[0] is missing 'identifier'."
}
if ([string]::IsNullOrWhiteSpace($packageEntry.version)) {
    throw "server.json packages[0] is missing 'version'."
}

if ($csprojVersion -cne $serverJson.version) {
    throw "Version mismatch: csproj has '$csprojVersion' but server.json has '$($serverJson.version)'."
}
if ($csprojVersion -cne $packageEntry.version) {
    throw "Version mismatch: csproj has '$csprojVersion' but server.json packages[0].version has '$($packageEntry.version)'."
}
if (-not [string]::IsNullOrWhiteSpace($ExpectedVersion) -and ($csprojVersion -cne $ExpectedVersion.Trim())) {
    throw "Version mismatch: expected '$($ExpectedVersion.Trim())' but csproj and server.json have '$csprojVersion'."
}
if ($csprojPackageId -cne $packageEntry.identifier) {
    throw "PackageId mismatch: csproj has '$csprojPackageId' but server.json packages[0].identifier has '$($packageEntry.identifier)'."
}

$readmeContent = Get-Content -LiteralPath $readmePath -Raw
$mcpNameMatches = [regex]::Matches($readmeContent, '(?m)^<!-- mcp-name: ([^\r\n]+?) -->\r?$')
if ($mcpNameMatches.Count -ne 1) {
    throw "Package README must contain exactly one '<!-- mcp-name: <name> -->' line; found $($mcpNameMatches.Count)."
}
$readmeMcpName = $mcpNameMatches[0].Groups[1].Value
if ($readmeMcpName -cne $serverJson.name) {
    throw "MCP name mismatch: README has '$readmeMcpName' but server.json has '$($serverJson.name)'."
}

# 2. Pack Release into a fresh artifacts/packages-<stamp> folder
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$packageRoot = Join-Path $repositoryRoot "artifacts\packages-$stamp"
if (Test-Path -LiteralPath $packageRoot) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $packageRoot = Join-Path $repositoryRoot "artifacts\packages-$stamp"
}
New-Item -ItemType Directory -Path $packageRoot -Force | Out-Null

$packArguments = @('pack', $projectPath, '-c', 'Release', '-o', $packageRoot)
if (Test-Path -LiteralPath (Join-Path $projectDir 'obj\project.assets.json')) {
    $packArguments += '--no-restore'
}
& dotnet @packArguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$nupkgs = @(Get-ChildItem -LiteralPath $packageRoot -Filter '*.nupkg')
if ($nupkgs.Count -ne 1) {
    throw "Expected exactly one .nupkg in $packageRoot; found $($nupkgs.Count)."
}
$nupkg = $nupkgs[0]

# 3. Inspect nupkg entries and text contents
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($nupkg.FullName)
try {
    $entryMap = @{}
    foreach ($entry in $archive.Entries) {
        $normalized = $entry.FullName -replace '\\', '/'
        $entryMap[$normalized] = $entry
    }
    $entryNames = @($entryMap.Keys)

    $requiredRootEntries = @(
        'README.md',
        '.mcp/server.json',
        'LICENSE',
        'NOTICE',
        'THIRD-PARTY-NOTICES.md'
    )
    foreach ($required in $requiredRootEntries) {
        if (-not $entryMap.ContainsKey($required)) {
            throw "Required root entry '$required' is missing from $($nupkg.Name)."
        }
    }

    $toolDllEntries = @($entryNames | Where-Object { $_ -match '^tools/.+/Paper\.RevitDocs\.Mcp\.dll$' })
    if ($toolDllEntries.Count -ne 1) {
        throw "Expected exactly one tool Paper.RevitDocs.Mcp.dll entry in $($nupkg.Name); found $($toolDllEntries.Count)."
    }
    $toolFolder = $toolDllEntries[0].Substring(0, $toolDllEntries[0].Length - 'Paper.RevitDocs.Mcp.dll'.Length)

    $requiredToolEntries = @(
        ($toolFolder + 'Configuration/repository-sources.json'),
        ($toolFolder + 'Configuration/paper-docs.allowlist.json')
    )
    foreach ($required in $requiredToolEntries) {
        if (-not $entryMap.ContainsKey($required)) {
            throw "Required tool entry '$required' is missing from $($nupkg.Name)."
        }
    }

    $duplicateContentEntries = @($entryNames | Where-Object { $_ -match '^(?i)(content|contentFiles)/' })
    if ($duplicateContentEntries.Count -gt 0) {
        throw "Unexpected content/contentFiles entries in $($nupkg.Name): $($duplicateContentEntries -join ', ')"
    }

    $forbiddenNames = @('CLAUDE.md', 'CODEX.md', 'AGENTS.md', 'INSTRUCTION.md')
    foreach ($name in $entryNames) {
        $leaf = [System.IO.Path]::GetFileName($name)
        if ($forbiddenNames -contains $leaf) {
            throw "Forbidden file '$name' found inside $($nupkg.Name)."
        }
    }

    $repoLicense = Get-Content -LiteralPath $licensePath -Raw
    $textExtensions = @('.json', '.md', '.toml', '.xml', '.nuspec', '.txt')
    foreach ($name in $entryNames) {
        $leaf = [System.IO.Path]::GetFileName($name)
        $ext = [System.IO.Path]::GetExtension($name).ToLowerInvariant()
        $isText = ($textExtensions -contains $ext) -or ($leaf -eq 'LICENSE') -or ($leaf -eq 'NOTICE')
        if (-not $isText) { continue }

        $stream = $entryMap[$name].Open()
        $reader = New-Object System.IO.StreamReader($stream)
        try {
            $text = $reader.ReadToEnd()
        }
        finally {
            $reader.Dispose()
            $stream.Dispose()
        }

        if ($name -eq 'LICENSE' -and $text -cne $repoLicense) {
            throw "Packaged LICENSE does not match repository LICENSE."
        }
        if ($text -match '(?i)D:[\\/]Repository[\\/]Cazorlas' -or $text -match '(?i)\b[A-Z]:[\\/]Users[\\/][^\\/\s]+[\\/]') {
            throw "Absolute developer path found inside packaged entry '$name'."
        }
    }
}
finally {
    $archive.Dispose()
}

# 4 & 5. Install tool in an isolated temp folder with isolated NUGET_PACKAGES and run Protocol tests
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("PaperMcpToolCheck-" + [System.Guid]::NewGuid().ToString('N'))
$toolPath = Join-Path $tempRoot 'tool'
$isolatedNuGetPackages = Join-Path $tempRoot 'nuget-packages'
$isolatedNuGetConfig = Join-Path $tempRoot 'nuget.config'

$previousNuGetPackages = $env:NUGET_PACKAGES
$previousServerPath = $env:PAPER_MCP_SERVER_PATH

try {
    New-Item -ItemType Directory -Path $toolPath -Force | Out-Null
    New-Item -ItemType Directory -Path $isolatedNuGetPackages -Force | Out-Null

    $nugetConfigXml = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
  </packageSources>
</configuration>
"@
    [System.IO.File]::WriteAllText($isolatedNuGetConfig, $nugetConfigXml, (New-Object System.Text.UTF8Encoding($false)))

    $env:NUGET_PACKAGES = $isolatedNuGetPackages
    try {
        & dotnet tool install --tool-path $toolPath --configfile $isolatedNuGetConfig --add-source $packageRoot --version $csprojVersion $csprojPackageId
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    finally {
        if ($null -eq $previousNuGetPackages) {
            Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
        }
        else {
            $env:NUGET_PACKAGES = $previousNuGetPackages
        }
    }

    $shimPath = Join-Path $toolPath 'Paper.RevitDocs.Mcp.exe'
    if (-not (Test-Path -LiteralPath $shimPath)) {
        throw "Installed tool shim not found: $shimPath"
    }

    $env:PAPER_MCP_SERVER_PATH = $shimPath
    $testArguments = @('test', $testProject, '-c', 'Release', '--filter', 'FullyQualifiedName~Protocol')
    $testProjectDir = Split-Path -Parent $testProject
    if (Test-Path -LiteralPath (Join-Path $testProjectDir 'obj\project.assets.json')) {
        $testArguments += '--no-restore'
    }
    & dotnet @testArguments
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    if ($null -eq $previousNuGetPackages) {
        Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
    }
    else {
        $env:NUGET_PACKAGES = $previousNuGetPackages
    }

    if ($null -eq $previousServerPath) {
        Remove-Item Env:PAPER_MCP_SERVER_PATH -ErrorAction SilentlyContinue
    }
    else {
        $env:PAPER_MCP_SERVER_PATH = $previousServerPath
    }

    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$hash = (Get-FileHash -LiteralPath $nupkg.FullName -Algorithm SHA256).Hash
Write-Output "Package: $($nupkg.FullName)"
Write-Output "SHA256: $hash"
