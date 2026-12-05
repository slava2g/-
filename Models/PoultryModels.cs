using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FarmManagement.Models;

public record FlockListItem(
    int Id,
    string Name,
    string SpeciesName,
    string BreedName,
    int BirdsCount,
    DateOnly PlacedOn);

public class FlockForm : IValidatableObject
{
    [Display(Name = "Назва стада")]
    [Required(ErrorMessage = "Введіть назву стада.")]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Порода")]
    [Required(ErrorMessage = "Оберіть породу птиці.")]
    public int? BreedId { get; set; }

    [Display(Name = "Кількість птахів")]
    [Required(ErrorMessage = "Вкажіть кількість птахів.")]
    [Range(1, 1000000, ErrorMessage = "Кількість птахів має бути від 1 до 1 000 000.")]
    public int? BirdsCount { get; set; }

    [Display(Name = "Дата формування стада")]
    [Required(ErrorMessage = "Вкажіть дату формування стада.")]
    public DateOnly? PlacedOn { get; set; }

    [BindNever]
    public List<SelectListItem> Breeds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PlacedOn is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата формування стада не може бути в майбутньому.", [nameof(PlacedOn)]);
        }
    }
}

public record EggEntry(
    int Id,
    DateOnly CollectedOn,
    string FlockName,
    int EggsTotal,
    int EggsBroken);

public record EggJournal(IReadOnlyList<EggEntry> Entries, int? FlockId, string? FlockName);

public class EggForm : IValidatableObject
{
    [Display(Name = "Стадо")]
    [Required(ErrorMessage = "Оберіть стадо.")]
    public int? FlockId { get; set; }

    [Display(Name = "Дата збору")]
    [Required(ErrorMessage = "Вкажіть дату збору.")]
    public DateOnly? CollectedOn { get; set; }

    [Display(Name = "Зібрано яєць")]
    [Required(ErrorMessage = "Вкажіть кількість яєць.")]
    [Range(0, 1000000, ErrorMessage = "Кількість яєць має бути невід'ємним числом.")]
    public int? EggsTotal { get; set; }

    [Display(Name = "З них пошкоджених")]
    [Required(ErrorMessage = "Вкажіть кількість пошкоджених яєць (0, якщо немає).")]
    [Range(0, 1000000, ErrorMessage = "Кількість пошкоджених яєць має бути невід'ємним числом.")]
    public int? EggsBroken { get; set; } = 0;

    [BindNever]
    public List<SelectListItem> Flocks { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CollectedOn is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата збору не може бути в майбутньому.", [nameof(CollectedOn)]);
        }

        if (EggsTotal is { } total && EggsBroken is { } broken && broken > total)
        {
            yield return new ValidationResult(
                "Пошкоджених яєць не може бути більше, ніж зібрано.", [nameof(EggsBroken)]);
        }
    }
}
