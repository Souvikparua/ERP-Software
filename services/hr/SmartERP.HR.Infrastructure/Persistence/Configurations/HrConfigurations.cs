using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Infrastructure.Persistence.Configurations;

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("Departments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.TenantId).IsRequired();

        builder.Property(d => d.Name).IsRequired().HasMaxLength(128);
        builder.Property(d => d.Code).IsRequired().HasMaxLength(16).IsUnicode(false);
        builder.Property(d => d.Head).HasMaxLength(128);
        builder.Property(d => d.IsActive).HasDefaultValue(true);
        builder.Property(d => d.CreatedBy).HasMaxLength(128);
        builder.Property(d => d.ModifiedBy).HasMaxLength(128);
        builder.Property(d => d.DeletedBy).HasMaxLength(128);

        // Code is unique per tenant. TenantId leads the index, so it also serves the tenant filter.
        builder.HasIndex(d => new { d.TenantId, d.Code })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Departments_Tenant_Code");

        builder.Ignore(d => d.DomainEvents);
    }
}

public sealed class DesignationConfiguration : IEntityTypeConfiguration<Designation>
{
    public void Configure(EntityTypeBuilder<Designation> builder)
    {
        builder.ToTable("Designations");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.TenantId).IsRequired();

        builder.Property(d => d.Title).IsRequired().HasMaxLength(128);
        builder.Property(d => d.Code).IsRequired().HasMaxLength(16).IsUnicode(false);
        builder.Property(d => d.IsActive).HasDefaultValue(true);
        builder.Property(d => d.CreatedBy).HasMaxLength(128);
        builder.Property(d => d.ModifiedBy).HasMaxLength(128);
        builder.Property(d => d.DeletedBy).HasMaxLength(128);

        builder.HasIndex(d => new { d.TenantId, d.Code })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Designations_Tenant_Code");

        builder.Ignore(d => d.DomainEvents);
    }
}

public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.TenantId).IsRequired();

        builder.Property(e => e.Code).IsRequired().HasMaxLength(24).IsUnicode(false);
        builder.Property(e => e.FirstName).IsRequired().HasMaxLength(64);
        builder.Property(e => e.LastName).IsRequired().HasMaxLength(64);
        builder.Property(e => e.Email).IsRequired().HasMaxLength(256);
        builder.Property(e => e.Phone).HasMaxLength(32).IsUnicode(false);
        builder.Property(e => e.JoiningDate).IsRequired();
        builder.Property(e => e.Salary).HasPrecision(18, 2);

        // Persisted as int. A renamed enum member must not change the stored value.
        builder.Property(e => e.Status).HasConversion<int>().IsRequired();

        builder.Property(e => e.PhotoUrl).HasMaxLength(512).IsUnicode(false);
        builder.Property(e => e.CreatedBy).HasMaxLength(128);
        builder.Property(e => e.ModifiedBy).HasMaxLength(128);
        builder.Property(e => e.DeletedBy).HasMaxLength(128);

        // FullName is computed from FirstName + LastName; never a column.
        builder.Ignore(e => e.FullName);
        builder.Ignore(e => e.DomainEvents);

        builder.HasIndex(e => new { e.TenantId, e.Code })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Employees_Tenant_Code");

        builder.HasIndex(e => new { e.TenantId, e.Email })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Employees_Tenant_Email");

        builder.HasIndex(e => e.DepartmentId).HasDatabaseName("IX_Employees_DepartmentId");
        builder.HasIndex(e => e.UserId).HasDatabaseName("IX_Employees_UserId");
        builder.HasIndex(e => e.IsDeleted).HasDatabaseName("IX_Employees_IsDeleted");

        // Department and Designation are master data in THIS service, so real navigations with FKs.
        // Restrict, not cascade: deleting a department that still has employees is refused in the
        // service layer, and a stray cascade would silently take the employees with it.
        builder.HasOne(e => e.Department)
            .WithMany()
            .HasForeignKey(e => e.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Designation)
            .WithMany()
            .HasForeignKey(e => e.DesignationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
