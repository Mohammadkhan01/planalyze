using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

public sealed class Sale : TenantEntity
{
    private Sale() : base(Guid.Empty) { }

    public Sale(
        Guid tenantId, Guid? id, Guid cycleId, DateOnly saleDate, string product,
        decimal quantity, string quantityUnit, decimal rate, string? buyer, decimal paidAmount) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (string.IsNullOrWhiteSpace(product)) throw new DomainException("Product is required.");
        if (string.IsNullOrWhiteSpace(quantityUnit)) throw new DomainException("Quantity unit is required.");
        if (quantity <= 0) throw new DomainException("Quantity must be greater than zero.");
        if (rate < 0) throw new DomainException("Rate cannot be negative.");
        if (!Money.HasValidScale(rate) || !Money.HasValidScale(paidAmount))
            throw new DomainException("Money values can have at most 2 decimal places.");

        var amount = decimal.Round(quantity * rate, Money.Scale, MidpointRounding.AwayFromZero);
        if (paidAmount < 0 || paidAmount > amount) throw new DomainException("Paid amount must be between 0 and the sale amount.");

        CycleId = cycleId;
        SaleDate = saleDate;
        Product = product.Trim();
        Quantity = quantity;
        QuantityUnit = quantityUnit.Trim();
        Rate = rate;
        Amount = amount;
        Buyer = string.IsNullOrWhiteSpace(buyer) ? null : buyer.Trim();
        PaidAmount = paidAmount;
    }

    public Guid CycleId { get; private set; }
    public DateOnly SaleDate { get; private set; }
    public string Product { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string QuantityUnit { get; private set; } = string.Empty;
    public decimal Rate { get; private set; }
    public decimal Amount { get; private set; }
    public string? Buyer { get; private set; }
    public decimal PaidAmount { get; private set; }

    public decimal Due => Amount - PaidAmount;

    /// <summary>Used when two spellings of one buyer are merged.</summary>
    public void ReassignBuyer(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Buyer name is required.");
        Buyer = name.Trim();
    }
}
