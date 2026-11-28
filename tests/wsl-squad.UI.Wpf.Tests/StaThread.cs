using System.Runtime.ExceptionServices;

namespace WslSquad.UI.Wpf.Tests;

internal static class StaThread
{
    public static T Run<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        Thread thread = new(() =>
        {
            try
            {
                completion.SetResult(action());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        try
        {
            return completion.Task.GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            ExceptionDispatchInfo.Capture(exception).Throw();
            throw;
        }
    }
}
