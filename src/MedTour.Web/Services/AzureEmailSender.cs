using Azure;
using Azure.Communication.Email;

namespace MedTour.Web.Services;

/// <summary>Sends through Azure Communication Services Email.</summary>
public class AzureEmailSender(string connectionString, string from, ILogger<AzureEmailSender> log) : IEmailSender
{
    private readonly EmailClient _client = new(connectionString);

    public async Task SendAsync(string to, string subject, string body)
    {
        try
        {
            await _client.SendAsync(WaitUntil.Started, from, to, subject, htmlContent: null, plainTextContent: body);
        }
        catch (RequestFailedException e)
        {
            // A failed send must not break the page, or reveal whether an address has an account.
            // The body is never logged: it can hold a sign-in code.
            log.LogError("Email '{Subject}' was not sent: {Status} {Code}", subject, e.Status, e.ErrorCode);
        }
    }
}

/// <summary>Keeps made-up *.test addresses (the demo accounts) in the development outbox.</summary>
public class DemoAwareEmailSender(IEmailSender outbox, IEmailSender real) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body) =>
        (to.EndsWith(".test", StringComparison.OrdinalIgnoreCase) ? outbox : real).SendAsync(to, subject, body);
}
