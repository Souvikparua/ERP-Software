namespace SmartERP.Common.Abstractions;

/// <summary>
/// Marker for anything the persistence layer can treat as an entity with identity.
/// Exists so generic repositories can be constrained without knowing the key type.
/// </summary>
public interface IEntity
{
}

/// <summary>
/// An entity with a strongly typed primary key.
/// </summary>
/// <typeparam name="TKey">The primary key type. Across SmartERP this is always <see cref="Guid"/>.</typeparam>
public interface IEntity<out TKey> : IEntity
    where TKey : notnull
{
    TKey Id { get; }
}

/// <summary>
/// Written to on every insert and update. Implemented by <see cref="Entities.AuditableEntity"/>
/// and populated automatically by the <c>AuditingInterceptor</c> in each service's
/// Infrastructure layer - never by hand in a service method.
/// </summary>
public interface IAuditable
{
    DateTime CreatedAtUtc { get; set; }
    string? CreatedBy { get; set; }
    DateTime? ModifiedAtUtc { get; set; }
    string? ModifiedBy { get; set; }
}

/// <summary>
/// Rows are never physically deleted. An ERP needs to answer "who deleted this invoice
/// and when" during an audit, and a hard DELETE cannot.
/// </summary>
/// <remarks>
/// Every DbContext applies a global query filter on <see cref="IsDeleted"/>, so ordinary
/// queries never see soft-deleted rows. Use <c>IgnoreQueryFilters()</c> to inspect them.
/// </remarks>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAtUtc { get; set; }
    string? DeletedBy { get; set; }
}

/// <summary>
/// Opt-in optimistic concurrency, mapped to a SQL Server <c>rowversion</c> column.
/// </summary>
/// <remarks>
/// Applied only where concurrent writes are realistic and losing one would corrupt data -
/// stock levels being the obvious case: two warehouse clerks dispatching the last unit at
/// the same moment must not both succeed. Putting a rowversion on every table would cost
/// 8 bytes per row and a concurrency exception on benign edits.
/// </remarks>
public interface IHasRowVersion
{
    byte[] RowVersion { get; set; }
}
