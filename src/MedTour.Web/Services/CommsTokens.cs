using Azure.Communication.Identity;

namespace MedTour.Web.Services;

public record CommsAccess(string UserId, string Token);

/// <summary>Issues the short-lived token a browser needs to join a video call.</summary>
public interface ICommsTokens
{
    /// <param name="userId">The person's video identity, or null to create one.</param>
    Task<CommsAccess> IssueAsync(string? userId);
}

public class AzureCommsTokens(string connectionString) : ICommsTokens
{
    private readonly CommunicationIdentityClient _client = new(connectionString);

    public async Task<CommsAccess> IssueAsync(string? userId)
    {
        var user = userId is null
            ? (await _client.CreateUserAsync()).Value
            : new Azure.Communication.CommunicationUserIdentifier(userId);
        // The service's default lifetime; the browser asks again if a call outlasts it.
        var token = await _client.GetTokenAsync(user, [CommunicationTokenScope.VoIP]);
        return new CommsAccess(user.Id, token.Value.Token);
    }
}
