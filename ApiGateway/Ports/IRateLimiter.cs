namespace ApiGateway.Ports;

/// <summary>
/// Port interface for rate limiting functionality
/// </summary>
public interface IRateLimiter
{
    /// <summary>
    /// Checks if a request from a client is allowed based on rate limits
    /// </summary>
    /// <param name="clientId">Unique identifier for the client</param>
    /// <param name="endpoint">The endpoint being accessed</param>
    /// <returns>True if request is allowed, false if rate limit exceeded</returns>
    Task<bool> IsRequestAllowedAsync(string clientId, string endpoint);

    /// <summary>
    /// Gets the remaining number of requests for a client
    /// </summary>
    Task<int> GetRemainingRequestsAsync(string clientId, string endpoint);

    /// <summary>
    /// Resets the rate limit counter for a client
    /// </summary>
    Task ResetLimitAsync(string clientId, string endpoint);
}