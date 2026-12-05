namespace FarmManagement.Models;

public record MilkYieldListItem(
    int Id,
    string EarTag,
    string AnimalName,
    DateOnly MilkDate,
    decimal Liters);