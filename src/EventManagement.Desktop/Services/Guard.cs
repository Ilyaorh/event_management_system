using EventManagement.Core.Contracts;
using EventManagement.Desktop.Views;

namespace EventManagement.Desktop.Services;

public static class Guard
{
    public static async Task<bool> RunAsync(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (DomainException error)
        {
            MessageDialog.Show("Не удалось выполнить действие", error.Message);
        }
        catch (Exception error)
        {
            MessageDialog.Show("Ошибка базы данных", error.Message);
        }
        return false;
    }
}
