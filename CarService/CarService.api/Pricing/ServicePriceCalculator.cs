namespace CarService.Api.Pricing;

public class ServicePriceCalculator : IServicePriceCalculator
{
    public decimal CalculateWithVat(decimal basePrice, decimal vatRate = 0.20m) =>
        Math.Round(basePrice * (1 + vatRate), 2);

    public string FormatPriceSummary(string code, decimal price, decimal normHours) =>
        $"[{code}] {price:F2} грн ({normHours:F1} н/год, з ПДВ: {CalculateWithVat(price):F2} грн)";
}