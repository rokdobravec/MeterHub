using MeterHub.Collector;
using MeterHub.Data;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDbContextFactory<MeterHubDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("MeterHub")));

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
