using FarmOps.Domain.Enums;

namespace FarmOps.Api.Infrastructure;

public static class Policies
{
    public const string CanViewFinance = nameof(CanViewFinance);
    public const string CanManageStructure = nameof(CanManageStructure);
    public const string CanManageUsers = nameof(CanManageUsers);

    public static readonly string[] FinanceRoles = [nameof(UserRole.Owner), nameof(UserRole.Manager)];
    public static readonly string[] OwnerOnly = [nameof(UserRole.Owner)];
}
