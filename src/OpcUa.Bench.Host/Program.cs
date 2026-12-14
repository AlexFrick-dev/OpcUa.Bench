using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Storage;

var builder = WebApplication.CreateBuilder(args);
var databasePath = Path.GetFullPath(builder.Configuration["Storage:Path"] ?? "Data/opcua-bench.db",
    builder.Environment.ContentRootPath);
var store = new SqliteConfigurationStore(databasePath);
store.Initialize();
builder.Services.AddSingleton<IConfigurationStore>(store);
builder.Services.AddSingleton<ISignalCatalog, SignalCatalog>();

var app = builder.Build();

app.UseFileServer();

app.Run();
