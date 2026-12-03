-- Row-level security for FarmOps. Generated from the EF model; do not edit by hand.
-- The app sets SESSION_CONTEXT 'TenantId' on every connection. Requests with no signed-in user (login, register,
-- token refresh) set 'Bypass' = 1 instead, because they have to look people up before a business is known.

IF SCHEMA_ID(N'security') IS NULL EXEC(N'CREATE SCHEMA security');
GO
IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy' AND schema_id = SCHEMA_ID(N'security'))
    DROP SECURITY POLICY security.TenantPolicy;
GO
CREATE OR ALTER FUNCTION security.fn_tenant_access(@TenantId uniqueidentifier)
RETURNS TABLE WITH SCHEMABINDING AS
RETURN SELECT 1 AS allowed
WHERE @TenantId = TRY_CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier)
   OR TRY_CAST(SESSION_CONTEXT(N'Bypass') AS int) = 1;
GO
CREATE SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AccountEntries],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AccountEntries] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AccountEntries] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalEvents],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalEvents] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalEvents] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalMilk],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalMilk] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalMilk] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalWeights],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalWeights] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[AnimalWeights] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Animals],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Animals] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Animals] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Attendance],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Attendance] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Attendance] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[BuyerPayments],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[BuyerPayments] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[BuyerPayments] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Collections],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Collections] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Collections] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Cycles],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Cycles] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Cycles] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Employees],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Employees] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Employees] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[ExpenseAttachments],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[ExpenseAttachments] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[ExpenseAttachments] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Expenses],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Expenses] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Expenses] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Farms],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Farms] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Farms] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[InventoryItems],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[InventoryItems] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[InventoryItems] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[LivestockEvents],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[LivestockEvents] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[LivestockEvents] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[MoneyAccounts],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[MoneyAccounts] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[MoneyAccounts] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[NotificationLogs],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[NotificationLogs] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[NotificationLogs] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[RoutineCompletions],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[RoutineCompletions] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[RoutineCompletions] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[RoutineTasks],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[RoutineTasks] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[RoutineTasks] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Sales],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Sales] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Sales] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[StockMovements],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[StockMovements] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[StockMovements] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[SupplierEntries],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[SupplierEntries] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[SupplierEntries] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Units],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Units] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[Units] AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[WagePayments],
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[WagePayments] AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON [dbo].[WagePayments] AFTER UPDATE
    WITH (STATE = ON);
GO
