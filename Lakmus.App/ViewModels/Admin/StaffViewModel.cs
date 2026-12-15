using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Master;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Admin;

public sealed class StaffCard
{
    public required MasterDto Master { get; init; }
    public required string StatusText { get; init; }
    public required string ShiftText { get; init; }
    public required IReadOnlyList<string> ServiceNames { get; init; }
    public required int TodayAppointments { get; init; }
    public string FullName => Master.FullName;
    public string Specialization => Master.Specialization;
    public bool IsActive => Master.IsActive;
    public bool IsWorkingToday => StatusText == "На работе";
    public string ServicesText => ServiceNames.Count == 0 ? "Услуги не назначены" : string.Join(", ", ServiceNames);
    public string ServicesCountText => $"Услуг: {ServiceNames.Count}";
    public string TodayText => $"Записей сегодня: {TodayAppointments}";
}

/// <summary>Сотрудники (макет 3): карточки мастеров, добавление, привязка услуг.</summary>
public sealed partial class StaffViewModel : ViewModelBase
{
    private readonly ICatalogService _catalog;
    private readonly IScheduleService _schedule;
    private readonly IBookingService _booking;
    private readonly IUserAdminService _users;
    private readonly INavigationService _navigation;
    private List<StaffCard> _all = new();
    private IReadOnlyList<ServiceDto> _services = Array.Empty<ServiceDto>();

    public StaffViewModel(ICatalogService catalog, IScheduleService schedule, IBookingService booking,
                          IUserAdminService users, INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
        _schedule = schedule;
        _booking = booking;
        _users = users;
        _navigation = navigation;
    }

    public override string Title => "Сотрудники";

    public string TodayText => "Сегодня, " + DateTime.Today.ToString("d MMMM yyyy");
    public ObservableCollection<FilterOption> Filters { get; } = new();
    public ObservableCollection<StaffCard> Cards { get; } = new();

    [ObservableProperty] private FilterOption? _selectedFilter;
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private string _teamSummary = string.Empty;
    [ObservableProperty] private bool _isEmpty;

    partial void OnSelectedFilterChanged(FilterOption? value) => Apply();
    partial void OnSearchChanged(string value) => Apply();

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var masters = await _catalog.GetMastersAsync();
        _services = await _catalog.GetServicesAsync(activeOnly: false);
        var shifts = await _schedule.GetShiftsAsync(today, today.AddDays(30));
        var todayApps = await _booking.GetAllAsync(today, today);

        _all = masters.OrderBy(m => m.FullName).Select(m =>
        {
            var own = shifts.Where(s => s.MasterId == m.MasterId).OrderBy(s => s.WorkDate).ToList();
            var todayShift = own.FirstOrDefault(s => s.WorkDate == today);
            var next = own.FirstOrDefault(s => s.WorkDate > today);
            var shiftText = todayShift is not null
                ? $"Сегодня, {todayShift.StartTime:HH\\:mm}–{todayShift.EndTime:HH\\:mm}"
                : next is not null
                    ? (next.WorkDate == today.AddDays(1) ? "Следующая смена — завтра" : $"Следующая смена — {next.WorkDate:d MMMM}")
                    : "Смены не запланированы";
            return new StaffCard
            {
                Master = m,
                StatusText = todayShift is not null ? "На работе" : "Выходной",
                ShiftText = shiftText,
                ServiceNames = _services.Where(s => m.ServiceIds.Contains(s.ServiceId)).Select(s => s.Name).OrderBy(n => n).ToList(),
                TodayAppointments = todayApps.Count(a => a.MasterId == m.MasterId && a.Status != StatusNames.Cancelled)
            };
        }).ToList();

        var working = _all.Count(c => c.IsWorkingToday);
        var key = SelectedFilter?.Key ?? "all";
        Filters.Clear();
        Filters.Add(new FilterOption("all", $"Все · {_all.Count}"));
        Filters.Add(new FilterOption("work", $"На работе · {working}"));
        Filters.Add(new FilterOption("off", $"Выходной · {_all.Count - working}"));
        SelectedFilter = Filters.First(f => f.Key == key);
        TeamSummary = $"{_all.Count} {(_all.Count is 1 ? "сотрудник" : _all.Count is >= 2 and <= 4 ? "сотрудника" : "сотрудников")} · {working} на работе сегодня";
        Apply();
    });

    private void Apply()
    {
        var q = _all.AsEnumerable();
        if (SelectedFilter?.Key == "work") q = q.Where(c => c.IsWorkingToday);
        if (SelectedFilter?.Key == "off") q = q.Where(c => !c.IsWorkingToday);
        if (!string.IsNullOrWhiteSpace(Search))
        {
            var s = Search.Trim();
            q = q.Where(c => c.FullName.Contains(s, StringComparison.CurrentCultureIgnoreCase)
                          || c.Specialization.Contains(s, StringComparison.CurrentCultureIgnoreCase));
        }
        Cards.Clear();
        foreach (var c in q) Cards.Add(c);
        IsEmpty = Cards.Count == 0;
    }

    [RelayCommand]
    private async Task AddMaster()
    {
        var dialog = new MasterEditDialogViewModel(Dialogs, _users, _services.Where(s => s.IsActive).ToList());
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task EditServices(StaffCard? card)
    {
        if (card is null) return;
        var dialog = new MasterEditDialogViewModel(Dialogs, _users, _services, card.Master);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task Edit(StaffCard? card)
    {
        if (card is null) return;
        var dialog = new MasterEditDialogViewModel(Dialogs, _users, _services, card.Master, editDetails: true);
        if (await Dialogs.ShowAsync(dialog) || dialog.HasChanges) await LoadAsync();
    }

    [RelayCommand]
    private async Task ResetPassword(StaffCard? card)
    {
        if (card is null) return;
        var prompt = new PromptDialogViewModel(Dialogs, "Сброс пароля",
            $"Задайте новый пароль для {card.FullName}. Сообщите его сотруднику лично.",
            "Новый пароль", "Сохранить пароль", isPassword: true, InputValidation.ValidatePassword);
        if (!await Dialogs.ShowAsync(prompt)) return;

        Result? result = null;
        if (!await RunAsync(async () => result = await _users.ResetPasswordAsync(card.Master.UserId, prompt.Value))) return;
        if (result is not null) Report(result, "Пароль изменён.");
    }

    [RelayCommand]
    private async Task ToggleActive(StaffCard? card)
    {
        if (card is null) return;
        var disable = card.Master.IsActive;
        var ok = await Dialogs.ConfirmAsync(disable ? "Отключить сотрудника?" : "Включить сотрудника?",
            disable ? $"{card.FullName} не сможет войти в приложение, а клиенты не смогут к нему записаться. Данные и история записей сохранятся."
                    : $"{card.FullName} снова сможет входить в приложение и принимать записи.",
            disable ? "Отключить" : "Включить", danger: disable);
        if (!ok) return;

        Result? result = null;
        if (!await RunAsync(async () => result = await _users.SetUserActiveAsync(card.Master.UserId, !disable))) return;
        if (result is not null && Report(result, disable ? "Сотрудник отключён." : "Сотрудник включён.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task Delete(StaffCard? card)
    {
        if (card is null) return;
        if (!await Dialogs.ConfirmAsync("Удалить сотрудника?",
                $"Удалить сотрудника «{card.FullName}»? Это действие нельзя отменить.", "Удалить", danger: true))
            return;

        Result? result = null;
        if (!await RunAsync(async () => result = await _users.DeleteMasterAsync(card.Master.MasterId))) return;
        if (result is not null && Report(result, "Сотрудник удалён.")) await LoadAsync();
    }

    [RelayCommand]
    private void OpenShifts(StaffCard? card) => _navigation.NavigateTo<ShiftsViewModel>(card?.Master.MasterId);
}
