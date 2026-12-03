using Microsoft.EntityFrameworkCore;
using AdTrackerApi.Data;
using AdTrackerApi.Services;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.Configure<RabbitMqSettings>(builder.Configuration.GetSection("RabbitMQ"));
var useInMemoryPublisher = builder.Environment.IsEnvironment("Testing") ||
    builder.Configuration.GetValue<bool>("RabbitMQ:UseInMemoryPublisher");
if (useInMemoryPublisher)
{
    builder.Services.AddSingleton<IAdEventPublisher, InMemoryAdEventPublisher>();
}
else
{
    builder.Services.AddSingleton<IAdEventPublisher, RabbitMqEventPublisher>();
}
if (!useInMemoryPublisher)
{
    builder.Services.AddHostedService<EventProcessorWorker>();
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (dbContext.Database.IsRelational())
    {
        await dbContext.Database.MigrateAsync();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.MapControllers();

app.Run();