namespace FarmOps.Application.Features.Notifications;

public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    /// <summary>"None" (default: messages are only logged) or "Twilio".</summary>
    public string Provider { get; set; } = "None";

    /// <summary>Added to numbers typed with a leading zero, so 01712345678 becomes +8801712345678.</summary>
    public string DefaultCountryCode { get; set; } = "+880";

    /// <summary>The farm-local hour after which the day's summary may be sent.</summary>
    public int DigestHour { get; set; } = 7;

    /// <summary>A summary that could not be sent by this hour is dropped for the day, so nobody gets last night's news at midnight.</summary>
    public int DigestLastHour { get; set; } = 21;

    public TwilioOptions Twilio { get; set; } = new();
}

public sealed class TwilioOptions
{
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";

    /// <summary>A number or sender id Twilio lets you send SMS from.</summary>
    public string FromSms { get; set; } = "";

    /// <summary>The WhatsApp sender, for example +14155238886 for Twilio's sandbox.</summary>
    public string FromWhatsApp { get; set; } = "";
}
