using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

/// <summary>Money a buyer handed over after the sale, for example the rest of a milk bill. Reduces what the buyer owes.</summary>
public sealed class BuyerPayment : TenantEntity
{
    private BuyerPayment() : base(Guid.Empty) { }

    public BuyerPayment(
        Guid tenantId, Guid? id, Guid farmId, string buyer, DateOnly date, decimal amount, string? note,
        Guid recordedByUserId, string recordedByName, Guid? accountId = null) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (string.IsNullOrWhiteSpace(buyer)) throw new DomainException("Buyer name is required.");
        if (amount <= 0) throw new DomainException("Amount must be greater than zero.");
        if (!Money.HasValidScale(amount)) throw new DomainException("Money values can have at most 2 decimal places.");

        FarmId = farmId;
        AccountId = accountId;
        Buyer = buyer.Trim();
        PaymentDate = date;
        Amount = amount;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid FarmId { get; private set; }

    /// <summary>Where the money went. Empty means the cash box.</summary>
    public Guid? AccountId { get; private set; }
    public string Buyer { get; private set; } = string.Empty;
    public DateOnly PaymentDate { get; private set; }
    public decimal Amount { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;

    public void ReassignBuyer(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Buyer name is required.");
        Buyer = name.Trim();
    }
}
