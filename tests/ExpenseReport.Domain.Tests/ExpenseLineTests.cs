using ExpenseReport.Domain.Catalog;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Expenses;
using ExpenseReport.Domain.Periods;
using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Domain.Tests;

public sealed class ExpenseLineTests
{
    private static readonly string Hash = new('d', 64);
    private static readonly DateTime Now = new(2026, 7, 31, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ReportPeriod July = ReportPeriod.ForMonth(2026, 7);

    private static readonly ExpenseCatalog Catalog = new(
    [
        new Category("office", 1, "Обеспечение офисов", "Обеспечение", [new Subcategory("office.stationery", "канцелярия")]),
        new Category("travel", 4, "Поездки", "Поездки", [new Subcategory("travel.hotel", "проживание")]),
    ]);

    private static Document Create(string? hash = null)
    {
        var document = new Document(
            Guid.NewGuid(), "01_Обеспечение/Канцелярия/чек.jpg", hash ?? Hash, 2048, FileKind.Jpeg, "originals/dd/x.jpg", Now);
        var office = Catalog.FindCategory("office")!;
        document.AssignManually(office, office.FindSubcategory("office.stationery"));
        return document;
    }

    private static RecognitionResult Result(
        long kopecks = 123450,
        DateOnly? date = null,
        string? seller = "  ООО \"Ромашка\"\n  магазин №5 ",
        SettlementType? operation = SettlementType.Income,
        bool needsReview = false) =>
        new(
            ReceiptType.FiscalReceipt,
            new ReceiptRequisites(
                date ?? new DateOnly(2026, 7, 15),
                new TimeOnly(13, 45),
                new Money(kopecks),
                seller,
                "7707083893",
                "7380440800000001",
                "12345",
                "1234567890",
                operation),
            new Dictionary<string, FieldEvidence>
            {
                [ReceiptField.Amount] = new(FieldSource.Qr, FieldConfidence.High),
                [ReceiptField.Date] = new(FieldSource.Qr, FieldConfidence.High),
            },
            null,
            needsReview,
            [],
            1,
            "ИТОГО 1234.50",
            "QR");

    private static LineEdit EditOf(ExpenseLine line) => new(line.Date, line.Amount, line.Details, line.Comment);

    [Fact]
    public void NewDocument_HasEmptyUnconfirmedLine()
    {
        var line = Create().Line;

        Assert.Null(line.Date);
        Assert.Null(line.Amount);
        Assert.Null(line.Details);
        Assert.Equal(LineStatus.New, line.Status);
        Assert.Empty(line.EditedFields);
    }

    [Fact]
    public void Recognition_PrefillsLineWithNormalizedSeller()
    {
        var document = Create();

        document.CompleteRecognition(Result(), Now);

        Assert.Equal(new DateOnly(2026, 7, 15), document.Line.Date);
        Assert.Equal(new Money(123450), document.Line.Amount);
        Assert.Equal("ООО \"Ромашка\" магазин №5", document.Line.Details);
        Assert.Empty(document.Line.EditedFields);
    }

    [Theory]
    [InlineData(SettlementType.IncomeReturn)]
    [InlineData(SettlementType.ExpenseReturn)]
    public void Refund_GetsNegativeAmount(SettlementType operation)
    {
        var document = Create();

        document.CompleteRecognition(Result(operation: operation), Now);

        Assert.Equal(new Money(-123450), document.Line.Amount);
    }

    [Fact]
    public void ManualEdits_SurviveNewRecognition()
    {
        var document = Create();
        document.CompleteRecognition(Result(), Now);
        document.EditLine(EditOf(document.Line) with { Amount = new Money(100000), Comment = "  такси до офиса " }, Catalog);

        document.CompleteRecognition(Result(kopecks: 99900, date: new DateOnly(2026, 7, 16), seller: "ИП Иванов"), Now);

        Assert.Equal(new Money(100000), document.Line.Amount);
        Assert.Equal(new DateOnly(2026, 7, 16), document.Line.Date);
        Assert.Equal("ИП Иванов", document.Line.Details);
        Assert.Equal("такси до офиса", document.Line.Comment);
        Assert.Equal([LineField.Amount], document.Line.EditedFields);
    }

    [Fact]
    public void EnteringRecognizedValueBack_ClearsEditedMark()
    {
        var document = Create();
        document.CompleteRecognition(Result(), Now);
        document.EditLine(EditOf(document.Line) with { Details = "Канцтовары" }, Catalog);
        Assert.Equal([LineField.Details], document.Line.EditedFields);

        document.EditLine(EditOf(document.Line) with { Details = "ООО \"Ромашка\" магазин №5" }, Catalog);

        Assert.Empty(document.Line.EditedFields);
    }

    [Fact]
    public void Edit_RejectsTooLongDetails()
    {
        var document = Create();

        Assert.Throws<ArgumentException>(() =>
            document.EditLine(new LineEdit(null, null, new string('x', ExpenseLine.MaxDetailsLength + 1), null), Catalog));
    }

    [Fact]
    public void FailedRecognition_ClearsUneditedFields()
    {
        var document = Create();
        document.CompleteRecognition(Result(), Now);
        document.EditLine(EditOf(document.Line) with { Date = new DateOnly(2026, 7, 20) }, Catalog);

        document.FailRecognition("Файл не читается.", Now);

        Assert.Equal(new DateOnly(2026, 7, 20), document.Line.Date);
        Assert.Null(document.Line.Amount);
        Assert.Null(document.Line.Details);
    }

    [Fact]
    public void ConfirmedLine_IsFrozen()
    {
        var document = Create();
        document.CompleteRecognition(Result(), Now);
        document.ConfirmLine(Catalog, Now);

        document.CompleteRecognition(Result(kopecks: 1), Now);
        document.FailRecognition("Сбой", Now);

        Assert.True(document.Line.IsConfirmed);
        Assert.Equal(Now, document.Line.ConfirmedAt);
        Assert.Equal(new Money(123450), document.Line.Amount);
    }

    [Fact]
    public void ConfirmationProblems_ListMissingFields()
    {
        var document = new Document(Guid.NewGuid(), "без папки/чек.jpg", Hash, 1, FileKind.Jpeg, "originals/dd/y.jpg", Now);

        var problems = document.ConfirmationProblems(Catalog);

        Assert.Equal(
            [LineField.Date, LineField.Amount, LineField.Details, LineField.Category],
            problems.Select(p => p.Field));
        Assert.Throws<InvalidOperationException>(() => document.ConfirmLine(Catalog, Now));
    }

    [Fact]
    public void ConfirmationProblems_RejectZeroAmountAndMissingSubcategory()
    {
        var document = Create();
        document.CompleteRecognition(Result(kopecks: 0), Now);
        document.AssignManually(Catalog.FindCategory("travel"), null);

        var problems = document.ConfirmationProblems(Catalog);

        Assert.Equal([LineField.Amount, LineField.Subcategory], problems.Select(p => p.Field));
    }

    [Fact]
    public void DuplicateCannotBeConfirmed()
    {
        var original = Create();
        var duplicate = Create();
        duplicate.CompleteRecognition(Result(), Now);
        duplicate.MarkDuplicateOf(original);

        Assert.Contains(duplicate.ConfirmationProblems(Catalog), p => p.Field.Length == 0);
        Assert.False(duplicate.NeedsAttention(July));
        Assert.False(duplicate.CanConfirmAutomatically(Catalog, July));
    }

    [Fact]
    public void ClearingRequiredField_UnconfirmsLine()
    {
        var document = Create();
        document.CompleteRecognition(Result(), Now);
        document.ConfirmLine(Catalog, Now);

        document.EditLine(EditOf(document.Line) with { Comment = "проверено" }, Catalog);
        Assert.True(document.Line.IsConfirmed);

        document.EditLine(EditOf(document.Line) with { Amount = null }, Catalog);
        Assert.False(document.Line.IsConfirmed);
        Assert.Null(document.Line.ConfirmedAt);
    }

    [Fact]
    public void ClearingSubcategory_UnconfirmsLine()
    {
        var document = Create();
        document.CompleteRecognition(Result(), Now);
        document.ConfirmLine(Catalog, Now);

        document.AssignManually(Catalog.FindCategory("office"), null);

        Assert.Equal(LineStatus.New, document.Line.Status);
    }

    [Fact]
    public void NeedsAttention_FailedDoubtfulOrOutOfPeriod()
    {
        var pending = Create();
        var confident = Create();
        confident.CompleteRecognition(Result(), Now);
        var doubtful = Create();
        doubtful.CompleteRecognition(Result(needsReview: true), Now);
        var failed = Create();
        failed.FailRecognition("Сбой", Now);
        var outOfPeriod = Create();
        outOfPeriod.CompleteRecognition(Result(date: new DateOnly(2026, 6, 30)), Now);

        Assert.False(pending.NeedsAttention(July));
        Assert.False(confident.NeedsAttention(July));
        Assert.True(doubtful.NeedsAttention(July));
        Assert.True(failed.NeedsAttention(July));
        Assert.True(outOfPeriod.NeedsAttention(July));

        outOfPeriod.ConfirmLine(Catalog, Now);
        Assert.False(outOfPeriod.NeedsAttention(July));
    }

    [Fact]
    public void CanConfirmAutomatically_OnlyConfidentCompletePurchases()
    {
        var confident = Create();
        confident.CompleteRecognition(Result(), Now);
        var refund = Create();
        refund.CompleteRecognition(Result(operation: SettlementType.IncomeReturn), Now);
        var noSeller = Create();
        noSeller.CompleteRecognition(Result(seller: null), Now);

        Assert.True(confident.CanConfirmAutomatically(Catalog, July));
        Assert.False(refund.CanConfirmAutomatically(Catalog, July));
        Assert.False(noSeller.CanConfirmAutomatically(Catalog, July));

        confident.ConfirmLine(Catalog, Now);
        Assert.False(confident.CanConfirmAutomatically(Catalog, July));
    }

    [Theory]
    [InlineData(90, 90)]
    [InlineData(360, 0)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    public void Rotate_NormalizesAngle(int degrees, int expected)
    {
        var document = Create();

        document.Rotate(degrees);

        Assert.Equal(expected, document.Rotation);
    }

    [Fact]
    public void Rotate_RejectsOddAngle() => Assert.Throws<ArgumentException>(() => Create().Rotate(45));
}
