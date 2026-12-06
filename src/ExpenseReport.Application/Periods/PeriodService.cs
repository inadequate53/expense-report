using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.Common;
using ExpenseReport.Application.Documents;
using ExpenseReport.Domain.Expenses;
using ExpenseReport.Domain.Periods;
using Microsoft.EntityFrameworkCore;

namespace ExpenseReport.Application.Periods;

public sealed class PeriodService(
    IAppDbContext db,
    ICatalogProvider catalogProvider,
    DocumentCleanup cleanup,
    TimeProvider time)
{
    public async Task<IReadOnlyList<PeriodListItem>> ListAsync(CancellationToken cancellationToken)
    {
        var periods = await db.Periods.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var stats = await db.Documents
            .AsNoTracking()
            .GroupBy(d => d.PeriodId)
            .Select(g => new
            {
                PeriodId = g.Key,
                Count = g.Count(),
                NeedsCategory = g.Count(d => d.CategoryCode == null || d.SubcategoryCode == null),
                Duplicates = g.Count(d => d.DuplicateOfId != null),
            })
            .ToDictionaryAsync(s => s.PeriodId, cancellationToken)
            .ConfigureAwait(false);

        // EF не переводит условие по owned-строке внутри агрегата GroupBy, поэтому отдельный запрос.
        var confirmed = await db.Documents
            .AsNoTracking()
            .Where(d => d.DuplicateOfId == null && d.Line.Status == LineStatus.Confirmed)
            .GroupBy(d => d.PeriodId)
            .Select(g => new { PeriodId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(s => s.PeriodId, s => s.Count, cancellationToken)
            .ConfigureAwait(false);

        return periods
            .OrderByDescending(p => p.Start)
            .ThenByDescending(p => p.CreatedAt)
            .Select(p => stats.TryGetValue(p.Id, out var s)
                ? new PeriodListItem(p, s.Count, s.NeedsCategory, s.Duplicates, s.Count - s.Duplicates, confirmed.GetValueOrDefault(p.Id))
                : new PeriodListItem(p, 0, 0, 0, 0, 0))
            .ToArray();
    }

    public async Task<PeriodDetails> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var period = await db.Periods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.Period(id);
        var documents = await db.Documents.AsNoTracking().Where(d => d.PeriodId == id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PeriodDetails(period, PeriodSummaryCalculator.Calculate(catalogProvider.GetCatalog(), period.Dates, documents));
    }

    public async Task<PeriodDetails> CreateAsync(PeriodInput input, CancellationToken cancellationToken)
    {
        var (title, start, end) = Validate(input);
        var period = new Period(title, start, end, time.GetUtcNow().UtcDateTime);
        db.Periods.Add(period);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(period.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PeriodDetails> UpdateAsync(Guid id, PeriodInput input, CancellationToken cancellationToken)
    {
        var period = await db.Periods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.Period(id);
        var (title, start, end) = Validate(input);
        period.Rename(title);
        period.Reschedule(start, end);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Удаляет период и его документы. Оригиналы удаляются, если на них не ссылаются другие периоды.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var period = await db.Periods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.Period(id);
        var documents = await db.Documents.Where(d => d.PeriodId == id).ToListAsync(cancellationToken).ConfigureAwait(false);

        db.Documents.RemoveRange(documents);
        db.Periods.Remove(period);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cleanup.DeleteUnreferencedAsync(documents.Select(d => d.StoragePath), cancellationToken).ConfigureAwait(false);
    }

    private static (string Title, DateOnly Start, DateOnly End) Validate(PeriodInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string[]>();
        var title = input.Title?.Trim() ?? string.Empty;

        if (title.Length == 0)
        {
            errors["title"] = ["Укажите название периода."];
        }
        else if (title.Length > Period.MaxTitleLength)
        {
            errors["title"] = [$"Название не длиннее {Period.MaxTitleLength} символов."];
        }

        if (input.StartDate is null)
        {
            errors["startDate"] = ["Укажите дату начала."];
        }

        if (input.EndDate is null)
        {
            errors["endDate"] = ["Укажите дату окончания."];
        }

        if (input is { StartDate: { } start, EndDate: { } end })
        {
            if (end < start)
            {
                errors["endDate"] = ["Дата окончания раньше даты начала."];
            }
            else if (end.DayNumber - start.DayNumber + 1 > Period.MaxLengthDays)
            {
                errors["endDate"] = [$"Период не длиннее {Period.MaxLengthDays} дней."];
            }
        }

        return errors.Count > 0
            ? throw new AppValidationException(errors)
            : (title, input.StartDate!.Value, input.EndDate!.Value);
    }
}
