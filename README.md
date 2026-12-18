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

## Загрузки

### Android

- [Универсальный APK для телефонов](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-v22-universal-release.apk) — рекомендуемый вариант.
- [APK для ARM64](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-v22-arm64-v8a-release.apk) — большинство современных устройств.
- [APK для ARMv7](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-v22-armeabi-v7a-release.apk) — 32-битные ARM-устройства.
- [APK для x86_64](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-v22-x86_64-release.apk) — эмуляторы и x86_64-устройства.
- [Все Android-файлы и контрольные суммы SHA-256](https://github.com/nikitazsaw/fWDTT/releases/tag/v22.0.0-build.20261218).

### Windows

- [Установщик Windows x64](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-22.0.0-x64-setup.exe) — рекомендуемый вариант.
- [MSI-пакет Windows x64](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-22.0.0-x64.msi).
- [SHA-256 установщика](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-22.0.0-x64-setup.exe.sha256) и [MSI](https://github.com/nikitazsaw/fWDTT/releases/download/v22.0.0-build.20261218/FWDTT-22.0.0-x64.msi.sha256).
- [Все файлы Windows-релиза](https://github.com/nikitazsaw/fWDTT/releases/tag/v22.0.0-build.20261218).

APK предназначен для Android 9 (API 28) и новее. Windows-пакеты x64 собраны без Authenticode-подписи. Проверяйте опубликованные SHA-256 перед установкой.

## Последние добавления и изменения

### Windows-клиент

- Переработана главная панель: добавлены показатели соединения и трафика, графики, карта маршрута и обновлённый статус подключения.
- Перестроена навигация по профилям, истории, трафику, качеству соединения, журналам и настройкам.
- Обновлены тема, компоновка и поведение окна для настольных экранов.
- Исправлено аварийное закрытие WinUI при переключении графиков: элементы легенды отсоединяются от прежнего контейнера перед повторным использованием.

### Android и общая сборка

- Сборка APK на Windows использует Android NDK для Windows вместо Linux-only Bash-обёртки.
- Android native-клиент Go собирается для ARM64, ARMv7 и x86_64; сборка также учитывает Linux/macOS NDK host toolchain.
- Проверки версий, серверного бинарника и protocol core libraries перенесены в Gradle-задачи, доступные на разных хост-платформах.
- Android-релиз включает универсальный APK и отдельные APK для поддерживаемых ABI.

### Сайт и серверная часть

- Добавлен адаптивный сайт с главной страницей, загрузками, FAQ, конфигурациями, подпиской, входом, аккаунтом и поддержкой.
- Добавлен Node.js backend с API аккаунтов, конфигураций и загрузок, обработкой подписок/платежей YooKassa и уведомлениями Telegram.
- Добавлены CSP и защитные HTTP-заголовки, проверка входных данных и тесты сайта, API, оплаты и уведомлений.

### Проверки

- Windows Release: сборка проходит; .NET-набор — 1705 пройдено, 84 пропущено.
- Сайт: 26 тестов пройдено.
- Android APK собраны для универсального варианта и трёх ABI. Android unit-тесты в текущей Windows-среде требуют исправления запуска Gradle test worker.
