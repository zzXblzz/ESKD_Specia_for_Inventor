$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'bin_dev\package2026'
& "$root\build.ps1" -Test -OutDir $out -InventorVersion 2026
$name = 'ESKD_Specia_SchlosserV'
$exe = "$root\${name}_Inventor2026_Setup.exe"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll /r:System.Xml.dll "/resource:$out\$name.dll,payload" "/resource:$root\$name.addin,manifest" "/out:$exe" "$PSScriptRoot\Setup.cs"
if ($LASTEXITCODE) { throw 'Setup build failed' }
$p = Start-Process -FilePath $exe -ArgumentList '/test' -WindowStyle Hidden -Wait -PassThru
if ($p.ExitCode) { throw "Setup test failed: $($p.ExitCode)" }
Get-Item $exe | Select-Object FullName,Length
