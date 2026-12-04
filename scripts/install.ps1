param(
    [string]$GameDir = "D:\Games\Cuphead",
    [string]$BepInExVersion = "5.4.23.4",
    [switch]$Uninstall,
    [switch]$RemoveBepInEx
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$pluginDir = Join-Path $GameDir "BepInEx\plugins\Gatsby"
$old = @((Join-Path $GameDir "BepInEx\plugins\CupheadGym"), (Join-Path $GameDir "BepInEx\config\local.cupheadgym.cfg"))
$brainDir = Join-Path $GameDir "BepInEx\gatsby"

if (-not (Test-Path (Join-Path $GameDir "Cuphead.exe"))) {
    throw "Cuphead.exe not found in '$GameDir'. Pass -GameDir with your Cuphead folder."
}
if (Get-Process -Name Cuphead -ErrorAction SilentlyContinue) {
    throw "Cuphead is running and keeps the plugin file locked. Close the game (Alt+F4) and run this again."
}
foreach ($p in $old) {
    if (Test-Path $p) { Remove-Item -Recurse -Force $p; "Removed $p" }
}

if ($Uninstall) {
    foreach ($d in $pluginDir, $brainDir) { if (Test-Path $d) { Remove-Item -Recurse -Force $d; "Removed $d" } }
    if ($RemoveBepInEx) {
        foreach ($p in "BepInEx", "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt") {
            $full = Join-Path $GameDir $p
            if (Test-Path $full) { Remove-Item -Recurse -Force $full; "Removed $full" }
        }
    }
    return
}

if (-not (Test-Path (Join-Path $GameDir "winhttp.dll")) -or -not (Test-Path (Join-Path $GameDir "BepInEx\core\BepInEx.dll"))) {
    $name = "BepInEx_win_x64_$BepInExVersion.zip"
    $url = "https://github.com/BepInEx/BepInEx/releases/download/v$BepInExVersion/$name"
    $zip = Join-Path ([IO.Path]::GetTempPath()) $name
    "Downloading $url"
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $GameDir -Force
    Remove-Item $zip
    "Installed BepInEx $BepInExVersion into $GameDir"
} else {
    "BepInEx already installed."
}

foreach ($proj in "host", "brain") {
    dotnet build (Join-Path $repo "plugin\$proj") -c Release -nologo -v quiet "-p:CupheadDir=$GameDir"
    if ($LASTEXITCODE -ne 0) { throw "Build of plugin\$proj failed." }
}
New-Item -ItemType Directory -Force $pluginDir | Out-Null
Copy-Item (Join-Path $repo "plugin\host\bin\Release\Gatsby.dll") $pluginDir -Force
"Installed Gatsby into $pluginDir and its brain into $(Join-Path $GameDir 'BepInEx\gatsby\brain')"
"Start Cuphead and load a save. Brain rebuilds load into the running game by themselves."
