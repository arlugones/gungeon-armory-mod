param(
  [string]$GameDir = "D:\games\EnterTheGungeon",
  [switch]$RemoveBepInEx
)

$plugin = Join-Path $GameDir "BepInEx\plugins\GungeonArmoryMod.dll"
if (Test-Path $plugin) {
  Remove-Item $plugin -Force
  Write-Host "Eliminado: $plugin"
} else {
  Write-Host "El mod no estaba instalado en: $plugin"
}

if ($RemoveBepInEx) {
  foreach ($item in @("winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt", "BepInEx")) {
    $path = Join-Path $GameDir $item
    if (Test-Path $path) {
      Remove-Item $path -Recurse -Force
      Write-Host "Eliminado: $path"
    }
  }
  Write-Host "BepInEx eliminado completamente de $GameDir."
} else {
  Write-Host "Para eliminar tambien BepInEx, ejecuta: .\mod\uninstall.ps1 -RemoveBepInEx"
}
