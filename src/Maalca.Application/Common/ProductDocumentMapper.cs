using Maalca.Application.Common.DTOs;
using Maalca.Domain.Entities;

namespace Maalca.Application.Common;

public static class ProductDocumentMapper
{
    public static readonly string[] Kinds = { "datasheet", "sanitary_registration", "certificate", "manual" };

    public static ProductDocumentDto ToDto(ProductDocument d) =>
        new(d.Id, d.InventoryItemId, d.Kind, d.Name, d.NameEn, d.Url, d.ExpiresAt, d.IsPublic, d.SortOrder, d.IsDemo);
}
