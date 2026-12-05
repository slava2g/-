using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FarmManagement.Models;

public record FeedItem(int Id, string Name);

public record FeedUsageRow(int Id, DateOnly UsedOn, string FeedName, decimal Kilograms);

public record FeedPurchaseRow(int Id, DateOnly PurchasedOn, string FeedName, decimal Kilograms, decimal Cost);

public record FeedBalanceRow(string Name, decimal PurchasedKg, decimal UsedKg, decimal BalanceKg);

public record FeedsPage(
    IReadOnlyList<FeedItem> Feeds,
    IReadOnlyList<FeedBalanceRow> Balance,
    IReadOnlyList<FeedPurchaseRow> Purchases,
    IReadOnlyList<FeedUsageRow> Usage);

public class FeedUsageForm : IValidatableObject
{
    [Required(ErrorMessage = "Оберіть корм.")]
    public int? FeedId { get; set; }

    [Required(ErrorMessage = "Вкажіть дату.")]
    public DateOnly? UsedOn { get; set; }

    [Required(ErrorMessage = "Вкажіть кількість корму.")]
    [RegularExpression(@"[0-9]{1,6}([.,][0-9]{1,2})?",
        ErrorMessage = "Введіть кількість у кілограмах, наприклад 35,5.")]
    public string Kilograms { get; set; } = string.Empty;

    [BindNever]
    public List<SelectListItem> Feeds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UsedOn is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата витрати не може бути в майбутньому.", [nameof(UsedOn)]);
        }
    }
}

public class FeedPurchaseForm : IValidatableObject
{
    [Required(ErrorMessage = "Оберіть корм.")]
    public int? FeedId { get; set; }

    [Required(ErrorMessage = "Вкажіть дату закупівлі.")]
    public DateOnly? PurchasedOn { get; set; }

    [Required(ErrorMessage = "Вкажіть кількість корму.")]
    [RegularExpression(@"[0-9]{1,6}([.,][0-9]{1,2})?",
        ErrorMessage = "Введіть кількість у кілограмах, наприклад 500.")]
    public string Kilograms { get; set; } = string.Empty;

    [Required(ErrorMessage = "Вкажіть вартість (0, якщо невідома).")]
    [RegularExpression(@"[0-9]{1,8}([.,][0-9]{1,2})?",
        ErrorMessage = "Введіть вартість у гривнях, наприклад 12500,50.")]
    public string Cost { get; set; } = "0";

    [BindNever]
    public List<SelectListItem> Feeds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PurchasedOn is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата закупівлі не може бути в майбутньому.", [nameof(PurchasedOn)]);
        }
    }
}
