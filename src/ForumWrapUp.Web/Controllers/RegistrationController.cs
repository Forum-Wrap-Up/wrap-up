using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using FluentResults;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Web.Errors;
using ForumWrapUp.Web.Models;
using ForumWrapUp.Web.Security;
using ForumWrapUp.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForumWrapUp.Web.Controllers;

[AllowAnonymous]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class RegistrationController : Controller
{
    private const string CookieName = "NillWrapUp.Registration";
    private readonly RegistrationService _registration;
    private readonly RegistrationAttemptLimiter _limiter;
    private readonly IWebHostEnvironment _environment;

    public RegistrationController(RegistrationService registration, RegistrationAttemptLimiter limiter, IWebHostEnvironment environment)
    {
        _registration = registration;
        _limiter = limiter;
        _environment = environment;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (Request.Path != "/registrati")
            return RedirectToRoutePermanent("registration-it");

        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "WrapUp");

        RegistrationAttempt? attempt = await CurrentAttemptAsync(cancellationToken);
        if (attempt is not null)
            return ShowAttempt(attempt);

        return View("Register", new RegistrationViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(RegistrationViewModel model, CancellationToken cancellationToken)
    {
        using RateLimitLease lease = _limiter.Acquire(HttpContext);
        if (!lease.IsAcquired)
            return RateLimited(model);

        if (!int.TryParse(model.Mid, NumberStyles.None, CultureInfo.InvariantCulture, out int mid) || mid <= 0)
        {
            ModelState.AddModelError(nameof(model.Mid), "Inserisci un MID valido: un numero intero maggiore di zero.");
            return View("Register", model);
        }

        Result<RegistrationAttempt> result = await _registration.StartAsync(mid, cancellationToken);
        if (result.IsFailed)
        {
            ApplicationError error = result.Errors.OfType<ApplicationError>().First();
            switch (error.Code)
            {
                case ApplicationErrorCode.ProfileNotFound:
                    Response.StatusCode = StatusCodes.Status400BadRequest;
                    ModelState.AddModelError(nameof(model.Mid), "Non abbiamo trovato un profilo con questo MID. Controlla il numero e riprova.");
                    break;
                case ApplicationErrorCode.Conflict:
                    ModelState.AddModelError(string.Empty, "Esiste già un account per questo MID. Prova ad accedere.");
                    break;
                case ApplicationErrorCode.PersistenceFailure:
                    ModelState.AddModelError(string.Empty, "Non è stato possibile avviare la registrazione. Riprova.");
                    break;
                default:
                    Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    ModelState.AddModelError(string.Empty, "Non riusciamo a controllare il MID in questo momento. Riprova più tardi.");
                    break;
            }
            return View("Register", model);
        }

        RegistrationAttempt attempt = result.Value;
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = !_environment.IsDevelopment() || Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Path = "/registrati",
            Expires = new DateTimeOffset(attempt.ExpiresAtUtc, TimeSpan.Zero)
        };
        Response.Cookies.Append(CookieName, attempt.Id.ToString("D"), cookieOptions);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(CancellationToken cancellationToken)
    {
        RegistrationAttempt? attempt = await CurrentAttemptAsync(cancellationToken);
        if (attempt is null)
            return Expired();

        using RateLimitLease lease = _limiter.Acquire(HttpContext);
        if (!lease.IsAcquired)
            return RateLimited(ToModel(attempt));

        Result<RegistrationAttempt> result = await _registration.VerifyAsync(attempt, cancellationToken);
        if (result.IsSuccess)
            return RedirectToAction(nameof(Index));

        if (result.HasError<ApplicationError>(error => error.Code == ApplicationErrorCode.Expired))
            return Expired();

        if (result.HasError<ApplicationError>(error => error.Code is ApplicationErrorCode.VerificationFailed or ApplicationErrorCode.ProfileNotFound))
            ModelState.AddModelError(string.Empty, "Non abbiamo trovato il codice nei contatti. Controlla di aver salvato il profilo e riprova.");
        else
            ModelState.AddModelError(string.Empty, "Non riusciamo a verificare il profilo in questo momento. Riprova più tardi.");

        return ShowAttempt(attempt);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(RegistrationViewModel model, CancellationToken cancellationToken)
    {
        RegistrationAttempt? attempt = await CurrentAttemptAsync(cancellationToken);
        if (attempt is null)
            return Expired();

        using RateLimitLease lease = _limiter.Acquire(HttpContext);
        if (!lease.IsAcquired)
            return RateLimited(ToModel(attempt));

        ModelState.Remove(nameof(model.Mid));
        if (!ModelState.IsValid)
            return ShowAttempt(attempt);

        Result<UserAccount> result = await _registration.CompleteAsync(attempt, model.Password, model.ConfirmPassword, cancellationToken);
        if (result.HasError<ApplicationError>(error => error.Code == ApplicationErrorCode.NotVerified))
            return RedirectToAction(nameof(Index));

        if (result.IsFailed)
        {
            foreach (ApplicationError error in result.Errors.OfType<ApplicationError>())
            {
                string message = error.Code switch
                {
                    ApplicationErrorCode.Validation when error.Field == nameof(model.Password) => "Scegli una password di almeno 12 caratteri.",
                    ApplicationErrorCode.Validation when error.Field == nameof(model.ConfirmPassword) => "Le password non coincidono.",
                    ApplicationErrorCode.PersistenceFailure => "Non è stato possibile creare l'account. Riprova o accedi se è già stato creato.",
                    _ => "Non è possibile completare la registrazione. Il tentativo potrebbe essere scaduto o l'account già esistente."
                };
                ModelState.AddModelError(error.Field ?? string.Empty, message);
            }
            return ShowAttempt(attempt);
        }

        UserAccount account = result.Value;
        ClearCookie();
        string identifier = account.Mid.ToString(CultureInfo.InvariantCulture);
        string displayName = string.IsNullOrWhiteSpace(account.ForumProfile.Nickname) ? $"MID {identifier}" : account.ForumProfile.Nickname;
        Claim[] claims = [new Claim(ClaimTypes.NameIdentifier, identifier), new Claim(ClaimTypes.Name, displayName)];
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var properties = new AuthenticationProperties { IsPersistent = true, AllowRefresh = false };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
        TempData["StatusMessage"] = "Account creato con successo.";
        return RedirectToAction("Index", "WrapUp");
    }

    private async Task<RegistrationAttempt?> CurrentAttemptAsync(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(CookieName, out string? value) || !Guid.TryParse(value, out Guid id))
            return null;

        RegistrationAttempt? attempt = await _registration.FindAsync(id, cancellationToken);
        if (attempt is null)
            ClearCookie();

        return attempt;
    }

    private IActionResult Expired()
    {
        ClearCookie();
        ModelState.AddModelError(string.Empty, "La registrazione è scaduta o non è disponibile in questo browser. Inizia di nuovo.");
        return View("Register", new RegistrationViewModel());
    }

    private IActionResult RateLimited(RegistrationViewModel model)
    {
        Response.StatusCode = StatusCodes.Status429TooManyRequests;
        Response.Headers.RetryAfter = "60";
        ModelState.AddModelError(string.Empty, "Troppi tentativi. Attendi un minuto e riprova.");
        return View("Register", model);
    }

    private IActionResult ShowAttempt(RegistrationAttempt attempt)
    {
        return View("Register", ToModel(attempt));
    }

    private static RegistrationViewModel ToModel(RegistrationAttempt attempt)
    {
        return new RegistrationViewModel
        {
            Mid = attempt.Mid.ToString(CultureInfo.InvariantCulture),
            VerificationCode = attempt.VerificationCode,
            ExpiresAtUtc = attempt.ExpiresAtUtc,
            Verified = attempt.ProfileVerifiedAtUtc is not null
        };
    }

    private void ClearCookie()
    {
        Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/registrati" });
    }
}
