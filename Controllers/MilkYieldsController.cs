using System.Security.Claims;
using System.Globalization;
using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class MilkYieldsController(NpgsqlDataSource database) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT m.id, a.ear_tag, a.name, m.milk_date, m.liters
            FROM milk_yields AS m
            JOIN animals AS a ON a.id = m.animal_id
            ORDER BY m.milk_date DESC, a.ear_tag;
            """);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var records = new List<MilkYieldListItem>();

        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(new MilkYieldListItem(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetFieldValue<DateOnly>(3),
                reader.GetDecimal(4)));
        }

        return View(records);
    }

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        var form = new MilkYieldForm
        {
            MilkDate = DateOnly.FromDateTime(DateTime.Today)
        };

        return FormViewAsync(form, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(MilkYieldForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        MilkYieldForm form;

        await using (var command = database.CreateCommand("""
            SELECT animal_id, milk_date, liters
            FROM milk_yields
            WHERE id = @id;
            """))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new MilkYieldForm
            {
                AnimalId = reader.GetInt32(0),
                MilkDate = reader.GetFieldValue<DateOnly>(1),
                Liters = reader.GetDecimal(2).ToString("0.00", CultureInfo.CurrentCulture)
            };
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(
        [FromRoute] int id, MilkYieldForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand(
            "DELETE FROM milk_yields WHERE id = @id;");

        command.Parameters.AddWithValue("id", id);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(
        MilkYieldForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await FormViewAsync(form, id, cancellationToken);
        }

        var liters = decimal.Parse(form.Liters.Replace(',', '.'), CultureInfo.InvariantCulture);
        if (liters <= 0)
        {
            ModelState.AddModelError(nameof(form.Liters), "Обсяг має бути більшим за нуль.");
            return await FormViewAsync(form, id, cancellationToken);
        }

        var sql = id.HasValue
            ? """
              UPDATE milk_yields
              SET animal_id = @animalId, milk_date = @milkDate, liters = @liters
              WHERE id = @id;
              """
            : """
              WITH added AS (
                  INSERT INTO milk_yields (animal_id, milk_date, liters)
                  VALUES (@animalId, @milkDate, @liters)
                  RETURNING id
              )
              INSERT INTO notifications (user_id, message)
              SELECT @userId, 'Запис про надій додано.' FROM added;
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.AddWithValue("animalId", form.AnimalId!.Value);
        command.Parameters.AddWithValue("milkDate", form.MilkDate!.Value);
        command.Parameters.AddWithValue("liters", liters);

        if (id.HasValue)
        {
            command.Parameters.AddWithValue("id", id.Value);
        }
        else
        {
            command.Parameters.AddWithValue("userId",
                int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!));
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
            ModelState.AddModelError(nameof(form.MilkDate),
                "Для цієї тварини вже є запис за вибрану дату.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.AnimalId), "Оберіть тварину зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.AnimalId), exception.MessageText);
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> FormViewAsync(
        MilkYieldForm form, int? id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT a.id, a.ear_tag, a.name
            FROM animals AS a
            JOIN breeds AS b ON b.id = a.breed_id
            JOIN species AS s ON s.id = b.species_id
            WHERE s.gives_milk OR a.id = (
                SELECT animal_id FROM milk_yields WHERE id = @entryId
            )
            ORDER BY a.ear_tag;
            """);
        command.Parameters.AddWithValue("entryId", id ?? 0);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            form.Animals.Add(new SelectListItem(
                $"{reader.GetString(1)} — {reader.GetString(2)}",
                reader.GetInt32(0).ToString()));
        }

        ViewData["MilkYieldId"] = id;
        return View(nameof(Create), form);
    }
}