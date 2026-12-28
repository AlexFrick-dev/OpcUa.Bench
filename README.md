# OpcUa.Bench

OpcUa.Bench — стенд для испытания OPC UA-клиентов на синтетических данных. Через веб-интерфейс пользователь задаёт форму, шаг отсчётов и период передачи аналоговых, дискретных и целочисленных сигналов.

Стенд запускает OPC UA-серверы на отдельных портах. Для каждого сервера пользователь выбирает сигналы или целые папки, настраивает параметры уведомлений и управляет запуском и остановкой. Подключённые клиенты получают значения выбранных сигналов через подписки OPC UA.

## Стек

- **.NET 10 и ASP.NET Core** — хост и HTTP API.
- **OPC Foundation UA-.NETStandard SDK 2.0.3** — OPC UA-серверы и испытательный клиент.
- **React, TypeScript и Vite** — веб-интерфейс и его сборка.
- **SQLite** — локальное хранение сигналов и конфигураций серверов.

## Анализатор контрактов

Проект хоста подключает `AlexFrick.ContractAnalyzer` версии `0.2.0` для проверки правил CT001–CT005. Публичные объявления находятся в `src/OpcUa.Bench.Host/Contracts`, реализации — в `src/OpcUa.Bench.Host/Implementation`. Доменные подпапки и пространства имён в этих каталогах совпадают.

Корневой `NuGet.Config` добавляет опубликованный feed анализатора `https://alexfrick-dev.github.io/contract-analyzer/index.json` под именем `contracts`, сохраняя `nuget.org` для остальных пакетов. Сопоставление источников направляет `AlexFrick.ContractAnalyzer` только в `contracts`, прочие пакеты — в `nuget.org`. Ссылка на пакет задана только в `OpcUa.Bench.Host.csproj` с `PrivateAssets="all"`.

Проверить интеграцию можно командами:

```sh
dotnet restore OpcUa.Bench.slnx
dotnet build OpcUa.Bench.slnx
dotnet test OpcUa.Bench.slnx
```

## База конфигурации

При первом запуске хост создаёт базу SQLite в `Data/opcua-bench.db` относительно корневого каталога хоста. При запуске через `dotnet run --project src/OpcUa.Bench.Host` файл находится в `src/OpcUa.Bench.Host/Data/`.

Другой путь к файлу можно задать параметром `Storage:Path` или переменной окружения `Storage__Path`. При повторном запуске хост использует существующую базу.

## Архитектура

- [C4-диаграмма контейнеров](doc/architecture/c4-containers.md)
- [C4-диаграмма компонентов хоста](doc/architecture/c4-components.md)
