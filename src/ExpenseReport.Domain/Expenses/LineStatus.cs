namespace ExpenseReport.Domain.Expenses;

/// <summary>Стадия проверки строки расхода.</summary>
public enum LineStatus
{
    /// <summary>Заполнена распознаванием, человек её ещё не подтвердил.</summary>
    New,

    /// <summary>Пользователь проверил значения по чеку и подтвердил.</summary>
    Confirmed,
}
