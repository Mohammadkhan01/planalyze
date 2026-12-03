using FarmOps.Domain.Enums;

namespace FarmOps.Application.Abstractions;

public sealed record MessageResult(bool Sent, string? Error)
{
    public static MessageResult Ok() => new(true, null);
    public static MessageResult Fail(string error) => new(false, error);
}

/// <summary>Sends a text message by SMS or WhatsApp. The provider behind it is chosen in configuration.</summary>
public interface IMessageSender
{
    /// <summary>The provider's name, shown to the owner, or "None" when messages are not set up.</summary>
    string Provider { get; }

    /// <summary>False when no provider is configured, so nothing can actually be delivered.</summary>
    bool IsReady { get; }

    Task<MessageResult> SendAsync(AlertChannel channel, string toPhone, string text, CancellationToken ct);
}
