# Compare the same Argon benchmark in two exported revisions. The temporary
# projectile hook observes instant impacts before they disappear within a tick.
param([string] $Reference = '0bbd9bf9', [string] $Candidate = 'HEAD')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$output = Join-Path ([IO.Path]::GetTempPath()) "cce-combat-$([Guid]::NewGuid())"

# Fail explicitly if a future change invalidates a probe location.
function Set-TraceProbe([string] $Path, [string] $Marker, [string] $Replacement) {
    $source = [IO.File]::ReadAllText($Path)
    if ($source.IndexOf($Marker) -lt 0 -or $source.IndexOf($Marker) -ne $source.LastIndexOf($Marker)) {
        throw "Expected one '$Marker' in $Path"
    }
    [IO.File]::WriteAllText($Path, $source.Replace($Marker, $Replacement))
}

# Instrument an isolated copy. The working tree and the shipped simulation stay untouched.
function Invoke-TraceMatch([string] $Revision, [string] $Directory) {
    $commit = git rev-parse --verify --end-of-options "$Revision^{commit}"
    if ($LASTEXITCODE) { throw "Unknown revision $Revision" }
    New-Item -ItemType Directory -Path $Directory | Out-Null
    $archive = Join-Path $Directory 'source.tar'
    git archive -o $archive $commit -- Directory.Build.props Directory.Packages.props scripts/argon `
        src/GameCoreLib src/GameAssetFormatsLib src/GameAi.BuildingPlacement src/GameAi.TerrainAnalysis `
        src/GameAi.AiBotArgon src/GameAi.AiBotHelium
    if ($LASTEXITCODE) { throw "Could not export $commit" }
    tar -xf $archive -C $Directory
    if ($LASTEXITCODE) { throw "Could not extract $commit" }

    $project = Join-Path $Directory 'scripts/argon'
    $map = Join-Path $Directory 'src/GameCoreLib/Map/GameMap.cs'
    Set-TraceProbe $map 'public void AddEntity(GameEntity entity)' @'
public Action<Projectile>? TraceShot { get; set; }

    public void AddEntity(GameEntity entity)
'@
    Set-TraceProbe $map 'if (entity.Id == Guid.Empty || _entitiesById.ContainsKey(entity.Id))' @'
if (entity is Projectile shot) TraceShot?.Invoke(shot);
        if (entity.Id == Guid.Empty || _entitiesById.ContainsKey(entity.Id))
'@
    $trace = Join-Path $project 'MatchTrace.cs'
    Set-TraceProbe $trace 'IMatchObserver, IAiDiagnosticsSink' 'IMatchObserver, IAiDiagnosticsSink, ISimulationEventSink'
    Set-TraceProbe $trace 'public void OnStarted(HeadlessMatch match) { }' @'
public void OnStarted(HeadlessMatch match)
    {
        // CurrentTick is committed only after all systems finish processing the next tick.
        match.State.Map.TraceShot = p => Events.Add(
            $"shot {match.CurrentTick + 1} {p.Id} {p.ShooterId} {p.WeaponId} {p.TargetEntityId} " +
            $"{p.TargetPosition.X.RawValue} {p.TargetPosition.Y.RawValue}");
    }

    internal List<string> Events { get; } = [];
    ISimulationEventSink IMatchObserver.SimulationEvents => this;

    /// <inheritdoc/>
    public void OnCommandApplied(int tick, GameCommand command, bool accepted) { }

    /// <inheritdoc/>
    public void OnDamage(int tick, DamageableEntity target, int amount, int? owner, DamageableEntity? attacker) =>
        Events.Add($"damage {tick} {target.Id} {amount} {owner} {attacker?.Id}");

    /// <inheritdoc/>
    public void OnDestroyed(int tick, DamageableEntity victim, EntityDeathCause cause, int? owner,
        DamageableEntity? killer) => Events.Add($"death {tick} {victim.Id} {cause} {owner} {killer?.Id}");
'@
    Set-TraceProbe (Join-Path $project 'Program.cs') 'var result = match.CreateResult();' @'
File.WriteAllLines(Path.Combine(args[0], "events.txt"), trace.Events);
    var result = match.CreateResult();
'@
    Write-Host "Running $commit"
    dotnet run -c Release --project $project -- $Directory normal 4 1 36000 0
    if ($LASTEXITCODE) { throw "Benchmark failed at $commit" }
}

Push-Location $root
try {
    Write-Host "Comparison files in $output"
    Invoke-TraceMatch $Reference "$output/reference"
    Invoke-TraceMatch $Candidate "$output/candidate"
    $before = [IO.File]::ReadAllLines("$output/reference/events.txt")
    $after = [IO.File]::ReadAllLines("$output/candidate/events.txt")
    for ($i = 0; $i -lt [Math]::Max($before.Length, $after.Length); $i++) {
        if ($before[$i] -cne $after[$i]) {
            throw "First difference at line $($i + 1)`nReference $($before[$i])`nCandidate $($after[$i])"
        }
    }
    foreach ($kind in 'shot', 'damage', 'death') {
        $count = @($before -cmatch "^$kind ").Count
        if (!$count) { throw "No $kind events recorded" }
        Write-Host "$count matching $kind events"
    }
    $json = 'normal-4-00.json'
    if ((Get-FileHash "$output/reference/$json").Hash -ne (Get-FileHash "$output/candidate/$json").Hash) {
        throw 'Benchmark results differ'
    }
    Write-Host 'Identical combat events and benchmark results.'
}
finally {
    Pop-Location
}
