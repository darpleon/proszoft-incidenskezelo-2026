using incidenskezelo_backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace incidenskezelo_backend.Tests.Helpers;

public static class TestDbContextFactory
{
    public static AppDbContext Create()
    {
        return Create(Guid.NewGuid().ToString());
    }


    public static AppDbContext Create(string databaseName, params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName)
            .AddInterceptors(interceptors)
            .Options;

        var dbContext = new AppDbContext(options);
        dbContext.Database.EnsureCreated();

        return dbContext;
    }
}
