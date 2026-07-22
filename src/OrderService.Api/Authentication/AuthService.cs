using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderService.Api.Contracts;
using OrderService.Api.Exceptions;
using OrderService.Domain.Entities;
using OrderService.Infrastructure.Persistence;

namespace OrderService.Api.Authentication;

public sealed class AuthService(
    OrderServiceDbContext dbContext,
    IPasswordHasher<string> passwordHasher,
    JwtTokenService tokenService)
{
    public async Task RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await dbContext.Customers.AnyAsync(customer => customer.Email == email, cancellationToken))
            throw new ConflictException("An account with this email already exists.");

        var hash = passwordHasher.HashPassword(email, request.Password);
        dbContext.Customers.Add(Customer.Create(email, hash));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
               {
                   SqlState: PostgresErrorCodes.UniqueViolation,
                   ConstraintName: "IX_Customers_Email"
               })
        {
            throw new ConflictException("An account with this email already exists.");
        }
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var customer = await dbContext.Customers.SingleOrDefaultAsync(c => c.Email == email, cancellationToken);
        if (customer is null || passwordHasher.VerifyHashedPassword(email, customer.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            throw new UnauthorizedAccessException("Invalid email or password.");

        return tokenService.Create(customer);
    }
}
