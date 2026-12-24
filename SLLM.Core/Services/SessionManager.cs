using Microsoft.EntityFrameworkCore;
using SLLM.Core.Models;
using SLLM.Core.Storage;

namespace SLLM.Core.Services;

public class SessionManager
{
    private readonly IDbContextFactory<SllmDbContext> _factory;

    public SessionManager(IDbContextFactory<SllmDbContext> factory)
    {
        _factory = factory;
    }

    public ChatSession CreateSession(string title = "New chat", Guid? workspaceId = null)
    {
        using var db = _factory.CreateDbContext();

        var now = DateTime.UtcNow;

        var session = new ChatSession
        {
            Id = Guid.NewGuid(),
            Title = title,
            WorkspaceId = workspaceId,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Sessions.Add(session);
        db.SaveChanges();

        return session;
    }

    public ChatSession? GetSession(Guid id)
    {
        using var db = _factory.CreateDbContext();

        return db.Sessions.Find(id);
    }

    public void SetWorkspace(Guid sessionId, Guid? workspaceId)
    {
        using var db = _factory.CreateDbContext();
        db.Sessions.Where(s => s.Id == sessionId)
            .ExecuteUpdate(setters => setters.SetProperty(s => s.WorkspaceId, workspaceId));
    }

    public IReadOnlyList<ChatSession> GetSessions()
    {
        using var db = _factory.CreateDbContext();

        return db.Sessions
            .AsNoTracking()
            .OrderByDescending(s => s.UpdatedAt)
            .ToList();
    }

    public void RenameSession(Guid id, string newTitle)
    {
        if (string.IsNullOrWhiteSpace(newTitle))
        {
            throw new ArgumentException(
                "Session title cannot be empty.",
                nameof(newTitle));
        }

        using var db = _factory.CreateDbContext();

        db.Sessions
            .Where(s => s.Id == id)
            .ExecuteUpdate(setters => setters
                .SetProperty(s => s.Title, newTitle)
                .SetProperty(s => s.UpdatedAt, DateTime.UtcNow));
    }

    public bool DeleteSession(Guid id)
    {
        using var db = _factory.CreateDbContext();

        return db.Sessions
            .Where(s => s.Id == id)
            .ExecuteDelete() > 0;
    }

    public ChatMessage AddMessage(
        Guid sessionId,
        MessageRole role,
        string content,
        bool isIncomplete = false)
    {
        using var db = _factory.CreateDbContext();

        var session = db.Sessions.Find(sessionId);

        if (session == null)
        {
            throw new KeyNotFoundException("Session not found.");
        }

        var now = DateTime.UtcNow;

        var message = new ChatMessage
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            Role = role,
            Content = content,
            CreatedAt = now,
            IsIncomplete = isIncomplete
        };

        session.UpdatedAt = now;

        db.Messages.Add(message);
        db.SaveChanges();

        return message;
    }

    public IReadOnlyList<ChatMessage> GetMessages(Guid sessionId)
    {
        using var db = _factory.CreateDbContext();

        return db.Messages
            .AsNoTracking()
            .Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.CreatedAt)
            .ToList();
    }

    public static string GenerateTitle(string prompt)
    {
        const int maxLength = 40;

        string title = prompt.Trim();

        if (title.Length > maxLength)
        {
            title = title.Substring(0, maxLength)
                .TrimEnd(' ', ',', '.', '!', '?', ':', ';', '-', '—') + "...";
        }

        return title;
    }
}