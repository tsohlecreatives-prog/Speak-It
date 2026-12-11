using EnglishSchool.Modules.Enrolment.Contracts;
using EnglishSchool.Modules.Identity.Contracts;
using EnglishSchool.SharedKernel.Modules;
using EnglishSchool.SharedKernel.Outbox;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EnglishSchool.Modules.Notifications;

/// <summary>
/// Stage 1a stub: subscribes to Identity events and sends email. No database yet; the outgoing email log,
/// preferences and templates arrive in Stage 6.
/// </summary>
public sealed class NotificationsModule : IModule
{
    public string Name => "notifications";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddNotificationsModule(configuration);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        // No endpoints yet.
    }
}

public static class NotificationsModuleExtensions
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.Section))
            .ValidateDataAnnotations()
            .Validate(SmtpEmailSender.CredentialsComplete, "Email:SmtpUsername and Email:SmtpPassword must be set together.")
            .ValidateOnStart();

        services.TryAddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<ConfirmationEmails>();

        services.AddIntegrationEventHandler<AccountRegistered, SendConfirmationOnAccountRegistered>();
        services.AddIntegrationEventHandler<EmailConfirmationRequested, SendConfirmationOnRequest>();
        services.AddIntegrationEventHandler<ExistingAccountSignUpAttempted, SendAlreadyRegisteredNotice>();
        services.AddIntegrationEventHandler<PasswordResetRequested, SendPasswordResetLink>();
        services.AddIntegrationEventHandler<StaffInvited, SendStaffInvitation>();
        services.AddScoped<TrialEmails>();
        services.AddIntegrationEventHandler<TrialStarted, SendTrialStarted>();
        services.AddIntegrationEventHandler<TrialEndingSoon, SendTrialEndingSoon>();
        services.AddIntegrationEventHandler<TrialEnded, SendTrialEnded>();

        return services;
    }
}
