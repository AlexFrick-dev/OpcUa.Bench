# Интеграция ContractAnalyzer в opcua.bench

**Этап: Завершено по поручению Алекса**

## Цель

Подключить опубликованный пакет AlexFrick.ContractAnalyzer версии 0.2.0 к OpcUa.Bench.Host и включить проверку правил CT001–CT005, сохранив текущее публичное API и поведение приложения.

## Контекст и ограничения

- Проект хоста нацелен на .NET 10.
- В проекте пока нет NuGet.Config и каталогов Contracts / Implementation.
- Анализатор относит файлы к Contracts или Implementation по их пути. Части одного partial-типа должны сохранить одинаковые namespace и имя типа.
- В текущем коде есть первичные конструкторы в публичных типах и приватных вложенных помощниках. CT005 запрещает их в Implementation, включая непубличные типы.
- Публичный интерфейс или тип может остаться только в Contracts; в README анализатора указано, что такой тип не требует Implementation.
- Анализатор применяется к OpcUa.Bench.Host; тестовый проект не подключает пакет напрямую.
- Пакет подключается из опубликованного NuGet feed, описанного в README репозитория contract-analyzer; nuget.org сохраняется для остальных пакетов.
- Один публичный тип верхнего уровня размещается в отдельном файле. Вложенные приватные помощники остаются рядом с содержащим их типом.
- Не менять поведение приложения и публичные сигнатуры без отдельного согласования.

## Согласованные решения

- Использовать AlexFrick.ContractAnalyzer версии 0.2.0 и опубликованный feed.
- Добавить корневой `NuGet.Config`: пакет `AlexFrick.ContractAnalyzer` направлять в feed `contracts`, остальные пакеты — в nuget.org.
- Ограничить непосредственное подключение анализатора проектом OpcUa.Bench.Host.
- Указать `PrivateAssets="all"`, чтобы анализатор не переходил в проекты, ссылающиеся на хост.
- Подготовить проект к выполнению всех правил CT001–CT005, а не только добавить ссылку на пакет.
- Зеркально сохранить доменную структуру подпапок в Contracts и Implementation. Слова Contracts и Implementation в namespace не добавлять; существующий namespace сохранять в обеих частях.
- Разнести несколько публичных типов верхнего уровня из одного файла: каждому типу назначить отдельный файл.
- Переносить публичный тип вместе с парным контрактным partial-объявлением, затем собирать хост перед следующим небольшим пакетом переноса.
- Позиционные записи можно объявлять только в Contracts, если отдельная реализация не нужна. Если реализация нужна, первичное объявление записи остаётся в Contracts, а парная partial-запись в Implementation не содержит первичного конструктора.

## Карта типов

Целевые пути ниже относительны к src/OpcUa.Bench.Host. Карта составлена по текущему коду и согласована с Алексом. Для парных типов файлы в Contracts и Implementation должны объявлять один и тот же namespace и тип. Типы без отдельной реализации оставлены только в Contracts.

| Тип | Текущий файл | Contracts | Implementation | Основание |
|---|---|---|---|---|
| SignalGrid | Signals/SignalGrid.cs | Signals/SignalGrid.cs | Signals/SignalGrid.cs | Проверка инвариантов конструктора и вычисление SampleCount. |
| SignalDataType | Signals/SignalValue.cs | Signals/SignalDataType.cs | — | Перечисление данных контракта. |
| SignalValue | Signals/SignalValue.cs | Signals/SignalValue.cs | Signals/SignalValue.cs | Публичные фабрики и преобразования значений. |
| SignalDefinition | Signals/SignalDefinition.cs | Signals/SignalDefinition.cs | Signals/SignalDefinition.cs | Проверка согласованности настроек сигнала. |
| SignalSelection | Signals/SignalSelection.cs | Signals/SignalSelection.cs | Signals/SignalSelection.cs | Публичное поведение выбора сигналов и папок. |
| SignalName | Signals/SignalName.cs | Signals/SignalName.cs | Signals/SignalName.cs | Публичный разбор и представление имени. |
| SignalWaveform | Signals/SignalWaveform.cs | Signals/SignalWaveform.cs | — | Позиционная запись-снимок данных. |
| IWaveformChangeSet | Signals/IWaveformChangeSet.cs | Signals/IWaveformChangeSet.cs | — | Интерфейс контракта. |
| WaveformChangeSet | Signals/WaveformChangeSet.cs | Signals/WaveformChangeSet.cs | Signals/WaveformChangeSet.cs | Реализация снимка и фильтрации форм. |
| ISignalCatalog | Signals/ISignalCatalog.cs | Signals/ISignalCatalog.cs | — | Интерфейс контракта. |
| SignalCatalog | Signals/SignalCatalog.cs | Signals/SignalCatalog.cs | Signals/SignalCatalog.cs | Координация хранилища и событий формы. |
| SignalSourceDefinition | Signals/Sources/SignalSourceDefinition.cs | Signals/Sources/SignalSourceDefinition.cs | — | Абстрактный публичный тип модели. |
| ConstantSourceDefinition | Signals/Sources/SignalSourceDefinition.cs | Signals/Sources/ConstantSourceDefinition.cs | Signals/Sources/ConstantSourceDefinition.cs | Позиционная запись параметров источника и реализация свойства DataType. |
| PeriodicSourceDefinition | Signals/Sources/SignalSourceDefinition.cs | Signals/Sources/PeriodicSourceDefinition.cs | Signals/Sources/PeriodicSourceDefinition.cs | Проверка диапазона циклов и общие свойства периодических источников. |
| SineSourceDefinition | Signals/Sources/SignalSourceDefinition.cs | Signals/Sources/SineSourceDefinition.cs | — | Позиционная запись параметров источника. |
| SawSourceDefinition | Signals/Sources/SignalSourceDefinition.cs | Signals/Sources/SawSourceDefinition.cs | — | Позиционная запись параметров источника. |
| InterpolationMode | Signals/Sources/ManualSourceDefinition.cs | Signals/Sources/InterpolationMode.cs | — | Перечисление данных контракта. |
| ManualSourceDefinition | Signals/Sources/ManualSourceDefinition.cs | Signals/Sources/ManualSourceDefinition.cs | Signals/Sources/ManualSourceDefinition.cs | Проверка исходных точек и режима интерполяции. |
| ISampleSource | Signals/Sources/ISampleSource.cs | Signals/Sources/ISampleSource.cs | — | Интерфейс контракта. |
| ISampleSourceFactory | Signals/Sources/ISampleSourceFactory.cs | Signals/Sources/ISampleSourceFactory.cs | — | Интерфейс контракта. |
| SampleSourceFactory | Signals/Sources/SampleSourceFactory.cs | Signals/Sources/SampleSourceFactory.cs | Signals/Sources/SampleSourceFactory.cs | Создание источников и вычисление отсчётов. |
| IConfigurationStore | Storage/IConfigurationStore.cs | Storage/IConfigurationStore.cs | — | Интерфейс контракта. |
| SqliteConfigurationStore | Storage/SqliteConfigurationStore.cs | Storage/SqliteConfigurationStore.cs | Storage/SqliteConfigurationStore.cs | Реализация хранения конфигураций. |
| SignalScheduler | Scheduling/SignalScheduler.cs | Scheduling/SignalScheduler.cs | Scheduling/SignalScheduler.cs | Планирование публикаций и управление worker. |
| SignalSchedule | Scheduling/SignalSchedule.cs | Scheduling/SignalSchedule.cs | Scheduling/SignalSchedule.cs | Расчёт сроков и передача отсчётов. |
| SignalSample | Scheduling/SignalSample.cs | Scheduling/SignalSample.cs | — | Позиционная запись отсчёта. |
| PublicationTimer | Scheduling/PublicationTimer.cs | Scheduling/PublicationTimer.cs | Scheduling/PublicationTimer.cs | Управление таймером публикации. |
| PublicationClock | Scheduling/PublicationClock.cs | Scheduling/PublicationClock.cs | Scheduling/PublicationClock.cs | Публичные часы и создание таймера. |
| ISignalScheduler | Scheduling/ISignalScheduler.cs | Scheduling/ISignalScheduler.cs | — | Интерфейс контракта. |
| ISampleBatchSink | Scheduling/ISampleBatchSink.cs | Scheduling/ISampleBatchSink.cs | — | Интерфейс контракта. |
| ServerFault | OpcUa/ServerFaultChannel.cs | OpcUa/ServerFault.cs | — | Позиционная запись события отказа. |
| ServerFaultChannel | OpcUa/ServerFaultChannel.cs | OpcUa/ServerFaultChannel.cs | OpcUa/ServerFaultChannel.cs | Канал отказов и публичное чтение. |
| OpcUaServerState | OpcUa/OpcUaServerStatus.cs | OpcUa/OpcUaServerState.cs | — | Перечисление данных контракта. |
| OpcUaServerStatus | OpcUa/OpcUaServerStatus.cs | OpcUa/OpcUaServerStatus.cs | — | Позиционная запись состояния сервера. |
| OpcUaServerController | OpcUa/OpcUaServerController.cs | OpcUa/OpcUaServerController.cs | OpcUa/OpcUaServerController.cs | Управление жизненным циклом сервера. |
| OpcUaServerConfiguration | OpcUa/OpcUaServerConfiguration.cs | OpcUa/OpcUaServerConfiguration.cs | — | Позиционная запись конфигурации сервера. |
| IOpcUaServerManager | OpcUa/IOpcUaServerManager.cs | OpcUa/IOpcUaServerManager.cs | — | Интерфейс контракта. |
| IOpcUaServerInstance | OpcUa/IOpcUaServerFactory.cs | OpcUa/IOpcUaServerInstance.cs | — | Интерфейс контракта; вынести в отдельный файл. |
| IOpcUaServerFactory | OpcUa/IOpcUaServerFactory.cs | OpcUa/IOpcUaServerFactory.cs | — | Интерфейс контракта. |

### Внутренние типы и первичные конструкторы

Следующие первичные конструкторы находятся во вложенных приватных помощниках, которые будут в Implementation. CT005 распространяется и на них; заменить синтаксис без изменения их внутреннего поведения:

- SampleSourceFactory.Direct, Previous, Linear, Constant, Sine и Saw.
- SignalScheduler.ScheduledPublication.
- ServerFaultChannel.Sink.
- SignalSourceJson.Manual<T>.
- Публичные конструкторы SignalCatalog и PublicationClock оформить как partial constructors: объявление сигнатуры в Contracts, тело в Implementation. Целевая версия C# 14 поддерживает partial constructors.

SignalSourceJson остаётся внутренним типом Implementation/Storage. Program.cs содержит top-level composition и не образует публичный тип для этой карты.

## Пункты

1. [x] Настроить пакетный источник и ссылку на анализатор в проекте хоста. Результат: пакет версии 0.2.0 восстанавливается как анализатор, nuget.org остаётся доступен, пакет не становится транзитивной runtime-зависимостью.
2. [x] Разделить файлы с несколькими публичными типами и перенести типы по согласованной карте. Результат: у каждого публичного типа верхнего уровня свой файл; подпапки доменов зеркальны в Contracts и Implementation; namespace сохраняются; хост компилируется после каждой пары или небольшого пакета переноса.
3. [x] Адаптировать реализации к CT001–CT005. Результат: в Implementation нет первичных конструкторов, публичные сигнатуры и поведение сохранены, анализатор не выдаёт ошибок.
4. [x] Обновить README проекта. Результат: описаны подключение анализатора и необходимый NuGet feed.
5. [x] Проверить интеграцию. Результат: сборка проходит без CT001–CT005, существующие тесты проходят.

## Проверка и завершение

- После каждой доменной группы: `dotnet build src/OpcUa.Bench.Host/OpcUa.Bench.Host.csproj --no-restore` и `dotnet test tests/OpcUa.Bench.Host.Tests/OpcUa.Bench.Host.Tests.csproj --no-build --no-restore` — успешно, 180 тестов проходят.
- Финальная проверка: `dotnet restore OpcUa.Bench.slnx`, `dotnet build OpcUa.Bench.slnx` и `dotnet test OpcUa.Bench.slnx`.
- В выводе финальной сборки диагностик CT001–CT005 нет; результаты указаны в разделе «Итоги».

## Итоги

Работа выполнена в ветке `contract-analyzer-integration` по прямому поручению Алекса. Типы перенесены группами с отдельной сборкой и тестированием перед каждым коммитом. README обновлён. TODO оставлен; слияние в другую ветку не выполнялось.

### Результаты проверки

- `dotnet restore OpcUa.Bench.slnx` — успешно.
- `dotnet build OpcUa.Bench.slnx` — успешно, 0 предупреждений и 0 ошибок; диагностик CT001–CT005 нет.
- `dotnet test OpcUa.Bench.slnx` — один запуск завершился таймаутом одного сценария `PublicationTimingTests` (179/180); отдельный повтор сценария прошёл (6/6), следующий полный запуск прошёл (180/180).

### Коммиты групп

- `b0faec2` — подключение ContractAnalyzer и NuGet feed.
- `18b6769` — базовые модели сигналов.
- `28f66e6` — каталог сигналов и изменения форм.
- `045e348` — модели и фабрика источников.
- `a927457` — расписание и планировщик.
- `ead0c3b` — хранилище и сериализация.
- `39c25fb` — OPC UA модели и контроллер.

## Ревью интеграции ContractAnalyzer

Проверены 9 коммитов ветки `contract-analyzer-integration` от `master` (`20108cf`) до `3acc1bf`.

**Блокирующих замечаний нет.** Пункты 1–4 исправлены. До слияния рекомендую закрыть пункт 7.

### 1. Повторный boxing при чтении WaveformChangeSet.SignalIds

`28f66e6` · [WaveformChangeSet.cs, строки 8–16](../src/OpcUa.Bench.Host/Implementation/Signals/WaveformChangeSet.cs#L8-L16)

**Исправлено.** Поле `signalIds` снова имеет тип `IReadOnlyList<Guid>`. Конструктор создаёт неизменяемый массив и один раз упаковывает его при присваивании полю. Геттер возвращает сохранённую ссылку. Публичная сигнатура и разделение на `Contracts` и `Implementation` сохранены.

После замены автосвойства полем типа `ImmutableArray<Guid>` каждое чтение свойства заново упаковывало структуру в объект без копирования элементов. В [планировщике](../src/OpcUa.Bench.Host/Implementation/Scheduling/SignalScheduler.cs#L106) свойство читается один раз за обработку изменения. Лишние выделения памяти возникали при повторных чтениях одного снимка.

**Проверка.** Для непустого снимка `ReferenceEquals(set.SignalIds, set.SignalIds)` до исправления вернуло `false`, после исправления — `true`, как в `master`. Идентификатор сигнала сохранился. В Release прошли все 180 тестов.

### 2. Часть публичного контракта видна только в Implementation

`28f66e6`

**Исправлено.** После обновления `AlexFrick.ContractAnalyzer` до `0.3.0` анализатор выявил одно нарушение CT006 и восемь нарушений CT007.

- **CT006.** Событие [SignalCatalog.WaveformsChanged](../src/OpcUa.Bench.Host/Contracts/Signals/SignalCatalog.cs#L7) объявлено в `Contracts` как `partial event`. В [реализации](../src/OpcUa.Bench.Host/Implementation/Signals/SignalCatalog.cs#L12-L18) аксессоры `add` и `remove` передают подписки приватному событию.
- **CT007.** Объявление `IWaveformChangeSet` перенесено в [контракт WaveformChangeSet](../src/OpcUa.Bench.Host/Contracts/Signals/WaveformChangeSet.cs#L3). У семи других публичных типов удалены дублирующие списки базовых типов из `Implementation`.

**Проверка.** Полная сборка Release с анализатором прошла без ошибок и предупреждений. Прошли все 180 тестов. Отдельно на `SignalCatalog` с SQLite проверены отписка через класс и интерфейс, а также вызов следующего подписчика после исключения в предыдущем обработчике.

### 3. Приватные вложенные типы в Contracts

`045e348`, `a927457`, `ead0c3b`, `39c25fb`

**Исправлено.** Все девять приватных вложенных типов теперь объявлены целиком в `Implementation`. Из [контракта SampleSourceFactory](../src/OpcUa.Bench.Host/Contracts/Signals/Sources/SampleSourceFactory.cs) убраны шесть [классов источников](../src/OpcUa.Bench.Host/Implementation/Signals/Sources/SampleSourceFactory.cs#L23). Так же перенесены [ScheduledPublication](../src/OpcUa.Bench.Host/Implementation/Scheduling/SignalScheduler.cs#L308), [Sink](../src/OpcUa.Bench.Host/Implementation/OpcUa/ServerFaultChannel.cs#L17) и [`Manual<T>`](../src/OpcUa.Bench.Host/Implementation/Storage/SignalSourceJson.cs#L16).

Правила CT001–CT003 оставили без изменений. Приватные типы используют первичные конструкторы, разрешённые CT005 в версии 0.3.0. Методы `ISampleSource.GetValue` и `ISampleBatchSink.Submit` реализованы явно.

**Проверка.** В `Contracts` больше нет объявлений с модификатором `private`. Полная сборка Release с анализатором прошла без ошибок и предупреждений. Прошли все 180 тестов.

### 4. Реализации override в Contracts

`18b6769`, `045e348`

**Исправлено.** В `Contracts` остались только объявления `override partial`. В `Implementation` перенесены тела [SignalName.ToString()](../src/OpcUa.Bench.Host/Implementation/Signals/SignalName.cs#L49) и геттеров `DataType` у [ManualSourceDefinition](../src/OpcUa.Bench.Host/Implementation/Signals/Sources/ManualSourceDefinition.cs#L14), [PeriodicSourceDefinition](../src/OpcUa.Bench.Host/Implementation/Signals/Sources/PeriodicSourceDefinition.cs#L9) и [ConstantSourceDefinition](../src/OpcUa.Bench.Host/Implementation/Signals/Sources/ConstantSourceDefinition.cs#L5).

**Проверка.** Сборка Release с анализатором прошла без ошибок и предупреждений, все 180 тестов прошли. Отдельно проверены вызов `ToString()` через `object` и чтение `DataType` через `SignalSourceDefinition` для постоянного, синусоидального, пилообразного и ручного источников.

### 5. Нестабильный тест первого пробуждения планировщика

[PublicationTimingTests.cs, строка 225](../tests/OpcUa.Bench.Host.Tests/Scheduling/SignalSchedulerTests/PublicationTimingTests.cs#L225) · `FirstWakeupPublishesOnlyCompletedWindowsInOneBatch`

| Прогон Release | Результат |
|---|---|
| Ветка, первый запуск | 179/180, таймаут ожидания пачки при 99 мс |
| Ветка, повторный запуск | 180/180 |
| `master`, повторные запуски | Тот же таймаут воспроизведён при 50 мс |

Сбой воспроизводится до интеграции анализатора. Причина пока не установлена.

**Предложение.** Вынести исследование в отдельную задачу. Проверить порядок завершения `SetSignalsAsync`, установки таймера и вызова `FakeTimeProvider.Advance`.

### 6. Промежуточные прогоны могли использовать предыдущую DLL хоста

`3acc1bf` · [Проверка и завершение](#проверка-и-завершение)

После каждой группы изменений собирали только хост, затем запускали тестовый проект с `--no-build`. Сборка хоста сама по себе не обновляет копию его DLL в выходном каталоге тестового проекта. Поэтому эти прогоны не подтверждают работоспособность каждого промежуточного коммита. Итоговую версию проверили после сборки всего решения.

**Предложение.** После восстановления пакетов запускать `dotnet test OpcUa.Bench.slnx --no-restore` для каждой группы изменений. Если нужен отдельный шаг сборки, собирать всё решение перед `dotnet test --no-build`.

### 7. Завершённый план остался в TODO

`3acc1bf` · [Итоги](#итоги) · [Правила репозитория](../AGENTS.md#L36)

План отмечен как завершённый. По правилам репозитория его удаляют последним коммитом задачи.

**Предложение.** После обсуждения перенести открытые вопросы в отдельные задачи, а полезные итоги проверки сохранить в описании PR. Затем удалить завершённый план.

### Что проверено

- Решение собрано в Release. Сравнение DLL показало 40 экспортируемых типов и 356 записей в каждой сборке. Различий в проверенных сигнатурах нет.
- В отдельной копии хоста намеренно нарушены все пять правил. Анализатор выдал ожидаемые ошибки CT001–CT005.
- Пакет анализатора присутствует только в зависимостях сборки хоста. В зависимостях тестового проекта и в `OpcUa.Bench.Host.deps.json` он отсутствует.
- `git diff --check master...HEAD` прошёл без замечаний.
- Использовался локальный кеш NuGet. Доступность опубликованного источника с пустым кешем не проверялась.

## Журнал изменений

- 2026-12-28 — fix(analyzers): обновить ContractAnalyzer до 0.3.0 и устранить нарушения CT006 и CT007
- 2026-12-28 — fix(contracts): перенести приватные вложенные типы в Implementation
- 2026-12-28 — fix(contracts): перенести тела переопределённых членов в Implementation
