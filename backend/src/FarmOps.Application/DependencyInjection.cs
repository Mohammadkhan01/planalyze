using Microsoft.Extensions.DependencyInjection;
using FarmOps.Application.Auth;
using FarmOps.Application.Features.Ai;
using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Livestock;
using FarmOps.Application.Features.Notifications;
using FarmOps.Application.Features.Stock;
using FarmOps.Application.Features.Wages;
using FarmOps.Application.Features.Accounts;
using FarmOps.Application.Features.Alerts;
using FarmOps.Application.Features.Animals;
using FarmOps.Application.Features.Exports;
using FarmOps.Application.Features.Collections;
using FarmOps.Application.Features.Routine;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Expenses;
using FarmOps.Application.Features.Farms;
using FarmOps.Application.Features.Reports;
using FarmOps.Application.Features.Sales;
using FarmOps.Application.Features.Users;

namespace FarmOps.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IPasskeyService, PasskeyService>();
        services.AddScoped<IFarmService, FarmService>();
        services.AddScoped<ICycleService, CycleService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IExpenseAttachmentService, ExpenseAttachmentService>();
        services.AddScoped<ISaleService, SaleService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IPerformanceService, PerformanceService>();
        services.AddScoped<IAiService, AiService>();
        services.AddScoped<IRoutineService, RoutineService>();
        services.AddScoped<ICollectionService, CollectionService>();
        services.AddScoped<IBuyerService, BuyerService>();
        services.AddScoped<ILivestockService, LivestockService>();
        services.AddScoped<IStockService, StockService>();
        services.AddScoped<IWageService, WageService>();
        services.AddScoped<IAlertService, AlertService>();
        services.AddScoped<IExportService, ExportService>();
        services.AddScoped<ISupplierService, SupplierService>();
        services.AddScoped<IAnimalService, AnimalService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ICashBookService, CashBookService>();
        return services;
    }
}
