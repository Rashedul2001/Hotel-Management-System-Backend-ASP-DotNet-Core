using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data
{

    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<Room> Rooms { get; set; }
        public DbSet<RoomImage> RoomImages { get; set; }
        public DbSet<Amenity> Amenities { get; set; }
        public DbSet<Review> Reviews { get; set; }
        public DbSet<UserProfile> UserProfiles { get; set; }
        public DbSet<Booking> Bookings { get; set; }
        public DbSet<SystemSetting> SystemSettings { get; set; }
        public DbSet<Offer> Offers { get; set; }
        public DbSet<RoomType> RoomTypes { get; set; }
        public DbSet<GalleryImage> GalleryImages { get; set; }
        public DbSet<ContactMessage> ContactMessages { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Designation> Designations { get; set; }
        public DbSet<StaffMember> StaffMembers { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<SystemLog> SystemLogs { get; set; }
        public DbSet<ClientErrorLog> ClientErrorLogs { get; set; }
        public DbSet<HousekeepingTask> HousekeepingTasks { get; set; }
        public DbSet<MaintenanceWorkOrder> MaintenanceWorkOrders { get; set; }
        public DbSet<RoomServiceOrder> RoomServiceOrders { get; set; }
        public DbSet<InventoryItem> InventoryItems { get; set; }
        public DbSet<FoodItem> FoodItems { get; set; }
        public DbSet<PushSubscription> PushSubscriptions { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<AuditLog>(entity =>
            {
                entity.HasKey(a => a.Id);
                entity.HasIndex(a => a.Timestamp);
                entity.HasIndex(a => a.Category);
                entity.HasIndex(a => a.Action);
                entity.HasIndex(a => a.UserId);
            });

            builder.Entity<SystemLog>(entity =>
            {
                entity.HasKey(s => s.Id);
                entity.HasIndex(s => s.Timestamp);
                entity.HasIndex(s => s.LogLevel);
                entity.HasIndex(s => s.SourceContext);
            });

            builder.Entity<ClientErrorLog>(entity =>
            {
                entity.HasKey(c => c.Id);
                entity.HasIndex(c => c.Timestamp);
                entity.HasIndex(c => c.Severity);
            });

            builder.Entity<Department>(entity =>
            {
                entity.HasKey(d => d.Id);
                entity.HasIndex(d => d.Code).IsUnique();
                entity.HasIndex(d => d.Name);
            });

            builder.Entity<Designation>(entity =>
            {
                entity.HasKey(dg => dg.Id);
                entity.HasOne(dg => dg.Department)
                    .WithMany(d => d.Designations)
                    .HasForeignKey(dg => dg.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<StaffMember>(entity =>
            {
                entity.HasKey(s => s.Id);
                entity.HasIndex(s => s.StaffCode).IsUnique();
                entity.HasIndex(s => s.Email);
                entity.HasOne(s => s.Department)
                    .WithMany(d => d.StaffMembers)
                    .HasForeignKey(s => s.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(s => s.Designation)
                    .WithMany()
                    .HasForeignKey(s => s.DesignationId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(s => s.User)
                    .WithMany()
                    .HasForeignKey(s => s.UserId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<ApplicationUser>(entity =>
            {
                entity.HasOne(u => u.Department)
                    .WithMany()
                    .HasForeignKey(u => u.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<RoomType>()
                .HasIndex(rt => rt.Name)
                .IsUnique();

            builder.Entity<SystemSetting>()
                .HasIndex(s => s.Key)
                .IsUnique();

            builder.Entity<Offer>(entity =>
            {
                entity.HasOne(o => o.Room)
                    .WithMany()
                    .HasForeignKey(o => o.RoomId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<Room>()
                .HasIndex(r => r.RoomNumber)
                .IsUnique();

            builder.Entity<Booking>(entity =>
            {
                entity.HasKey(b => b.Id);

                entity.HasOne(b => b.Room)
                    .WithMany(r => r.Bookings)
                    .HasForeignKey(b => b.RoomId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(b => b.User)
                    .WithMany()
                    .HasForeignKey(b => b.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(b => b.Offer)
                    .WithMany()
                    .HasForeignKey(b => b.OfferId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(b => b.RoomId);
                entity.HasIndex(b => b.UserId);
                entity.HasIndex(b => b.TransactionId);
            });

            builder.Entity<UserProfile>(entity =>
            {
                entity.HasKey(p => p.Id);

                entity.HasOne(p => p.User)
                    .WithOne(u => u.Profile)
                    .HasForeignKey<UserProfile>(p => p.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(p => p.UserId)
                    .IsUnique();
            });

            builder.Entity<PushSubscription>(entity =>
            {
                entity.HasKey(ps => ps.Id);

                entity.HasOne(ps => ps.User)
                    .WithMany()
                    .HasForeignKey(ps => ps.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(ps => ps.UserId);
                entity.HasIndex(ps => ps.Endpoint);
            });
        }

    }
}