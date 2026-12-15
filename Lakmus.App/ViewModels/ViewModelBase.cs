using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Lakmus.App.Services;

namespace Lakmus.App.ViewModels;

/// <summary>
/// Базовый ViewModel: индикатор загрузки, безопасный запуск операций с БД
/// (любое исключение → дружелюбное сообщение, без падения приложения).
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    public const string DbErrorMessage = "Не удалось связаться с базой данных. Проверьте подключение и попробуйте ещё раз.";

    protected ViewModelBase(IDialogService dialogs)
    {
        Dialogs = dialogs;
    }

    protected IDialogService Dialogs { get; }

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Заголовок экрана (для подсказок и заголовка окна).</summary>
    public virtual string Title => string.Empty;

    /// <summary>Вызывается навигацией после показа экрана.</summary>
    public virtual Task OnNavigatedToAsync(object? parameter) => Task.CompletedTask;

    /// <summary>Точка входа навигации: никакие исключения наружу не выходят.</summary>
    public async Task InitializeAsync(object? parameter)
    {
        try
        {
            await OnNavigatedToAsync(parameter);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            IsBusy = false;
            Dialogs.Toast(DbErrorMessage, ToastKind.Error);
        }
    }

    /// <summary>Выполнить операцию с сервисом под индикатором загрузки. false — если упало исключение.</summary>
    protected async Task<bool> RunAsync(Func<Task> action)
    {
        try
        {
            IsBusy = true;
            await action();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Dialogs.Toast(DbErrorMessage, ToastKind.Error);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Показать результат операции: ошибку — тостом, успех — опционально.</summary>
    protected bool Report(Result result, string? successMessage = null)
    {
        if (!result.Ok)
        {
            Dialogs.Toast(result.Error ?? "Операция не выполнена.", ToastKind.Error);
            return false;
        }
        if (successMessage is not null)
            Dialogs.Toast(successMessage, ToastKind.Success);
        return true;
    }

    protected bool Report<T>(Result<T> result, string? successMessage = null)
        => Report(result.Ok ? Result.Success() : Result.Fail(result.Error ?? "Операция не выполнена."), successMessage);
}
