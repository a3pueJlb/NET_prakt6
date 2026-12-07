using CarService.DAL.Entities;

namespace CarService.Api.Dtos;

public static class MappingExtensions
{
    public static ServiceCategoryDto ToDto(this ServiceCategory category) =>
        new(category.Id, category.Name, category.Description);
}