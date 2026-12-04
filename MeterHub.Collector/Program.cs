using MeterHub.Collector;
using MeterHub.Data;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

// bind the "Collector" section of appsettings.json to CollectorOptions
builder.Services.Configure<CollectorOptions>(
    builder.Configuration.GetSection(CollectorOptions.Section));

builder.Services.AddDbContextFactory<MeterHubDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("MeterHub")));

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
