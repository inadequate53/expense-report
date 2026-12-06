namespace ExpenseReport.Api.Security;

/// <summary>
/// Защита от CSRF: изменяющие запросы к API принимаются только с заголовком X-Requested-With.
/// Чужой сайт, открытый в том же браузере, не может добавить такой заголовок без CORS-разрешения,
/// а CORS приложение не разрешает. Свой интерфейс отправляет заголовок всегда.
/// </summary>
internal static class ClientHeaderCheck
{
    public const string HeaderName = "X-Requested-With";

    public static IApplicationBuilder UseClientHeaderCheck(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var isUnsafe = !HttpMethods.IsGet(request.Method)
                && !HttpMethods.IsHead(request.Method)
                && !HttpMethods.IsOptions(request.Method);

            if (isUnsafe && request.Path.StartsWithSegments("/api") && !request.Headers.ContainsKey(HeaderName))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                var problems = context.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status403Forbidden,
                        Title = $"Запрос отклонён: нет заголовка {HeaderName}.",
                    },
                });
                return;
            }

            await next(context);
        });
}
