using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class AnimalsController(NpgsqlDataSource database) : Controller
{
    public async Task<IActionResult> Index(
    string? search, string? species, CancellationToken cancellationToken)
{
    search = search?.Trim() ?? string.Empty;
    species = species?.Trim() ?? string.Empty;

    ViewData["Search"] = search;
    ViewData["Species"] = species;
    ViewData["SpeciesFilters"] = await LoadSpeciesNamesAsync(cancellationToken);

    await using var command = database.CreateCommand("""
        SELECT a.id, a.ear_tag, a.name, a.birth_date, b.name, s.name
        FROM animals AS a
        JOIN breeds AS b ON b.id = a.breed_id
        JOIN species AS s ON s.id = b.species_id
        WHERE (@species = '' OR s.name = @species)
          AND (@search = ''
               OR strpos(lower(a.ear_tag), lower(@search)) > 0
               OR strpos(lower(a.name), lower(@search)) > 0)
        ORDER BY a.ear_tag;
        """);

    command.Parameters.AddWithValue("search", search);
    command.Parameters.AddWithValue("species", species);

    var animals = new List<AnimalListItem>();
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);

    while (await reader.ReadAsync(cancellationToken))
    {
        animals.Add(new AnimalListItem(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetFieldValue<DateOnly>(3),
            reader.GetString(4),
            reader.GetString(5)));
    }

    return View(animals);
}

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        return AnimalFormViewAsync(new AnimalForm(), cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AnimalForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || !await BreedMatchesSpeciesAsync(form, cancellationToken))
        {
            return await AnimalFormViewAsync(form, cancellationToken);
        }

        await using var command = database.CreateCommand("""
            INSERT INTO animals (ear_tag, name, birth_date, breed_id)
            VALUES (@earTag, @name, @birthDate, @breedId)
            ON CONFLICT (ear_tag) DO NOTHING;
            """);

        command.Parameters.AddWithValue("earTag", form.EarTag.Trim());
        command.Parameters.AddWithValue("name", form.Name.Trim());
        command.Parameters.AddWithValue("birthDate", form.BirthDate!.Value);
        command.Parameters.AddWithValue("breedId", form.BreedId!.Value);

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 1)
            {
                return RedirectToAction(nameof(Index));
            }

            ModelState.AddModelError(nameof(form.EarTag), "Тварина з таким номером бирки вже є.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.BreedId), "Оберіть породу зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.BreedId), exception.MessageText);
        }

        return await AnimalFormViewAsync(form, cancellationToken);
    }

    [HttpGet]
public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
{
    const string sql =
        "SELECT a.ear_tag, a.name, a.birth_date, a.breed_id, b.species_id " +
        "FROM animals AS a " +
        "JOIN breeds AS b ON b.id = a.breed_id " +
        "WHERE a.id = @id;";

    AnimalForm form;

    await using (var command = database.CreateCommand(sql))
    {
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return NotFound();
        }

        form = new AnimalForm
        {
            EarTag = reader.GetString(0),
            Name = reader.GetString(1),
            BirthDate = reader.GetFieldValue<DateOnly>(2),
            BreedId = reader.GetInt32(3),
            SpeciesId = reader.GetInt32(4)
        };
    }

    return await AnimalFormViewAsync(form, cancellationToken, id);
}

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        [FromRoute] int id, AnimalForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || !await BreedMatchesSpeciesAsync(form, cancellationToken))
        {
            return await AnimalFormViewAsync(form, cancellationToken, id);
        }

        await using var command = database.CreateCommand("""
            UPDATE animals
            SET ear_tag = @earTag,
                name = @name,
                birth_date = @birthDate,
                breed_id = @breedId
            WHERE id = @id;
            """);

        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("earTag", form.EarTag.Trim());
        command.Parameters.AddWithValue("name", form.Name.Trim());
        command.Parameters.AddWithValue("birthDate", form.BirthDate!.Value);
        command.Parameters.AddWithValue("breedId", form.BreedId!.Value);

        try
        {
            var updated = await command.ExecuteNonQueryAsync(cancellationToken);
            if (updated == 0)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Index));
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            ModelState.AddModelError(nameof(form.EarTag), "Тварина з таким номером бирки вже є.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.BreedId), "Оберіть породу зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.BreedId), exception.MessageText);
        }

        return await AnimalFormViewAsync(form, cancellationToken, id);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand(
            "DELETE FROM animals WHERE id = @id;");

        command.Parameters.AddWithValue("id", id);

        try
        {
            var deleted = await command.ExecuteNonQueryAsync(cancellationToken);
            if (deleted == 0)
            {
                return NotFound();
            }
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            TempData["Error"] = "Тварину не можна видалити: для неї є записи надоїв, стрижок або ветеринарні записи.";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<List<string>> LoadSpeciesNamesAsync(CancellationToken cancellationToken)
    {
        var names = new List<string>();

        await using var command = database.CreateCommand(
            """
            SELECT s.name
            FROM species AS s
            WHERE NOT s.is_poultry OR EXISTS (
                SELECT 1 FROM animals AS a
                JOIN breeds AS b ON b.id = a.breed_id
                WHERE b.species_id = s.id
            )
            ORDER BY s.name;
            """);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private async Task<ViewResult> AnimalFormViewAsync(
    AnimalForm form, CancellationToken cancellationToken, int? animalId = null)
{
    await using var command = database.CreateCommand("""
        SELECT s.id, s.name, b.id, b.name
        FROM species AS s
        LEFT JOIN breeds AS b ON b.species_id = s.id
        WHERE NOT s.is_poultry OR b.id = (
            SELECT breed_id FROM animals WHERE id = @animalId
        )
        ORDER BY s.name, b.name;
        """);
    command.Parameters.AddWithValue("animalId", animalId ?? 0);

    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    int? previousSpeciesId = null;

    while (await reader.ReadAsync(cancellationToken))
    {
        var speciesId = reader.GetInt32(0);

        if (speciesId != previousSpeciesId)
        {
            form.SpeciesOptions.Add(new SelectListItem(
                reader.GetString(1), speciesId.ToString()));

            previousSpeciesId = speciesId;
        }

        if (!reader.IsDBNull(2))
        {
            form.Breeds.Add(new AnimalBreedOption(
                reader.GetInt32(2), speciesId, reader.GetString(3)));
        }
    }

    ViewData["AnimalId"] = animalId;
    return View(nameof(Create), form);
}

private async Task<bool> BreedMatchesSpeciesAsync(
    AnimalForm form, CancellationToken cancellationToken)
{
    await using var command = database.CreateCommand("""
        SELECT EXISTS (
            SELECT 1
            FROM breeds
            WHERE id = @breedId AND species_id = @speciesId
        );
        """);

    command.Parameters.AddWithValue("breedId", form.BreedId!.Value);
    command.Parameters.AddWithValue("speciesId", form.SpeciesId!.Value);

    if (await command.ExecuteScalarAsync(cancellationToken) is true)
    {
        return true;
    }

    ModelState.AddModelError(nameof(form.BreedId), "Оберіть породу для вибраного виду.");
    return false;
}
}