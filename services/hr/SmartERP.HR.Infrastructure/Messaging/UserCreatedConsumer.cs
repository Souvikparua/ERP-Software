using MassTransit;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Contracts.Identity;
using SmartERP.HR.Application.Abstractions;

namespace SmartERP.HR.Infrastructure.Messaging;

/// <summary>
/// Links an Identity login to the employee it was created for.
/// </summary>
/// <remarks>
/// <para>
/// HR's first integration-event consumer, and the proof that the event path between two services
/// works. When Identity creates a user for an existing employee, that account's <c>EmployeeId</c>
/// rides on <see cref="UserCreated"/>; this consumer stores the login's id on the employee so HR
/// screens can show "has a login" and the Attendance module can key off it later.
/// </para>
/// <para>
/// Delivery is at-least-once, so this must be idempotent - MassTransit's inbox deduplicates on
/// MessageId, and <see cref="Domain.Entities.Employee.LinkUser"/> is a no-op if already linked, so a
/// redelivery changes nothing.
/// </para>
/// <para>
/// The consumer runs with no HTTP request and therefore no ambient tenant. The event carries its
/// tenant, and <c>ICurrentTenant.Change</c> resolves it for the duration of the handler - without it
/// the global query filter would hide the employee (unresolved tenant on a write path is a bug) or,
/// worse, the update would target the wrong tenant.
/// </para>
/// </remarks>
public sealed class UserCreatedConsumer : IConsumer<UserCreated>
{
    private readonly IEmployeeRepository _employees;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<UserCreatedConsumer> _logger;

    public UserCreatedConsumer(
        IEmployeeRepository employees,
        IUnitOfWork unitOfWork,
        ICurrentTenant currentTenant,
        ILogger<UserCreatedConsumer> logger)
    {
        _employees = employees;
        _unitOfWork = unitOfWork;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<UserCreated> context)
    {
        var message = context.Message;

        // A user created without an employee id is a service or administrator account, not a person
        // HR tracks. Nothing to link.
        if (message.EmployeeId is not { } employeeId)
        {
            return;
        }

        using (_currentTenant.Change(message.TenantId))
        {
            var employee = await _employees.FindByIdAsync(employeeId, context.CancellationToken);

            if (employee is null)
            {
                // The login references an employee this service does not have. Not an error worth
                // failing the message over - the employee may live in a tenant we did not expect, or
                // was removed. Log and move on rather than parking a message that will never succeed.
                _logger.LogWarning(
                    "UserCreated for user {UserId} references employee {EmployeeId}, which was not found in tenant {TenantId}.",
                    message.UserId, employeeId, message.TenantId);
                return;
            }

            if (employee.UserId == message.UserId)
            {
                return; // already linked; a redelivery
            }

            employee.LinkUser(message.UserId);
            await _unitOfWork.SaveChangesAsync(context.CancellationToken);

            _logger.LogInformation(
                "Linked login {UserId} to employee {EmployeeId} ({Code}).",
                message.UserId, employee.Id, employee.Code);
        }
    }
}
