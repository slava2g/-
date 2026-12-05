using System.Globalization;
using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class FlocksController(NpgsqlDataSource database) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT f.id, f.name, s.name, b.name, f.birds_count, f.placed_on
            FROM flocks AS f
            JOIN breeds AS b ON b.id = f.breed_id
            JOIN species AS s ON s.id = b.species_id
            ORDER BY f.name;
            """);

        var flocks = new List<FlockListItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            flocks.Add(new FlockListItem(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4),
                reader.GetFieldValue<DateOnly>(5)));
        }

        return View(flocks);
    }

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        return FormViewAsync(
            new FlockForm { PlacedOn = DateOnly.FromDateTime(DateTime.Today) }, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(FlockForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        FlockForm form;

        await using (var command = database.CreateCommand(
            "SELECT name, breed_id, birds_count, placed_on FROM flocks WHERE id = @id;"))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new FlockForm
            {
                Name = reader.GetString(0),
                BreedId = reader.GetInt32(1),
                BirdsCount = reader.GetInt32(2),
                PlacedOn = reader.GetFieldValue<DateOnly>(3)
            };
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit([FromRoute] int id, FlockForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM flocks WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return NotFound();
            }
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            TempData["Error"] = "Стадо не можна видалити: для нього є записи збору яєць або ветеринарні записи.";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(FlockForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await FormViewAsync(form, id, cancellationToken);
        }

        var sql = id.HasValue
            ? """
              UPDATE flocks
              SET name = @name, breed_id = @breedId, birds_count = @birdsCount, placed_on = @placedOn
              WHERE id = @id;
              """
            : """
              INSERT INTO flocks (name, breed_id, birds_count, placed_on)
              VALUES (@name, @breedId, @birdsCount, @placedOn);
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.AddWithValue("name", form.Name.Trim());
        command.Parameters.AddWithValue("breedId", form.BreedId!.Value);
        command.Parameters.AddWithValue("birdsCount", form.BirdsCount!.Value);
        command.Parameters.AddWithValue("placedOn", form.PlacedOn!.Value);

        if (id.HasValue)
        {
            command.Parameters.AddWithValue("id", id.Value);
        }

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Index));
        }
        catch (PostgresException exception) when (DbErrors.IsUnique(exception))
        {
            ModelState.AddModelError(nameof(form.Name), "Стадо з такою назвою вже є.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.BreedId), "Оберіть породу зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.BreedId), exception.MessageText);
        }
        catch (PostgresException exception) when (
            exception.SqlState == PostgresErrorCodes.CheckViolation)
        {
            ModelState.AddModelError(nameof(form.BirdsCount), "Перевірте введені значення.");
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> FormViewAsync(FlockForm form, int? id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT b.id, s.name, b.name
            FROM breeds AS b
            JOIN species AS s ON s.id = b.species_id
            WHERE s.is_poultry
            ORDER BY s.name, b.name;
            """);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            form.Breeds.Add(new SelectListItem(
                $"{reader.GetString(1)} — {reader.GetString(2)}",
                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture)));
        }

        ViewData["FlockId"] = id;
        return View(nameof(Create), form);
    }
}
