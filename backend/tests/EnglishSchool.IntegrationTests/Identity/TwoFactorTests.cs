using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnglishSchool.IntegrationTests.Infrastructure;
using EnglishSchool.Modules.Identity.Infrastructure;
using EnglishSchool.SharedKernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnglishSchool.IntegrationTests.Identity;

/// <summary>Two-factor sign-in: staff set-up and gate, the second sign-in step, recovery codes, lockout, and the optional
/// set-up for account holders (children refused, staff cannot turn it off).</summary>
public sealed class TwoFactorTests(ApiFactory factory) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Staff_without_two_factor_can_only_reach_set_up_until_they_turn_it_on()
    {
        var (client, email) = await AcceptedAdminAsync();
        var signIn = await client.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        (await signIn.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("twoFactorRequired").GetBoolean().ShouldBeFalse();
        client.ForgetAntiforgeryToken();

        var me = await client.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        me.GetProperty("user").GetProperty("twoFactorEnabled").GetBoolean().ShouldBeFalse();
        me.GetProperty("user").GetProperty("twoFactorSession").GetBoolean().ShouldBeFalse();
        (await client.Http.GetAsync("/api/v1/staff", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var status = await client.Http.GetFromJsonAsync<JsonElement>("/api/v1/auth/two-factor", Ct);
        status.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        var key = status.GetProperty("sharedKey").GetString()!;
        status.GetProperty("authenticatorUri").GetString()!.ShouldStartWith("otpauth://totp/");
        status.GetProperty("authenticatorUri").GetString()!.ShouldContain("issuer=");

        var wrong = await client.PostAsync("/api/v1/auth/two-factor/enable", new { code = "000000" });
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ApiClient.ProblemAsync(wrong)).GetProperty("code").GetString().ShouldBe("identity.two_factor_invalid");

        var enabled = await client.PostAsync("/api/v1/auth/two-factor/enable", new { code = Totp.Code(key) });
        enabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await enabled.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recoveryCodes").GetArrayLength().ShouldBe(10);
        client.ForgetAntiforgeryToken();

        (await client.Http.GetAsync("/api/v1/staff", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK); // session upgraded
        (await client.PostAsync("/api/v1/auth/two-factor/enable", new { code = Totp.Code(key) })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        (await db.Set<AuditEntry>().CountAsync(e => e.Action == "user.two_factor_enabled", Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task With_two_factor_on_the_password_alone_does_not_sign_in()
    {
        var (_, email, key) = await TestStaff.SignedInAdminAsync(factory);
        var client = new ApiClient(factory.CreateClient());

        var signIn = await client.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await signIn.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("twoFactorRequired").GetBoolean().ShouldBeTrue();
        signIn.Headers.TryGetValues("Set-Cookie", out var cookies);
        (cookies ?? []).ShouldNotContain(c => c.StartsWith("es_session=", StringComparison.Ordinal));
        (await client.Http.GetAsync("/api/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var wrong = await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = "000000", rememberMe = false });
        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ApiClient.ProblemAsync(wrong)).GetProperty("code").GetString().ShouldBe("identity.two_factor_invalid");

        (await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = Totp.Code(key), rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        client.ForgetAntiforgeryToken();

        var me = await client.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        me.GetProperty("user").GetProperty("twoFactorSession").GetBoolean().ShouldBeTrue();
        (await client.Http.GetAsync("/api/v1/staff", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_second_step_without_the_password_step_fails()
    {
        var client = new ApiClient(factory.CreateClient());

        var response = await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = "123456", rememberMe = false });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Exactly_one_of_code_and_recovery_code_is_needed()
    {
        var client = new ApiClient(factory.CreateClient());

        (await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { rememberMe = false })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = "123456", recoveryCode = "abcd", rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_recovery_code_signs_in_once()
    {
        var (admin, email, _) = await TestStaff.SignedInAdminAsync(factory);
        var renewed = await admin.PostAsync("/api/v1/auth/two-factor/recovery-codes", new { });
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var code = (await renewed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recoveryCodes")[0].GetString()!;

        var first = new ApiClient(factory.CreateClient());
        await first.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        (await first.PostAsync("/api/v1/auth/sign-in/two-factor", new { recoveryCode = code, rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var second = new ApiClient(factory.CreateClient());
        await second.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        (await second.PostAsync("/api/v1/auth/sign-in/two-factor", new { recoveryCode = code, rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var status = await admin.Http.GetFromJsonAsync<JsonElement>("/api/v1/auth/two-factor", Ct);
        status.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(9);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_account()
    {
        var (_, email, key) = await TestStaff.SignedInAdminAsync(factory);
        var client = new ApiClient(factory.CreateClient());
        await client.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });

        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = "000000", rememberMe = false });
        }

        last!.StatusCode.ShouldBe(HttpStatusCode.Locked);
        (await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = Totp.Code(key), rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.Locked);
    }

    [Fact]
    public async Task An_adult_can_turn_two_factor_on_and_must_then_use_it_to_sign_in()
    {
        var (learner, email, key) = await AdultWithTwoFactorAsync();
        (await learner.Http.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct)).GetProperty("user").GetProperty("twoFactorSession").GetBoolean().ShouldBeTrue();

        var again = new ApiClient(factory.CreateClient());
        var signIn = await again.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        (await signIn.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("twoFactorRequired").GetBoolean().ShouldBeTrue();
        (await again.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = "000000", rememberMe = false })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await again.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = Totp.Code(key), rememberMe = false })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Turning_it_off_needs_a_valid_code_and_then_the_password_alone_signs_in()
    {
        var (learner, email, key) = await AdultWithTwoFactorAsync();

        var wrong = await learner.PostAsync("/api/v1/auth/two-factor/disable", new { code = "000000" });
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ApiClient.ProblemAsync(wrong)).GetProperty("code").GetString().ShouldBe("identity.two_factor_invalid");
        (await learner.PostAsync("/api/v1/auth/two-factor/disable", new { })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await learner.PostAsync("/api/v1/auth/two-factor/disable", new { code = Totp.Code(key) })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        learner.ForgetAntiforgeryToken();

        (await learner.Http.GetAsync("/api/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK); // still signed in
        var status = await learner.Http.GetFromJsonAsync<JsonElement>("/api/v1/auth/two-factor", Ct);
        status.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        status.GetProperty("sharedKey").GetString().ShouldNotBe(key); // new key next time (both lower-case groups)
        (await learner.PostAsync("/api/v1/auth/two-factor/disable", new { code = Totp.Code(key) })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var again = new ApiClient(factory.CreateClient());
        var signIn = await again.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        (await signIn.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("twoFactorRequired").GetBoolean().ShouldBeFalse();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        (await db.Set<AuditEntry>().CountAsync(e => e.Action == "user.two_factor_disabled", Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_recovery_code_can_turn_it_off_and_old_codes_stop_working()
    {
        var (learner, email, _) = await AdultWithTwoFactorAsync();
        var codes = await (await learner.PostAsync("/api/v1/auth/two-factor/recovery-codes", new { })).Content.ReadFromJsonAsync<JsonElement>(Ct);
        learner.ForgetAntiforgeryToken();

        (await learner.PostAsync("/api/v1/auth/two-factor/disable", new { recoveryCode = codes.GetProperty("recoveryCodes")[0].GetString() }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        learner.ForgetAntiforgeryToken();

        // Turn it on again with the new key: the old recovery codes must not sign in.
        var key = (await learner.Http.GetFromJsonAsync<JsonElement>("/api/v1/auth/two-factor", Ct)).GetProperty("sharedKey").GetString()!;
        (await learner.PostAsync("/api/v1/auth/two-factor/enable", new { code = Totp.Code(key) })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var again = new ApiClient(factory.CreateClient());
        await again.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        (await again.PostAsync("/api/v1/auth/sign-in/two-factor", new { recoveryCode = codes.GetProperty("recoveryCodes")[1].GetString(), rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Staff_cannot_turn_two_factor_off()
    {
        var (admin, _, key) = await TestStaff.SignedInAdminAsync(factory);

        var response = await admin.PostAsync("/api/v1/auth/two-factor/disable", new { code = Totp.Code(key) });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ApiClient.ProblemAsync(response)).GetProperty("code").GetString().ShouldBe("identity.two_factor_required_for_staff");
    }

    [Fact]
    public async Task Children_cannot_use_two_factor()
    {
        var guardian = new ApiClient(factory.CreateClient());
        var guardianEmail = await TestUsers.ConfirmedGuardianAsync(factory, guardian);
        var username = await TestUsers.ChildOfAsync(factory, guardianEmail);
        var child = new ApiClient(factory.CreateClient());
        (await child.PostAsync("/api/v1/auth/sign-in/child", new { username, pin = "482915" })).IsSuccessStatusCode.ShouldBeTrue();
        child.ForgetAntiforgeryToken();

        (await child.Http.GetAsync("/api/v1/auth/two-factor", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await child.PostAsync("/api/v1/auth/two-factor/enable", new { code = "123456" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Signed_out_visitors_cannot_reach_set_up()
    {
        var anonymous = new ApiClient(factory.CreateClient());

        (await anonymous.Http.GetAsync("/api/v1/auth/two-factor", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Seeded_development_staff_have_two_factor_with_the_documented_key()
    {
        await using var seeded = factory.WithWebHostBuilder(b => b.UseSetting("Database:SeedDevelopmentData", "true"));
        _ = seeded.Services;
        var client = new ApiClient(seeded.CreateClient());

        var signIn = await client.PostAsync("/api/v1/auth/sign-in", new { email = DevelopmentSeeder.AdminEmail, password = DevelopmentSeeder.Password, rememberMe = false });
        (await signIn.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("twoFactorRequired").GetBoolean().ShouldBeTrue();
        (await client.PostAsync("/api/v1/auth/sign-in/two-factor", new { code = Totp.Code(DevelopmentSeeder.StaffAuthenticatorKey), rememberMe = false }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    /// <summary>A signed-in adult who has just turned two-factor on (session upgraded).</summary>
    private async Task<(ApiClient Client, string Email, string Key)> AdultWithTwoFactorAsync()
    {
        var learner = new ApiClient(factory.CreateClient());
        var email = await TestUsers.ConfirmedAdultAsync(factory, learner);
        await learner.PostAsync("/api/v1/auth/sign-in", new { email, password = TestUsers.Password, rememberMe = false });
        learner.ForgetAntiforgeryToken();

        var key = (await learner.Http.GetFromJsonAsync<JsonElement>("/api/v1/auth/two-factor", Ct)).GetProperty("sharedKey").GetString()!;
        (await learner.PostAsync("/api/v1/auth/two-factor/enable", new { code = Totp.Code(key) })).StatusCode.ShouldBe(HttpStatusCode.OK);
        learner.ForgetAntiforgeryToken();
        return (learner, email, key);
    }

    private async Task<(ApiClient Client, string Email)> AcceptedAdminAsync()
    {
        var email = TestUsers.NewEmail();
        var token = await StaffSeeding.SeedAdminAsync(factory.Services, email, Ct) ?? throw new InvalidOperationException();
        var client = new ApiClient(factory.CreateClient());
        (await client.PostAsync("/api/v1/auth/accept-invitation", new { userId = token.UserId, token = token.Token, password = TestUsers.Password }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return (client, email);
    }
}
