using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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

            // Existing installations used EnsureCreated, not EF migrations.
            // Keep the schema check and upgrade in the same SQLite write transaction.
            using var transaction = Database.BeginTransaction();
            using var command = Database.GetDbConnection().CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Sessions') WHERE name = 'WorkspaceId'";
            if (Convert.ToInt64(command.ExecuteScalar()) == 0)
                Database.ExecuteSqlRaw("ALTER TABLE Sessions ADD COLUMN WorkspaceId TEXT NULL");
            transaction.Commit();
        }
    }
}
