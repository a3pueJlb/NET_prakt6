namespace CarService.Api.Pricing;

public interface IServicePriceCalculator
{
    decimal CalculateWithVat(decimal basePrice, decimal vatRate = 0.20m);
    string FormatPriceSummary(string code, decimal price, decimal normHours);
}