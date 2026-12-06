using System.Threading.Channels;
using ExpenseReport.Application.Recognition;

namespace ExpenseReport.Infrastructure.Recognition;

/// <summary>Очередь в памяти. Она не обязана переживать перезапуск: состояние «ждёт» хранится в БД.</summary>
public sealed class RecognitionQueue : IRecognitionQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    public ChannelReader<Guid> Reader => _channel.Reader;

    public void Enqueue(IEnumerable<Guid> documentIds)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        foreach (var id in documentIds)
        {
            _channel.Writer.TryWrite(id);
        }
    }
}
