using Microsoft.EntityFrameworkCore;

namespace EventManagement.Core.Data;

public sealed class EventManagementDbContext(DbContextOptions<EventManagementDbContext> options) : DbContext(options)
{
    public DbSet<EventRecord> Events => Set<EventRecord>();
    public DbSet<ParticipantRecord> Participants => Set<ParticipantRecord>();
    public DbSet<RegistrationRecord> Registrations => Set<RegistrationRecord>();
    public DbSet<TicketRecord> Tickets => Set<TicketRecord>();
    public DbSet<AccountRecord> Accounts => Set<AccountRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EventRecord>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Location).HasMaxLength(300);
            e.Property(x => x.Status).HasMaxLength(20);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Events_Capacity", "\"TotalCapacity\" BETWEEN 1 AND 100000");
                t.HasCheckConstraint("CK_Events_Seats", "\"AvailableSeats\" >= 0 AND \"AvailableSeats\" <= \"TotalCapacity\"");
                t.HasCheckConstraint("CK_Events_Status", "\"Status\" IN ('Published','Cancelled')");
            });
        });
        modelBuilder.Entity<ParticipantRecord>().Property(x => x.Name).HasMaxLength(200);
        modelBuilder.Entity<AccountRecord>(e =>
        {
            e.Property(x => x.Login).HasMaxLength(64);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(256);
            e.Property(x => x.Role).HasMaxLength(20);
            e.HasIndex(x => x.Login).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Accounts_Role", "\"Role\" IN ('Admin','Organizer')"));
        });
        modelBuilder.Entity<RegistrationRecord>(e =>
        {
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => new { x.EventId, x.UserId }).IsUnique().HasFilter("\"Status\" = 'Active'");
            e.HasOne<EventRecord>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ParticipantRecord>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Registrations_Status", "\"Status\" IN ('Active','Cancelled')"));
        });
        modelBuilder.Entity<TicketRecord>(e =>
        {
            e.Property(x => x.UniqueCode).HasMaxLength(64);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => x.RegistrationId).IsUnique();
            e.HasIndex(x => x.UniqueCode).IsUnique();
            e.HasOne<RegistrationRecord>().WithMany().HasForeignKey(x => x.RegistrationId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Tickets_Status", "\"Status\" IN ('Active','Used','Cancelled')"));
        });
    }
}
