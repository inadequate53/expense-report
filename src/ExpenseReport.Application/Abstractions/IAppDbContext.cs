using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Periods;
using Microsoft.EntityFrameworkCore;

namespace ExpenseReport.Application.Abstractions;

/// <summary>База данных приложения. Реализация — SQLite через EF Core в слое Infrastructure.</summary>
public interface IAppDbContext
{
    DbSet<Period> Periods { get; }

    DbSet<Document> Documents { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
