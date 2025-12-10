namespace ApiGateway.Ports;

/// <summary>
/// Port interface for publishing messages to external messaging systems
/// </summary>
public interface IMessagePublisher
{
    /// <summary>
    /// Publishes a message to a specific topic
    /// </summary>
    /// <param name="topic">The topic/queue name</param>
    /// <param name="message">The message content</param>
    /// <param name="key">Optional message key for partitioning</param>
    Task PublishAsync(string topic, string message, string? key = null);

    /// <summary>
    /// Publishes a domain event
    /// </summary>
    Task PublishEventAsync<T>(string topic, T eventData) where T : class;
}