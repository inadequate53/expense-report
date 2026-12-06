namespace ExpenseReport.Domain.Recognition;

/// <summary>Что за документ.</summary>
public enum ReceiptType
{
    /// <summary>Не удалось определить (скриншот приложения, счёт, акт…).</summary>
    Other,

    /// <summary>Кассовый чек по 54-ФЗ (бумажный или электронный).</summary>
    FiscalReceipt,

    /// <summary>Квитанция банка о переводе.</summary>
    BankTransfer,
}

/// <summary>Признак расчёта кассового чека (тег 1054).</summary>
public enum SettlementType
{
    /// <summary>Приход — обычная покупка.</summary>
    Income,

    /// <summary>Возврат прихода — деньги вернули покупателю.</summary>
    IncomeReturn,

    /// <summary>Расход.</summary>
    Expense,

    /// <summary>Возврат расхода.</summary>
    ExpenseReturn,
}
