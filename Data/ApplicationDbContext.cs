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

        public DbSet<Book> Books { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Seed initial data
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
