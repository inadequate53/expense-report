using ExpenseReport.Application.DocEngine;

namespace ExpenseReport.Application.Status;

/// <summary>Состояние приложения для экрана «Состояние системы».</summary>
public sealed record SystemStatus(string Api, string Version, DocEngineHealth DocEngine);
