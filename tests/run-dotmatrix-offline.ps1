param()
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$csc = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"

# 1. Palette single-source sync check (finds a real Python 3, skips Store alias).
$pythonExe = $null; $pythonArgs = @()
$prevEap = $ErrorActionPreference
$ErrorActionPreference = "Continue"
foreach ($cand in @("py", "python3", "python")) {
  $cmd = Get-Command $cand -ErrorAction SilentlyContinue
  if (-not $cmd -or $cmd.Source -like "*\WindowsApps\python*") { continue }
  $testArgs = @()
  if ($cand -eq "py") { $testArgs += "-3" }
  $testArgs += @("-c", "import sys; sys.exit(0 if sys.version_info[0] >= 3 else 1)")
  $out = & $cmd.Source @testArgs 2>&1
  if ($LASTEXITCODE -eq 0) { $pythonExe = $cmd.Source; if ($cand -eq "py") { $pythonArgs = @("-3") }; break }
}
$ErrorActionPreference = $prevEap
if ($pythonExe) {
  $bpArgs = $pythonArgs + @((Join-Path $root "tools\build_palette.py"), "--check")
  & $pythonExe @bpArgs
  if ($LASTEXITCODE -ne 0) { throw "palette --check failed" }
} else {
  Write-Host "WARN: Python 3 not found; skipping build_palette.py --check"
}

# 2. Compile and run DotMatrixTests in an isolated temp directory (never touches repo binaries).
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("gpulcd-dot-tests-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmp -Force | Out-Null
try {
  $exe = Join-Path $tmp "DotMatrixTests.exe"
  & $csc /nologo /target:exe /platform:x64 /optimize+ "/out:$exe" /r:System.Web.Extensions.dll `
    (Join-Path $root "integration\Palette.g.cs") `
    (Join-Path $root "integration\DotMatrixScene.cs") `
    (Join-Path $root "integration\DotMatrixClient.cs") `
    (Join-Path $root "integration\DotFeedRunner.cs") `
    (Join-Path $root "tests\DotMatrixTests.cs")
  if ($LASTEXITCODE -ne 0) { throw "DotMatrixTests compile failed" }
  & $exe (Join-Path $root "integration\palette.json")
  if ($LASTEXITCODE -ne 0) { throw "DotMatrixTests failed" }
} finally {
  Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

# 3. SignalRGB effect script checks (reads palette.json).
node (Join-Path $root "integration\test-effect.cjs")
if ($LASTEXITCODE -ne 0) { throw "test-effect.cjs failed" }
Write-Host "ALL DOT-MATRIX OFFLINE TESTS PASSED"
