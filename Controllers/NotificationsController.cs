using System.Security.Claims;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace FarmManagement.Controllers;

public class NotificationsController(NpgsqlDataSource database) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var command = database.CreateCommand("""
            SELECT message, created_at AT TIME ZONE 'Europe/Kyiv', read_at IS NOT NULL
            FROM notifications
            WHERE user_id = @userId
            ORDER BY id DESC;
            """);
        command.Parameters.AddWithValue("userId", userId);

        var items = new List<FarmNotification>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new FarmNotification(reader.GetString(0), reader.GetDateTime(1), reader.GetBoolean(2)));
        }

        return View(items);
    }

    [HttpPost]
    public async Task<IActionResult> ReadAll(CancellationToken cancellationToken)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var command = database.CreateCommand("""
            UPDATE notifications
            SET read_at = CURRENT_TIMESTAMP
            WHERE user_id = @userId AND read_at IS NULL;
            """);
        command.Parameters.AddWithValue("userId", userId);
        await command.ExecuteNonQueryAsync(cancellationToken);

        return RedirectToAction(nameof(Index));
    }
}
