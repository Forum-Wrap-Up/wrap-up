using FluentResults;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Data.Entities.Raw;
using ForumWrapUp.Web.Errors;
using ForumWrapUp.Web.Validation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ForumWrapUp.Web.Services;

public sealed class UserAccountService
{
    private readonly ForumWrapUpDbContext _dbContext;
    private readonly IPasswordHasher<UserAccount> _passwordHasher;

    public UserAccountService(ForumWrapUpDbContext dbContext, IPasswordHasher<UserAccount> passwordHasher)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
    }

    public Task<List<UserAccount>> GetAllAsync(CancellationToken cancellationToken)
    {
        return _dbContext.UserAccounts
            .AsNoTracking()
            .Include(account => account.ForumProfile)
            .OrderBy(account => account.Mid)
            .ToListAsync(cancellationToken);
    }

    public Task<UserAccount?> GetByMidAsync(int mid, CancellationToken cancellationToken)
    {
        return _dbContext.UserAccounts
            .AsNoTracking()
            .Include(account => account.ForumProfile)
            .SingleOrDefaultAsync(account => account.Mid == mid, cancellationToken);
    }

    public async Task<Result<UserAccount>> CreateAsync(int mid, string password, CancellationToken cancellationToken)
    {
        if (mid <= 0)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.Validation, "MID must be positive."));

        Result policy = PasswordPolicyValidator.Validate(password);
        if (policy.IsFailed)
            return Result.Fail<UserAccount>(policy.Errors);

        bool accountExists = await _dbContext.UserAccounts.AnyAsync(
            account => account.Mid == mid,
            cancellationToken);

        if (accountExists)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.Conflict, "An account already exists for this MID."));

        ForumProfile? forumProfile = await _dbContext.ForumProfiles
            .SingleOrDefaultAsync(profile => profile.Mid == mid, cancellationToken);

        if (forumProfile is null)
        {
            forumProfile = new ForumProfile { Mid = mid };
            _dbContext.ForumProfiles.Add(forumProfile);
        }

        DateTime createdAtUtc = DateTime.UtcNow;
        UserAccount account = new()
        {
            Mid = mid,
            ForumProfile = forumProfile,
            CreatedAtUtc = createdAtUtc,
            ProfileVerifiedAtUtc = createdAtUtc,
            IsActive = true
        };
        account.PasswordHash = _passwordHasher.HashPassword(account, password);

        _dbContext.UserAccounts.Add(account);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Ok(account);
    }

    public async Task<Result<UserAccount>> SetPasswordAsync(int mid, string password, CancellationToken cancellationToken)
    {
        Result policy = PasswordPolicyValidator.Validate(password);
        if (policy.IsFailed)
            return Result.Fail<UserAccount>(policy.Errors);

        UserAccount? account = await _dbContext.UserAccounts
            .SingleOrDefaultAsync(item => item.Mid == mid, cancellationToken);

        if (account is null)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.NotFound, "The account does not exist."));

        account.PasswordHash = _passwordHasher.HashPassword(account, password);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Ok(account);
    }

    public async Task<bool> DeactivateAsync(int mid, CancellationToken cancellationToken)
    {
        UserAccount? account = await _dbContext.UserAccounts
            .SingleOrDefaultAsync(item => item.Mid == mid, cancellationToken);

        if (account is null)
            return false;

        if (!account.IsActive)
            return true;

        account.IsActive = false;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<bool> ReactivateAsync(int mid, CancellationToken cancellationToken)
    {
        UserAccount? account = await _dbContext.UserAccounts
            .SingleOrDefaultAsync(item => item.Mid == mid, cancellationToken);

        if (account is null)
            return false;

        if (account.IsActive)
            return true;

        account.IsActive = true;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }
}
