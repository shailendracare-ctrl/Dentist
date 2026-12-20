using System.Collections.Concurrent;

namespace MedTour.Web.Services;

public record EmailMessage(string To, string Subject, string Body, DateTimeOffset At);

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body);
}

/// <summary>
/// Stands in for a real email provider during development: nothing leaves the machine.
/// Messages are kept in memory and shown on /Dev/Outbox (Development only).
/// </summary>
public class OutboxEmailSender(TimeProvider time) : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();
    public IReadOnlyList<EmailMessage> Messages => [.. _messages];

    public Task SendAsync(string to, string subject, string body)
    {
        _messages.Enqueue(new(to, subject, body, time.GetUtcNow()));
        while (_messages.Count > 100) _messages.TryDequeue(out _);
        return Task.CompletedTask;
    }
}
