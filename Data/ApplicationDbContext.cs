using Microsoft.EntityFrameworkCore;
using BookEase.Models;

namespace BookEase.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Book> Books { get; set; }
        public DbSet<Inventory> Inventory { get; set; }
        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<SupportTicket> SupportRequests { get; set; }
        public DbSet<TicketReply> TicketReplies { get; set; }
        public DbSet<CustomerAddress> CustomerAddresses { get; set; }
        public DbSet<DamagedInventory> DamagedInventory { get; set; }
        public DbSet<SystemSetting> SystemSettings { get; set; }
        public DbSet<RoleModuleAccess> RoleModuleAccesses { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<InventoryStatusView> InventoryStatusView { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // ── User ──
            modelBuilder.Entity<User>(entity =>
            {
                entity.HasIndex(u => u.Email).IsUnique();
            });

            // ── Inventory → Book (1:1) ──
            modelBuilder.Entity<Inventory>(entity =>
            {
                entity.HasOne(i => i.Book)
                      .WithOne()
                      .HasForeignKey<Inventory>(i => i.BookId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Property(i => i.LowStockThreshold).HasDefaultValue(5);
                entity.Property(i => i.LastUpdated).HasDefaultValueSql("GETUTCDATE()");
            });

            // ── CartItem → User ──
            modelBuilder.Entity<CartItem>(entity =>
            {
                entity.HasOne(c => c.User)
                      .WithMany()
                      .HasForeignKey(c => c.UserId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(c => c.Book)
                      .WithMany()
                      .HasForeignKey(c => c.BookId)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            // ── Order → User ──
            modelBuilder.Entity<Order>(entity =>
            {
                entity.HasOne(o => o.User)
                      .WithMany()
                      .HasForeignKey(o => o.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // ── OrderItem → Order, Book ──
            modelBuilder.Entity<OrderItem>(entity =>
            {
                entity.HasOne(oi => oi.Order)
                      .WithMany(o => o.Items)
                      .HasForeignKey(oi => oi.OrderId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(oi => oi.Book)
                      .WithMany()
                      .HasForeignKey(oi => oi.BookId)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            // ── Invoice → Order ──
            modelBuilder.Entity<Invoice>(entity =>
            {
                entity.HasOne(inv => inv.Order)
                      .WithMany()
                      .HasForeignKey(inv => inv.OrderId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // ── Payment → Order ──
            modelBuilder.Entity<Payment>(entity =>
            {
                entity.HasOne(p => p.Order)
                      .WithMany(o => o.Payments)
                      .HasForeignKey(p => p.OrderId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // ── SupportRequest → User, Order ──
            modelBuilder.Entity<SupportTicket>(entity =>
            {
                entity.HasOne(s => s.User)
                      .WithMany()
                      .HasForeignKey(s => s.UserId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(s => s.Order)
                      .WithMany()
                      .HasForeignKey(s => s.OrderId)
                      .OnDelete(DeleteBehavior.NoAction);
            });

            // ── CustomerAddress → User ──
            modelBuilder.Entity<CustomerAddress>(entity =>
            {
                entity.HasOne(a => a.User)
                      .WithMany()
                      .HasForeignKey(a => a.UserId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(a => new { a.UserId, a.IsActive });
            });

            // ── TicketReply → SupportTicket ──
            modelBuilder.Entity<TicketReply>(entity =>
            {
                entity.HasOne(r => r.Ticket)
                      .WithMany(t => t.Replies)
                      .HasForeignKey(r => r.TicketId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // ── DamagedInventory → Order, Book, Ticket ──
            modelBuilder.Entity<DamagedInventory>(entity =>
            {
                entity.HasOne(d => d.Order)
                      .WithMany()
                      .HasForeignKey(d => d.OrderId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(d => d.Book)
                      .WithMany()
                      .HasForeignKey(d => d.BookId)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(d => d.Ticket)
                      .WithMany()
                      .HasForeignKey(d => d.TicketId)
                      .OnDelete(DeleteBehavior.NoAction);
            });

            // ── View_InventoryStatus (SQL View, keyless) ──
            modelBuilder.Entity<InventoryStatusView>()
                .ToView("View_InventoryStatus")
                .HasNoKey();

            // ── RoleModuleAccesses ──
            modelBuilder.Entity<RoleModuleAccess>(entity =>
            {
                entity.HasIndex(r => new { r.Role, r.ModuleKey }).IsUnique();
            });

            // ── Seed initial book data ──
            modelBuilder.Entity<Book>().HasData(
                new Book
                {
                    Id = 1,
                    Title = "The Great Gatsby",
                    Author = "F. Scott Fitzgerald",
                    ISBN = "9780743273565",
                    Description = "A story of decadence and excess, Gatsby explores the darker side of the American Dream.",
                    Price = 12.99m,
                    Stock = 15,
                    Category = "Fiction",
                    PublishedDate = new DateTime(1925, 4, 10),
                    ImageUrl = "/images/books/great-gatsby.jpg"
                },
                new Book
                {
                    Id = 2,
                    Title = "To Kill a Mockingbird",
                    Author = "Harper Lee",
                    ISBN = "9780061120084",
                    Description = "A powerful story of racial injustice and the destruction of innocence.",
                    Price = 10.50m,
                    Stock = 8,
                    Category = "Fiction",
                    PublishedDate = new DateTime(1960, 7, 11),
                    ImageUrl = "/images/books/mockingbird.jpg"
                },
                new Book
                {
                    Id = 3,
                    Title = "1984",
                    Author = "George Orwell",
                    ISBN = "9780451524935",
                    Description = "A dystopian social science fiction novel and cautionary tale.",
                    Price = 9.99m,
                    Stock = 5,
                    Category = "Science Fiction",
                    PublishedDate = new DateTime(1949, 6, 8),
                    ImageUrl = "/images/books/1984.jpg"
                }
            );
        }
    }
}
