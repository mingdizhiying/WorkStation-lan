$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force dist | Out-Null
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /codepage:65001 /target:winexe /optimize+ /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll /win32icon:assets\workstation.ico /resource:assets\workstation.ico,WorkStation.Icon /resource:assets\workstation.png,WorkStation.Brand /out:dist\WorkStation.exe *.cs
    if ($LASTEXITCODE) { throw 'Compile failed' }
    $version = [regex]::Match((Get-Content ReleaseInfo.cs -Raw), 'const string Version = "([0-9.]+)"').Groups[1].Value
    if (!$version) { throw 'Missing release version' }
    $compiler = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe'
    ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$compiler) { throw 'Install Inno Setup before building.' }
    & $compiler "/DAppVersion=$version" installer.iss
    if ($LASTEXITCODE) { throw 'Installer build failed' }
    $installer = Get-Item "dist\WorkStation-lan-$version-Setup.exe"
    $hash = Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256
    "$($hash.Hash)  $($installer.Name)" | Set-Content dist\SHA256SUMS.txt -Encoding ascii
} finally { Pop-Location }
