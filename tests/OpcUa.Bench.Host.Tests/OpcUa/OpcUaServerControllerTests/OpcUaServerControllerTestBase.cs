using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerControllerTests;

/// <summary>
/// Проверяет управление экземпляром OPC UA-сервера при запуске, остановке и удалении.
///
/// Контроллер назначает планировщику выбранные сигналы после готовности сервера и дожидается
/// завершения передач перед освобождением нод. Ошибки и устаревшие faults не останавливают другой экземпляр.
/// </summary>
public abstract class OpcUaServerControllerTestBase : IAsyncLifetime
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");
    protected readonly SqliteConfigurationStore store;
    protected readonly SignalDefinition signal = new(Guid.NewGuid(), SignalName.Parse("Ток"),
        new SignalGrid(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10)),
        TimeSpan.FromMilliseconds(50), new ConstantSourceDefinition(1));
    protected readonly OpcUaServerConfiguration configuration;
    protected readonly ServerFaultChannel faults = new();
    protected readonly Factory factory = new();
    protected readonly SignalSchedulerMock schedulerMock = new();
    protected readonly OpcUaServerController controller;

    protected OpcUaServerControllerTestBase()
    {
        store = new SqliteConfigurationStore(Path.Combine(directory.FullName, "test.db"));
        store.Initialize();
        configuration = new(Guid.NewGuid(), 4840, 100, 100, new([signal.Id], []));
        controller = new OpcUaServerController(configuration.Id, new SignalCatalog(store), factory,
            schedulerMock, faults, TimeProvider.System);
    }

    public Task InitializeAsync() => store.SaveSignalAsync(signal, default);

    public Task DisposeAsync()
    {
        directory.Delete(recursive: true);
        return Task.CompletedTask;
    }

    protected sealed class Factory : IOpcUaServerFactory
    {
        public List<Server> Servers { get; } = [];
        public Task Ready { get; set; } = Task.CompletedTask;

        public async Task<IOpcUaServerInstance> StartAsync(OpcUaServerConfiguration configuration,
            IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken)
        {
            await Ready.WaitAsync(cancellationToken);
            var server = new Server();
            Servers.Add(server);
            return server;
        }
    }

    protected sealed class Server : IOpcUaServerInstance
    {
        public int Calls;
        public bool Disposed { get; private set; }

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            Interlocked.Increment(ref Calls);
            throw new InvalidOperationException("Ошибка публикации");
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    protected sealed class SignalSchedulerMock : ISignalScheduler
    {
        public ISampleBatchSink Destination { get; private set; } = null!;
        public Task Drain { get; set; } = Task.CompletedTask;
        public bool FailAssignment { get; set; }
        public List<(ISampleBatchSink Sink, Guid[] SignalIds)> SetSignalsCalls { get; } = [];

        public Task SetSignalsAsync(
            ISampleBatchSink sink, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            SetSignalsCore(sink, signalIds);

        private Task SetSignalsCore(ISampleBatchSink sink, IReadOnlyList<Guid> signalIds)
        {
            var call = (sink, signalIds.ToArray());
            SetSignalsCalls.Add(call);
            if (signalIds.Count == 0)
                return Drain;

            if (FailAssignment)
                throw new InvalidOperationException("Ошибка назначения сигналов.");

            Destination = sink;
            return Task.CompletedTask;
        }
    }
}
