using System.ComponentModel.DataAnnotations;

namespace CarService.Api.Dtos;

public record ServiceCategoryDto(int Id, string Name, string? Description);

public record SaveServiceCategoryDto(
    [Required, StringLength(100, MinimumLength = 2)] string Name,
    [StringLength(500)] string? Description);