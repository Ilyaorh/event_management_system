# Сборка готового приложения для пользователя (Windows). Запуск из корня репозитория:
#   powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
# Скрипт останавливается при ошибке и не сообщает об успехе, если dotnet publish завершился неудачно.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$output = 'publish/EventManagement'

dotnet publish src/EventManagement.Desktop -c Release -r win-x64 --self-contained true -o $output
if ($LASTEXITCODE -ne 0) {
    Write-Host "Ошибка: dotnet publish завершился с кодом $LASTEXITCODE. Сборка не создана." -ForegroundColor Red
    exit $LASTEXITCODE
}

$exe = Join-Path $output 'EventManagement.exe'
if (-not (Test-Path $exe)) {
    Write-Host "Ошибка: после публикации не найден $exe." -ForegroundColor Red
    exit 1
}

Copy-Item .env.example (Join-Path $output '.env.example') -Force
Write-Host "Готово: $exe" -ForegroundColor Green
