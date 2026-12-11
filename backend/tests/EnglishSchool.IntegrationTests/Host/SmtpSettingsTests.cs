using System.Net;
using EnglishSchool.Modules.Notifications;
using Shouldly;

namespace EnglishSchool.IntegrationTests.Host;

/// <summary>SMTP sign-in settings: Mailpit needs none; providers such as Resend need a user name and key.</summary>
public sealed class SmtpSettingsTests
{
    [Fact]
    public void Without_credentials_the_client_does_not_sign_in()
    {
        using var client = SmtpEmailSender.CreateClient(new EmailOptions());

        client.Credentials.ShouldBeNull();
    }

    [Fact]
    public void With_credentials_the_client_signs_in_with_them()
    {
        var settings = new EmailOptions
        {
            SmtpHost = "smtp.example.test", SmtpPort = 587, EnableSsl = true, SmtpUsername = "resend", SmtpPassword = "key",
        };

        using var client = SmtpEmailSender.CreateClient(settings);

        var credential = client.Credentials.ShouldBeOfType<NetworkCredential>();
        credential.UserName.ShouldBe("resend");
        credential.Password.ShouldBe("key");
        client.EnableSsl.ShouldBeTrue();
        client.Port.ShouldBe(587);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("resend", "key", true)]
    [InlineData("resend", null, false)]
    [InlineData(null, "key", false)]
    [InlineData("", "key", false)]
    public void User_name_and_password_must_be_set_together(string? username, string? password, bool valid) =>
        SmtpEmailSender.CredentialsComplete(new EmailOptions { SmtpUsername = username, SmtpPassword = password }).ShouldBe(valid);
}
