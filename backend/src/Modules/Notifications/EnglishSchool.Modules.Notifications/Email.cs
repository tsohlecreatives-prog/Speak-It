using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Text;

namespace EnglishSchool.Modules.Notifications;

/// <summary>Bound from <c>Email</c>.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    [Required]
    public string SmtpHost { get; set; } = "localhost";

    [Range(1, 65535)]
    public int SmtpPort { get; set; } = 1025;

    /// <summary>STARTTLS (System.Net.Mail does not do implicit TLS, so use a STARTTLS port such as 587).</summary>
    public bool EnableSsl { get; set; }

    /// <summary>SMTP user name. Leave empty for servers without sign-in (Mailpit). Set together with the password.</summary>
    public string? SmtpUsername { get; set; }

    /// <summary>SMTP password or provider API key. A secret: Fly secrets / user-secrets / Key Vault only.</summary>
    public string? SmtpPassword { get; set; }

    [Required]
    [EmailAddress]
    public string FromAddress { get; set; } = "no-reply@englishschool.local";

    [Required]
    public string FromName { get; set; } = "Speak-It";

    /// <summary>Base URL of the web app, used to build links in emails (no trailing slash).</summary>
    [Required]
    [Url]
    public string AppBaseUrl { get; set; } = "http://localhost:5173";
}

/// <summary>An email ready to send.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody, string HtmlBody);

/// <summary>Sends email. SMTP in Stage 1a (Mailpit locally); the production provider is chosen later.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

internal sealed class SmtpEmailSender(Microsoft.Extensions.Options.IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;

        using var mail = new MailMessage
        {
            From = new MailAddress(settings.FromAddress, settings.FromName),
            Subject = message.Subject,
            Body = message.TextBody,
            IsBodyHtml = false,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        mail.To.Add(message.To);
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, Encoding.UTF8, "text/html"));

        using var client = CreateClient(settings);
        await client.SendMailAsync(mail, cancellationToken);
    }

    internal static SmtpClient CreateClient(EmailOptions settings)
    {
        var client = new SmtpClient(settings.SmtpHost, settings.SmtpPort) { EnableSsl = settings.EnableSsl };
        if (HasCredentials(settings))
        {
            client.UseDefaultCredentials = false;
            client.Credentials = new System.Net.NetworkCredential(settings.SmtpUsername, settings.SmtpPassword);
        }

        return client;
    }

    internal static bool HasCredentials(EmailOptions settings) =>
        !string.IsNullOrEmpty(settings.SmtpUsername) && !string.IsNullOrEmpty(settings.SmtpPassword);

    /// <summary>Only one of user name and password set is a configuration mistake: refuse to start.</summary>
    internal static bool CredentialsComplete(EmailOptions settings) =>
        string.IsNullOrEmpty(settings.SmtpUsername) == string.IsNullOrEmpty(settings.SmtpPassword);
}
