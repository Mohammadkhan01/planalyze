using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using FarmOps.Application.Features.Alerts;
using FarmOps.Application.Features.Notifications;
using FarmOps.Domain.Enums;
using FarmOps.Infrastructure.Notifications;

namespace FarmOps.Tests.Unit;

public sealed class NotificationTextTests
{
    [Theory]
    [InlineData("01712345678", "+8801712345678")]
    [InlineData("017-1234 5678", "+8801712345678")]
    [InlineData("+880 1712-345678", "+8801712345678")]
    [InlineData("8801712345678", "+8801712345678")]
    [InlineData("008801712345678", "+8801712345678")]
    public void Phone_numbers_are_turned_into_the_international_form(string typed, string expected) =>
        Assert.Equal(expected, PhoneNumber.Normalize(typed, "+880"));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123")]
    [InlineData("1712345678")]
    public void Numbers_that_cannot_be_read_are_refused(string typed) => Assert.Null(PhoneNumber.Normalize(typed, "+880"));

    [Fact]
    public void A_masked_number_shows_only_the_last_four_digits() => Assert.Equal("**********5678", PhoneNumber.Mask("+8801712345678"));

    private static IReadOnlyList<FarmAlerts> Sample(int extra = 0, bool twoFarms = false)
    {
        var alerts = new List<AlertDto>
        {
            new("mortality-high", "critical", "Broiler batch", null, null, null, "/cycles/1"),
            new("stock-low", "warning", "Feed", null, 12, null, "/stock")
        };
        for (var i = 0; i < extra; i++) alerts.Add(new AlertDto("buyer-due", "warning", $"Buyer {i}", null, 1000 + i, 9, "/buyers"));
        return twoFarms
            ? [new FarmAlerts("Main farm", alerts), new FarmAlerts("River farm", [new AlertDto("stock-low", "warning", "Medicine", null, 2, null, "/stock")])]
            : [new FarmAlerts("Main farm", alerts)];
    }

    [Fact]
    public void The_message_names_the_farm_puts_critical_items_first_and_stays_short()
    {
        var text = AlertMessages.Compose("en", "Huzaif Farm", new DateOnly(2026, 12, 4), Sample(extra: 40));
        Assert.Contains("Huzaif Farm", text);
        Assert.Contains("Broiler batch", text);
        Assert.True(text.Length <= 700, $"{text.Length} characters");
        Assert.True(text.Split('\n').Length <= 11);
        Assert.StartsWith("!", text.Split('\n').First(l => l.Contains("Broiler batch")).TrimStart());
    }

    [Fact]
    public void The_message_can_be_written_in_bangla()
    {
        var text = AlertMessages.Compose("bn", "Huzaif Farm", new DateOnly(2026, 12, 4), Sample());
        Assert.Contains("Broiler batch", text);
        Assert.Contains(text, c => c is >= '\u0980' and <= '\u09FF');
    }

    [Fact]
    public void Farm_names_are_shown_only_when_more_than_one_farm_has_something_to_report()
    {
        var one = AlertMessages.Compose("en", "Huzaif Farm", new DateOnly(2026, 12, 4), Sample());
        var two = AlertMessages.Compose("en", "Huzaif Farm", new DateOnly(2026, 12, 4), Sample(twoFarms: true));
        Assert.DoesNotContain("Main farm", one);
        Assert.Contains("Main farm", two);
        Assert.Contains("River farm", two);
    }

    private sealed class Recorder(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        public string? Form;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Form = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static TwilioMessageSender Sender(Recorder handler, TwilioOptions? twilio = null) => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.twilio.com/") },
        Options.Create(new NotificationOptions { Provider = "Twilio", Twilio = twilio ?? new TwilioOptions { AccountSid = "ACtest", AuthToken = "secret-token", FromSms = "+15005550006", FromWhatsApp = "+14155238886" } }),
        NullLogger<TwilioMessageSender>.Instance);

    [Fact]
    public async Task An_SMS_goes_to_the_messages_endpoint_with_the_account_login()
    {
        var handler = new Recorder(HttpStatusCode.Created, "{}");
        var result = await Sender(handler).SendAsync(AlertChannel.Sms, "+8801712345678", "Hello", CancellationToken.None);

        Assert.True(result.Sent);
        Assert.Equal("https://api.twilio.com/2010-04-01/Accounts/ACtest/Messages.json", handler.Request!.RequestUri!.ToString());
        Assert.Equal("Basic", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("ACtest:secret-token", Encoding.UTF8.GetString(Convert.FromBase64String(handler.Request.Headers.Authorization.Parameter!)));
        Assert.Contains("To=%2B8801712345678", handler.Form);
        Assert.Contains("From=%2B15005550006", handler.Form);
        Assert.Contains("Body=Hello", handler.Form);
    }

    [Fact]
    public async Task A_WhatsApp_message_uses_the_whatsapp_prefix_on_both_numbers()
    {
        var handler = new Recorder(HttpStatusCode.Created, "{}");
        await Sender(handler).SendAsync(AlertChannel.WhatsApp, "+8801712345678", "Hi", CancellationToken.None);

        Assert.Contains("To=whatsapp%3A%2B8801712345678", handler.Form);
        Assert.Contains("From=whatsapp%3A%2B14155238886", handler.Form);
    }

    [Fact]
    public async Task A_refusal_comes_back_as_a_readable_reason_that_never_includes_the_token()
    {
        var handler = new Recorder(HttpStatusCode.BadRequest, "{\"code\":21211,\"message\":\"The 'To' number is not a valid phone number.\"}");
        var result = await Sender(handler).SendAsync(AlertChannel.Sms, "+8801", "Hi", CancellationToken.None);

        Assert.False(result.Sent);
        Assert.Contains("not a valid phone number", result.Error);
        Assert.DoesNotContain("secret-token", result.Error);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_account_is_not_set_up()
    {
        var handler = new Recorder(HttpStatusCode.Created, "{}");
        var sender = Sender(handler, new TwilioOptions());

        Assert.False(sender.IsReady);
        Assert.False((await sender.SendAsync(AlertChannel.Sms, "+8801712345678", "Hi", CancellationToken.None)).Sent);
        Assert.Null(handler.Request);
    }

    [Fact]
    public async Task A_channel_with_no_sender_number_is_refused_without_calling_Twilio()
    {
        var handler = new Recorder(HttpStatusCode.Created, "{}");
        var sender = Sender(handler, new TwilioOptions { AccountSid = "ACtest", AuthToken = "t", FromSms = "+15005550006" });

        Assert.False((await sender.SendAsync(AlertChannel.WhatsApp, "+8801712345678", "Hi", CancellationToken.None)).Sent);
        Assert.Null(handler.Request);
    }
}
