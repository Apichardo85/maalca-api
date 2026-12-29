namespace Maalca.Infrastructure.Data;

/// <summary>
/// Check de "a lo sumo / exactamente una entidad local" para ExternalLinks e IntegrationJobs: la columna de tipo
/// dice cuál FK va llena y las demás van vacías. Así un enlace nunca queda ambiguo ni apunta por texto.
/// Al sumar una entidad nueva se agrega aquí y en ExternalEntityType, en la misma migración.
/// </summary>
internal static class IntegrationSubjectCheck
{
    private static readonly (string Type, string Column)[] Subjects =
    {
        ("Order", "OrderId"),
        ("CatalogItem", "CatalogItemId"),
        ("Customer", "CustomerId"),
        ("Payment", "PaymentId"),
        ("Invoice", "InvoiceId"),
    };

    public static string Sql(string typeColumn, bool required)
    {
        var all = string.Join(", ", Subjects.Select(s => $"\"{s.Column}\""));
        var matches = string.Join(" OR ", Subjects.Select(s => $"(\"{typeColumn}\" = '{s.Type}' AND \"{s.Column}\" IS NOT NULL)"));
        var one = $"(num_nonnulls({all}) = 1 AND ({matches}))";
        return required ? one : $"((\"{typeColumn}\" IS NULL AND num_nonnulls({all}) = 0) OR {one})";
    }
}
