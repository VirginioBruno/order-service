using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrderService.Domain.Entities;
using OrderService.Domain.Enums;
using OrderService.Infrastructure.Persistence;

namespace OrderService.Api.Infrastructure;

public sealed class BootstrapDataSeeder(
    OrderServiceDbContext dbContext,
    IConfiguration configuration,
    IPasswordHasher<string> passwordHasher,
    ILogger<BootstrapDataSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var email = configuration["BootstrapAdmin:Email"]?.Trim().ToLowerInvariant();
        var password = configuration["BootstrapAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;
        if (password.Length < 12)
            throw new InvalidOperationException("BootstrapAdmin:Password must contain at least 12 characters.");
        if (await dbContext.Customers.AnyAsync(customer => customer.Email == email, cancellationToken))
            return;

        var passwordHash = passwordHasher.HashPassword(email, password);
        dbContext.Customers.Add(Customer.Create(email, passwordHash, UserRole.Admin));
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Bootstrapped administrator account {Email}", email);
    }
}
