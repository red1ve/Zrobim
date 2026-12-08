using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zrobim.Api.Auth;
using Zrobim.Api.Bookings;
using Zrobim.Api.Data;

namespace Zrobim.Api.Chat;

[ApiController]
[Authorize(Roles = Roles.Client + "," + Roles.Master)]
[Route("api/bookings/{bookingId:guid}/chat")]
public class BookingChatController(ZrobimDbContext db, TimeProvider time) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<BookingChatResponse>> Get(Guid bookingId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var pair = await FindPair(bookingId, userId, ct);
        if (pair is null)
            return NotFound();

        var recent = await db.Messages.AsNoTracking()
            .Where(m => m.Conversation.ClientId == pair.ClientId && m.Conversation.MasterId == pair.MasterId)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(100)
            .Select(m => new ChatMessageResponse(m.Id, m.Text, m.CreatedAt, m.SenderId == userId))
            .ToListAsync(ct);
        recent.Reverse();
        return new BookingChatResponse(recent);
    }

    [HttpPost]
    public async Task<ActionResult<ChatMessageResponse>> Send(Guid bookingId, SendChatMessageRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var pair = await FindPair(bookingId, userId, ct);
        if (pair is null)
            return NotFound();

        var text = request.Text.Trim();
        if (text.Length == 0)
        {
            ModelState.AddModelError(nameof(request.Text), "Напишите сообщение.");
            return ValidationProblem(ModelState);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO conversations (client_id, master_id) VALUES ({pair.ClientId}, {pair.MasterId})
            ON CONFLICT (client_id, master_id) DO NOTHING
            """, ct);

        var now = time.GetUtcNow().UtcDateTime;
        var conversation = db.Conversations.Where(c => c.ClientId == pair.ClientId && c.MasterId == pair.MasterId);
        var conversationId = await conversation.Select(c => c.Id).SingleAsync(ct);
        var message = new Message { ConversationId = conversationId, SenderId = userId, Text = text, CreatedAt = now };
        db.Messages.Add(message);
        await db.SaveChangesAsync(ct);
        await conversation.Where(c => c.LastMessageAt == null || c.LastMessageAt < now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.LastMessageAt, now), ct);
        await transaction.CommitAsync(ct);
        return new ChatMessageResponse(message.Id, message.Text, message.CreatedAt, true);
    }

    private Task<ChatPair?> FindPair(Guid bookingId, Guid userId, CancellationToken ct) =>
        db.Bookings.Where(b => b.Id == bookingId && (b.ClientId == userId || b.Master.UserId == userId) &&
                (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Completed ||
                 b.Status == BookingStatus.Disputed || b.Status == BookingStatus.ClientNoShow))
            .Select(b => new ChatPair(b.ClientId, b.MasterId))
            .SingleOrDefaultAsync(ct);

    private sealed record ChatPair(Guid ClientId, Guid MasterId);
}

public sealed record SendChatMessageRequest([Required, MaxLength(4000)] string Text);
public sealed record ChatMessageResponse(Guid Id, string? Text, DateTime CreatedAt, bool IsMine);
public sealed record BookingChatResponse(List<ChatMessageResponse> Messages);
