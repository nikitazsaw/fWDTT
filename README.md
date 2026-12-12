# FWDTT

FWDTT — Windows-клиент для WireGuard поверх VK TURN/DTLS с Linux-сервером, SOCKS5/HTTP-прокси, управлением VPS, профилями подключений и резервным копированием.

Репозиторий проекта: https://github.com/nikitazsaw/fWDTT

Проект основан на GPLv3 исходниках [WDTT Plus](https://github.com/Ivan4537/WDTT-Plus) и [qWDTT](https://github.com/SpaceNeuroX/proxy-turn-vk-android). Сетевой транспорт, сервер и установщик сохранены как рабочая база; интерфейс и сборка переименованы для форка FWDTT.

## Сборка Windows

Требуется Windows 10/11 x64 и .NET SDK 10.0.405.

```powershell
dotnet restore windows\Fwdtt.sln --locked-mode
dotnet test windows\tests\Fwdtt.Protocol.Tests\Fwdtt.Protocol.Tests.csproj -c Release --no-restore
dotnet test windows\tests\Fwdtt.Core.Tests\Fwdtt.Core.Tests.csproj -c Release --no-restore
.\windows\scripts\build.ps1 -IncludeApp
```

## Документация

- [Windows-клиент](windows/README.md)
- [Возможности](windows/docs/features.md)
- [VPN и маршрутизация](windows/docs/full-vpn.md)
- [Управление сервером](windows/docs/server-management.md)
- [Аудит исходных проектов](AUDIT.md)

## Лицензия

Исходная база распространяется под GPLv3. Производная сборка FWDTT сохраняет исходные уведомления об авторстве и лицензии.
