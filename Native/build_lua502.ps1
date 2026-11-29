# Builds lua502.dll (official Lua 5.0.2 C core + tsg_lua_shim.c) using local LLVM clang + MSVC link.exe.
param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "lua502.dll"),
    [string]$ClangPath = "B:\Installed_Apps\AppData_Local_Programs\Cosmos\Tools\llvm-tools\bin\clang.exe"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $ClangPath)) {
    throw "clang.exe not found at '$ClangPath'"
}

$linkExe = Get-ChildItem "C:\Program Files\Microsoft Visual Studio" -Recurse -Filter "link.exe" -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\Hostx64\\x64\\link\.exe$" } |
    Select-Object -First 1 -ExpandProperty FullName

if (-not $linkExe) {
    throw "MSVC x64 link.exe not found under C:\Program Files\Microsoft Visual Studio"
}

$linkDir = Split-Path -Parent $linkExe
$env:PATH = "$linkDir;$env:PATH"

$luaRoot = Join-Path $PSScriptRoot "lua-5.0.2"
$includeDir = Join-Path $luaRoot "include"
$srcDir = Join-Path $luaRoot "src"
$libDir = Join-Path $srcDir "lib"

$cFiles = @()
$cFiles += Get-ChildItem -LiteralPath $srcDir -Filter "*.c" -File | Where-Object { $_.Name -ne "ltests.c" } | Select-Object -ExpandProperty FullName
$cFiles += Get-ChildItem -LiteralPath $libDir -Filter "*.c" -File | Where-Object { $_.Name -notin @("liolib.c", "ldblib.c") } | Select-Object -ExpandProperty FullName
$cFiles += Join-Path $luaRoot "tsg_lua_shim.c"

$outDir = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}

$args = @(
    "-shared",
    "-O2",
    "-fuse-ld=link",
    "-D_CRT_SECURE_NO_WARNINGS",
    "-DLUA_API=__declspec(dllexport)",
    "-DLUALIB_API=__declspec(dllexport)",
    "-I$includeDir",
    "-I$srcDir",
    "-o", $OutputPath
) + $cFiles

Write-Host "[build_lua502] Compiling $($cFiles.Count) C files -> $OutputPath"
& $ClangPath @args
if ($LASTEXITCODE -ne 0) {
    throw "clang failed with exit code $LASTEXITCODE"
}

# Remove linker artifacts (.lib/.exp) placed next to OutputPath if any
$baseNoExt = Join-Path $outDir ([System.IO.Path]::GetFileNameWithoutExtension($OutputPath))
foreach ($ext in @(".lib", ".exp")) {
    $artifact = "$baseNoExt$ext"
    if (Test-Path -LiteralPath $artifact) {
        Remove-Item -LiteralPath $artifact -Force
    }
}

Write-Host "[build_lua502] Built $OutputPath ($((Get-Item -LiteralPath $OutputPath).Length) bytes)"
