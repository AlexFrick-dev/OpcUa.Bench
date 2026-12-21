using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

var timeProvider = TimeProvider.System;
var publicationClock = new PublicationClock(timeProvider);
var builder = WebApplication.CreateBuilder(args);
var databasePath = Path.GetFullPath(builder.Configuration["Storage:Path"] ?? "Data/opcua-bench.db",
    builder.Environment.ContentRootPath);
var store = new SqliteConfigurationStore(databasePath);
store.Initialize();
builder.Services.AddSingleton<IConfigurationStore>(store);
builder.Services.AddSingleton<ISignalCatalog, SignalCatalog>();
builder.Services.AddSingleton(timeProvider);
builder.Services.AddSingleton(publicationClock);
builder.Services.AddSingleton<ISampleSourceFactory, SampleSourceFactory>();
builder.Services.AddSingleton<ISignalScheduler, SignalScheduler>();
builder.Services.AddSingleton<ServerPublications>();
builder.Services.AddSingleton<ServerFaultChannel>();

var app = builder.Build();

app.UseFileServer();

app.Run();
