# Сборка готового приложения для пользователя (Windows). Запуск из корня репозитория:
#   powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
dotnet publish src/EventManagement.Desktop -c Release -r win-x64 --self-contained true -o publish/EventManagement
Copy-Item .env.example publish/EventManagement/.env.example
Write-Host "Готово: publish\EventManagement\EventManagement.exe"
