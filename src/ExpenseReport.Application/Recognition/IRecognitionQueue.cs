namespace ExpenseReport.Application.Recognition;

/// <summary>Очередь документов на распознавание. Обрабатывается фоновым сервисом по одному документу.</summary>
public interface IRecognitionQueue
{
    void Enqueue(IEnumerable<Guid> documentIds);
}
