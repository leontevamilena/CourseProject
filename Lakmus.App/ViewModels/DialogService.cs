using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lakmus.App.ViewModels;

public enum ToastKind { Info, Success, Error }

public interface IDialogService
{
    /// <summary>Открытые модальные диалоги (оверлей в главном окне), последний — сверху.</summary>
    ObservableCollection<DialogViewModel> OpenDialogs { get; }

    /// <summary>Текущее всплывающее уведомление (плашка).</summary>
    ToastViewModel? CurrentToast { get; }
    event Action? ToastChanged;

    Task<bool> ShowAsync(DialogViewModel dialog);
    Task AlertAsync(string title, string message);
    Task<bool> ConfirmAsync(string title, string message, string confirmText = "Да", bool danger = false);
    void Toast(string message, ToastKind kind = ToastKind.Info);
}

/// <summary>Базовый ViewModel модального диалога в стиле приложения.</summary>
public abstract partial class DialogViewModel : ViewModelBase
{
    private TaskCompletionSource<bool>? _tcs;

    protected DialogViewModel(IDialogService dialogs) : base(dialogs) { }

    /// <summary>Ширина карточки диалога.</summary>
    public virtual double DialogWidth => 480;

    internal Task<bool> Open()
    {
        _tcs = new TaskCompletionSource<bool>();
        return _tcs.Task;
    }

    protected void Close(bool result)
    {
        Dialogs.OpenDialogs.Remove(this);
        _tcs?.TrySetResult(result);
    }

    [RelayCommand]
    protected virtual void Cancel() => Close(false);
}

public sealed partial class MessageDialogViewModel : DialogViewModel
{
    public MessageDialogViewModel(IDialogService dialogs, string title, string message, string confirmText,
                                  string? cancelText, bool danger) : base(dialogs)
    {
        DialogTitle = title;
        Message = message;
        ConfirmText = confirmText;
        CancelText = cancelText;
        IsDanger = danger;
    }

    public string DialogTitle { get; }
    public string Message { get; }
    public string ConfirmText { get; }
    public string? CancelText { get; }
    public bool HasCancel => CancelText is not null;
    public bool IsDanger { get; }
    public override double DialogWidth => 440;

    [RelayCommand]
    private void Confirm() => Close(true);
}

public sealed class ToastViewModel
{
    public ToastViewModel(string message, ToastKind kind)
    {
        Message = message;
        Kind = kind;
    }

    public string Message { get; }
    public ToastKind Kind { get; }
    public bool IsError => Kind == ToastKind.Error;
    public bool IsSuccess => Kind == ToastKind.Success;
    public string Icon => Kind switch
    {
        ToastKind.Error => "",
        ToastKind.Success => "",
        _ => ""
    };
}

public sealed partial class DialogService : ObservableObject, IDialogService
{
    private readonly DispatcherTimer _toastTimer;

    public DialogService()
    {
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        _toastTimer.Tick += (_, _) => HideToast();
    }

    public ObservableCollection<DialogViewModel> OpenDialogs { get; } = new();

    [ObservableProperty]
    private ToastViewModel? _currentToast;

    public event Action? ToastChanged;

    public Task<bool> ShowAsync(DialogViewModel dialog)
    {
        var task = dialog.Open();
        OpenDialogs.Add(dialog);
        return task;
    }

    public Task AlertAsync(string title, string message)
        => ShowAsync(new MessageDialogViewModel(this, title, message, "Понятно", null, false));

    public Task<bool> ConfirmAsync(string title, string message, string confirmText = "Да", bool danger = false)
        => ShowAsync(new MessageDialogViewModel(this, title, message, confirmText, "Отмена", danger));

    public void Toast(string message, ToastKind kind = ToastKind.Info)
    {
        _toastTimer.Stop();
        CurrentToast = new ToastViewModel(message, kind);
        ToastChanged?.Invoke();
        _toastTimer.Interval = kind == ToastKind.Error ? TimeSpan.FromSeconds(6) : TimeSpan.FromSeconds(3.5);
        _toastTimer.Start();
    }

    [RelayCommand]
    private void HideToast()
    {
        _toastTimer.Stop();
        CurrentToast = null;
        ToastChanged?.Invoke();
    }
}
