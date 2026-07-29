using System.Text.RegularExpressions;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Shared.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<Caterer> Caterers => Set<Caterer>();
    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<MenuType> MenuTypes => Set<MenuType>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<EventRequest> EventRequests => Set<EventRequest>();
    public DbSet<EventRequestMeal> EventRequestMeals => Set<EventRequestMeal>();
    public DbSet<EventRequestVip> EventRequestVips => Set<EventRequestVip>();
    public DbSet<EventRequestItem> EventRequestItems => Set<EventRequestItem>();
    public DbSet<WorkflowSetting> WorkflowSettings => Set<WorkflowSetting>();
    public DbSet<RequestApproval> RequestApprovals => Set<RequestApproval>();
    public DbSet<RequestReview> RequestReviews => Set<RequestReview>();
    public DbSet<RequestSequence> RequestSequences => Set<RequestSequence>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<string>().HaveMaxLength(200);
        configurationBuilder.Properties<RequestStatus>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<ApprovalStage>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<DecisionType>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<RoleName>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<EntityStatus>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>(e =>
        {
            e.HasKey(x => x.EmpNo);
            e.Property(x => x.EmpNo).HasMaxLength(8).ValueGeneratedNever();
            e.Property(x => x.ReportsTo).HasMaxLength(8);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.ReportsTo);
        });

        modelBuilder.Entity<Role>(e => e.HasKey(x => x.RoleId));

        modelBuilder.Entity<Venue>(e => e.HasKey(x => x.VenueId));

        modelBuilder.Entity<Caterer>(e => e.HasKey(x => x.CatererId));

        modelBuilder.Entity<Menu>(e => e.HasKey(x => x.MenuId));

        modelBuilder.Entity<MenuType>(e =>
        {
            e.HasKey(x => x.MenuTypeId);
            e.HasOne(x => x.Menu).WithMany(x => x.MenuTypes).HasForeignKey(x => x.MenuId);
        });

        modelBuilder.Entity<MenuItem>(e =>
        {
            e.HasKey(x => x.ItemId);
            e.Property(x => x.Price).HasPrecision(8, 2);
            e.HasOne(x => x.MenuType).WithMany(x => x.Items).HasForeignKey(x => x.MenuTypeId);
            e.HasOne(x => x.Caterer).WithMany().HasForeignKey(x => x.CatererId);
            e.HasOne<MenuItem>().WithMany().HasForeignKey(x => x.ReplacesItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.EmpNo).HasMaxLength(8);
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmpNo);
            e.HasOne<Caterer>().WithMany().HasForeignKey(x => x.CatererId);
        });

        modelBuilder.Entity<EventRequest>(e =>
        {
            e.HasKey(x => x.RequestId);
            e.Property(x => x.RequestId).HasMaxLength(20).ValueGeneratedNever();
            e.Property(x => x.InitiatorEmpNo).HasMaxLength(8);
            e.Property(x => x.AssignedLeadEmpNo).HasMaxLength(8);
            e.Property(x => x.AssignedHrEmpNo).HasMaxLength(8);
            e.Property(x => x.LeadOverrideReason).HasMaxLength(255);
            e.Property(x => x.EstimatedCost).HasPrecision(10, 2);
            e.HasOne(x => x.Venue).WithMany().HasForeignKey(x => x.VenueId);
            e.HasOne(x => x.Caterer).WithMany().HasForeignKey(x => x.CatererId);
            e.HasOne(x => x.Initiator).WithMany().HasForeignKey(x => x.InitiatorEmpNo);
            e.HasOne(x => x.AssignedLead).WithMany().HasForeignKey(x => x.AssignedLeadEmpNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedHr).WithMany().HasForeignKey(x => x.AssignedHrEmpNo).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.AssignedLeadEmpNo);
            e.HasIndex(x => x.AssignedHrEmpNo);
            e.HasMany(x => x.Meals).WithOne().HasForeignKey(x => x.RequestId);
            e.HasMany(x => x.Vips).WithOne().HasForeignKey(x => x.RequestId);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.RequestId);
            e.HasMany(x => x.Approvals).WithOne().HasForeignKey(x => x.RequestId);
        });

        modelBuilder.Entity<EventRequestMeal>(e =>
        {
            e.HasKey(x => x.RequestMealId);
            e.Property(x => x.RequestId).HasMaxLength(20);
            e.Property(x => x.Headcount).HasDefaultValue(1);
            e.HasIndex(x => new { x.RequestId, x.MenuId }).IsUnique(); // a meal can't be added twice
            e.HasOne(x => x.Menu).WithMany().HasForeignKey(x => x.MenuId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EventRequestVip>(e =>
        {
            e.HasKey(x => x.VipId);
            e.Property(x => x.RequestId).HasMaxLength(20);
        });

        modelBuilder.Entity<EventRequestItem>(e =>
        {
            e.HasKey(x => x.LineId);
            e.Property(x => x.RequestId).HasMaxLength(20);
            e.Property(x => x.UnitPriceSnapshot).HasPrecision(8, 2);
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId);
            e.HasOne<EventRequestMeal>().WithMany(m => m.Items).HasForeignKey(x => x.RequestMealId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WorkflowSetting>(e =>
        {
            e.HasKey(x => x.SettingId);
            e.Property(x => x.SettingId).ValueGeneratedNever();
            e.Property(x => x.DesignatedHrEmpNo).HasMaxLength(8);
            e.Property(x => x.BackupHrEmpNo).HasMaxLength(8);
            e.Property(x => x.UpdatedBy).HasMaxLength(8);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.DesignatedHrEmpNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.BackupHrEmpNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.UpdatedBy).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RequestApproval>(e =>
        {
            e.HasKey(x => x.ApprovalId);
            e.Property(x => x.RequestId).HasMaxLength(20);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RequestSequence>(e =>
        {
            e.HasKey(x => x.DateKey);
            e.Property(x => x.DateKey).HasMaxLength(8).ValueGeneratedNever();
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.HasKey(x => x.NotificationId);
            e.Property(x => x.EmpNo).HasMaxLength(8);
            e.Property(x => x.RequestId).HasMaxLength(20);
            e.Property(x => x.Message).HasMaxLength(500);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmpNo);
            e.HasOne<EventRequest>().WithMany().HasForeignKey(x => x.RequestId);
        });

        modelBuilder.Entity<RequestReview>(e =>
        {
            e.HasKey(x => x.ReviewId);
            e.Property(x => x.RequestId).HasMaxLength(20);
            e.HasIndex(x => x.RequestId).IsUnique();
            e.HasOne<EventRequest>().WithOne().HasForeignKey<RequestReview>(x => x.RequestId);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.ToTable(t => t.HasCheckConstraint("ck_request_review_rating", "rating BETWEEN 1 AND 5"));
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.LogId);
            e.Property(x => x.Details).HasMaxLength(2000);
        });

        // lower_snake_case tables and columns, mapped in one place
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            entity.SetTableName(ToSnakeCase(entity.ClrType.Name));
            foreach (var property in entity.GetProperties())
                property.SetColumnName(ToSnakeCase(property.Name));
        }
    }

    private static string ToSnakeCase(string name) =>
        Regex.Replace(name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();
}
