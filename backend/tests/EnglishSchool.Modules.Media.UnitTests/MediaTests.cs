using System.Security.Cryptography;
using System.Text;
using EnglishSchool.Modules.Media.Contracts;
using EnglishSchool.Modules.Media.Domain;
using EnglishSchool.Modules.Media.Features;
using EnglishSchool.Modules.Media.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace EnglishSchool.Modules.Media.UnitTests;

public sealed class VideoTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static Video New() => Video.Create(Guid.CreateVersion7(), "bunny", "abc", "  Lesson 1  ", Guid.CreateVersion7(), Now);

    [Fact]
    public void A_new_video_is_uploading()
    {
        var video = New();

        video.Status.ShouldBe(VideoStatus.Uploading);
        video.Title.ShouldBe("Lesson 1");
        video.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Uploading_then_encoding_then_ready_raises_ready_once()
    {
        var video = New();

        video.MarkEncoding(Now).ShouldBeTrue();
        video.MarkReady(125, Now).ShouldBeTrue();
        video.MarkReady(125, Now).ShouldBeFalse();

        video.Status.ShouldBe(VideoStatus.Ready);
        video.DurationSeconds.ShouldBe(125);
        video.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<VideoReady>().DurationSeconds.ShouldBe(125);
    }

    [Fact]
    public void A_late_encoding_notice_never_undoes_ready()
    {
        var video = New();
        video.MarkReady(10, Now);

        video.MarkEncoding(Now).ShouldBeFalse();

        video.Status.ShouldBe(VideoStatus.Ready);
    }

    [Fact]
    public void Ready_can_arrive_without_encoding_first()
    {
        var video = New();

        video.MarkReady(null, Now).ShouldBeTrue();

        video.Status.ShouldBe(VideoStatus.Ready);
    }

    [Fact]
    public void Failure_is_raised_once_and_a_later_ready_recovers()
    {
        var video = New();

        video.MarkFailed(Now).ShouldBeTrue();
        video.MarkFailed(Now).ShouldBeFalse();
        video.MarkReady(30, Now).ShouldBeTrue();

        video.DomainEvents.Select(e => e.GetType()).ShouldBe([typeof(VideoFailed), typeof(VideoReady)]);
    }
}

public sealed class BunnyTests
{
    private static BunnyWebhookReader Reader(string secret = "hook-secret") =>
        new(Options.Create(new MediaOptions { Provider = "Bunny", Bunny = new BunnyOptions { WebhookSecret = secret } }));

    private static HeaderDictionary Signed(string signature) => new() { [BunnyWebhookReader.SignatureHeader] = signature };

    private const string Body = """{"VideoLibraryId":42,"VideoGuid":"abc-123","Status":3}""";

    [Fact]
    public void Upload_signature_is_sha256_of_library_key_expiry_and_video()
    {
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("42" + "key" + "1800000000" + "abc")));

        BunnyVideoHost.UploadSignature("42", "key", "1800000000", "abc").ShouldBe(expected);
    }

    [Fact]
    public void A_correctly_signed_webhook_is_authentic_in_any_letter_case()
    {
        var signature = BunnyWebhookReader.Sign(Body, "hook-secret");

        Reader().IsAuthentic(Body, Signed(signature)).ShouldBeTrue();
        Reader().IsAuthentic(Body, Signed(signature.ToUpperInvariant())).ShouldBeTrue();
    }

    [Fact]
    public void Tampered_unsigned_or_wrongly_keyed_webhooks_are_rejected()
    {
        var signature = BunnyWebhookReader.Sign(Body, "hook-secret");

        Reader().IsAuthentic(Body.Replace("\"Status\":3", "\"Status\":5", StringComparison.Ordinal), Signed(signature)).ShouldBeFalse();
        Reader().IsAuthentic(Body, new HeaderDictionary()).ShouldBeFalse();
        Reader().IsAuthentic(Body, Signed(BunnyWebhookReader.Sign(Body, "other"))).ShouldBeFalse();
        Reader(secret: "").IsAuthentic(Body, Signed(BunnyWebhookReader.Sign(Body, ""))).ShouldBeFalse();
    }

    [Fact]
    public void A_notice_is_read_with_video_and_status_as_its_reference()
    {
        var notice = Reader().Read(Body)!;

        notice.ProviderVideoId.ShouldBe("abc-123");
        notice.Reference.ShouldBe("abc-123:3");
        notice.Status.ShouldBe(HostVideoStatus.Ready);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"VideoGuid":"abc"}""")]
    public void Unreadable_bodies_give_no_notice(string body)
    {
        Reader().Read(body).ShouldBeNull();
    }

    [Theory]
    [InlineData(0, "Encoding")]
    [InlineData(1, "Encoding")]
    [InlineData(2, "Encoding")]
    [InlineData(3, "Ready")]
    [InlineData(5, "Failed")]
    [InlineData(8, "Failed")]
    public void Bunny_statuses_map_to_ours(int bunny, string ours)
    {
        BunnyWebhookReader.Map(bunny).ToString().ShouldBe(ours);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(9)]
    [InlineData(10)]
    public void Other_bunny_statuses_change_nothing(int bunny)
    {
        BunnyWebhookReader.Map(bunny).ShouldBeNull();
    }
}

public sealed class OptionsAndTusTests
{
    [Fact]
    public void Bunny_needs_its_keys()
    {
        var options = new MediaOptions { Provider = "Bunny" };

        options.Validate(new(options)).ShouldNotBeEmpty();

        options.Bunny = new BunnyOptions { LibraryId = "1", ApiKey = "k", WebhookSecret = "s" };
        options.Validate(new(options)).ShouldBeEmpty();
    }

    [Fact]
    public void Unknown_providers_are_refused()
    {
        var options = new MediaOptions { Provider = "Vimeo" };

        options.Validate(new(options)).ShouldNotBeEmpty();
    }

    [Fact]
    public void Tus_metadata_is_decoded_and_bad_pairs_skipped()
    {
        var header = $"videoId {Convert.ToBase64String("abc"u8.ToArray())}, filename {Convert.ToBase64String("a b.mp4"u8.ToArray())}, broken !!!, empty";

        var metadata = LocalUploadEndpoints.ReadMetadata(header);

        metadata["videoId"].ShouldBe("abc");
        metadata["filename"].ShouldBe("a b.mp4");
        metadata["empty"].ShouldBe("");
        metadata.ShouldNotContainKey("broken");
    }
}

public sealed class MediaEnvironmentCheckTests
{
    private sealed class Env(string name) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Demo")]
    public void The_local_host_is_allowed_for_development_tests_and_the_demo(string environment) =>
        new MediaEnvironmentCheck(new Env(environment)).Validate(null, new MediaOptions()).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void The_local_host_is_refused_anywhere_real(string environment)
    {
        var result = new MediaEnvironmentCheck(new Env(environment)).Validate(null, new MediaOptions());

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Media:Provider is Local");
    }

    [Fact]
    public void Bunny_is_allowed_everywhere() =>
        new MediaEnvironmentCheck(new Env("Production")).Validate(null, new MediaOptions { Provider = "Bunny" })
            .Succeeded.ShouldBeTrue();
}
