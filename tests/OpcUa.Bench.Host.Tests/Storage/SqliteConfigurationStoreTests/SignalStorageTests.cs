using Microsoft.Data.Sqlite;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Storage.SqliteConfigurationStoreTests;

public sealed class SignalStorageTests : SqliteConfigurationStoreTestBase
{
    [Fact]
    public async Task ReopeningPreservesEverySourceAndIndependentTimeSteps()
    {
        var step = TimeSpan.FromTicks(15);
        SignalDefinition[] signals =
        [
            Signal("Цех.Давление[12]"),
            Signal("Цех.Синус", new SineSourceDefinition(3.2, -1.5, 6)),
            Signal("Цех.Пила", new SawSourceDefinition(7.5, 0.1, 3, Descending: true)),
            Signal("Цех.Уровень", new ManualSourceDefinition(step,
                [SignalValue.From(-2.25), SignalValue.From(Math.PI)], InterpolationMode.Linear)),
            Signal("Цех.Пуск", new ManualSourceDefinition(step, [SignalValue.From(true), SignalValue.From(false)])),
            Signal("Цех.Режим", new ManualSourceDefinition(step,
                [SignalValue.From(int.MinValue), SignalValue.From(int.MaxValue)]))
        ];
        foreach (var signal in signals)
            await store.SaveSignalAsync(signal, default);

        var loaded = (await OpenStore().LoadSignalsAsync(default)).ToDictionary(s => s.Id);
        Assert.Equal(signals.Length, loaded.Count);
        foreach (var signal in signals)
        {
            var actual = loaded[signal.Id];
            Assert.Equal(signal.Name, actual.Name);
            Assert.Equal(signal.Grid, actual.Grid);
            Assert.Equal(signal.SubmitInterval, actual.SubmitInterval);
            if (signal.Source is ManualSourceDefinition manual)
            {
                var source = Assert.IsType<ManualSourceDefinition>(actual.Source);
                Assert.Equal(manual.PointStep, source.PointStep);
                Assert.Equal(manual.Interpolation, source.Interpolation);
                Assert.Equal<SignalValue>(manual.Points, source.Points);
            }
            else
                Assert.Equal(signal.Source, actual.Source);
        }
    }

    [Fact]
    public async Task FullNamesAreUniqueIgnoringCaseIncludingCyrillic()
    {
        var signal = Signal("Цех.Давление[12]");
        await store.SaveSignalAsync(signal, default);
        var duplicate = Signal("цех.ДАВЛЕНИЕ[12]");
        var error = await Assert.ThrowsAsync<SqliteException>(() => store.SaveSignalAsync(duplicate, default));
        Assert.Equal(2067, error.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_UNIQUE

        var renamed = Signal("ЦЕХ.давление[12]", id: signal.Id);
        await store.SaveSignalAsync(renamed, default);
        Assert.Equal(renamed, Assert.Single(await store.LoadSignalsAsync(default)));
    }
}
