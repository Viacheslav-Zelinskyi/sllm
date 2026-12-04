using Microsoft.EntityFrameworkCore;
using SLLM.Core.Models;

namespace SLLM.Core.Storage
{
    public class SllmDbContext : DbContext
    {
        public SllmDbContext(DbContextOptions<SllmDbContext> options)
            : base(options)
        {
        }

        public DbSet<ChatSession> Sessions { get; set; }
        public DbSet<ChatMessage> Messages { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ChatMessage>()
                .HasOne<ChatSession>()
                .WithMany()
                .HasForeignKey(m => m.SessionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ChatMessage>()
                .Property(m => m.Role)
                .HasConversion<string>();
        }

        public void Initialize()
        {
            Database.EnsureCreated();
        }
    }
}
