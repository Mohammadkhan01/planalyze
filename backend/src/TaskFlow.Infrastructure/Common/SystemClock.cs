using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Common;

internal sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
