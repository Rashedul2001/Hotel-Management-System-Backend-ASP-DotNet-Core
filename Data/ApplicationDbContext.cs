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

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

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
        }

    }
}