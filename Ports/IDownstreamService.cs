namespace ApiGateway.Ports;

/// <summary>
/// Port interface for calling downstream services
/// </summary>
public interface IDownstreamService
{
    /// <summary>
    /// Forwards a request to a downstream service
    /// </summary>
    Task<ServiceResponse> ForwardRequestAsync(string serviceName, string path, string method, object? body = null);
}

public class ServiceResponse
{
    public int StatusCode { get; set; }
    public string Content { get; set; } = string.Empty;
    public Dictionary<string, string> Headers { get; set; } = new();
}