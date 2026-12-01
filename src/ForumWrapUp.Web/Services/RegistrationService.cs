using FluentResults;
using ForumFree.Net.Models;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Data.Entities.Raw;
using ForumWrapUp.Web.Errors;
using ForumWrapUp.Web.Models;
using ForumWrapUp.Web.Validation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ForumWrapUp.Web.Services;

public sealed class RegistrationService
{
    private readonly ForumWrapUpDbContext _database;
    private readonly ForumProfileApplicationService _profiles;
    private readonly IPasswordHasher<UserAccount> _hasher;
    private readonly RegistrationOptions _options;
    private readonly ILogger<RegistrationService> _logger;

    public RegistrationService(ForumWrapUpDbContext database, ForumProfileApplicationService profiles, IPasswordHasher<UserAccount> hasher, IOptions<RegistrationOptions> options, ILogger<RegistrationService> logger)
    {
        _database = database;
        _profiles = profiles;
        _hasher = hasher;
        _options = options.Value;
        _logger = logger;
    }

    public Task<RegistrationAttempt?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        DateTime now = DateTime.UtcNow;
        return _database.RegistrationAttempts.SingleOrDefaultAsync(attempt => attempt.Id == id && attempt.ExpiresAtUtc > now, cancellationToken);
    }

    public Task<Result<RegistrationAttempt>> StartAsync(int mid, CancellationToken cancellationToken)
    {
        return PersistenceResult.ExecuteAsync(() => StartCoreAsync(mid, cancellationToken), _logger, cancellationToken);
    }

    private async Task<Result<RegistrationAttempt>> StartCoreAsync(int mid, CancellationToken cancellationToken)
    {
        if (mid <= 0)
            return Result.Fail<RegistrationAttempt>(new ApplicationError(ApplicationErrorCode.Validation, "MID must be positive.", "Mid"));

        if (await _database.UserAccounts.AnyAsync(account => account.Mid == mid, cancellationToken))
            return Result.Fail<RegistrationAttempt>(new ApplicationError(ApplicationErrorCode.Conflict, "An account already exists for this MID."));

        Result<UserProfile> profile = await _profiles.FindAsync(mid, cancellationToken);
        if (profile.IsFailed)
            return Result.Fail<RegistrationAttempt>(profile.Errors);

        DateTime now = DateTime.UtcNow;
        List<RegistrationAttempt> expired = await _database.RegistrationAttempts
            .Where(attempt => attempt.ExpiresAtUtc <= now || attempt.Mid == mid)
            .ToListAsync(cancellationToken);
        _database.RegistrationAttempts.RemoveRange(expired);
        await _database.SaveChangesAsync(cancellationToken);

        RegistrationAttempt attempt = new()
        {
            Id = Guid.NewGuid(),
            Mid = mid,
            VerificationCode = Guid.NewGuid().ToString("D"),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(_options.Retention)
        };
        _database.RegistrationAttempts.Add(attempt);
        await _database.SaveChangesAsync(cancellationToken);
        return Result.Ok(attempt);
    }

    public Task<Result<RegistrationAttempt>> VerifyAsync(RegistrationAttempt attempt, CancellationToken cancellationToken)
    {
        return PersistenceResult.ExecuteAsync(() => VerifyCoreAsync(attempt, cancellationToken), _logger, cancellationToken);
    }

    private async Task<Result<RegistrationAttempt>> VerifyCoreAsync(RegistrationAttempt attempt, CancellationToken cancellationToken)
    {
        if (attempt.ExpiresAtUtc <= DateTime.UtcNow)
            return Result.Fail<RegistrationAttempt>(new ApplicationError(ApplicationErrorCode.Expired, "The registration attempt has expired."));
        if (attempt.ProfileVerifiedAtUtc is not null)
            return Result.Ok(attempt);

        Guid code = Guid.Parse(attempt.VerificationCode);
        Result<bool> verification = await _profiles.VerifyGuidAsync(attempt.Mid, code, cancellationToken);
        if (verification.IsFailed)
            return Result.Fail<RegistrationAttempt>(verification.Errors);

        await _database.Entry(attempt).ReloadAsync(cancellationToken);
        if (_database.Entry(attempt).State == EntityState.Detached || attempt.ExpiresAtUtc <= DateTime.UtcNow)
            return Result.Fail<RegistrationAttempt>(new ApplicationError(ApplicationErrorCode.Expired, "The registration attempt has expired."));

        if (!verification.Value)
            return Result.Fail<RegistrationAttempt>(new ApplicationError(ApplicationErrorCode.VerificationFailed, "The verification code was not found in the profile contacts."));

        attempt.ProfileVerifiedAtUtc = DateTime.UtcNow;
        await _database.SaveChangesAsync(cancellationToken);
        return Result.Ok(attempt);
    }

    public Task<Result<UserAccount>> CompleteAsync(RegistrationAttempt attempt, string? password, string? confirmPassword, CancellationToken cancellationToken)
    {
        return PersistenceResult.ExecuteAsync(() => CompleteCoreAsync(attempt, password, confirmPassword, cancellationToken), _logger, cancellationToken);
    }

    private async Task<Result<UserAccount>> CompleteCoreAsync(RegistrationAttempt attempt, string? password, string? confirmPassword, CancellationToken cancellationToken)
    {
        if (attempt.ExpiresAtUtc <= DateTime.UtcNow)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.Expired, "The registration attempt has expired."));
        if (attempt.ProfileVerifiedAtUtc is null)
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.NotVerified, "The profile has not been verified."));

        Result policy = PasswordPolicyValidator.Validate(password);
        if (password != confirmPassword)
            policy.WithError(new ApplicationError(ApplicationErrorCode.Validation, "The passwords do not match.", "ConfirmPassword"));
        if (policy.IsFailed)
            return Result.Fail<UserAccount>(policy.Errors);

        if (await _database.UserAccounts.AnyAsync(account => account.Mid == attempt.Mid, cancellationToken))
            return Result.Fail<UserAccount>(new ApplicationError(ApplicationErrorCode.Conflict, "An account already exists for this MID."));

        ForumProfile? profile = await _database.ForumProfiles.SingleOrDefaultAsync(item => item.Mid == attempt.Mid, cancellationToken);
        if (profile is null)
        {
            profile = new ForumProfile { Mid = attempt.Mid };
            _database.ForumProfiles.Add(profile);
        }

        UserAccount account = new()
        {
            Mid = attempt.Mid,
            ForumProfile = profile,
            CreatedAtUtc = DateTime.UtcNow,
            ProfileVerifiedAtUtc = attempt.ProfileVerifiedAtUtc.Value,
            IsActive = true
        };
        account.PasswordHash = _hasher.HashPassword(account, password!);
        _database.UserAccounts.Add(account);
        _database.RegistrationAttempts.Remove(attempt);
        await _database.SaveChangesAsync(cancellationToken);
        return Result.Ok(account);
    }
}
