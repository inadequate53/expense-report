using System.Text;

namespace ExpenseReport.Application.Import;

/// <summary>
/// Кодировка имён файлов в ZIP без флага UTF-8. Проводник Windows («Отправить → Сжатая ZIP-папка»)
/// записывает русские имена в DOS-кодировке CP866, а архиватор macOS — в UTF-8 без флага.
/// Если байты — корректный UTF-8, читаем как UTF-8, иначе как CP866. Используется только для чтения.
/// </summary>
internal sealed class ZipEntryNameEncoding : Encoding
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    private static readonly Encoding Dos;

    static ZipEntryNameEncoding()
    {
        RegisterProvider(CodePagesEncodingProvider.Instance);
        Dos = GetEncoding(866);
    }

    public static ZipEntryNameEncoding Instance { get; } = new();

    public override string EncodingName => "UTF-8 или CP866";

    public override int GetByteCount(char[] chars, int index, int count) => UTF8.GetByteCount(chars, index, count);

    public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) =>
        UTF8.GetBytes(chars, charIndex, charCount, bytes, byteIndex);

    public override int GetCharCount(byte[] bytes, int index, int count) =>
        Pick(bytes, index, count).GetCharCount(bytes, index, count);

    public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) =>
        Pick(bytes, byteIndex, byteCount).GetChars(bytes, byteIndex, byteCount, chars, charIndex);

    public override int GetMaxByteCount(int charCount) => UTF8.GetMaxByteCount(charCount);

    public override int GetMaxCharCount(int byteCount) => byteCount;

    private static Encoding Pick(byte[] bytes, int index, int count)
    {
        try
        {
            StrictUtf8.GetCharCount(bytes, index, count);
            return StrictUtf8;
        }
        catch (DecoderFallbackException)
        {
            return Dos;
        }
    }
}
