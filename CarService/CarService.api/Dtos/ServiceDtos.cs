using System.ComponentModel.DataAnnotations;

namespace CarService.Api.Dtos;

public record ServiceListItemDto(
    int Id,
    string Code,
    string Name,
    string CategoryName,
    decimal Price,
    decimal NormHours);

public record ServiceDetailsDto(
    int Id,
    string Code,
    string Name,
    decimal Price,
    decimal NormHours,
    int ServiceCategoryId,
    string CategoryName);

public record SaveServiceDto(
    [Range(1, int.MaxValue)] int ServiceCategoryId,
    [Required, RegularExpression(@"^[A-Z]{2}-\d{3}$",
        ErrorMessage = "Код послуги має відповідати шаблону XX-000 (наприклад, EN-001)")]
    string Code,
    [Required, StringLength(100, MinimumLength = 2)] string Name,
    [Range(0.01, 1_000_000, ErrorMessage = "Ціна має бути більшою за 0")] decimal Price,
    [Range(0.1, 40.0, ErrorMessage = "Нормогодини мають бути в межах від 0,1 до 40")] decimal NormHours);

public class ServiceQuery : PageQuery
{
    public int? CategoryId { get; set; }

    [StringLength(100)]
    public string? Search { get; set; }

    [RegularExpression("^(price|normHours)$",
        ErrorMessage = "sortBy може приймати значення: price або normHours")]
    public string? SortBy { get; set; }

    public bool Desc { get; set; }
}