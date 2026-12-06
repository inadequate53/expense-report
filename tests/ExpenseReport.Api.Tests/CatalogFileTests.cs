using ExpenseReport.Infrastructure.Catalog;

namespace ExpenseReport.Api.Tests;

/// <summary>
/// Справочник в config/catalog.json должен совпадать с шаблоном таблицы заказчика (лист «Отчет»):
/// по этим строкам формулы SUMIFS считают суммы, поэтому важен каждый символ.
/// </summary>
public sealed class CatalogFileTests
{
    private static readonly string CatalogPath = Path.Combine(FindRepositoryRoot(), "config", "catalog.json");

    [Fact]
    public void CategoriesMatchTemplate()
    {
        var catalog = JsonCatalogProvider.Load(CatalogPath);

        Assert.Equal(
            [
                "1. Обеспечение офисов",
                "2. Лояльность сотрудников",
                "3. ПО, техника и эксперименты",
                "4. Стажировки, конференции, поездки",
            ],
            catalog.Categories.Select(c => c.ReportName));
        Assert.Equal(
            ["01_Обеспечение", "02_Лояльность", "03_Техника", "04_Поездки"],
            catalog.Categories.Select(c => c.FolderName));
    }

    [Theory]
    [InlineData("office", "аренда/коммуналка|интернет|клининг|страховые|канцелярия и расходники|ремонтные работы/закупка мебели/интерьер|хозяйственные товары|продукты|обеды|курьерская доставка|СДЭК")]
    [InlineData("loyalty", "ДМС(страховка)|премии сотрудникам|такси до дома|корпоративные тренировки|уроки английского|мерч/подарки для сотрудников|онлайн-подписки для развлечения")]
    [InlineData("tech", "ноутбуки, мониторы, периферия, комплектующие для серверов|облачные сервисы/подписки")]
    [InlineData("travel", "логистика и проживание|билеты на конференции")]
    public void SubcategoriesMatchTemplate(string categoryCode, string expected)
    {
        var category = JsonCatalogProvider.Load(CatalogPath).FindCategory(categoryCode);

        Assert.NotNull(category);
        Assert.Equal(expected.Split('|'), category.Subcategories.Select(s => s.Name));
    }

    [Theory]
    [InlineData(@"03_Техника\Мониторы\2026-07-08_94999_DNS.pdf", "tech.hardware")]
    [InlineData(@"01_Обеспечение\аренда_коммуналка\счёт.pdf", "office.rent")]
    [InlineData(@"02_Лояльность\ДМС (страховка)\полис.pdf", "loyalty.dms")]
    [InlineData(@"Корпоративные поездки\Логистика и проживание\билет.pdf", "travel.logistics")]
    public void FolderNamesFromSpecificationAreRecognized(string path, string expectedSubcategory)
    {
        var result = JsonCatalogProvider.Load(CatalogPath).ClassifyRelativePath(path);

        Assert.True(result.IsComplete, result.Problem);
        Assert.Equal(expectedSubcategory, result.Subcategory!.Code);
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ExpenseReport.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Не найден корень репозитория (ExpenseReport.slnx).");
    }
}
