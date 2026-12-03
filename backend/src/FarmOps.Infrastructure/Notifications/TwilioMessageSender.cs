using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Features.Notifications;
using FarmOps.Domain.Enums;

namespace FarmOps.Infrastructure.Notifications;

/// <summary>Sends SMS and WhatsApp messages through Twilio's Messages API. The account token is only ever sent to Twilio.</summary>
public sealed class TwilioMessageSender(HttpClient http, IOptions<NotificationOptions> options, ILogger<TwilioMessageSender> logger) : IMessageSender
{
    private TwilioOptions Twilio => options.Value.Twilio;

    public string Provider => "Twilio";

    public bool IsReady => !string.IsNullOrWhiteSpace(Twilio.AccountSid) && !string.IsNullOrWhiteSpace(Twilio.AuthToken)
                           && (!string.IsNullOrWhiteSpace(Twilio.FromSms) || !string.IsNullOrWhiteSpace(Twilio.FromWhatsApp));

    public async Task<MessageResult> SendAsync(AlertChannel channel, string toPhone, string text, CancellationToken ct)
    {
        var whatsApp = channel == AlertChannel.WhatsApp;
        var from = whatsApp ? Twilio.FromWhatsApp : Twilio.FromSms;
        if (!IsReady || string.IsNullOrWhiteSpace(from))
            return MessageResult.Fail(whatsApp ? "WhatsApp is not set up on this server." : "SMS is not set up on this server.");

        string Address(string number) => whatsApp ? $"whatsapp:{number}" : number;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"2010-04-01/Accounts/{Uri.EscapeDataString(Twilio.AccountSid)}/Messages.json")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = Address(toPhone),
                ["From"] = Address(from),
                ["Body"] = text
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Twilio.AccountSid}:{Twilio.AuthToken}")));

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return MessageResult.Ok();

            var reason = await ReadReasonAsync(response, ct);
            logger.LogWarning("Twilio refused a message to {Phone}: {Status} {Reason}", PhoneNumber.Mask(toPhone), (int)response.StatusCode, reason);
            return MessageResult.Fail($"Twilio said: {reason}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not reach Twilio to send a message to {Phone}", PhoneNumber.Mask(toPhone));
            return MessageResult.Fail("Could not reach the message provider. It will be tried again.");
        }
    }

    private static async Task<string> ReadReasonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("message", out var message) && message.GetString() is { Length: > 0 } text)
                return text.Length <= 200 ? text : text[..200];
        }
        catch (JsonException)
        {
        }
        return $"HTTP {(int)response.StatusCode}";
    }
}

/// <summary>Used when no provider is configured: nothing is delivered, and the app says so rather than pretending.</summary>
public sealed class NoMessageSender : IMessageSender
{
    public string Provider => "None";
    public bool IsReady => false;

    public Task<MessageResult> SendAsync(AlertChannel channel, string toPhone, string text, CancellationToken ct) =>
        Task.FromResult(MessageResult.Fail("No message provider is set up on this server."));
}
