# TODO — открытые вопросы по планировщику сигналов

Связанные тесты — [расписание публикаций](Scheduling/SignalSchedulerTests/PublicationTimingTests.cs), [доставка получателям](Scheduling/SignalSchedulerTests/SinkDeliveryTests.cs), [замена наборов назначений](Scheduling/SignalSchedulerTests/SetSignalsBatchTests.cs) и [отмена замены назначений](Scheduling/SignalSchedulerTests/SetSignalsCancellationTests.cs).

[Спецификация пакетного изменения публикаций](../../doc/specs/scheduler/signal-changes.md) описывает подключение и отключение получателей, применение и отмену изменений. В ней приведены примеры первой пачки, смены формы, временных параметров и типа данных.

## Архитектура планировщика

- [ ] Нужна ли общая `PriorityQueue` на всё приложение или стоит распределить расписания сигналов по нескольким очередям?
- [ ] Сколько независимых циклов планирования и таймеров нужно?

## Производительность и отказоустойчивость

[Открытые вопросы по производительности и отказоустойчивости](../../doc/specs/scheduler/open-questions.md) собраны рядом со спецификацией планировщика.
