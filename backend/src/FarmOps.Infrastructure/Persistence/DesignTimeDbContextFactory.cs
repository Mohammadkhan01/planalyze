using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Enums;

namespace FarmOps.Infrastructure.Persistence;

internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=FarmOps;Trusted_Connection=True;")
            .Options;
        return new AppDbContext(options, new NoUser());
    }

    private sealed class NoUser : ICurrentUser
    {
        public bool IsAuthenticated => false;
        public Guid UserId => throw new InvalidOperationException();
        public Guid TenantId => throw new InvalidOperationException();
        public UserRole Role => UserRole.Worker;
    }
}
