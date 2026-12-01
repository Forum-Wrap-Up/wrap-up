using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;
using ForumWrapUp.Web.ForumFree;
using ForumWrapUp.Web.Models;
using ForumWrapUp.Web.Security;
using ForumWrapUp.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ForumWrapUp.Web;

public sealed class Program
{
    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        string? connectionString = builder.Configuration.GetConnectionString("ForumWrapUp");
        bool integrationRequired = !string.IsNullOrWhiteSpace(connectionString);

        builder.Services.AddControllersWithViews();
        IConfigurationSection loginFormSection = builder.Configuration.GetSection("LoginForm");
        builder.Services.Configure<LoginFormOptions>(loginFormSection);

        builder.Services.AddOptions<RegistrationOptions>()
            .Bind(builder.Configuration.GetSection("Registration"))
            .Validate(options => options.Retention > TimeSpan.Zero && options.Retention <= TimeSpan.FromDays(365), "Registration retention must be between zero and 365 days.")
            .ValidateOnStart();

        builder.Services.Configure<AnnualWrapUpGenerationOptions>(
            builder.Configuration.GetSection(AnnualWrapUpGenerationOptions.SectionName));

        builder.Services.AddForumWrapUpImporting(builder.Configuration, integrationRequired);
        OptionsBuilder<ForumApiCookieOptions> cookieOptions = builder.Services.AddOptions<ForumApiCookieOptions>()
            .Bind(builder.Configuration.GetSection(ForumImportApiOptions.SectionName))
            .Validate(options => ForumApiCookieOptions.IsValidCookie(options.Cookie), "ForumApi:Cookie must be nonempty and contain no line breaks.");
        
        if (integrationRequired)
            cookieOptions.ValidateOnStart();

        builder.Services.AddSingleton<IForumApiCookieProvider, ConfigurationForumApiCookieProvider>();
        builder.Services.AddAdminApiAuthentication(builder.Configuration);
        bool isDevelopment = builder.Environment.IsDevelopment();
        builder.Services.AddUserAuthentication(isDevelopment);
        builder.Services.AddSingleton<IPasswordHasher<UserAccount>, PasswordHasher<UserAccount>>();
        builder.Services.AddScoped<UserAccountService>();
        builder.Services.AddScoped<RegistrationService>();
        builder.Services.AddScoped<ForumProfileApplicationService>();
        builder.Services.AddScoped<ForumImportApplicationService>();
        builder.Services.AddSingleton<RegistrationAttemptLimiter>();
        builder.Services.AddScoped<WrapUpYearService>();
        builder.Services.AddScoped<AnnualWrapUpGenerationService>();

        if (integrationRequired)
        {
            builder.Services.AddForumWrapUpData(connectionString!);
            builder.Services.AddHostedService<ForumImportBackgroundService>();
            builder.Services.AddHostedService<ExpiredRegistrationCleanupService>();
        }

        WebApplication app = builder.Build();

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Home/Error");
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapStaticAssets();

        if (!string.IsNullOrWhiteSpace(connectionString))
            app.MapControllers();

        app.MapControllerRoute(
            name: "home",
            pattern: "",
            defaults: new { controller = "Home", action = "Index" });

        app.MapControllerRoute(
            name: "privacy",
            pattern: "informativa-privacy",
            defaults: new { controller = "Home", action = "Privacy" });

        app.MapControllerRoute(
            name: "login",
            pattern: "accedi/{action=Login}",
            defaults: new { controller = "Account" });

        app.MapControllerRoute(
            name: "registration-it",
            pattern: "registrati/{action=Index}",
            defaults: new { controller = "Registration" });

        app.MapControllerRoute(
            name: "wrap-up-it",
            pattern: "riepilogo-annuale",
            defaults: new { controller = "WrapUp", action = "Index" });

        app.MapControllerRoute(
            name: "registration",
            pattern: "Account/Register/{action=Index}",
            defaults: new { controller = "Registration" });

        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}")
            .WithStaticAssets();

        app.Run();
    }
}
