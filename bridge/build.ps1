#requires -Version 5.1
<#
.SYNOPSIS
  Rebuilds DshSolidWorksBridge.exe with the .NET Framework C# compiler shipped with Windows.
.NOTES
  The script uses the x64 csc.exe so the bridge is a 64-bit process and can marshal
  SOLIDWORKS' 64-bit COM automation interfaces. Run it from any directory:
      powershell -NoProfile -ExecutionPolicy Bypass -File bridge\build.ps1
#>
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "The .NET Framework 4.x x64 C# compiler was not found at $csc"
}
$out = Join-Path $here 'DshSolidWorksBridge.exe'
$argsList = @(
    '/nologo'
    '/target:exe'
    '/platform:x64'
    '/optimize+'
    '/codepage:65001'
    '/utf8output'
    "/out:$out"
    '/r:System.dll'
    '/r:System.Core.dll'
    '/r:System.Drawing.dll'
    '/r:System.Web.Extensions.dll'
    "/r:$(Join-Path $here 'SolidWorks.Interop.sldworks.dll')"
    "/r:$(Join-Path $here 'SolidWorks.Interop.swconst.dll')"
    (Join-Path $here 'Program.cs')
)
& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
Write-Host "Built $out"
