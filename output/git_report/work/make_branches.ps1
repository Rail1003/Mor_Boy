$ErrorActionPreference = 'Stop'
Set-Location 'C:\Users\railm\.codex\worktrees\git-practice\Mor_boy'
git switch -c codex/git-practice-first
if ($LASTEXITCODE -ne 0) { throw 'branch failed' }
$readme = "# Morskoy Boy`n`nПроект морского боя на Unity 6000.3.10f1.`n`nОсновная сцена: Assets/MorskoyBoy/Scenes/Battle.unity. Для проверки открыть проект в Unity и загрузить сцену Battle. Временные файлы исключены с помощью .gitignore.`n"
[System.IO.File]::WriteAllText((Join-Path (Get-Location) 'README.md'),$readme,[System.Text.UTF8Encoding]::new($false))
$p = 'Assets/MorskoyBoy/Scenes/Battle.unity'
$s = [System.IO.File]::ReadAllText((Resolve-Path $p))
if (-not $s.Contains('  m_FogDensity: 0.01')) { throw 'expected scene value missing' }
$s = $s.Replace('  m_FogDensity: 0.01','  m_FogDensity: 0.012')
[System.IO.File]::WriteAllText((Resolve-Path $p),$s,[System.Text.UTF8Encoding]::new($false))
git add README.md $p
git commit -m 'Document project and adjust battle scene fog'
if ($LASTEXITCODE -ne 0) { throw 'commit failed' }
git switch --detach cd2a0ad
git switch -c codex/git-practice-alternative
$s = [System.IO.File]::ReadAllText((Resolve-Path $p))
$s = $s.Replace('  m_FogDensity: 0.01','  m_FogDensity: 0.008')
[System.IO.File]::WriteAllText((Resolve-Path $p),$s,[System.Text.UTF8Encoding]::new($false))
git add $p
git commit -m 'Try alternative battle scene fog density'
if ($LASTEXITCODE -ne 0) { throw 'commit failed' }
git log --all --oneline -4
