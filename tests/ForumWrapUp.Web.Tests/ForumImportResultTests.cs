using FluentResults;
using ForumFree.Net.Models;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ForumWrapUp.Web.Tests;

public sealed class ForumImportResultTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Processor_ExpectedFailure_CanPersistFailedOutcomeWithoutRawWrites(bool invalidPage)
    {
        var api = new TestForumProfileApiClient
        {
            Error = invalidPage ? null : new ImportError(ImportErrorCode.Unavailable, "private upstream details"),
            Posts = _ => Result.Ok(new UserPostsResponse { IdForum = 0 })
        };
        using var factory = new LoginWebApplicationFactory();
        using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IForumFreeApiClient>();
            services.AddSingleton<IForumFreeApiClient>(api);
            services.Configure<ForumImportApiOptions>(options => options.ForumUri = new Uri("https://forum.invalid/"));
        }));
        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        var operation = new ImportOperation
        {
            Id = Guid.NewGuid(),
            Mid = 123,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 12, 31),
            Status = ImportOperationStatus.Running
        };
        database.ImportOperations.Add(operation);
        await database.SaveChangesAsync();
        ForumImportProcessor processor = scope.ServiceProvider.GetRequiredService<ForumImportProcessor>();
        ForumImportOperationManager manager = scope.ServiceProvider.GetRequiredService<ForumImportOperationManager>();

        Result result = await processor.ProcessAsync(operation, CancellationToken.None);
        Assert.True(result.IsFailed);
        await manager.MarkFailedAsync(operation.Id, result.Errors);

        database.ChangeTracker.Clear();
        ImportOperation persisted = await database.ImportOperations.SingleAsync();
        Assert.Equal(ImportOperationStatus.Failed, persisted.Status);
        Assert.NotNull(persisted.CompletedAtUtc);
        Assert.Equal(invalidPage ? "Import failed (InvalidResponse)." : "Import failed (Unavailable).", persisted.ErrorMessage);
        Assert.Empty(await database.ForumPosts.ToListAsync());
        Assert.Empty(await database.ForumInstances.ToListAsync());
        Assert.Equal(invalidPage ? 1 : 0, api.RequestedPages.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PageImporter_EmptyOrChangedPagination_ReturnsResultAndPreservesProgress(bool changedPagination)
    {
        var api = new TestForumProfileApiClient
        {
            Posts = page => Result.Ok(new UserPostsResponse
            {
                IdForum = 1,
                Pages = changedPagination ? 2 : 0,
                Total = changedPagination ? (page == 1 ? 10 : 11) : 0,
                CurrentPage = page
            })
        };
        using var factory = new LoginWebApplicationFactory();
        using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IForumFreeApiClient>();
            services.AddSingleton<IForumFreeApiClient>(api);
            services.Configure<ForumImportApiOptions>(options => options.ForumUri = new Uri("https://forum.invalid/"));
        }));
        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        var operation = new ImportOperation
        {
            Id = Guid.NewGuid(),
            Mid = 123,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 12, 31),
            Status = ImportOperationStatus.Running
        };
        database.ImportOperations.Add(operation);
        await database.SaveChangesAsync();
        ForumPostPageImporter importer = scope.ServiceProvider.GetRequiredService<ForumPostPageImporter>();
        Result<ForumImportDateRange> range = ForumImportDateRange.Create(operation.FromDate, operation.ToDate);

        Result<ForumPostImportBatch> result = await importer.FetchAsync(operation, range.Value, CancellationToken.None);

        Assert.Equal(changedPagination, result.IsFailed);
        if (changedPagination)
            Assert.Equal(ImportErrorCode.InvalidResponse, Assert.IsType<ImportError>(Assert.Single(result.Errors)).Code);
        else
            Assert.Empty(result.Value.PostsById);
        Assert.Equal(changedPagination ? new[] { 1, 2 } : new[] { 1 }, api.RequestedPages);
        Assert.Equal(1, operation.PagesFetched);
        database.ChangeTracker.Clear();
        Assert.Equal(1, (await database.ImportOperations.SingleAsync()).PagesFetched);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DateRange_InvalidRange_ReturnsValidationResult(bool maximumDate)
    {
        DateOnly from = new(2026, 1, 2);
        DateOnly to = maximumDate ? DateOnly.MaxValue : new DateOnly(2026, 1, 1);

        Result<ForumImportDateRange> result = ForumImportDateRange.Create(from, to);

        Assert.True(result.IsFailed);
        Assert.Equal(ImportErrorCode.Validation, Assert.IsType<ImportError>(Assert.Single(result.Errors)).Code);
    }
}
