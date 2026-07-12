using SmartERP.Common.Abstractions;
using SmartERP.Common.Guids;

namespace SmartERP.Common.Entities;

/// <summary>
/// Root of every persistent type in SmartERP.
/// </summary>
/// <remarks>
/// <para>
/// The key is a <see cref="Guid"/> rather than an <c>int</c> identity. In a distributed system an
/// <c>int</c> identity forces a database round trip before an entity has identity, which makes it
/// impossible to build an aggregate + its outbox message + its child rows in memory and commit them
/// in one transaction. It also means two services can never merge data without a key collision.
/// </para>
/// <para>
/// The cost of a Guid key is index fragmentation, because random Guids insert into the middle of a
/// clustered index. <see cref="SequentialGuid.NewGuid"/> solves that: it produces Guids that ascend
/// in SQL Server's peculiar comparison order, so inserts go to the end of the index like an identity
/// column would.
/// </para>
/// </remarks>
public abstract class BaseEntity : IEntity<Guid>, IHasDomainEvents
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected BaseEntity() => Id = SequentialGuid.NewGuid();

    protected BaseEntity(Guid id) => Id = id;

    public Guid Id { get; protected set; }

    /// <summary>
    /// Domain events raised but not yet dispatched. Not mapped to a column.
    /// </summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void RaiseDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// Entities are equal when they are the same type and carry the same identity.
    /// Two <c>Employee</c> instances loaded by different queries are the same employee;
    /// two with default ids are not equal to each other, because neither has identity yet.
    /// </summary>
    public override bool Equals(object? obj)
    {
        if (obj is not BaseEntity other) return false;
        if (ReferenceEquals(this, other)) return true;
        if (GetType() != other.GetType()) return false;
        if (Id == Guid.Empty || other.Id == Guid.Empty) return false;
        return Id == other.Id;
    }

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public static bool operator ==(BaseEntity? left, BaseEntity? right) => Equals(left, right);

    public static bool operator !=(BaseEntity? left, BaseEntity? right) => !Equals(left, right);
}

/// <summary>
/// A <see cref="BaseEntity"/> that additionally records who touched it and when, and is
/// soft-deleted rather than removed. Almost every ERP table wants this.
/// </summary>
/// <remarks>
/// All six audit properties are filled in by the <c>AuditingInterceptor</c> registered on each
/// service's DbContext. If you find yourself assigning <c>CreatedBy</c> in a service method, the
/// interceptor is not wired up.
/// </remarks>
public abstract class AuditableEntity : BaseEntity, IAuditable, ISoftDeletable
{
    protected AuditableEntity() { }

    protected AuditableEntity(Guid id) : base(id) { }

    public DateTime CreatedAtUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public string? ModifiedBy { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public string? DeletedBy { get; set; }
}

/// <summary>
/// An <see cref="AuditableEntity"/> that additionally belongs to a tenant. The base class for every
/// tenant-owned aggregate root in SmartERP - employees, products, invoices, and so on.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TenantId"/> has no public setter. It is stamped once by the tenant interceptor on
/// insert, from <c>ICurrentTenant</c>, exactly as the audit columns are stamped - never assigned in a
/// service method. Making it settable would let a caller write a row into another tenant by accident,
/// which is precisely the failure the shared-database model has to prevent.
/// </para>
/// <para>
/// EF still populates it: the interceptor writes through the change-tracker entry (the backing field),
/// and materialisation uses the private setter. The domain simply cannot reassign it.
/// </para>
/// </remarks>
public abstract class TenantEntity : AuditableEntity, ITenantScoped
{
    protected TenantEntity() { }

    protected TenantEntity(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
}
