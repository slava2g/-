using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FarmManagement.Models;

public record AnimalBreedOption(int Id, int SpeciesId, string Name);

public class AnimalForm : IValidatableObject
{
    [Display(Name = "Номер бирки")]
    [Required(ErrorMessage = "Введіть номер бирки.")]
    [StringLength(30)]
    public string EarTag { get; set; } = string.Empty;

    [Display(Name = "Кличка")]
    [Required(ErrorMessage = "Введіть кличку.")]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Дата народження")]
    [Required(ErrorMessage = "Вкажіть дату народження.")]
    public DateOnly? BirthDate { get; set; }

    [Display(Name = "Вид тварини")]
    [Required(ErrorMessage = "Оберіть вид тварини.")]
    public int? SpeciesId { get; set; }

    [Display(Name = "Порода")]
    [Required(ErrorMessage = "Оберіть породу.")]
    public int? BreedId { get; set; }

    [BindNever]
    public List<SelectListItem> SpeciesOptions { get; set; } = [];

    [BindNever]
    public List<AnimalBreedOption> Breeds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BirthDate is { } birthDate && birthDate > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата народження не може бути в майбутньому.", [nameof(BirthDate)]);
        }
    }
}
