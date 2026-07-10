using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Persistence.Configurations;

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.Name).IsRequired().HasMaxLength(32);
        builder.Property(r => r.NormalisedName).IsRequired().HasMaxLength(32);
        builder.Property(r => r.Description).IsRequired().HasMaxLength(256);
        builder.Property(r => r.CreatedBy).HasMaxLength(128);
        builder.Property(r => r.ModifiedBy).HasMaxLength(128);
        builder.Property(r => r.DeletedBy).HasMaxLength(128);

        // Uniqueness on the normalised name gives case-insensitive uniqueness without depending on
        // the database collation - which differs between a developer's SQLEXPRESS and the container.
        builder.HasIndex(r => r.NormalisedName)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_Roles_NormalisedName");

        builder.Ignore(r => r.DomainEvents);
        builder.Metadata.FindNavigation(nameof(Role.UserRoles))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles");

        // Composite key: the database refuses a duplicate grant, rather than trusting SetRoles to.
        builder.HasKey(ur => new { ur.UserId, ur.RoleId });

        builder.Property(ur => ur.AssignedAtUtc).IsRequired();

        builder.HasOne(ur => ur.Role)
            .WithMany(r => r.UserRoles)
            .HasForeignKey(ur => ur.RoleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(ur => ur.RoleId).HasDatabaseName("IX_UserRoles_RoleId");
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        // SHA-256 hex is 64 chars, ASCII. IsUnicode(false) halves the index size.
        builder.Property(t => t.TokenHash).IsRequired().HasMaxLength(64).IsUnicode(false);
        builder.Property(t => t.ReplacedByTokenHash).HasMaxLength(64).IsUnicode(false);
        builder.Property(t => t.RevokedReason).HasMaxLength(256);
        builder.Property(t => t.CreatedByIp).HasMaxLength(45);   // fits an IPv6 literal
        builder.Property(t => t.UserAgent).HasMaxLength(512);

        // Every refresh is a lookup by hash. Unique, because two rows with the same hash would mean
        // a collision in the CSPRNG or a bug, and either way the database should refuse.
        builder.HasIndex(t => t.TokenHash)
            .IsUnique()
            .HasDatabaseName("UX_RefreshTokens_TokenHash");

        // Replay detection walks the chain forwards through this column.
        builder.HasIndex(t => t.ReplacedByTokenHash)
            .HasDatabaseName("IX_RefreshTokens_ReplacedByTokenHash")
            .HasFilter("[ReplacedByTokenHash] IS NOT NULL");

        builder.HasIndex(t => t.UserId).HasDatabaseName("IX_RefreshTokens_UserId");

        // Serves the nightly purge of dead tokens.
        builder.HasIndex(t => t.ExpiresAtUtc).HasDatabaseName("IX_RefreshTokens_ExpiresAtUtc");

        builder.Ignore(t => t.DomainEvents);
    }
}

public sealed class UserPreferenceConfiguration : IEntityTypeConfiguration<UserPreference>
{
    public void Configure(EntityTypeBuilder<UserPreference> builder)
    {
        builder.ToTable("UserPreferences");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        // Stored as int, not string. A renamed enum member must not silently change what is
        // persisted, and the client sends "dark"/"light"/"system" which the API maps explicitly.
        builder.Property(p => p.Theme).HasConversion<int>().IsRequired();

        builder.Property(p => p.DefaultPageSize).HasDefaultValue(20);
        builder.Property(p => p.Locale).IsRequired().HasMaxLength(16).IsUnicode(false);

        builder.Property(p => p.DashboardLayoutJson)
            .HasMaxLength(UserPreference.MaxDashboardLayoutLength);

        builder.Property(p => p.CreatedBy).HasMaxLength(128);
        builder.Property(p => p.ModifiedBy).HasMaxLength(128);
        builder.Property(p => p.DeletedBy).HasMaxLength(128);

        builder.HasOne(p => p.User)
            .WithOne()
            .HasForeignKey<UserPreference>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => p.UserId)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_UserPreferences_UserId");

        builder.Ignore(p => p.DomainEvents);
    }
}
