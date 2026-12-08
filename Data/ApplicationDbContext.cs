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
        public DbSet<InventoryMovement> InventoryMovements { get; set; }
        public DbSet<FoodItem> FoodItems { get; set; }
        public DbSet<PushSubscription> PushSubscriptions { get; set; }
        public DbSet<StaffTask> StaffTasks { get; set; }
        public DbSet<LostAndFoundItem> LostAndFoundItems { get; set; }
        public DbSet<FundRequest> FundRequests { get; set; }
        public DbSet<FinanceTransaction> FinanceTransactions { get; set; }
        public DbSet<SalaryPayment> SalaryPayments { get; set; }
        public DbSet<FolioCharge> FolioCharges { get; set; }
        public DbSet<FolioPayment> FolioPayments { get; set; }
        public DbSet<LoyaltyTransaction> LoyaltyTransactions { get; set; }
        public DbSet<HotelKnowledgeEntry> HotelKnowledgeEntries { get; set; }
        public DbSet<ChatConversation> ChatConversations { get; set; }
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<ChatPendingAction> ChatPendingActions { get; set; }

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
                entity.HasIndex(d => d.ScopeKey);
                entity.HasOne(d => d.HeadStaff)
                    .WithMany()
                    .HasForeignKey(d => d.HeadStaffId)
                    .OnDelete(DeleteBehavior.SetNull);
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
                    .OnDelete(DeleteBehavior.SetNull);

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

            builder.Entity<StaffTask>(entity =>
            {
                entity.HasKey(t => t.Id);
                entity.HasOne(t => t.Department)
                    .WithMany()
                    .HasForeignKey(t => t.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(t => t.AssignedToUser)
                    .WithMany()
                    .HasForeignKey(t => t.AssignedToUserId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(t => t.AssignedByUser)
                    .WithMany()
                    .HasForeignKey(t => t.AssignedByUserId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(t => t.AssignedToUserId);
                entity.HasIndex(t => t.Status);
            });

            builder.Entity<LostAndFoundItem>(entity =>
            {
                entity.HasKey(l => l.Id);
                entity.HasOne(l => l.Room)
                    .WithMany()
                    .HasForeignKey(l => l.RoomId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(l => l.Status);
            });

            builder.Entity<InventoryItem>(entity =>
            {
                entity.HasKey(i => i.Id);
                entity.HasOne(i => i.Department)
                    .WithMany()
                    .HasForeignKey(i => i.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(i => i.DepartmentScope);
            });

            builder.Entity<InventoryMovement>(entity =>
            {
                entity.HasKey(m => m.Id);
                entity.HasOne(m => m.InventoryItem)
                    .WithMany()
                    .HasForeignKey(m => m.InventoryItemId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(m => m.InventoryItemId);
            });

            builder.Entity<FundRequest>(entity =>
            {
                entity.HasKey(f => f.Id);
                entity.HasIndex(f => f.RequestCode).IsUnique();
                entity.HasOne(f => f.Department)
                    .WithMany()
                    .HasForeignKey(f => f.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(f => f.RequestedByUser)
                    .WithMany()
                    .HasForeignKey(f => f.RequestedByUserId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(f => f.Status);
            });

            builder.Entity<FinanceTransaction>(entity =>
            {
                entity.HasKey(ft => ft.Id);
                entity.HasOne(ft => ft.Department)
                    .WithMany()
                    .HasForeignKey(ft => ft.DepartmentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(ft => ft.Type);
                entity.HasIndex(ft => ft.Category);
                entity.HasIndex(ft => ft.TransactionDate);
            });

            builder.Entity<SalaryPayment>(entity =>
            {
                entity.HasKey(sp => sp.Id);
                entity.HasOne(sp => sp.StaffMember)
                    .WithMany()
                    .HasForeignKey(sp => sp.StaffMemberId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(sp => sp.PayPeriod);
                entity.HasIndex(sp => sp.StaffMemberId);
                entity.HasIndex(sp => new { sp.StaffMemberId, sp.PayPeriod })
                    .IsUnique()
                    .HasFilter("\"StaffMemberId\" IS NOT NULL");
            });

            builder.Entity<FolioCharge>(entity =>
            {
                entity.HasKey(fc => fc.Id);
                entity.HasOne(fc => fc.Booking)
                    .WithMany(b => b.FolioCharges)
                    .HasForeignKey(fc => fc.BookingId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(fc => fc.BookingId);
            });

            builder.Entity<FolioPayment>(entity =>
            {
                entity.HasKey(fp => fp.Id);
                entity.HasOne(fp => fp.Booking)
                    .WithMany(b => b.FolioPayments)
                    .HasForeignKey(fp => fp.BookingId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(fp => fp.BookingId);
            });

            builder.Entity<LoyaltyTransaction>(entity =>
            {
                entity.HasKey(lt => lt.Id);
                entity.HasOne(lt => lt.User)
                    .WithMany()
                    .HasForeignKey(lt => lt.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(lt => lt.Booking)
                    .WithMany()
                    .HasForeignKey(lt => lt.BookingId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(lt => lt.UserId);
                entity.HasIndex(lt => lt.BookingId);
                entity.HasIndex(lt => lt.CreatedAt);
            });

            builder.Entity<HotelKnowledgeEntry>(entity =>
            {
                entity.HasKey(k => k.Id);
                entity.HasIndex(k => k.EntryType);
                entity.HasIndex(k => k.Audience);
                entity.HasIndex(k => new { k.EntryType, k.IsPublished, k.DisplayOrder });
            });

            builder.Entity<ChatConversation>(entity =>
            {
                entity.HasKey(c => c.Id);
                entity.HasOne(c => c.User)
                    .WithMany()
                    .HasForeignKey(c => c.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(c => c.UserId);
                entity.HasIndex(c => c.VisitorSessionId);
                entity.HasIndex(c => c.UpdatedAt);
            });

            builder.Entity<ChatMessage>(entity =>
            {
                entity.HasKey(m => m.Id);
                entity.HasOne(m => m.Conversation)
                    .WithMany(c => c.Messages)
                    .HasForeignKey(m => m.ConversationId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(m => new { m.ConversationId, m.CreatedAt });
            });

            builder.Entity<ChatPendingAction>(entity =>
            {
                entity.HasKey(pa => pa.Id);
                entity.HasOne(pa => pa.Conversation)
                    .WithMany(c => c.PendingActions)
                    .HasForeignKey(pa => pa.ConversationId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(pa => new { pa.ConversationId, pa.Status });
                entity.HasIndex(pa => pa.ExpiresAt);
            });
        }

    }
}