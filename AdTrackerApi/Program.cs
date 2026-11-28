using Microsoft.EntityFrameworkCore;
using AdTrackerApi.Data;
using AdTrackerApi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSingleton<EventQueue>();
builder.Services.AddHostedService<EventProcessorWorker>();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=adtracker.db"));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.MapControllers();

app.Run();