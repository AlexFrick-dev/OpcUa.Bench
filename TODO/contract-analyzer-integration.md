# Интеграция ContractAnalyzer в opcua.bench

**Этап: Работа над пунктом 1**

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
- Ограничить непосредственное подключение анализатора проектом OpcUa.Bench.Host.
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
| ConstantSourceDefinition | Signals/Sources/SignalSourceDefinition.cs | Signals/Sources/ConstantSourceDefinition.cs | — | Позиционная запись параметров источника. |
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

1. [ ] Настроить пакетный источник и ссылку на анализатор в проекте хоста. Результат: пакет версии 0.2.0 восстанавливается как анализатор, nuget.org остаётся доступен, пакет не становится транзитивной runtime-зависимостью.
2. [ ] Разделить файлы с несколькими публичными типами и перенести типы по согласованной карте. Результат: у каждого публичного типа верхнего уровня свой файл; подпапки доменов зеркальны в Contracts и Implementation; namespace сохраняются; хост компилируется после каждой пары или небольшого пакета переноса.
3. [ ] Адаптировать реализации к CT001–CT005. Результат: в Implementation нет первичных конструкторов, публичные сигнатуры и поведение сохранены, анализатор не выдаёт ошибок.
4. [ ] Обновить README проекта. Результат: описаны подключение анализатора и необходимый NuGet feed.
5. [ ] Проверить интеграцию. Результат: сборка проходит без CT001–CT005, существующие тесты проходят.

## Проверка и завершение

- После каждого шага переноса: dotnet build src/OpcUa.Bench.Host/OpcUa.Bench.Host.csproj
- После завершения: dotnet build OpcUa.Bench.slnx
- После завершения: dotnet test OpcUa.Bench.slnx
- Убедиться в выводе сборки, что CT001–CT005 не зарегистрированы.
- Отметить пункт выполненным после явной приёмки Алекса; после принятия всех пунктов предложить удалить TODO.

## Продолжение после паузы

Карта согласована. Текущий пункт 1 — настроить NuGet feed и ссылку на пакет в проекте хоста. Реализацию не начинать без отдельной команды Алекса.
