using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Domain.Tests;

public sealed class RecognitionTests
{
    private static readonly string Hash = new('c', 64);
    private static readonly DateTime Now = new(2026, 7, 31, 12, 0, 0, DateTimeKind.Utc);

    private static Document Create(string hash) =>
        new(Guid.NewGuid(), "01_Обеспечение/Канцелярия/чек.jpg", hash, 2048, FileKind.Jpeg, "originals/cc/x.jpg", Now);

    private static RecognitionResult Result(
        long kopecks = 123450,
        SettlementType? operation = SettlementType.Income,
        Dictionary<string, FieldEvidence>? evidence = null) =>
        new(
            ReceiptType.FiscalReceipt,
            new ReceiptRequisites(
                new DateOnly(2026, 7, 15),
                new TimeOnly(13, 45),
                new Money(kopecks),
                "ООО \"Ромашка\"",
                "7707083893",
                "7380440800000001",
                "12345",
                "1234567890",
                operation),
            evidence ?? new Dictionary<string, FieldEvidence>
            {
                [ReceiptField.Amount] = new(FieldSource.Qr, FieldConfidence.High),
                [ReceiptField.Date] = new(FieldSource.Qr, FieldConfidence.High),
            },
            null,
            false,
            [],
            1,
            "ИТОГО 1234.50",
            "QR");

    [Fact]
    public void NewDocument_WaitsForRecognition()
    {
        var recognition = Create(Hash).Recognition;

        Assert.Equal(RecognitionStatus.Pending, recognition.Status);
        Assert.Null(recognition.Amount);
        Assert.Empty(recognition.Evidence);
    }

    [Fact]
    public void Complete_StoresRequisitesAndEvidence()
    {
        var document = Create(Hash);

        document.CompleteRecognition(Result(), Now);

        var recognition = document.Recognition;
        Assert.Equal(RecognitionStatus.Done, recognition.Status);
        Assert.Equal(new Money(123450), recognition.Amount);
        Assert.Equal("7380440800000001", recognition.Fn);
        Assert.Equal(new FieldEvidence(FieldSource.Qr, FieldConfidence.High), recognition.EvidenceFor(ReceiptField.Amount));
        Assert.Null(recognition.EvidenceFor(ReceiptField.Seller));
        Assert.False(recognition.IsReturn);
        Assert.Equal(Now, recognition.CompletedAt);
    }

    [Fact]
    public void Complete_DropsMalformedRequisitesAndUnknownEvidence()
    {
        var document = Create(Hash);
        var result = Result(evidence: new Dictionary<string, FieldEvidence>
        {
            ["unknown"] = new(FieldSource.Ocr, FieldConfidence.Low),
            [ReceiptField.Amount] = new(FieldSource.Ocr, FieldConfidence.Low),
        }) with
        {
            Requisites = Result().Requisites with { SellerInn = "77О7083893", Fd = "12345678901" },
        };

        document.CompleteRecognition(result, Now);

        Assert.Null(document.Recognition.SellerInn);
        Assert.Null(document.Recognition.Fd);
        Assert.Equal([ReceiptField.Amount], document.Recognition.Evidence.Keys);
    }

    [Theory]
    [InlineData(SettlementType.IncomeReturn, true)]
    [InlineData(SettlementType.ExpenseReturn, true)]
    [InlineData(SettlementType.Expense, false)]
    public void IsReturn_DependsOnOperation(SettlementType operation, bool isReturn)
    {
        var document = Create(Hash);

        document.CompleteRecognition(Result(operation: operation), Now);

        Assert.Equal(isReturn, document.Recognition.IsReturn);
    }

    [Fact]
    public void Fail_ClearsPreviousRequisitesAndAsksForReview()
    {
        var document = Create(Hash);
        document.CompleteRecognition(Result(), Now);

        document.FailRecognition("PDF защищён паролем.", Now.AddMinutes(1));

        var recognition = document.Recognition;
        Assert.Equal(RecognitionStatus.Failed, recognition.Status);
        Assert.Equal("PDF защищён паролем.", recognition.Error);
        Assert.True(recognition.NeedsReview);
        Assert.Null(recognition.Amount);
        Assert.Empty(recognition.Evidence);
    }

    [Fact]
    public void Reset_ReturnsToQueue()
    {
        var document = Create(Hash);
        document.FailRecognition("Ошибка", Now);

        document.ResetRecognition();

        Assert.Equal(RecognitionStatus.Pending, document.Recognition.Status);
        Assert.Null(document.Recognition.Error);
        Assert.Null(document.Recognition.CompletedAt);
    }

    [Fact]
    public void CopyRecognitionFrom_TakesResultOfSameContent()
    {
        var original = Create(Hash);
        original.CompleteRecognition(Result(), Now);
        var copy = Create(Hash);

        copy.CopyRecognitionFrom(original);

        Assert.Equal(RecognitionStatus.Done, copy.Recognition.Status);
        Assert.Equal(original.Recognition.Amount, copy.Recognition.Amount);
        Assert.Equal(original.Recognition.Evidence, copy.Recognition.Evidence);
        Assert.NotSame(original.Recognition.Evidence, copy.Recognition.Evidence);
    }

    [Fact]
    public void CopyRecognitionFrom_RejectsOtherContentOrSelf()
    {
        var document = Create(Hash);

        Assert.Throws<ArgumentException>(() => document.CopyRecognitionFrom(Create(new string('d', 64))));
        Assert.Throws<ArgumentException>(() => document.CopyRecognitionFrom(document));
    }
}
