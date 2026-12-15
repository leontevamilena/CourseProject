using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.App.Data;

/// <summary>
/// Контекст EF Core для существующей БД Lakmus (MSSQL).
/// Схема описана code-first, но миграции не используются: БД уже создана.
/// </summary>
public class LakmusDbContext : DbContext
{
    public const string DefaultConnectionString =
        "Data Source=localhost\\SQLEXPRESS;Initial Catalog=Lakmus;Integrated Security=True;TrustServerCertificate=True";

    public LakmusDbContext(DbContextOptions<LakmusDbContext> options) : base(options)
    {
    }

    public DbSet<Role> Roles { get; set; } = null!;
    public DbSet<User> Users { get; set; } = null!;
    public DbSet<Master> Masters { get; set; } = null!;
    public DbSet<MasterService> MasterServices { get; set; } = null!;
    public DbSet<ServiceCategory> ServiceCategories { get; set; } = null!;
    public DbSet<Service> Services { get; set; } = null!;
    public DbSet<AppointmentStatus> AppointmentStatuses { get; set; } = null!;
    public DbSet<WorkShift> WorkShifts { get; set; } = null!;
    public DbSet<Appointment> Appointments { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Role>(e =>
        {
            e.ToTable("Role");
            e.HasKey(x => x.RoleId).HasName("PK_Role");
            e.Property(x => x.Name).HasMaxLength(30).IsRequired();
            e.HasAlternateKey(x => x.Name).HasName("UQ_Role_Name");
        });

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("User", t =>
                t.HasCheckConstraint("CK_User_Phone", "[Phone] LIKE '+7[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'"));
            e.HasKey(x => x.UserId).HasName("PK_User");
            e.Property(x => x.FullName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(12).IsRequired();
            e.HasAlternateKey(x => x.Phone).HasName("UQ_User_Phone");
            e.Property(x => x.PasswordHash).HasMaxLength(255).IsRequired();
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.Property(x => x.CreatedAt)
                .HasColumnType("datetime2(0)")
                .HasDefaultValueSql("sysdatetime()");

            e.HasOne(x => x.Role)
                .WithMany(r => r.Users)
                .HasForeignKey(x => x.RoleId)
                .HasConstraintName("FK_User_Role")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Master>(e =>
        {
            e.ToTable("Master");
            e.HasKey(x => x.MasterId).HasName("PK_Master");
            e.Property(x => x.Specialization).HasMaxLength(100).IsRequired();

            // Связь 1:1 с User (UQ_Master_UserId).
            e.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("UQ_Master_UserId");
            e.HasOne(x => x.User)
                .WithOne(u => u.Master)
                .HasForeignKey<Master>(x => x.UserId)
                .HasConstraintName("FK_Master_User")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MasterService>(e =>
        {
            e.ToTable("MasterService");
            e.HasKey(x => new { x.MasterId, x.ServiceId }).HasName("PK_MasterService");

            e.HasOne(x => x.Master)
                .WithMany(m => m.MasterServices)
                .HasForeignKey(x => x.MasterId)
                .HasConstraintName("FK_MasterService_Master")
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Service)
                .WithMany(s => s.MasterServices)
                .HasForeignKey(x => x.ServiceId)
                .HasConstraintName("FK_MasterService_Service")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceCategory>(e =>
        {
            e.ToTable("ServiceCategory");
            e.HasKey(x => x.CategoryId).HasName("PK_ServiceCategory");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasAlternateKey(x => x.Name).HasName("UQ_ServiceCategory_Name");
        });

        modelBuilder.Entity<Service>(e =>
        {
            e.ToTable("Service", t =>
            {
                t.HasCheckConstraint("CK_Service_Price", "[Price] >= 0");
                t.HasCheckConstraint("CK_Service_Duration", "[DurationMinutes] > 0");
            });
            e.HasKey(x => x.ServiceId).HasName("PK_Service");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.Property(x => x.IsActive).HasDefaultValue(true);

            e.HasOne(x => x.Category)
                .WithMany(c => c.Services)
                .HasForeignKey(x => x.CategoryId)
                .HasConstraintName("FK_Service_ServiceCategory")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppointmentStatus>(e =>
        {
            e.ToTable("AppointmentStatus");
            e.HasKey(x => x.StatusId).HasName("PK_AppointmentStatus");
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasAlternateKey(x => x.Name).HasName("UQ_AppointmentStatus_Name");
        });

        modelBuilder.Entity<WorkShift>(e =>
        {
            e.ToTable("WorkShift", t =>
                t.HasCheckConstraint("CK_WorkShift_Time", "[EndTime] > [StartTime]"));
            e.HasKey(x => x.WorkShiftId).HasName("PK_WorkShift");
            e.Property(x => x.WorkDate).HasColumnType("date");
            e.Property(x => x.StartTime).HasColumnType("time(0)");
            e.Property(x => x.EndTime).HasColumnType("time(0)");

            // Альтернативные ключи: по мастеру и дате; пара (Id, MasterId) — цель составного FK из Appointment.
            e.HasAlternateKey(x => new { x.MasterId, x.WorkDate }).HasName("UQ_WorkShift_Master_Date");
            e.HasAlternateKey(x => new { x.WorkShiftId, x.MasterId }).HasName("UQ_WorkShift_Id_Master");

            e.HasOne(x => x.Master)
                .WithMany(m => m.WorkShifts)
                .HasForeignKey(x => x.MasterId)
                .HasConstraintName("FK_WorkShift_Master")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Appointment>(e =>
        {
            e.ToTable("Appointment");
            e.HasKey(x => x.AppointmentId).HasName("PK_Appointment");
            e.Property(x => x.StartTime).HasColumnType("datetime2(0)");
            e.Property(x => x.CreatedAt)
                .HasColumnType("datetime2(0)")
                .HasDefaultValueSql("sysdatetime()");

            e.HasIndex(x => new { x.MasterId, x.StartTime }).HasDatabaseName("IX_Appointment_Master_StartTime");
            e.HasIndex(x => x.WorkShiftId).HasDatabaseName("IX_Appointment_WorkShift");

            e.HasOne(x => x.Client)
                .WithMany(u => u.ClientAppointments)
                .HasForeignKey(x => x.ClientId)
                .HasConstraintName("FK_Appointment_Client")
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Master)
                .WithMany(m => m.Appointments)
                .HasForeignKey(x => x.MasterId)
                .HasConstraintName("FK_Appointment_Master")
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Service)
                .WithMany(s => s.Appointments)
                .HasForeignKey(x => x.ServiceId)
                .HasConstraintName("FK_Appointment_Service")
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Status)
                .WithMany(s => s.Appointments)
                .HasForeignKey(x => x.StatusId)
                .HasConstraintName("FK_Appointment_Status")
                .OnDelete(DeleteBehavior.Restrict);

            // Составной FK: (WorkShiftId, MasterId) -> WorkShift(WorkShiftId, MasterId).
            e.HasOne(x => x.WorkShift)
                .WithMany(w => w.Appointments)
                .HasForeignKey(x => new { x.WorkShiftId, x.MasterId })
                .HasPrincipalKey(w => new { w.WorkShiftId, w.MasterId })
                .HasConstraintName("FK_Appointment_WorkShift")
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
