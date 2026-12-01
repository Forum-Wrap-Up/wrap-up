using FluentResults;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Web.Errors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ForumWrapUp.Web.Services;

public sealed class UserSignInService
{
    private readonly LoginPasswordVerifier _passwordVerifier;
    private readonly IPasswordHasher<UserAccount> _passwordHasher;
    private readonly ForumWrapUpDbContext? _dbContext;
    private readonly ILogger<UserSignInService> _logger;

    public UserSignInService(LoginPasswordVerifier passwordVerifier, IPasswordHasher<UserAccount> passwordHasher, ILogger<UserSignInService> logger, ForumWrapUpDbContext? dbContext = null)
    {
        _passwordVerifier = passwordVerifier;
        _passwordHasher = passwordHasher;
        _dbContext = dbContext;
        _logger = logger;
    }

    public Task<Result<UserAccount>> AuthenticateAsync(int mid, string password, CancellationToken cancellationToken)
    {
        return PersistenceResult.ExecuteAsync(() => AuthenticateCoreAsync(mid, password, cancellationToken), _logger, cancellationToken);
    }

    private async Task<Result<UserAccount>> AuthenticateCoreAsync(int mid, string password, CancellationToken cancellationToken)
    {
        if (_dbContext is null)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.Unavailable, "Sign-in is unavailable."));

        UserAccount? account = await _dbContext.UserAccounts
            .Include(item => item.ForumProfile)
            .SingleOrDefaultAsync(item => item.Mid == mid, cancellationToken);

        PasswordVerificationResult result = _passwordVerifier.Verify(account, password);

        if (account is null || !account.IsActive || result == PasswordVerificationResult.Failed)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.InvalidCredentials, "Invalid credentials."));

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            account.PasswordHash = _passwordHasher.HashPassword(account, password);

        account.LastLoginAtUtc = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Ok(account);
    }

    public Task<Result<UserAccount>> FindActiveAccountAsync(int mid, CancellationToken cancellationToken)
    {
        return PersistenceResult.ExecuteAsync(() => FindActiveAccountCoreAsync(mid, cancellationToken), _logger, cancellationToken);
    }

    private async Task<Result<UserAccount>> FindActiveAccountCoreAsync(int mid, CancellationToken cancellationToken)
    {
        if (_dbContext is null)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.Unavailable, "Account lookup is unavailable."));

        UserAccount? account = await _dbContext.UserAccounts
            .AsNoTracking()
            .Include(account => account.ForumProfile)
            .SingleOrDefaultAsync(account => account.Mid == mid && account.IsActive, cancellationToken);

        return account is null
            ? Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.NotFound, "No active account exists."))
            : Result.Ok(account);
    }
}
