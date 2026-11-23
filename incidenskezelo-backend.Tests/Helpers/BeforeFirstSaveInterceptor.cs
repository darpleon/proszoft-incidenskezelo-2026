using Microsoft.EntityFrameworkCore.Diagnostics;

namespace incidenskezelo_backend.Tests.Helpers;

public class BeforeFirstSaveInterceptor : SaveChangesInterceptor
{
    private Func<Task>? _action;


    public void RunOnce(Func<Task> action)
    {
        _action = action;
    }


    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        var action = _action;
        _action = null;

        if (action is not null)
        {
            await action();
        }

        return result;
    }
}
