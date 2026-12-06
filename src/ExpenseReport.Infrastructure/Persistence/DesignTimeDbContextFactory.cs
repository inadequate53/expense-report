using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ExpenseReport.Infrastructure.Persistence;

/// <summary>
/// Нужна только инструменту dotnet-ef для создания миграций:
/// dotnet ef migrations add Имя --project src/ExpenseReport.Infrastructure
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
