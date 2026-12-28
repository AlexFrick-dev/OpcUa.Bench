# Исследовать таймаут первой публикации SignalScheduler

**Статус** — открыто. Причина таймаута пока не установлена.

## Наблюдаемое поведение

В тесте [FirstWakeupPublishesOnlyCompletedWindowsInOneBatch](../../tests/OpcUa.Bench.Host.Tests/Scheduling/SignalSchedulerTests/PublicationTimingTests.cs#L213) после завершения `SetSignalsAsync` тест один раз продвигает часы через `FakeTimeProvider.Advance`. Иногда первая пачка не поступает за [5 секунд ожидания](../../tests/OpcUa.Bench.Host.Tests/Scheduling/SignalSchedulerTests/SchedulerTestBase.cs#L163). На [чтении пачки](../../tests/OpcUa.Bench.Host.Tests/Scheduling/SignalSchedulerTests/PublicationTimingTests.cs#L225) возникает `System.TimeoutException`.

| Сборка Release | Результат |
|---|---|
| `contract-analyzer-integration` (`3acc1bf`) | Таймаут при 99 мс, прошли 179 из 180 тестов. При повторном запуске прошли все 180. |
| `master` (`20108cf`) | При повторных прогонах тот же тест завершился по таймауту при 50 мс. |

Сбой воспроизводится и до интеграции ContractAnalyzer. В обоих случаях к моменту пробуждения завершилось одно окно публикации.

## Ожидаемое поведение

При интервале публикации 50 мс и шаге отсчётов 10 мс получатель должен получить ровно одну пачку с отсчётами всех завершённых окон. Дополнительное продвижение часов для получения пачки не требуется.

| Продвижение часов | Завершено окон | Отсчётов в пачке |
|---|---:|---:|
| 50 или 99 мс | 1 | 5 |
| 100, 130 или 149 мс | 2 | 10 |
| 150 мс | 3 | 15 |

## Как воспроизвести

Из корня репозитория собрать решение и повторить запуск всех шести вариантов теста. Сбой проявляется не при каждом запуске.

```powershell
dotnet build OpcUa.Bench.slnx -c Release
if ($LASTEXITCODE -ne 0) { throw 'Ошибка сборки' }
foreach ($attempt in 1..20) {
    Write-Output "Прогон $attempt"
    dotnet test OpcUa.Bench.slnx -c Release --no-build --filter "FullyQualifiedName~PublicationTimingTests.FirstWakeupPublishesOnlyCompletedWindowsInOneBatch"
    if ($LASTEXITCODE -ne 0) { break }
}
```

Если изолированные прогоны проходят, повторить запуск без `--filter`. Оба зафиксированных таймаута произошли при запуске полного набора тестов.

## Что проверить

1. Зафиксировать порядок [завершения команды](../../src/OpcUa.Bench.Host/Implementation/Scheduling/SignalScheduler.cs#L229), вызова `Advance`, [установки таймера](../../src/OpcUa.Bench.Host/Implementation/Scheduling/SignalScheduler.cs#L274) и первого вызова `Submit`.
2. Проверить продвижение часов до, во время и после установки таймера. [PublicationTimer](../../src/OpcUa.Bench.Host/Implementation/Scheduling/PublicationTimer.cs#L39-L50) повторно читает часы после `Change`, поэтому одного совпадения этих операций по времени недостаточно для вывода о причине сбоя.
3. Определить, где задерживается публикация, и проверить гипотезу с управляемым порядком выполнения операций.

## Критерии завершения

- Установлена причина таймаута и зафиксирован сценарий, воспроизводящий её до исправления.
- После исправления все шесть вариантов стабильно проходят отдельно и в полном наборе тестов с прежними проверками и таймаутом.
