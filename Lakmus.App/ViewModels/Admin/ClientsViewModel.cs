using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Admin;

public sealed class ClientRow
{
    public ClientRow(ClientSummaryDto dto) => Dto = dto;
    public ClientSummaryDto Dto { get; }
    public string FullName => Dto.FullName;
    public string Phone => Dto.Phone;
    public int VisitsCount => Dto.VisitsCount;
    public string LastVisitText => Dto.LastVisit is { } d ? d.ToString("dd.MM.yyyy") : "—";
    public string StatusText => Dto.IsActive ? "Активен" : "Заблокирован";
}

/// <summary>Клиенты: поиск, карточка с историей, блокировка, сброс пароля, запись за клиента.</summary>
public sealed partial class ClientsViewModel : ViewModelBase
{
    private readonly IUserAdminService _users;
    private readonly ICatalogService _catalog;
    private readonly IScheduleService _schedule;
    private readonly IBookingService _booking;
    private CancellationTokenSource? _searchCts;

    public ClientsViewModel(IUserAdminService users, ICatalogService catalog, IScheduleService schedule,
                            IBookingService booking, IDialogService dialogs) : base(dialogs)
    {
        _users = users;
        _catalog = catalog;
        _schedule = schedule;
        _booking = booking;
    }

    public override string Title => "Клиенты";

    public ObservableCollection<ClientRow> Clients { get; } = new();
    public ObservableCollection<AppointmentItem> History { get; } = new();

    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private ClientRow? _selectedClient;
    [ObservableProperty] private string _countText = string.Empty;
    [ObservableProperty] private int _completedVisits;
    [ObservableProperty] private decimal _totalSpent;
    [ObservableProperty] private bool _isHistoryEmpty;

    public bool HasSelected => SelectedClient is not null;

    partial void OnSearchChanged(string value) => _ = DebouncedSearchAsync();

    partial void OnSelectedClientChanged(ClientRow? value)
    {
        OnPropertyChanged(nameof(HasSelected));
        _ = LoadHistoryAsync();
    }

    private async Task DebouncedSearchAsync()
    {
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(350, cts.Token);
        }
        catch (TaskCanceledException)
        {
            return;
        }
        await LoadAsync();
    }

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        var selectedId = SelectedClient?.Dto.UserId;
        var list = await _users.GetClientsAsync(string.IsNullOrWhiteSpace(Search) ? null : Search.Trim());
        Clients.Clear();
        foreach (var c in list.OrderBy(c => c.FullName)) Clients.Add(new ClientRow(c));
        CountText = $"Найдено: {Clients.Count}";
        var again = Clients.FirstOrDefault(c => c.Dto.UserId == selectedId);
        if (again is not null) SelectedClient = again;
    });

    private async Task LoadHistoryAsync()
    {
        History.Clear();
        IsHistoryEmpty = false;
        if (SelectedClient is not { } client) return;
        await RunAsync(async () =>
        {
            var history = await _users.GetClientHistoryAsync(client.Dto.UserId);
            if (SelectedClient != client) return;
            History.Clear();
            foreach (var a in history.OrderByDescending(a => a.StartTime)) History.Add(new AppointmentItem(a));
            CompletedVisits = history.Count(a => a.Status == StatusNames.Completed);
            TotalSpent = history.Where(a => a.Status == StatusNames.Completed).Sum(a => a.Price);
            IsHistoryEmpty = History.Count == 0;
        });
    }

    [RelayCommand]
    private async Task ToggleActive()
    {
        if (SelectedClient is not { } client) return;
        var block = client.Dto.IsActive;
        var ok = await Dialogs.ConfirmAsync(block ? "Заблокировать клиента?" : "Разблокировать клиента?",
            block ? $"{client.FullName} не сможет войти в приложение и записываться онлайн."
                  : $"{client.FullName} снова сможет входить и записываться.",
            block ? "Заблокировать" : "Разблокировать", danger: block);
        if (!ok) return;

        Result? result = null;
        if (!await RunAsync(async () => result = await _users.SetUserActiveAsync(client.Dto.UserId, !block))) return;
        if (result is not null && Report(result, block ? "Клиент заблокирован." : "Клиент разблокирован.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task ResetPassword()
    {
        if (SelectedClient is not { } client) return;
        var prompt = new PromptDialogViewModel(Dialogs, "Сброс пароля",
            $"Задайте новый пароль для {client.FullName}. Сообщите его клиенту лично.",
            "Новый пароль", "Сохранить пароль", isPassword: true, InputValidation.ValidatePassword);
        if (!await Dialogs.ShowAsync(prompt)) return;

        Result? result = null;
        if (!await RunAsync(async () => result = await _users.ResetPasswordAsync(client.Dto.UserId, prompt.Value))) return;
        if (result is not null) Report(result, "Пароль изменён.");
    }

    [RelayCommand]
    private async Task BookForClient()
    {
        if (SelectedClient is not { } client) return;
        if (!client.Dto.IsActive)
        {
            Dialogs.Toast("Клиент заблокирован — сначала разблокируйте его.", ToastKind.Info);
            return;
        }
        var dialog = new AdminBookingDialogViewModel(Dialogs, _catalog, _schedule, _booking, _users, clientId: client.Dto.UserId);
        if (await Dialogs.ShowAsync(dialog))
        {
            await LoadAsync();
            await LoadHistoryAsync();
        }
    }

    [RelayCommand]
    private Task Refresh() => LoadAsync();
}
