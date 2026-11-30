$ErrorActionPreference = 'Stop'
Set-Location 'C:\Users\railm\.codex\worktrees\git-practice\Mor_boy'
$p = (Resolve-Path 'Assets/MorskoyBoy/Scenes/Battle.unity').Path
$s = [System.IO.File]::ReadAllText($p)
$pattern = '(?m)^<<<<<<< HEAD\r?\n  m_FogDensity: 0\.008\r?\n=======\r?\n  m_FogDensity: 0\.012\r?\n>>>>>>> origin/main'
$changed = [regex]::Replace($s, $pattern, '  m_FogDensity: 0.01')
if ($changed -eq $s) { throw 'Conflict not found' }
[System.IO.File]::WriteAllText($p,$changed,[System.Text.UTF8Encoding]::new($false))
git add Assets/MorskoyBoy/Scenes/Battle.unity
git commit -m 'Resolve scene fog conflict and restore original density'
if ($LASTEXITCODE -ne 0) { throw 'commit failed' }
git push origin codex/git-practice-alternative
if ($LASTEXITCODE -ne 0) { throw 'push failed' }
