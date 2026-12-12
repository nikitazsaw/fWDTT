param([string]$ScriptPath = (Join-Path $PSScriptRoot 'artifact-output.ps1'))
$ErrorActionPreference = 'Stop'
. $ScriptPath
$root = Join-Path ([IO.Path]::GetTempPath()) ('fwdtt-artifact-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$checks = 0
function Check([bool]$condition) { if (-not $condition) { throw 'Не прошла проверка хранения результатов сборки.' }; $script:checks++ }
function MustFail([scriptblock]$operation) {
    $failed = $false
    try { & $operation } catch { $failed = $true }
    Check $failed
}
function Publish([string]$path, [string]$value) {
    $output = New-FwdttArtifactOutput $path 'setup-x64'
    try {
        [IO.File]::WriteAllText((Join-Path $output.Stage 'fixture.exe'), $value)
        Complete-FwdttArtifactOutput $output
    } finally { Close-FwdttArtifactOutput $output }
}
try {
    $path = Join-Path $root 'published'
    Publish $path 'first'; Publish $path 'second'; Publish $path 'third'
    Check ([IO.File]::ReadAllText((Join-Path $path 'fixture.exe')) -eq 'third')
    Check ([IO.File]::ReadAllText((Join-Path ($path+'.previous') 'fixture.exe')) -eq 'second')
    Check (@(Get-ChildItem $root -Directory).Count -eq 2)
    $output = New-FwdttArtifactOutput $path 'setup-x64'
    try {
        [IO.File]::WriteAllText((Join-Path $output.Stage 'partial.exe'), 'failed-build')
        MustFail { New-FwdttArtifactOutput $path 'setup-x64' }
    } finally { Close-FwdttArtifactOutput $output }
    Check ([IO.File]::ReadAllText((Join-Path $path 'fixture.exe')) -eq 'third')
    Check (-not (Test-Path -LiteralPath $output.Stage))
    $empty = New-FwdttArtifactOutput $path 'setup-x64'
    try { MustFail { Complete-FwdttArtifactOutput $empty } } finally { Close-FwdttArtifactOutput $empty }
    Check ([IO.File]::ReadAllText((Join-Path $path 'fixture.exe')) -eq 'third')
    $foreign = Join-Path $root 'foreign'
    New-Item -ItemType Directory $foreign | Out-Null
    [IO.File]::WriteAllText((Join-Path $foreign 'user.txt'), 'keep-user-file')
    MustFail { New-FwdttArtifactOutput $foreign 'setup-x64' }
    Check ([IO.File]::ReadAllText((Join-Path $foreign 'user.txt')) -eq 'keep-user-file')
    MustFail { New-FwdttArtifactOutput $path 'msi-x64' }
    # Авария между двумя переименованиями: прежний текущий результат возвращается.
    Move-Item -LiteralPath $path -Destination ($path+'.pending')
    $recover = New-FwdttArtifactOutput $path 'setup-x64'
    try {
        Check ([IO.File]::ReadAllText((Join-Path $path 'fixture.exe')) -eq 'third')
        Check (-not (Test-Path -LiteralPath ($path+'.pending')))
    } finally { Close-FwdttArtifactOutput $recover }
    # Авария после установки нового результата, но до ротации предыдущего.
    Publish $path 'fourth'
    Move-Item -LiteralPath ($path+'.previous') -Destination ($path+'.pending')
    Publish ($path+'.previous') 'obsolete'
    $recover = New-FwdttArtifactOutput $path 'setup-x64'
    try { Check ([IO.File]::ReadAllText((Join-Path ($path+'.previous') 'fixture.exe')) -eq 'third') }
    finally { Close-FwdttArtifactOutput $recover }
    # Прерванная сборка оставила только свой помеченный stage.
    $aborted = New-FwdttArtifactOutput $path 'setup-x64'
    [IO.File]::WriteAllText((Join-Path $aborted.Stage 'partial.exe'), 'partial')
    $aborted.Lock.Dispose()
    $recover = New-FwdttArtifactOutput $path 'setup-x64'
    try { Check (-not (Test-Path -LiteralPath $aborted.Stage)) } finally { Close-FwdttArtifactOutput $recover }
    # Непомеченный каталог сходного имени не удаляется.
    $unknown = $path + '.staging-' + [guid]::NewGuid().ToString('N')
    New-Item -ItemType Directory $unknown | Out-Null
    MustFail { New-FwdttArtifactOutput $path 'setup-x64' }
    Check (Test-Path -LiteralPath $unknown)
    Remove-Item -LiteralPath $unknown
    # Открытый файл не должен разделить прежний результат на неполные каталоги.
    if ($env:OS -eq 'Windows_NT') {
        $lockedPath = Join-Path $root 'locked'
        Publish $lockedPath 'locked-old'
        $reader = [IO.File]::Open((Join-Path $lockedPath 'fixture.exe'), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            try { Publish $lockedPath 'locked-new' } catch { } # Windows может отклонить переименование целиком.
            Assert-FwdttArtifactOwner $lockedPath 'setup-x64'
            $oldFound = $false
            foreach ($candidate in @($lockedPath, ($lockedPath+'.previous'), ($lockedPath+'.pending'))) {
                if (Test-Path -LiteralPath $candidate) {
                    Assert-FwdttArtifactOwner $candidate 'setup-x64'
                    $value = [IO.File]::ReadAllText((Join-Path $candidate 'fixture.exe'))
                    Check ($value -in @('locked-old','locked-new'))
                    if ($value -eq 'locked-old') { $oldFound = $true }
                }
            }
            Check $oldFound
        } finally { $reader.Dispose() }
    }
    # Junction не позволяет очистке перейти к чужим данным.
    if ($env:OS -eq 'Windows_NT') {
        $link = Join-Path $root 'link'
        & cmd.exe /d /c "mklink /J `"$link`" `"$foreign`"" | Out-Null
        if ($LASTEXITCODE) { throw 'Не удалось создать тестовый junction.' }
        try {
            MustFail { New-FwdttArtifactOutput (Join-Path $link 'output') 'setup-x64' }
            Check ([IO.File]::ReadAllText((Join-Path $foreign 'user.txt')) -eq 'keep-user-file')
        } finally { [IO.Directory]::Delete($link) }
        $missing = Join-Path $root 'missing-target'
        & cmd.exe /d /c "mklink /J `"$link`" `"$missing`"" | Out-Null
        if ($LASTEXITCODE) { throw 'Не удалось создать тестовый junction.' }
        try {
            MustFail { New-FwdttArtifactOutput (Join-Path $link 'output') 'setup-x64' }
            Check (-not (Test-Path -LiteralPath $missing))
        } finally { [IO.Directory]::Delete($link) }
    }
    Write-Output "Artifact output checks passed: $checks"
} finally {
    Assert-FwdttArtifactTree $root
    Remove-Item -LiteralPath $root -Recurse -Force
}
