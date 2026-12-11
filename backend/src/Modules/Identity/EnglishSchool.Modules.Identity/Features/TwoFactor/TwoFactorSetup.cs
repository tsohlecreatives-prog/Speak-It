using System.Globalization;
using System.Security.Claims;
using System.Text;
using EnglishSchool.Modules.Identity.Domain;
using EnglishSchool.Modules.Identity.Infrastructure;
using EnglishSchool.SharedKernel.Audit;
using EnglishSchool.SharedKernel.Endpoints;
using EnglishSchool.SharedKernel.Results;
using EnglishSchool.SharedKernel.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace EnglishSchool.Modules.Identity.Features.TwoFactor;

/// <summary>The caller's two-factor state.</summary>
/// <param name="Enabled">Whether two-factor is on.</param>
/// <param name="SharedKey">While off: the key to type into an authenticator app, in groups of four.</param>
/// <param name="AuthenticatorUri">While off: the <c>otpauth://</c> link to show as a QR code.</param>
/// <param name="RecoveryCodesLeft">While on: unused recovery codes.</param>
public sealed record TwoFactorStatusResponse(bool Enabled, string? SharedKey, string? AuthenticatorUri, int RecoveryCodesLeft);

/// <summary>Turn two-factor on by proving the authenticator app works.</summary>
/// <param name="Code">The current 6-digit code from the app.</param>
public sealed record EnableTwoFactorCommand(string Code);

/// <summary>Turn two-factor off. Send exactly one of a current code and a recovery code.</summary>
/// <param name="Code">The current 6-digit code from the app.</param>
/// <param name="RecoveryCode">One of the recovery codes, if the phone is lost.</param>
public sealed record DisableTwoFactorCommand(string? Code, string? RecoveryCode);

/// <summary>New single-use recovery codes. Shown once: the user must save them.</summary>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

internal sealed class EnableTwoFactorValidator : AbstractValidator<EnableTwoFactorCommand>
{
    public EnableTwoFactorValidator() =>
        RuleFor(c => c.Code).NotEmpty().WithErrorCode("identity.two_factor_code_required").MaximumLength(10);
}

internal sealed class DisableTwoFactorValidator : AbstractValidator<DisableTwoFactorCommand>
{
    public DisableTwoFactorValidator()
    {
        RuleFor(c => c)
            .Must(c => string.IsNullOrWhiteSpace(c.Code) != string.IsNullOrWhiteSpace(c.RecoveryCode))
            .WithName("code")
            .WithErrorCode("identity.two_factor_code_required");
        RuleFor(c => c.Code).MaximumLength(10);
        RuleFor(c => c.RecoveryCode).MaximumLength(20);
    }
}

/// <summary>
/// Authenticator-app set-up (Google Authenticator or any TOTP app). Required for staff before they can use any staff
/// feature (ADR 0011); optional for account holders (adults and guardians). Children are refused: they sign in with a
/// PIN and their guardian manages the account. Turning it on verifies a code, creates 10 recovery codes, records it in
/// the audit log and upgrades the current session to "signed in with two-factor". Staff can never turn it off.
/// </summary>
internal sealed class TwoFactorSetupHandler(
    IdentityModuleDbContext db,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IOptions<IdentityModuleOptions> options,
    TimeProvider timeProvider)
{
    private const int RecoveryCodeCount = 10;

    internal static readonly Error InvalidCode =
        Error.Validation("identity.two_factor_invalid", "That code is wrong or has expired.",
            new Dictionary<string, string[]> { ["code"] = ["identity.two_factor_invalid"] });

    internal static readonly Error AlreadyEnabled =
        Error.Conflict("identity.two_factor_already_enabled", "Two-factor sign-in is already on.");

    internal static readonly Error NotEnabled =
        Error.Conflict("identity.two_factor_not_enabled", "Two-factor sign-in is not on.");

    internal static readonly Error StaffMustKeepIt =
        Error.Forbidden("identity.two_factor_required_for_staff", "Staff must keep two-factor sign-in on.");

    internal static readonly Error NotAllowed = Error.Forbidden("forbidden", "Two-factor sign-in is not available for this account.");

    internal static readonly Error NeedsTwoFactorSession =
        Error.Forbidden("identity.two_factor_session_required", "Sign in with two-factor to do this.");

    public async Task<Result<TwoFactorStatusResponse>> StatusAsync(ClaimsPrincipal principal)
    {
        var user = await EligibleAsync(principal);
        if (user is null)
        {
            return NotAllowed;
        }

        if (user.TwoFactorEnabled)
        {
            return new TwoFactorStatusResponse(true, null, null, await userManager.CountRecoveryCodesAsync(user));
        }

        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await userManager.ResetAuthenticatorKeyAsync(user);
            key = await userManager.GetAuthenticatorKeyAsync(user) ?? throw new InvalidOperationException("No authenticator key.");
        }

        return new TwoFactorStatusResponse(false, Group(key), AuthenticatorUri(user.Email ?? user.UserName ?? string.Empty, key), 0);
    }

    public async Task<Result<RecoveryCodesResponse>> EnableAsync(ClaimsPrincipal principal, EnableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var user = await EligibleAsync(principal);
        if (user is null)
        {
            return NotAllowed;
        }

        if (user.TwoFactorEnabled)
        {
            return AlreadyEnabled;
        }

        var code = new string(command.Code.Where(char.IsDigit).ToArray());
        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user, userManager.Options.Tokens.AuthenticatorTokenProvider, code);
        if (!valid)
        {
            return InvalidCode;
        }

        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? []).ToList();

        db.Set<AuditEntry>().Add(AuditEntry.Create(user.Id, "user.two_factor_enabled", "user", user.Id, new { kind = user.Kind.ToString() }, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);

        // They just proved the second factor, so this session counts as a two-factor sign-in.
        await signInManager.SignInWithClaimsAsync(user, isPersistent: false, [new Claim(TwoFactorClaim.Type, TwoFactorClaim.Value)]);
        return new RecoveryCodesResponse(codes);
    }

    public async Task<Result<RecoveryCodesResponse>> NewRecoveryCodesAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var user = await EligibleAsync(principal);
        if (user is null)
        {
            return NotAllowed;
        }

        if (!user.TwoFactorEnabled)
        {
            return NotEnabled;
        }

        if (!principal.HasClaim(TwoFactorClaim.Type, TwoFactorClaim.Value))
        {
            return NeedsTwoFactorSession;
        }

        var codes = (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? []).ToList();
        db.Set<AuditEntry>().Add(AuditEntry.Create(user.Id, "user.recovery_codes_renewed", "user", user.Id, new { kind = user.Kind.ToString() }, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        return new RecoveryCodesResponse(codes);
    }

    public async Task<Result> DisableAsync(ClaimsPrincipal principal, DisableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var user = await EligibleAsync(principal);
        if (user is null)
        {
            return NotAllowed;
        }

        if (user.Kind == UserKind.Staff)
        {
            return StaffMustKeepIt;
        }

        if (!user.TwoFactorEnabled)
        {
            return NotEnabled;
        }

        // Proving the second factor again stops someone with a borrowed session from switching it off.
        var proven = string.IsNullOrWhiteSpace(command.RecoveryCode)
            ? await userManager.VerifyTwoFactorTokenAsync(
                user, userManager.Options.Tokens.AuthenticatorTokenProvider, new string((command.Code ?? string.Empty).Where(char.IsDigit).ToArray()))
            : (await userManager.RedeemTwoFactorRecoveryCodeAsync(
                user, command.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal).Trim())).Succeeded;
        if (!proven)
        {
            return InvalidCode;
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user); // turning it on again starts with a new key
        await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 0); // and the old recovery codes stop working

        db.Set<AuditEntry>().Add(AuditEntry.Create(user.Id, "user.two_factor_disabled", "user", user.Id, new { kind = user.Kind.ToString() }, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);

        // The key reset changed the security stamp; issue a fresh cookie so this session stays signed in.
        await signInManager.RefreshSignInAsync(user);
        return Result.Success();
    }

    /// <summary>Staff and account holders; never children.</summary>
    private async Task<ApplicationUser?> EligibleAsync(ClaimsPrincipal principal) =>
        await userManager.GetUserAsync(principal) is { Kind: UserKind.Staff or UserKind.Holder } user ? user : null;

    private static string Group(string key)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            builder.Append(key.AsSpan(i, Math.Min(4, key.Length - i))).Append(' ');
        }

        return builder.ToString().TrimEnd().ToLowerInvariant();
    }

    private string AuthenticatorUri(string account, string key)
    {
        var issuer = Uri.EscapeDataString(options.Value.AuthenticatorIssuer);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/{issuer}:{Uri.EscapeDataString(account)}?secret={key}&issuer={issuer}&digits=6");
    }
}

internal static class TwoFactorSetupEndpoints
{
    /// <summary>
    /// <c>GET /api/v1/auth/two-factor</c> (status and set-up key), <c>POST /two-factor/enable</c> (200 with recovery
    /// codes; 400 wrong code; 409 already on), <c>POST /two-factor/recovery-codes</c> (new codes; needs a two-factor
    /// session), <c>POST /two-factor/disable</c> (204; 400 wrong code; 403 staff; 409 not on). Staff and account
    /// holders; children get 403. Any signed-in session may use them, which is how staff without two-factor get set up.
    /// </summary>
    public static IEndpointRouteBuilder MapTwoFactorSetup(this IEndpointRouteBuilder auth)
    {
        var group = auth.MapGroup("/two-factor").RequireAuthorization();

        group.MapGet("/", async (TwoFactorSetupHandler handler, HttpContext http) =>
                (await handler.StatusAsync(http.User)).Match(r => TypedResults.Ok(r)))
            .WithName("GetTwoFactor")
            .WithSummary("Your two-factor status, and the set-up key while it is off")
            .Produces<TwoFactorStatusResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/enable", async (EnableTwoFactorCommand command, TwoFactorSetupHandler handler, HttpContext http, CancellationToken ct) =>
                (await handler.EnableAsync(http.User, command, ct)).Match(r => TypedResults.Ok(r)))
            .WithValidation<EnableTwoFactorCommand>()
            .WithName("EnableTwoFactor")
            .WithSummary("Turn on two-factor sign-in")
            .Produces<RecoveryCodesResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireRateLimiting(RateLimitPolicies.Auth);

        group.MapPost("/recovery-codes", async (TwoFactorSetupHandler handler, HttpContext http, CancellationToken ct) =>
                (await handler.NewRecoveryCodesAsync(http.User, ct)).Match(r => TypedResults.Ok(r)))
            .WithName("RenewRecoveryCodes")
            .WithSummary("Replace your recovery codes")
            .Produces<RecoveryCodesResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/disable", async (DisableTwoFactorCommand command, TwoFactorSetupHandler handler, HttpContext http, CancellationToken ct) =>
                (await handler.DisableAsync(http.User, command, ct)).Match(TypedResults.NoContent))
            .WithValidation<DisableTwoFactorCommand>()
            .WithName("DisableTwoFactor")
            .WithSummary("Turn off two-factor sign-in (not for staff)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireRateLimiting(RateLimitPolicies.Auth);

        return auth;
    }
}
