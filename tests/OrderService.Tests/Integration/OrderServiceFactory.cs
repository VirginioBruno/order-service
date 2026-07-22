using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderService.Domain.Entities;
using OrderService.Domain.Enums;
using OrderService.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace OrderService.Tests.Integration;

public sealed class OrderServiceFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@orderservice.test";
    public const string AdminPassword = "AdminPassword123!";
    private const string JwtKey = "integration-test-key-with-at-least-32-bytes";

    private PostgreSqlContainer? _container;
    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        _connectionString = Environment.GetEnvironmentVariable("ORDERSERVICE_TEST_CONNECTION_STRING") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            _container = new PostgreSqlBuilder()
                .WithImage("postgres:17-alpine")
                .WithDatabase("orderservice_test")
                .WithUsername("orderservice")
                .WithPassword("orderservice")
                .Build();
            await _container.StartAsync();
            _connectionString = _container.GetConnectionString();
        }

        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderServiceDbContext>();
        await dbContext.Database.EnsureDeletedAsync();
        await dbContext.Database.MigrateAsync();

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<string>>();
        dbContext.Customers.Add(Customer.Create(
            AdminEmail,
            hasher.HashPassword(AdminEmail, AdminPassword),
            UserRole.Admin));
        await dbContext.SaveChangesAsync();
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:OrderServiceDb"] = _connectionString,
                ["Jwt:Key"] = JwtKey,
                ["Database:MigrateOnStartup"] = "false"
            }));
        builder.UseEnvironment("Testing");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IntegrationCollection : ICollectionFixture<OrderServiceFactory>
{
    public const string Name = "Order service integration";
}
