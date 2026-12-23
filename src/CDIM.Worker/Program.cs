using CDIM.Infrastructure;
using CDIM.Infrastructure.Services;
using CDIM.Worker;

// CDIM Pickup Service
// Runs the scheduled SFTP pickup + file-processing job as a Windows service: it starts with Windows
// and works whether or not the website is running. The job itself is in PickupWorker.cs.

var builder = Host.CreateApplicationBuilder(args);

// run as a Windows service (also runs fine as a console app for testing)
builder.Services.AddWindowsService(o => o.ServiceName = "CDIM Pickup Service");

// text log file (open it in Notepad): <service folder>\Logs\CDIM-Service-yyyy-MM-dd.log
// optional settings:  "ServiceLog": { "Folder": "D:\\CDIM\\Logs", "KeepDays": 30 }
builder.Logging.AddProvider(new FileLoggerProvider(
    builder.Configuration["ServiceLog:Folder"],
    builder.Configuration.GetValue("ServiceLog:KeepDays", 30)));

// services used by the processing engine
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();

string connectionString = builder.Configuration.GetConnectionString("CdimDb")
    ?? throw new InvalidOperationException("Connection string 'CdimDb' is missing from appsettings.json.");

// registers the repositories and services (CDIM.Infrastructure)
builder.Services.AddCdimServices(connectionString);

// AddCdimServices also registers the website's own copy of the job; this service uses PickupWorker instead
var webJob = builder.Services.FirstOrDefault(d =>
    d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(PickupHostedService));
if (webJob != null) builder.Services.Remove(webJob);

builder.Services.AddHostedService<PickupWorker>();

await builder.Build().RunAsync();
