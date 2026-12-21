#requires -Version 7.3
[CmdletBinding()]
param([switch]$Full, [switch]$Plan)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'UsbGuard.Tests/UsbGuard.Tests.csproj'
$cacheDir = Join-Path $root 'TestResults/affected-tests'
$artifacts = Join-Path $cacheDir 'artifacts'
$cachePath = Join-Path $cacheDir 'pass-cache.json'
$trxPath = Join-Path $cacheDir 'results.trx'

function Get-Digest([string[]]$Parts) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Parts | Sort-Object -CaseSensitive) -join "`n")
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}

function Get-InputHash([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
    return '<missing>'
}

function Get-ProjectFiles([string]$Directory) {
    foreach ($item in Get-ChildItem -LiteralPath $Directory -Force) {
        if ($item.PSIsContainer) {
            if ($item.Name -notin @('bin', 'obj', 'TestResults', '.git', '.vs')) {
                Get-ProjectFiles $item.FullName
            }
        } elseif ($item.Extension -ne '.md') {
            $item.FullName
        }
    }
}

function Get-Snapshot {
    $evaluation = & dotnet msbuild $project -nologo '-p:Configuration=Release' "-p:ArtifactsPath=$artifacts" `
        '-getProperty:ProjectAssetsFile,TargetFramework' '-getItem:Compile,EmbeddedResource,AdditionalFiles,ProjectReference,Analyzer'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot evaluate the test project.' }
    $evaluation = ($evaluation -join "`n") | ConvertFrom-Json
    $files = @{}
    $groups = @{}
    $owners = @{}
    $globalFiles = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $externalProject = @($evaluation.Items.ProjectReference).Count -gt 0
    $fallback = $externalProject

    foreach ($item in $evaluation.Items.Compile) {
        $file = $item.FullPath
        $source = [IO.File]::ReadAllText($file)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        $syntax = $tree.GetRoot()
        $nodes = @($syntax.DescendantNodes())
        $tokens = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($token in $syntax.DescendantTokens()) {
            if ($token.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) {
                [void]$tokens.Add($token.ValueText)
            }
        }
        $types = @($nodes | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax]
        })
        foreach ($type in $types) {
            $name = $type.Identifier.ValueText
            if (-not $owners.ContainsKey($name)) { $owners[$name] = @() }
            $owners[$name] += $file
            if ($name.EndsWith('Attribute') -and $name.Length -gt 9) {
                $short = $name.Substring(0, $name.Length - 9)
                if (-not $owners.ContainsKey($short)) { $owners[$short] = @() }
                $owners[$short] += $file
            }
        }

        # Implicit dispatch and assembly-wide behavior may affect tests without an explicit type reference.
        $uncertain = $source -match '\b(dynamic|GetTypes?|GetMethod|GetProperty|CreateInstance|InvokeMember|LoadFrom|LoadFile)\b'
        if ($source -match '\b(global\s+using|ModuleInitializer|CollectionDefinition|CollectionBehavior)\b|\[\s*(assembly|module)\s*:' -or
            ($nodes | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.OperatorDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConversionOperatorDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.GlobalStatementSyntax] -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                    $_.ParameterList.Parameters.Count -gt 0 -and
                    $_.ParameterList.Parameters[0].Modifiers.ToString() -match '\bthis\b')
            } | Select-Object -First 1)) {
            [void]$globalFiles.Add($file)
        }
        if ($tree.GetDiagnostics() | Where-Object { $_.Severity -eq 'Error' } | Select-Object -First 1) {
            $fallback = $true
        }
        $files[$file] = @{ Hash = Get-InputHash $file; Tokens = $tokens; Types = $types; Uncertain = $uncertain }

        foreach ($method in $nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }) {
            if ($method.AttributeLists.ToString() -notmatch '\b(Fact|Theory)(Attribute)?\b') { continue }
            $class = $method.Parent
            if ($class -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                $class.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax]) {
                $fallback = $true
                continue
            }
            $namespace = $class.Parent.Name.ToString()
            $group = "$namespace.$($class.Identifier.ValueText)"
            if ($groups.ContainsKey($group) -and $groups[$group] -ne $file) { $fallback = $true }
            $groups[$group] = $file
        }
    }

    # Include all files that can be referenced by an identifier. The reverse inheritance edge
    # covers tests exercising a base class or interface through a derived implementation.
    $edges = @{}
    foreach ($file in $files.Keys) {
        $references = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($token in $files[$file].Tokens) {
            if ($owners.ContainsKey($token)) {
                foreach ($owner in $owners[$token]) { [void]$references.Add($owner) }
            }
        }
        if ($files[$file].Uncertain) { foreach ($other in $files.Keys) { [void]$references.Add($other) } }
        $edges[$file] = $references
    }
    foreach ($file in $files.Keys) {
        foreach ($type in $files[$file].Types) {
            if ($type.BaseList) {
                foreach ($token in $type.BaseList.DescendantTokens()) {
                    if ($owners.ContainsKey($token.ValueText)) {
                        foreach ($owner in $owners[$token.ValueText]) { [void]$edges[$owner].Add($file) }
                    }
                }
            }
        }
    }

    $shared = @("runner=$(Get-InputHash $PSCommandPath)", "sdk=$(& dotnet --version)",
        "runtime=$((& dotnet --list-runtimes) -join ';')", "os=$([Runtime.InteropServices.RuntimeInformation]::OSDescription)",
        "arch=$([Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture)", "target=$($evaluation.Properties.TargetFramework)")
    foreach ($variable in Get-ChildItem Env: | Where-Object { $_.Name -match '^(DOTNET_|MSBUILD|NUGET|CI$|TZ$|LANG$)' }) {
        $shared += "env:$($variable.Name)=$($variable.Value)"
    }
    $sharedPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($directory in @('UsbGuard', 'UsbGuard.Worker', 'UsbGuard.Tests')) {
        foreach ($file in Get-ProjectFiles (Join-Path $root $directory)) {
            if (-not $files.ContainsKey($file)) { [void]$sharedPaths.Add($file) }
        }
    }
    foreach ($item in @($evaluation.Items.EmbeddedResource) + @($evaluation.Items.AdditionalFiles)) {
        if ($item.FullPath) { [void]$sharedPaths.Add($item.FullPath) }
    }
    $directory = Get-Item -LiteralPath $root
    while ($directory) {
        foreach ($name in @('global.json', 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Build.rsp', 'Directory.Packages.props', 'NuGet.Config', '.editorconfig')) {
            [void]$sharedPaths.Add((Join-Path $directory.FullName $name))
        }
        $directory = $directory.Parent
    }
    if ($env:APPDATA) { [void]$sharedPaths.Add((Join-Path $env:APPDATA 'NuGet/NuGet.Config')) }
    foreach ($file in $sharedPaths) { $shared += "$file=$(Get-InputHash $file)" }
    foreach ($file in $files.Keys) { $shared += "compile:$file" }

    $sharedHash = Get-Digest $shared
    $allParts = @($sharedHash) + @($files.Keys | ForEach-Object { "$_=$($files[$_].Hash)" })
    $inputHash = Get-Digest $allParts
    $dependencyParts = @((Get-InputHash $evaluation.Properties.ProjectAssetsFile))
    foreach ($analyzer in $evaluation.Items.Analyzer) {
        $dependencyParts += "$($analyzer.FullPath)=$(Get-InputHash $analyzer.FullPath)"
    }
    $dependencyHash = Get-Digest $dependencyParts
    $fullHash = Get-Digest @($inputHash, $dependencyHash)
    $fingerprints = @{}
    foreach ($group in $groups.Keys) {
        $visited = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        $pending = [Collections.Generic.Stack[string]]::new()
        $pending.Push($groups[$group])
        foreach ($file in $globalFiles) { $pending.Push($file) }
        while ($pending.Count) {
            $file = $pending.Pop()
            if ($visited.Add($file)) { foreach ($dependency in $edges[$file]) { $pending.Push($dependency) } }
        }
        $fingerprints[$group] = Get-Digest (@($sharedHash, $dependencyHash) + @($visited | ForEach-Object { "$_=$($files[$_].Hash)" }))
    }
    return @{ Groups = $fingerprints; InputHash = $inputHash; DependencyHash = $dependencyHash; FullHash = $fullHash;
        Fallback = $fallback -or !$groups.Count; DisableCache = $externalProject }
}

function Save-Cache($Cache) {
    $temporary = "$cachePath.tmp"
    [IO.File]::WriteAllText($temporary, ($Cache | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    [IO.File]::Move($temporary, $cachePath, $true)
}

function Read-Results {
    [xml]$trx = Get-Content -LiteralPath $trxPath -Raw
    $classes = @{}
    foreach ($definition in $trx.SelectNodes("//*[local-name()='UnitTest']")) {
        $method = $definition.SelectSingleNode("*[local-name()='TestMethod']")
        if ($method) { $classes[$definition.id] = $method.className }
    }
    $cases = @(foreach ($result in $trx.SelectNodes("//*[local-name()='UnitTestResult']")) {
        [pscustomobject]@{ Group = $classes[$result.testId]; Name = $result.testName; Outcome = $result.outcome }
    })
    $summary = $trx.SelectSingleNode("//*[local-name()='ResultSummary']")
    $counters = $summary.SelectSingleNode("*[local-name()='Counters']")
    $complete = $summary.outcome -in @('Completed', 'Passed', 'Failed') -and
        [int]$counters.total -eq $cases.Count -and [int]$counters.aborted -eq 0 -and
        [int]$counters.error -eq 0 -and [int]$counters.timeout -eq 0 -and [int]$counters.inconclusive -eq 0
    return @{ Cases = $cases; Complete = $complete }
}

New-Item -ItemType Directory -Path $cacheDir -Force | Out-Null
$lock = $null
try {
    $lock = [IO.File]::Open((Join-Path $cacheDir 'run.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    Push-Location $root
    try {
        $cache = @{ Version = 1; Mode = 'groups'; Groups = @{} }
        if (Test-Path -LiteralPath $cachePath) {
            try {
                $saved = Get-Content -LiteralPath $cachePath -Raw | ConvertFrom-Json -AsHashtable
                if ($saved.Version -eq 1 -and $saved.Groups -is [Collections.IDictionary]) { $cache = $saved }
            } catch { Write-Warning 'Ignoring an unreadable test cache.' }
        }
        $snapshot = Get-Snapshot
        $fullMode = $snapshot.Fallback -or $cache.Mode -eq 'full'
        $selected = @($snapshot.Groups.Keys | Where-Object { $cache.Groups[$_].Fingerprint -ne $snapshot.Groups[$_] } | Sort-Object)
        $runAll = $Full -or $fullMode -or $selected.Count -eq $snapshot.Groups.Count
        $skip = !$Full -and !$snapshot.DisableCache -and $(if ($fullMode) { $cache.FullFingerprint -eq $snapshot.FullHash } else { $selected.Count -eq 0 })
        if ($skip) {
            $passing = if ($fullMode) { $cache.FullCount } else { ($cache.Groups.Values | ForEach-Object { $_.Tests.Count } | Measure-Object -Sum).Sum }
            Write-Output "Cached PASS: $passing tests. No affected tests to run."
            exit 0
        }
        if ($runAll) { Write-Output 'Running full test suite.' }
        else { Write-Output "Affected groups ($($selected.Count)): $($selected -join ', ')" }
        if ($Plan) { exit 0 }

        # Invalidate selected results before starting so interruption never reuses an unverified PASS.
        if ($runAll) { $cache.Groups = @{} } else { foreach ($group in $selected) { $cache.Groups.Remove($group) } }
        $cache.Remove('FullFingerprint')
        Save-Cache $cache
        do {
            if (Test-Path -LiteralPath $trxPath) { Remove-Item -LiteralPath $trxPath }
            $testArgs = @('test', $project, '-c', 'Release', '--artifacts-path', $artifacts, '--results-directory', $cacheDir,
                '--logger', 'trx;LogFileName=results.trx', '--nologo', '-v:minimal')
            if (!$runAll) { $testArgs += @('--filter', (($selected | ForEach-Object { "FullyQualifiedName~$_." }) -join '|')) }
            & dotnet @testArgs
            $exitCode = $LASTEXITCODE
            if (-not (Test-Path -LiteralPath $trxPath)) { throw 'No TRX results produced; selected results remain invalidated.' }
            $results = Read-Results
            $cases = $results.Cases
            if (!$results.Complete -or ($exitCode -ne 0 -and !($cases | Where-Object Outcome -eq 'Failed'))) {
                throw 'Test execution did not complete with valid results; selected results remain invalidated.'
            }
            $after = Get-Snapshot
            if ($after.InputHash -ne $snapshot.InputHash) { throw 'Test inputs changed during execution; run again.' }
            $repeatFull = !$runAll -and $after.DependencyHash -ne $snapshot.DependencyHash
            if ($repeatFull) {
                Write-Output 'Resolved dependencies changed; running the full suite.'
                $cache.Groups = @{}
                Save-Cache $cache
                $snapshot = $after
                $runAll = $true
            }
        } while ($repeatFull)
        $observed = @($cases | Group-Object Group)
        $unknown = @($observed | Where-Object { !$after.Groups.ContainsKey($_.Name) })
        if ($runAll -and ($snapshot.Fallback -or $unknown.Count -or $observed.Count -ne $after.Groups.Count)) {
            $cache.Mode = 'full'
            $cache.Groups = @{}
            if ($exitCode -eq 0 -and $cases.Count -gt 0 -and !($cases | Where-Object Outcome -ne 'Passed')) {
                $cache.FullFingerprint = $after.FullHash
                $cache.FullCount = $cases.Count
            }
        } else {
            $cache.Mode = 'groups'
            foreach ($group in $observed) {
                if ($after.Groups.ContainsKey($group.Name) -and !($group.Group | Where-Object Outcome -ne 'Passed')) {
                    $cache.Groups[$group.Name] = @{ Fingerprint = $after.Groups[$group.Name]; Tests = @($group.Group.Name); PassedAt = [DateTime]::UtcNow.ToString('o') }
                }
            }
            if (!$runAll -and ($unknown.Count -or @($selected | Where-Object { $_ -notin $observed.Name }).Count)) {
                $cache.Mode = 'full'
                $cache.Groups = @{}
                $exitCode = 1
            }
        }
        Save-Cache $cache
        if ($exitCode -eq 0 -and !$cases.Count) { throw 'Test runner returned no tests.' }
        exit $exitCode
    } finally { Pop-Location }
} finally { if ($lock) { $lock.Dispose() } }
