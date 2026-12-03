namespace AdTrackerApi.Services;

public sealed class RabbitMqSettings
{
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string QueueName { get; set; } = "ad-events";
    public int RetryDelaySeconds { get; set; } = 5;
    public int MaxRetryAttempts { get; set; } = 5;
}
