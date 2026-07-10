using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);

        // SequentialGuid already ascends in SQL Server's comparison order, so the primary key is a
        // fine clustered index: inserts append rather than splitting pages mid-index.
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.UserName).IsRequired().HasMaxLength(64);
        builder.Property(u => u.Email).IsRequired().HasMaxLength(256);
        builder.Property(u => u.FullName).IsRequired().HasMaxLength(128);

        // BCrypt output is exactly 60 chars, but the column is 200 so that a future migration to
        // Argon2id (longer encoded form) does not need to alter a table under load.
        builder.Property(u => u.PasswordHash).IsRequired().HasMaxLength(200).IsUnicode(false);
        builder.Property(u => u.SecurityStamp).IsRequired().HasMaxLength(64).IsUnicode(false);

        builder.Property(u => u.IsActive).HasDefaultValue(true);
        builder.Property(u => u.FailedLoginAttempts).HasDefaultValue(0);

        builder.Property(u => u.CreatedBy).HasMaxLength(128);
        builder.Property(u => u.ModifiedBy).HasMaxLength(128);
        builder.Property(u => u.DeletedBy).HasMaxLength(128);

        // Filtered unique indexes. The filter excludes soft-deleted rows, so a username can be
        // reused after the original account is deleted - which a plain unique index would forbid
        // forever, on a row nobody can see.
        builder.HasIndex(u => u.UserName)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Users_UserName");

        builder.HasIndex(u => u.Email)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Users_Email");

        // Login resolves a user by name OR email; both indexes above serve it.
        builder.HasIndex(u => u.EmployeeId).HasDatabaseName("IX_Users_EmployeeId");
        builder.HasIndex(u => u.IsDeleted).HasDatabaseName("IX_Users_IsDeleted");

        builder.HasMany(u => u.UserRoles)
            .WithOne(ur => ur.User)
            .HasForeignKey(ur => ur.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(u => u.RefreshTokens)
            .WithOne()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // The backing fields, not the read-only IReadOnlyCollection facades.
        builder.Metadata.FindNavigation(nameof(User.UserRoles))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);
        builder.Metadata.FindNavigation(nameof(User.RefreshTokens))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        // Not a column. Drained by the UnitOfWork before SaveChanges.
        builder.Ignore(u => u.DomainEvents);
    }
}
