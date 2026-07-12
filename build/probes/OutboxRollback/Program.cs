using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Contracts.Identity;
using SmartERP.EventBus;
using SmartERP.Identity.Infrastructure.Persistence;

// ---------------------------------------------------------------------------------------------
// Does a rolled-back transaction really publish nothing?
//
// This is the single claim the entire outbox pattern rests on, asserted in comments across
// IEventPublisher and UnitOfWork. It has never been tested. Test it.
//
//   Case A  publish an event, then make SaveChanges FAIL.
//           Expect: no OutboxMessage row, and nothing on the broker.
//
//   Case B  publish an event, then let SaveChanges succeed.
//           Expect: an OutboxMessage row, drained within seconds, and a message on the broker.
//
// Run against the compose stack (SQL on :1433, RabbitMQ on :5672 / :15672).
// ---------------------------------------------------------------------------------------------

var env = LoadDotEnv(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", ".env"));

// The probe runs on the HOST, so it reaches SQL Server at localhost - not at
// host.docker.internal, which only resolves inside a container.
var sqlPort = env.GetValueOrDefault("SQLSERVER_PORT", "1433");
var sqlDatabase = env.GetValueOrDefault("SQLSERVER_DB", "Erp");
var sqlUser = env.GetValueOrDefault("SQLSERVER_USER")
    ?? throw new InvalidOperationException("SQLSERVER_USER missing from .env");
var sqlPassword = env.GetValueOrDefault("SQLSERVER_PASSWORD")
    ?? throw new InvalidOperationException("SQLSERVER_PASSWORD missing from .env");

var rabbitUser = env.GetValueOrDefault("RABBITMQ_USER", "smarterp");
var rabbitPassword = env.GetValueOrDefault("RABBITMQ_PASSWORD")
    ?? throw new InvalidOperationException("RABBITMQ_PASSWORD missing from .env");

var settings = new Dictionary<string, string?>
{
    ["ConnectionStrings:IdentityDb"] =
        $"Server=localhost,{sqlPort};Database={sqlDatabase};User Id={sqlUser};Password={sqlPassword};TrustServerCertificate=true;Encrypt=true",
    ["EventBus:Transport"] = "RabbitMq",
    ["EventBus:Host"] = "localhost",
    ["EventBus:Port"] = "5672",
    ["EventBus:Username"] = rabbitUser,
    ["EventBus:Password"] = rabbitPassword,
    ["EventBus:Enabled"] = "true",
    ["EventBus:OutboxQueryDelaySeconds"] = "1"
};

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddInMemoryCollection(settings);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

builder.Services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
builder.Services.AddSingleton<ICurrentUser, ProbeCurrentUser>();
// IdentityDbContext now takes ICurrentTenant for its global tenant filter. This probe is about the
// outbox, not tenancy, so a tenant-less stub is exactly right - the outbox tables are not
// tenant-scoped, and a null tenant leaves the filter inert.
builder.Services.AddSingleton<ICurrentTenant, ProbeCurrentTenant>();

builder.Services.AddDbContext<IdentityDbContext>(o =>
    o.UseSqlServer(settings["ConnectionStrings:IdentityDb"]!,
        sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "auth")));

// The real wiring: MassTransit + the EF Core bus outbox, exactly as Identity configures it.
builder.Services.AddSmartErpEventBus<IdentityDbContext>(builder.Configuration, "Development");

using var host = builder.Build();

// Starting the host starts the bus AND the outbox delivery service that drains staged rows.
await host.StartAsync();

using var rabbit = CreateRabbitClient(rabbitUser, rabbitPassword);

var failures = 0;

// Non-static so it can close over `failures`. Local functions cannot be overloaded, hence the
// single signature with an optional detail.
void Report(bool condition, string description, string detail = "")
{
    if (condition)
    {
        Console.WriteLine($"  [pass] {description}");
        return;
    }

    Console.WriteLine($"  [FAIL] {description}  {detail}");
    failures++;
}

Console.WriteLine();
Console.WriteLine("=== Case A: transaction rolls back ================================");

var publishedBeforeA = await GetPublishCountAsync(rabbit);
var outboxBeforeA = await CountOutboxAsync(host);
Console.WriteLine($"  broker publish count before : {publishedBeforeA}");
Console.WriteLine($"  outbox rows before          : {outboxBeforeA}");

var rolledBack = false;
await using (var scope = host.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();

    // Stage an event. With UseBusOutbox() this writes an OutboxMessage entity into `db`'s change
    // tracker; it does NOT touch RabbitMQ.
    await events.PublishAsync(new UserCreated
    {
        UserId = Guid.NewGuid(),
        UserName = "probe.rollback",
        Email = "probe.rollback@smarterp.local",
        FullName = "Rollback Probe",
        Roles = ["Employee"]
    });

    // Now poison the SAME transaction. Inserting a Role whose primary key already exists is a
    // deterministic SQL failure, and it fails at COMMIT - after the outbox row has been staged.
    // That is precisely the window the pattern exists to make safe: the event is written, the
    // domain write then dies, and the two must live or die together.
    //
    // EF wraps a single SaveChangesAsync in one implicit transaction, so the OutboxMessage insert
    // and the Roles insert are in the same batch. Either both land or neither does.
    var existingRoleId = await db.Roles.Select(r => r.Id).FirstAsync();
    db.Roles.Add(SmartERP.Identity.Domain.Entities.Role.Seed(
        existingRoleId, "Duplicate", "duplicate primary key, on purpose"));

    try
    {
        await db.SaveChangesAsync();
        Console.WriteLine("  [FAIL] SaveChanges was supposed to throw and did not");
        failures++;
    }
    catch (DbUpdateException)
    {
        rolledBack = true;
        Console.WriteLine("  SaveChanges threw DbUpdateException, as designed");
    }
}

// Give the outbox delivery service more than its 1s query delay to do something wrong.
await Task.Delay(TimeSpan.FromSeconds(4));

var outboxAfterA = await CountOutboxAsync(host);
var publishedAfterA = await GetPublishCountAsync(rabbit);

Console.WriteLine($"  outbox rows after           : {outboxAfterA}");
Console.WriteLine($"  broker publish count after  : {publishedAfterA}");

Report(rolledBack, "SaveChanges failed and the transaction rolled back");
Report(outboxAfterA == outboxBeforeA, "no OutboxMessage row survived the rollback",
    $"before={outboxBeforeA} after={outboxAfterA}");
Report(publishedAfterA == publishedBeforeA, "NOTHING was published to the broker",
    $"before={publishedBeforeA} after={publishedAfterA}");

Console.WriteLine();
Console.WriteLine("=== Case B: transaction commits ==================================");

var publishedBeforeB = await GetPublishCountAsync(rabbit);
Console.WriteLine($"  broker publish count before : {publishedBeforeB}");

await using (var scope = host.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();

    await events.PublishAsync(new UserCreated
    {
        UserId = Guid.NewGuid(),
        UserName = "probe.commit",
        Email = "probe.commit@smarterp.local",
        FullName = "Commit Probe",
        Roles = ["Employee"]
    });

    await db.SaveChangesAsync();
    Console.WriteLine("  SaveChanges committed");
}

// Wait for the delivery service to drain the staged row.
var drained = false;
for (var attempt = 0; attempt < 15 && !drained; attempt++)
{
    await Task.Delay(TimeSpan.FromSeconds(1));
    drained = await CountOutboxAsync(host) == 0 && await GetPublishCountAsync(rabbit) > publishedBeforeB;
}

var publishedAfterB = await GetPublishCountAsync(rabbit);
var outboxAfterB = await CountOutboxAsync(host);

Console.WriteLine($"  broker publish count after  : {publishedAfterB}");
Console.WriteLine($"  outbox rows after drain     : {outboxAfterB}");

Report(publishedAfterB > publishedBeforeB, "the committed event WAS published to the broker",
    $"before={publishedBeforeB} after={publishedAfterB}");
Report(outboxAfterB == 0, "the outbox drained itself after delivery", $"rows={outboxAfterB}");

await host.StopAsync();

Console.WriteLine();
Console.WriteLine("==================================================================");
if (failures == 0)
{
    Console.WriteLine("PASS - the outbox is transactional.");
    return 0;
}

Console.WriteLine($"FAIL - {failures} check(s) failed.");
return 1;

// ---------------------------------------------------------------------------------------------


static async Task<int> CountOutboxAsync(IHost host)
{
    await using var scope = host.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    return await db.Database
        .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM auth.OutboxMessage")
        .SingleAsync();
}


static HttpClient CreateRabbitClient(string user, string password)
{
    var client = new HttpClient { BaseAddress = new Uri("http://localhost:15672/") };
    var credentials = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{user}:{password}"));
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    return client;
}

// Total messages the broker has accepted since it started. A delta of zero across Case A is the
// proof that nothing leaked out of a rolled-back transaction.
static async Task<long> GetPublishCountAsync(HttpClient rabbit)
{
    using var response = await rabbit.GetAsync("api/overview");
    response.EnsureSuccessStatusCode();

    await using var stream = await response.Content.ReadAsStreamAsync();
    using var document = await JsonDocument.ParseAsync(stream);

    if (document.RootElement.TryGetProperty("message_stats", out var stats) &&
        stats.TryGetProperty("publish", out var publish))
    {
        return publish.GetInt64();
    }

    return 0;
}

static Dictionary<string, string> LoadDotEnv(string path)
{
    var resolved = Path.GetFullPath(path);
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    if (!File.Exists(resolved))
    {
        throw new FileNotFoundException($".env not found at {resolved}. Run from the repository root.");
    }

    foreach (var line in File.ReadAllLines(resolved))
    {
        if (line.StartsWith('#') || !line.Contains('=')) continue;
        var index = line.IndexOf('=');
        result[line[..index].Trim()] = line[(index + 1)..].Trim();
    }

    return result;
}

/// <summary>No request, so no tenant. The outbox tables are not tenant-scoped anyway.</summary>
internal sealed class ProbeCurrentTenant : CurrentTenantBase
{
    protected override Guid? ResolveFromContext() => null;
}

/// <summary>No HTTP request here, so there is no current user. Same as a MassTransit consumer.</summary>
internal sealed class ProbeCurrentUser : ICurrentUser
{
    public Guid? UserId => null;
    public string? UserName => "outbox-probe";
    public string? Email => null;
    public Guid? EmployeeId => null;
    public IReadOnlyList<string> Roles => [];
    public bool IsAuthenticated => false;
    public string? CorrelationId => "outbox-probe";
    public bool IsInRole(string role) => false;
    public Guid RequireUserId() => throw new InvalidOperationException("No user in the probe.");
}
