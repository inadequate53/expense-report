using ExpenseReport.Domain.Catalog;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Periods;
using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Application.Periods;

public static class PeriodSummaryCalculator
{
    public static PeriodSummary Calculate(ExpenseCatalog catalog, ReportPeriod period, IReadOnlyCollection<Document> documents)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(documents);

        var categories = catalog.Categories
            .Select(category =>
            {
                var inCategory = documents.Where(d => string.Equals(d.CategoryCode, category.Code, StringComparison.OrdinalIgnoreCase)).ToArray();
                var subcategories = category.Subcategories
                    .Select(s => new SubcategoryCount(
                        s.Code,
                        s.Name,
                        inCategory.Count(d => string.Equals(d.SubcategoryCode, s.Code, StringComparison.OrdinalIgnoreCase))))
                    .ToArray();
                return new CategoryCount(
                    category.Code,
                    category.ReportName,
                    inCategory.Length,
                    inCategory.Length - subcategories.Sum(s => s.Count),
                    subcategories);
            })
            .ToArray();

        var withCategory = categories.Sum(c => c.Count);
        var needsCategory = documents.Count(d => !catalog.IsValidPair(d.CategoryCode, d.SubcategoryCode));

        return new PeriodSummary(
            documents.Count,
            documents.Sum(d => d.SizeBytes),
            documents.Count(d => d.IsDuplicate),
            needsCategory,
            documents.Count - withCategory,
            categories,
            CalculateRecognition(period, documents),
            CalculateReview(catalog, period, documents));
    }

    public static RecognitionSummary CalculateRecognition(ReportPeriod period, IReadOnlyCollection<Document> documents)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(documents);
        return new RecognitionSummary(
            documents.Count(d => d.Recognition.Status == RecognitionStatus.Pending),
            documents.Count(d => d.Recognition.Status == RecognitionStatus.Done),
            documents.Count(d => d.Recognition.Status == RecognitionStatus.Failed),
            documents.Count(d => d.NeedsAttention(period)),
            documents.Where(d => !d.IsDuplicate).Sum(d => d.Line.Amount?.Kopecks ?? 0));
    }

    public static ReviewSummary CalculateReview(ExpenseCatalog catalog, ReportPeriod period, IReadOnlyCollection<Document> documents)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(documents);
        var lines = documents.Where(d => !d.IsDuplicate).ToArray();
        var confirmed = lines.Where(d => d.Line.IsConfirmed).ToArray();
        return new ReviewSummary(
            lines.Length,
            confirmed.Length,
            lines.Count(d => d.CanConfirmAutomatically(catalog, period)),
            lines.Count(d => d.Line.Date is { } date && !period.Contains(date)),
            confirmed.Sum(d => d.Line.Amount?.Kopecks ?? 0));
    }
}
