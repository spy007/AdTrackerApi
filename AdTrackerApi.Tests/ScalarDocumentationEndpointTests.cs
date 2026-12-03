using System.Net;
using AdTrackerApi.Controllers;
using AdTrackerApi.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using AdTrackerApi.Services;

namespace AdTrackerApi.Tests;

public sealed class ScalarDocumentationEndpointTests
{
    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task ScalarReference_IsAvailableOnlyInDevelopment(
        string environment,
        HttpStatusCode expectedStatusCode)
    {
        await using var factory = new ScalarApiFactory(environment);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/scalar/v1");

        Assert.Equal(expectedStatusCode, response.StatusCode);
        if (environment == "Development")
        {
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        }
    }
}

internal sealed class ScalarApiFactory(string environment) : WebApplicationFactory<CampaignsController>
{
    private readonly string _databaseName = $"ScalarApiTests-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMQ:UseInMemoryPublisher"] = "true"
            }));
        builder.ConfigureServices(services =>
        {
            RemoveEventProcessorWorker(services);
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
        });
    }

    private static void RemoveEventProcessorWorker(IServiceCollection services)
    {
        foreach (var registration in services
                     .Where(descriptor =>
                         descriptor.ServiceType == typeof(IHostedService) &&
                         descriptor.ImplementationType == typeof(EventProcessorWorker))
                     .ToArray())
        {
            services.Remove(registration);
        }
    }
}
