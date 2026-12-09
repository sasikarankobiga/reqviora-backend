using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.Documents;
using Reqviora.Infrastructure.Services;
using Xunit.Sdk;

namespace Reqviora.Infrastructure.Tests;

// External provider tests are opt-in. CI enables only the OCR adapter test against its own isolated gateway.
public sealed partial class LiveInputProviderAcceptanceTests
{
    [LiveProviderFact("ocr")]
    public async Task Ocr_recognizes_synthetic_scanned_pdf()
    {
        var settings = Options.Create(new OcrOptions
        {
            Enabled = true, Endpoint = Required("OCR_ENDPOINT"),
            ApiKey = Required("OCR_API_KEY"), Provider = Required("OCR_PROVIDER"),
            Model = Required("OCR_MODEL"), MaxAttempts = 1
        });
        var localFixture = Environment.GetEnvironmentVariable("REQVIORA_LOCAL_OCR_FIXTURE") == "1";
        if (localFixture && settings.Value.Endpoint != "https://127.0.0.1:8443/recognize")
            throw new XunitException("Local OCR acceptance requires the isolated loopback gateway.");
        using var http = Client(settings.Value.Endpoint);
        var service = new HttpDocumentOcrProvider(http, settings);
        await SafeStage("OCR scanned PDF", async ct =>
        {
            using var file = File.OpenRead(Fixture("scan.pdf"));
            var input = new DocumentInputRequest(Guid.NewGuid(), Guid.NewGuid(),
                "scan.pdf", "application/pdf", file.Length);
            var result = await service.RecognizeAsync(input, file, ct);
            var text = string.Join(" ", result.Segments.Select(segment => segment.Text));
            if (result.UploadedFileId != input.UploadedFileId ||
                !text.Contains("library", StringComparison.OrdinalIgnoreCase) ||
                !text.Contains("books", StringComparison.OrdinalIgnoreCase) ||
                result.Segments.Any(segment => segment.Evidence.SourceId != input.UploadedFileId.ToString("D")))
                throw new InvalidDataException();
        });
        if (localFixture)
        {
            await SafeStage("Local Tamil OCR scanned PDF", async ct =>
            {
                using var file = File.OpenRead(Fixture("tamil.pdf"));
                var input = new DocumentInputRequest(Guid.NewGuid(), Guid.NewGuid(),
                    "tamil.pdf", "application/pdf", file.Length);
                var result = await service.RecognizeAsync(input, file, ct);
                var text = string.Join(" ", result.Segments.Select(segment => segment.Text));
                if (result.UploadedFileId != input.UploadedFileId ||
                    text.Count(c => c is >= '\u0B80' and <= '\u0BFF') < 5 ||
                    result.Segments.Any(segment => segment.Evidence.SourceId != input.UploadedFileId.ToString("D")))
                    throw new InvalidDataException();
            });
        }
    }

    [LiveProviderFact("voice")]
    public async Task Voice_transcribes_synthetic_english_and_tamil()
    {
        var settings = Options.Create(new AiOptions
        {
            Enabled = true, ApiKey = Required("VOICE_API_KEY"),
            Endpoint = Required("VOICE_ENDPOINT"), TranscriptionModel = Required("VOICE_MODEL"),
            TranscriptionResponseFormat = Environment.GetEnvironmentVariable("VOICE_RESPONSE_FORMAT") is { Length: > 0 } format ? format : "auto",
            MaxAttempts = 1
        });
        if (!settings.Value.Endpoint.EndsWith("/", StringComparison.Ordinal))
            throw new XunitException("VOICE_ENDPOINT must end with a slash.");
        using var http = Client(settings.Value.Endpoint);
        var service = new OpenAiCompatibleVoiceTranscriber(http, settings);
        await SafeStage("Voice English transcription", async ct =>
        {
            using var file = File.OpenRead(Fixture("en.wav"));
            var input = new VoiceInputRequest(Guid.NewGuid(), Guid.NewGuid(), "en-LK",
                "audio/wav", file.Length, Duration("en"), true);
            var result = await service.TranscribeAsync(input, file, ct);
            if (result.AudioFileId != input.AudioFileId ||
                !result.OriginalText.Contains("library", StringComparison.OrdinalIgnoreCase) ||
                !result.OriginalText.Contains("books", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
        });
        await SafeStage("Voice Tamil transcription", async ct =>
        {
            using var file = File.OpenRead(Fixture("ta.wav"));
            var input = new VoiceInputRequest(Guid.NewGuid(), Guid.NewGuid(), "ta-LK",
                "audio/wav", file.Length, Duration("ta"), true);
            var result = await service.TranscribeAsync(input, file, ct);
            if (result.AudioFileId != input.AudioFileId ||
                result.OriginalText.Count(c => c is >= '\u0B80' and <= '\u0BFF') < 5)
                throw new InvalidDataException();
        });
    }

    [LiveProviderFact("smtp")]
    public async Task Smtp_accepts_synthetic_test_message()
    {
        if (!int.TryParse(Required("SMTP_PORT"), out var port) || port is < 1 or > 65535)
            throw new XunitException("SMTP_PORT is invalid.");
        var settings = Options.Create(new SmtpOptions
        {
            Host = Required("SMTP_HOST"), Port = port, UseSsl = true,
            UserName = Required("SMTP_USERNAME"), Password = Required("SMTP_PASSWORD"),
            FromAddress = Required("SMTP_FROM_ADDRESS"), MaxAttempts = 1, TimeoutSeconds = 60
        });
        var recipient = Required("SMTP_TEST_RECIPIENT");
        var service = new EmailService(new SmtpEmailTransport(settings), settings);
        await SafeStage("SMTP server acceptance", ct => service.SendAsync(recipient,
            "REQVIORA authorized synthetic acceptance test",
            "Synthetic provider test only. No user data or login code.", ct));
        // SMTP acceptance is not proof of inbox delivery. Check the authorized mailbox separately.
    }

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new XunitException("Missing authorized configuration: " + name);
        return value;
    }

    private static string Fixture(string name) => Path.Combine(Required("REQVIORA_FIXTURE_DIR"), name);

    private static int Duration(string language)
    {
        if (!int.TryParse(File.ReadAllText(Fixture(language + ".duration")), out var duration) ||
            duration is < 1 or > 30)
            throw new InvalidDataException();
        return duration;
    }

    private static HttpClient Client(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new XunitException("Provider endpoint must be an authorized HTTPS URL without credentials or query.");
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = uri, Timeout = Timeout.InfiniteTimeSpan
        };
    }

    private static async Task SafeStage(string stage, Func<CancellationToken, Task> operation)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        try { await operation(deadline.Token); }
        catch (Exception failure)
        {
            // Only fixed categories and explicitly bounded HTTP status codes are
            // reported. Never include provider bodies, URLs, credentials or
            // exception messages, including inner exceptions.
            throw new XunitException(stage + ": FAIL (" + SafeFailureCategory(failure) + ")");
        }
    }

    private static string SafeFailureCategory(Exception failure)
    {
        if (failure is ExternalProviderException provider)
        {
            var code = provider.Code;
            foreach (var prefix in new[] { "TRANSCRIPTION", "OCR" })
            {
                var httpPrefix = prefix + "_HTTP_";
                if (code.StartsWith(httpPrefix, StringComparison.Ordinal) &&
                    code.Length == httpPrefix.Length + 3 &&
                    int.TryParse(code.AsSpan(httpPrefix.Length), out var status) &&
                    status is >= 100 and <= 599)
                    return prefix + "_HTTP_" + status;
                foreach (var suffix in new[] { "_TIMEOUT", "_UNAVAILABLE", "_RETRY_LIMIT",
                    "_INVALID_RESPONSE", "_EMPTY_RESPONSE", "_RESPONSE_TOO_LARGE" })
                    if (code == prefix + suffix)
                        return prefix + suffix;
            }
            return "PROVIDER_FAILURE";
        }
        return failure switch
        {
            OperationCanceledException => "DEADLINE_OR_CANCELLATION",
            InvalidDataException => "ACCEPTANCE_CONTENT_MISMATCH",
            ArgumentException => "INPUT_OR_METADATA_VALIDATION",
            InvalidOperationException => "CONFIGURATION_OR_STATE",
            IOException => "FIXTURE_OR_IO_FAILURE",
            HttpRequestException => "TRANSPORT_FAILURE",
            _ => "UNCLASSIFIED_FAILURE"
        };
    }

    [Theory]
    [InlineData("TRANSCRIPTION_HTTP_401", "TRANSCRIPTION_HTTP_401")]
    [InlineData("TRANSCRIPTION_HTTP_429", "TRANSCRIPTION_HTTP_429")]
    [InlineData("TRANSCRIPTION_INVALID_RESPONSE", "TRANSCRIPTION_INVALID_RESPONSE")]
    [InlineData("OCR_TIMEOUT", "OCR_TIMEOUT")]
    [InlineData("TRANSCRIPTION_HTTP_401_PRIVATE", "PROVIDER_FAILURE")]
    [InlineData("UNRECOGNIZED_PRIVATE_CODE", "PROVIDER_FAILURE")]
    public void Provider_failure_category_never_includes_raw_diagnostics(string code, string expected)
    {
        var failure = new ExternalProviderException(code, "private provider detail",
            new InvalidOperationException("private inner detail"));
        Assert.Equal(expected, SafeFailureCategory(failure));
    }

    [Fact]
    public void Acceptance_content_mismatch_is_distinct_from_provider_failure()
    {
        Assert.Equal("ACCEPTANCE_CONTENT_MISMATCH",
            SafeFailureCategory(new InvalidDataException("private transcript")));
        Assert.Equal("INPUT_OR_METADATA_VALIDATION",
            SafeFailureCategory(new ArgumentException("private input")));
    }
}
