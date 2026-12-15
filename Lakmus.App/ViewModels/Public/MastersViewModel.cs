using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;

namespace Lakmus.App.ViewModels.Public;

public sealed record SlotOption(MasterCardViewModel Card, DateTime Time);

/// <summary>Карточка мастера со свободными слотами на выбранную дату.</summary>
public sealed partial class MasterCardViewModel : ObservableObject
{
    private readonly Func<MasterCardViewModel, Task> _reload;

    public MasterCardViewModel(MasterDto master, IReadOnlyList<ServiceDto> services, Func<MasterCardViewModel, Task> reload)
    {
        Master = master;
        _reload = reload;
        foreach (var s in services) Services.Add(s);
        _selectedService = Services.FirstOrDefault();
    }

    public MasterDto Master { get; }
    public string FullName => Master.FullName;
    public string Specialization => Master.Specialization;
    public ObservableCollection<ServiceDto> Services { get; } = new();
    public ObservableCollection<SlotOption> Slots { get; } = new();
    public bool HasServices => Services.Count > 0;

    [ObservableProperty] private ServiceDto? _selectedService;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _slotsMessage = string.Empty;

    partial void OnSelectedServiceChanged(ServiceDto? value) => _ = _reload(this);

    public Task ReloadAsync() => _reload(this);
}

public sealed partial class MastersViewModel : ViewModelBase
{
    private readonly ICatalogService _catalog;
    private readonly IScheduleService _schedule;
    private readonly INavigationService _navigation;

    public MastersViewModel(ICatalogService catalog, IScheduleService schedule, INavigationService navigation,
                            IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
        _schedule = schedule;
        _navigation = navigation;
    }

    public override string Title => "Мастера";

    public ObservableCollection<MasterCardViewModel> Masters { get; } = new();
    public DateTime MinDate => DateTime.Today;

    [ObservableProperty] private DateTime? _selectedDate = DateTime.Today;
    [ObservableProperty] private bool _isEmpty;

    partial void OnSelectedDateChanged(DateTime? value)
    {
        if (value is null) return;
        foreach (var card in Masters) _ = card.ReloadAsync();
    }

    public override Task OnNavigatedToAsync(object? parameter) => RunAsync(async () =>
    {
        var masters = await _catalog.GetMastersAsync();
        var services = await _catalog.GetServicesAsync();

        Masters.Clear();
        foreach (var m in masters)
        {
            var own = services.Where(s => m.ServiceIds.Contains(s.ServiceId)).OrderBy(s => s.Name).ToList();
            Masters.Add(new MasterCardViewModel(m, own, LoadSlotsAsync));
        }
        IsEmpty = Masters.Count == 0;
        foreach (var card in Masters) await LoadSlotsAsync(card);
    });

    private async Task LoadSlotsAsync(MasterCardViewModel card)
    {
        card.Slots.Clear();
        if (card.SelectedService is null)
        {
            card.SlotsMessage = "Нет доступных услуг";
            return;
        }
        if (SelectedDate is null) return;

        card.IsLoading = true;
        card.SlotsMessage = string.Empty;
        try
        {
            var slots = await _schedule.GetFreeSlotsAsync(card.Master.MasterId, card.SelectedService.ServiceId,
                                                           DateOnly.FromDateTime(SelectedDate.Value));
            card.Slots.Clear();
            foreach (var s in slots) card.Slots.Add(new SlotOption(card, s));
            if (slots.Count == 0) card.SlotsMessage = "Нет свободного времени на эту дату";
        }
        catch (Exception)
        {
            card.SlotsMessage = "Не удалось загрузить расписание";
            Dialogs.Toast(DbErrorMessage, ToastKind.Error);
        }
        finally
        {
            card.IsLoading = false;
        }
    }

    [RelayCommand]
    private void PrevDay()
    {
        if (SelectedDate is { } d && d.Date > DateTime.Today) SelectedDate = d.AddDays(-1);
    }

    [RelayCommand]
    private void NextDay() => SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(1);

    [RelayCommand]
    private void BookSlot(SlotOption? option)
    {
        if (option is null) return;
        var card = option.Card;
        _navigation.NavigateTo<BookingViewModel>(new BookingDraft(card.SelectedService?.ServiceId, card.Master.MasterId,
                                                                  DateOnly.FromDateTime(option.Time), option.Time));
    }

    [RelayCommand]
    private void BookMaster(MasterCardViewModel? card)
    {
        if (card is null) return;
        _navigation.NavigateTo<BookingViewModel>(new BookingDraft(card.SelectedService?.ServiceId, card.Master.MasterId));
    }
}
