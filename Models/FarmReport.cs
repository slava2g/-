namespace FarmManagement.Models;

public record ReportTotal(string Label, decimal Total);

public record StockRow(string Feed, decimal PurchasedKg, decimal UsedKg, decimal BalanceKg);

public record EggReportRow(string Flock, long EggsTotal, long EggsBroken);

public record FarmReport(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<ReportTotal> Milk,
    IReadOnlyList<ReportTotal> Wool,
    IReadOnlyList<EggReportRow> Eggs,
    IReadOnlyList<ReportTotal> Feed,
    IReadOnlyList<StockRow> Stock,
    string? Error = null);
