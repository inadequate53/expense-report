using System.Text.Json;
using ExpenseReport.Application.Abstractions;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Expenses;
using ExpenseReport.Domain.Periods;
using ExpenseReport.Domain.Recognition;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ExpenseReport.Infrastructure.Persistence;

/// <summary>База данных SQLite. Схема меняется только миграциями (папка Persistence/Migrations).</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Period> Periods => Set<Period>();

    public DbSet<Document> Documents => Set<Document>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // Время храним в UTC; SQLite не хранит DateTimeKind, восстанавливаем его при чтении.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<Period>(period =>
        {
            period.ToTable("Periods");
            period.HasKey(p => p.Id);
            period.Property(p => p.Title).HasMaxLength(Period.MaxTitleLength).IsRequired();
            period.Ignore(p => p.Dates);
        });

        modelBuilder.Entity<Document>(document =>
        {
            document.ToTable("Documents");
            document.HasKey(d => d.Id);
            document.Property(d => d.FileName).HasMaxLength(SourcePath.MaxLength).IsRequired();
            document.Property(d => d.SourcePath).HasMaxLength(SourcePath.MaxLength).IsRequired();
            document.Property(d => d.Sha256).HasMaxLength(64).IsFixedLength().IsRequired();
            document.Property(d => d.StoragePath).HasMaxLength(200).IsRequired();
            document.Property(d => d.Kind).HasConversion<string>().HasMaxLength(10);
            document.Property(d => d.CategoryCode).HasMaxLength(50);
            document.Property(d => d.SubcategoryCode).HasMaxLength(50);
            document.Property(d => d.ClassificationSource).HasConversion<string>().HasMaxLength(10);
            document.Property(d => d.ClassificationNote).HasMaxLength(Document.MaxNoteLength);
            document.Ignore(d => d.IsClassified);
            document.Ignore(d => d.IsDuplicate);

            document.HasOne<Period>().WithMany().HasForeignKey(d => d.PeriodId).OnDelete(DeleteBehavior.Cascade);
            document.HasOne<Document>().WithMany().HasForeignKey(d => d.DuplicateOfId).OnDelete(DeleteBehavior.SetNull);

            document.HasIndex(d => new { d.PeriodId, d.Sha256 });
            document.HasIndex(d => d.StoragePath);
            document.HasIndex(d => d.Sha256);

            document.Property(d => d.Rotation).HasDefaultValue(0);

            document.OwnsOne(d => d.Recognition, ConfigureRecognition);
            document.Navigation(d => d.Recognition).IsRequired();

            document.OwnsOne(d => d.Line, ConfigureLine);
            document.Navigation(d => d.Line).IsRequired();
        });
    }

    /// <summary>Строка расхода — колонки Line_ в таблице Documents (один документ — одна строка).</summary>
    private static void ConfigureLine(OwnedNavigationBuilder<Document, ExpenseLine> line)
    {
        line.Property(l => l.Amount).HasConversion(MoneyConverter);
        line.Property(l => l.Details).HasMaxLength(ExpenseLine.MaxDetailsLength);
        line.Property(l => l.Comment).HasMaxLength(ExpenseLine.MaxCommentLength);
        line.Property(l => l.Status).HasConversion<string>().HasMaxLength(10).HasDefaultValue(LineStatus.New);
        line.Property(l => l.DateEdited).HasDefaultValue(false);
        line.Property(l => l.AmountEdited).HasDefaultValue(false);
        line.Property(l => l.DetailsEdited).HasDefaultValue(false);
        line.Ignore(l => l.IsConfirmed);
        line.Ignore(l => l.EditedFields);
        line.HasIndex(l => l.Status);
    }

    /// <summary>Распознавание хранится в той же таблице Documents, колонки с префиксом Recognition_.</summary>
    private static void ConfigureRecognition(OwnedNavigationBuilder<Document, DocumentRecognition> recognition)
    {
        recognition.Property(r => r.Status).HasConversion<string>().HasMaxLength(10).HasDefaultValue(RecognitionStatus.Pending);
        recognition.Property(r => r.Error).HasMaxLength(DocumentRecognition.MaxErrorLength);
        recognition.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        recognition.Property(r => r.Amount).HasConversion(MoneyConverter);
        recognition.Property(r => r.Fee).HasConversion(MoneyConverter);
        recognition.Property(r => r.Seller).HasMaxLength(DocumentRecognition.MaxSellerLength);
        recognition.Property(r => r.SellerInn).HasMaxLength(12);
        recognition.Property(r => r.Fn).HasMaxLength(16);
        recognition.Property(r => r.Fd).HasMaxLength(10);
        recognition.Property(r => r.Fp).HasMaxLength(10);
        recognition.Property(r => r.Operation).HasConversion<string>().HasMaxLength(20);
        recognition.Property(r => r.Text).HasMaxLength(DocumentRecognition.MaxTextLength);
        recognition.Property(r => r.Engine).HasMaxLength(100);
        recognition.Ignore(r => r.IsReturn);

        recognition.Property(r => r.Warnings)
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => JsonSerializer.Deserialize<string[]>(v, JsonOptions) ?? Array.Empty<string>(),
                new ValueComparer<IReadOnlyList<string>>(
                    (a, b) => (a ?? Array.Empty<string>()).SequenceEqual(b ?? Array.Empty<string>()),
                    v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode(StringComparison.Ordinal))),
                    v => v.ToArray()))
            .HasColumnName("Recognition_Warnings");

        recognition.Property(r => r.Evidence)
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => JsonSerializer.Deserialize<Dictionary<string, FieldEvidence>>(v, JsonOptions)
                     ?? new Dictionary<string, FieldEvidence>(),
                new ValueComparer<IReadOnlyDictionary<string, FieldEvidence>>(
                    (a, b) => JsonSerializer.Serialize(a, JsonOptions) == JsonSerializer.Serialize(b, JsonOptions),
                    v => JsonSerializer.Serialize(v, JsonOptions).GetHashCode(StringComparison.Ordinal),
                    v => new Dictionary<string, FieldEvidence>(v)))
            .HasColumnName("Recognition_Evidence");

        recognition.HasIndex(r => r.Status);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static readonly ValueConverter<Money, long> MoneyConverter = new(m => m.Kopecks, v => new Money(v));

    private sealed class UtcDateTimeConverter()
        : ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
