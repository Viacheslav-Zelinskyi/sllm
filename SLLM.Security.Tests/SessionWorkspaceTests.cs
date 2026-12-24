using Microsoft.EntityFrameworkCore;
using SLLM.Core.Models;
using SLLM.Core.Services;
using SLLM.Core.Storage;

namespace SLLM.Security.Tests;

public sealed class SessionWorkspaceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("sllm-session-workspace-");

    [Fact]
    public void InitializeUpgradesLegacySqliteDbAndPreservesSessionBindings()
    {
        var factory = new TestDbFactory(new DbContextOptionsBuilder<SllmDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_root.FullName, "sessions.db")};Pooling=False")
            .Options);
        Guid legacyId = Guid.NewGuid();
        const string date = "2026-01-01 00:00:00";
        using (var db = factory.CreateDbContext())
        {
            db.Database.ExecuteSqlRaw("""
                CREATE TABLE Sessions (Id TEXT NOT NULL PRIMARY KEY, Title TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);
                CREATE TABLE Messages (Id TEXT NOT NULL PRIMARY KEY, SessionId TEXT NOT NULL REFERENCES Sessions (Id), Role TEXT NOT NULL, Content TEXT NOT NULL, CreatedAt TEXT NOT NULL, IsIncomplete INTEGER NOT NULL);
                """);
            db.Database.ExecuteSqlInterpolated($"INSERT INTO Sessions VALUES ({legacyId}, 'Legacy', {date}, {date})");
            db.Database.ExecuteSqlInterpolated($"INSERT INTO Messages VALUES ({Guid.NewGuid()}, {legacyId}, 'User', 'Existing message', {date}, 0)");
            db.Initialize();
        }

        var sessions = new SessionManager(factory);
        Assert.Null(sessions.GetSession(legacyId)!.WorkspaceId);
        Assert.Equal("Existing message", Assert.Single(sessions.GetMessages(legacyId)).Content);

        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var first = sessions.CreateSession("First", a);
        var second = sessions.CreateSession("Second", b);
        sessions.SetWorkspace(legacyId, a);
        sessions.SetWorkspace(first.Id, null);

        using (var db = factory.CreateDbContext())
            db.Initialize();

        Assert.Equal(a, sessions.GetSession(legacyId)!.WorkspaceId);
        Assert.Null(sessions.GetSession(first.Id)!.WorkspaceId);
        Assert.Equal(b, sessions.GetSession(second.Id)!.WorkspaceId);
    }

    public void Dispose() => _root.Delete(recursive: true);

    private sealed class TestDbFactory(DbContextOptions<SllmDbContext> options) : IDbContextFactory<SllmDbContext>
    {
        public SllmDbContext CreateDbContext() => new(options);
    }
}