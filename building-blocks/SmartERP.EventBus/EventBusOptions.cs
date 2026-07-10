using System.ComponentModel.DataAnnotations;

namespace SmartERP.EventBus;

/// <summary>
/// Which transport events travel over.
/// </summary>
public enum EventBusTransport
{
    /// <summary>
    /// In-process, no broker. Messages published in this process are consumed in this process.
    /// </summary>
    /// <remarks>
    /// For unit tests and for running a single service on a laptop with no Docker daemon. It is a
    /// <em>lie</em> in any multi-service scenario: Sales publishes <c>InvoiceRaised</c>, nothing in the
    /// Sales process consumes it, and the event evaporates with no error. Never set this in Staging
    /// or Production - <see cref="EventBusOptions.Validate"/> refuses to let you.
    /// </remarks>
    InMemory = 0,

    /// <summary>RabbitMQ. The real one.</summary>
    RabbitMq = 1
}

/// <summary>
/// Bound from the <c>EventBus</c> configuration section.
/// </summary>
/// <example>
/// <code>
/// "EventBus": {
///   "Transport": "RabbitMq",
///   "Host": "rabbitmq",
///   "Port": 5672,
///   "VirtualHost": "/",
///   "Username": "smarterp",
///   "Password": "from-user-secrets-or-env",
///   "RetryCount": 3,
///   "RetryIntervalSeconds": 5,
///   "OutboxQueryDelaySeconds": 1
/// }
/// </code>
/// </example>
public sealed class EventBusOptions
{
    public const string SectionName = "EventBus";

    public EventBusTransport Transport { get; set; } = EventBusTransport.RabbitMq;

    [Required]
    public string Host { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 5672;

    public string VirtualHost { get; set; } = "/";

    [Required]
    public string Username { get; set; } = "guest";

    /// <summary>
    /// Never committed. Supplied by user-secrets locally and by the environment in Docker/CI.
    /// </summary>
    [Required]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Immediate redelivery attempts before the message goes to <c>_error</c>.
    /// </summary>
    /// <remarks>
    /// Small on purpose. Retrying a poison message 100 times does not make it less poisonous; it
    /// makes the queue back up and the logs useless. Three attempts catches the transient blip -
    /// a deadlock, a failover - and gives up on the deterministic bug.
    /// </remarks>
    [Range(0, 10)]
    public int RetryCount { get; set; } = 3;

    [Range(1, 300)]
    public int RetryIntervalSeconds { get; set; } = 5;

    /// <summary>
    /// How often the outbox delivery service sweeps for staged messages.
    /// </summary>
    /// <remarks>
    /// This is the floor on end-to-end event latency, and therefore on how stale the dashboard can
    /// be. One second is a deliberate trade: lower burns CPU polling an empty table across seven
    /// services; higher and a user notices the dashboard lagging their own invoice.
    /// </remarks>
    [Range(1, 60)]
    public int OutboxQueryDelaySeconds { get; set; } = 1;

    /// <summary>
    /// Set false to disable the bus entirely. Publishing becomes a logged no-op.
    /// </summary>
    /// <remarks>
    /// Exists so an integration test can exercise a controller without a broker, and so a service
    /// can be started for a migration without one. Disabling it in a running system means other
    /// services silently stop hearing about anything that happens here.
    /// </remarks>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Fails fast on a configuration that would be silently wrong at runtime.
    /// </summary>
    /// <param name="environmentName">The ASP.NET Core environment name.</param>
    /// <exception cref="InvalidOperationException">The configuration is unsafe for this environment.</exception>
    public void Validate(string environmentName)
    {
        var isProductionLike =
            environmentName.Equals("Production", StringComparison.OrdinalIgnoreCase) ||
            environmentName.Equals("Staging", StringComparison.OrdinalIgnoreCase);

        if (!isProductionLike)
        {
            return;
        }

        if (Transport == EventBusTransport.InMemory)
        {
            throw new InvalidOperationException(
                $"EventBus:Transport is InMemory in the '{environmentName}' environment. " +
                "Integration events would be published into the void and no other service would " +
                "ever receive them. Set Transport to RabbitMq.");
        }

        if (!Enabled)
        {
            throw new InvalidOperationException(
                $"EventBus:Enabled is false in the '{environmentName}' environment. " +
                "Every integration event would be dropped.");
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            throw new InvalidOperationException(
                "EventBus:Password is not configured. Supply it via environment variable " +
                "EventBus__Password or a secrets store - never appsettings.json.");
        }

        if (Password is "guest" or "password" or "admin")
        {
            throw new InvalidOperationException(
                $"EventBus:Password is a default credential ('{Password}'). Refusing to start in " +
                $"'{environmentName}'.");
        }
    }
}
