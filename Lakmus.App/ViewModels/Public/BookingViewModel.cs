using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Client;

namespace Lakmus.App.ViewModels.Public;

/// <summary>Черновик записи: что уже выбрано (передаётся между экранами и через вход).</summary>
public sealed record BookingDraft(int? ServiceId = null, int? MasterId = null, DateOnly? Date = null, DateTime? Slot = null);

public enum BookingStep { Service = 1, Master = 2, Date = 3, Time = 4, Confirm = 5, Done = 6 }

public sealed partial class StepItem : ObservableObject
{
    public StepItem(int number, string title)
    {
        Number = number;
        Title = title;
    }

    public int Number { get; }
    public string Title { get; }
    [ObservableProperty] private bool _isCurrent;
    [ObservableProperty] private bool _isDone;
}

/// <summary>Мастер записи: услуга → мастер → дата → время → подтверждение.</summary>
public sealed partial class BookingViewModel : ViewModelBase
{
    private readonly ICatalogService _catalog;
    private readonly IScheduleService _schedule;
    private readonly IBookingService _booking;
    private readonly ISession _session;
    private readonly INavigationService _navigation;

    private IReadOnlyList<ServiceDto> _allServices = Array.Empty<ServiceDto>();
    private IReadOnlyList<MasterDto> _allMasters = Array.Empty<MasterDto>();

    public BookingViewModel(ICatalogService catalog, IScheduleService schedule, IBookingService booking, ISession session,
                            INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
        _schedule = schedule;
        _booking = booking;
        _session = session;
        _navigation = navigation;

        Steps.Add(new StepItem(1, "Услуга"));
        Steps.Add(new StepItem(2, "Мастер"));
        Steps.Add(new StepItem(3, "Дата"));
        Steps.Add(new StepItem(4, "Время"));
        Steps.Add(new StepItem(5, "Подтверждение"));
        UpdateSteps();
    }

    public override string Title => "Запись на услугу";

    public ObservableCollection<StepItem> Steps { get; } = new();
    public ObservableCollection<CategoryFilter> Categories { get; } = new();
    public ObservableCollection<ServiceDto> Services { get; } = new();
    public ObservableCollection<MasterDto> Masters { get; } = new();
    public ObservableCollection<DateTime> WorkDays { get; } = new();
    public ObservableCollection<DateTime> Slots { get; } = new();

    [ObservableProperty] private BookingStep _step = BookingStep.Service;
    [ObservableProperty] private CategoryFilter? _selectedCategory;
    [ObservableProperty] private ServiceDto? _selectedService;
    [ObservableProperty] private MasterDto? _selectedMaster;
    [ObservableProperty] private DateTime? _selectedDate;
    [ObservableProperty] private DateTime? _selectedSlot;
    [ObservableProperty] private MasterDto? _filterMaster;
    [ObservableProperty] private AppointmentDto? _created;
    [ObservableProperty] private bool _slotsLoaded;
    [ObservableProperty] private DateTime _calendarDisplayDate = DateTime.Today;

    public bool IsGuest => !_session.IsAuthenticated;
    public bool IsServiceStep => Step == BookingStep.Service;
    public bool IsMasterStep => Step == BookingStep.Master;
    public bool IsDateStep => Step == BookingStep.Date;
    public bool IsTimeStep => Step == BookingStep.Time;
    public bool IsConfirmStep => Step == BookingStep.Confirm;
    public bool IsDone => Step == BookingStep.Done;
    public bool ShowNavigation => Step is not (BookingStep.Done or BookingStep.Confirm);
    public bool CanGoBack => Step is > BookingStep.Service and < BookingStep.Done;
    public bool HasFilterMaster => FilterMaster is not null;
    public bool HasNoSlots => SlotsLoaded && Slots.Count == 0;
    public bool HasWorkDays => WorkDays.Count > 0;

    public string StepTitle => Step switch
    {
        BookingStep.Service => "Выберите услугу",
        BookingStep.Master => "Выберите мастера",
        BookingStep.Date => "Выберите дату визита",
        BookingStep.Time => "Выберите удобное время",
        BookingStep.Confirm => "Проверьте запись",
        _ => "Вы записаны!"
    };

    public string SummaryEnd => SelectedSlot is { } s && SelectedService is { } svc
        ? s.AddMinutes(svc.DurationMinutes).ToString("HH:mm") : string.Empty;

    partial void OnStepChanged(BookingStep value)
    {
        UpdateSteps();
        OnPropertyChanged(nameof(IsServiceStep));
        OnPropertyChanged(nameof(IsMasterStep));
        OnPropertyChanged(nameof(IsDateStep));
        OnPropertyChanged(nameof(IsTimeStep));
        OnPropertyChanged(nameof(IsConfirmStep));
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(ShowNavigation));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(StepTitle));
        OnPropertyChanged(nameof(IsGuest));
        NextCommand.NotifyCanExecuteChanged();
    }

    private bool _suppressFilter;

    partial void OnSelectedCategoryChanged(CategoryFilter? value)
    {
        if (!_suppressFilter) ApplyServiceFilter();
    }
    partial void OnFilterMasterChanged(MasterDto? value)
    {
        OnPropertyChanged(nameof(HasFilterMaster));
        ApplyServiceFilter();
    }

    partial void OnSelectedServiceChanged(ServiceDto? value)
    {
        NextCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SummaryEnd));
    }

    partial void OnSelectedMasterChanged(MasterDto? value) => NextCommand.NotifyCanExecuteChanged();

    partial void OnSelectedDateChanged(DateTime? value)
    {
        if (value is { } d) CalendarDisplayDate = d;
        SelectedSlot = null;
        SlotsLoaded = false;
        Slots.Clear();
        OnPropertyChanged(nameof(HasNoSlots));
        NextCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedSlotChanged(DateTime? value)
    {
        NextCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SummaryEnd));
    }

    partial void OnSlotsLoadedChanged(bool value) => OnPropertyChanged(nameof(HasNoSlots));

    private void UpdateSteps()
    {
        foreach (var s in Steps)
        {
            s.IsCurrent = s.Number == (int)Step;
            s.IsDone = s.Number < (int)Step;
        }
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        var draft = parameter as BookingDraft ?? new BookingDraft();

        var ok = await RunAsync(async () =>
        {
            var categories = await _catalog.GetCategoriesAsync();
            _allServices = await _catalog.GetServicesAsync();
            _allMasters = await _catalog.GetMastersAsync();

            Categories.Clear();
            Categories.Add(new CategoryFilter(null, "Все"));
            foreach (var c in categories.Where(c => _allServices.Any(s => s.CategoryId == c.CategoryId)))
                Categories.Add(new CategoryFilter(c.CategoryId, c.Name));
            _suppressFilter = true;
            SelectedCategory = Categories[0];
            _suppressFilter = false;
        });
        if (!ok) return;

        // мастер выбран заранее (со страницы «Мастера») и услуга не выбрана — показываем его услуги
        if (draft.MasterId is { } preMaster && draft.ServiceId is null)
            FilterMaster = _allMasters.FirstOrDefault(m => m.MasterId == preMaster);
        ApplyServiceFilter();

        if (draft.ServiceId is not { } serviceId) return;
        SelectedService = _allServices.FirstOrDefault(s => s.ServiceId == serviceId);
        if (SelectedService is null) return;

        await LoadMastersAsync();
        Step = BookingStep.Master;

        var masterId = draft.MasterId ?? (Masters.Count == 1 ? Masters[0].MasterId : null);
        SelectedMaster = Masters.FirstOrDefault(m => m.MasterId == masterId);
        if (SelectedMaster is null) return;

        await LoadWorkDaysAsync();
        Step = BookingStep.Date;
        if (draft.Date is not { } date || date < DateOnly.FromDateTime(DateTime.Today)) return;
        SelectedDate = date.ToDateTime(TimeOnly.MinValue);

        await LoadSlotsAsync();
        Step = BookingStep.Time;
        if (draft.Slot is not { } slot) return;
        if (Slots.Contains(slot))
        {
            SelectedSlot = slot;
            Step = BookingStep.Confirm;
        }
        else
        {
            Dialogs.Toast("Выбранное время уже занято — выберите другое.", ToastKind.Info);
        }
    }

    private void ApplyServiceFilter()
    {
        var current = SelectedService;
        Services.Clear();
        foreach (var s in _allServices
                     .Where(s => SelectedCategory?.CategoryId is null || s.CategoryId == SelectedCategory.CategoryId)
                     .Where(s => FilterMaster is null || FilterMaster.ServiceIds.Contains(s.ServiceId))
                     .OrderBy(s => s.CategoryName).ThenBy(s => s.Name))
            Services.Add(s);
        SelectedService = current is not null ? Services.FirstOrDefault(s => s.ServiceId == current.ServiceId) : null;
    }

    [RelayCommand]
    private void ClearMasterFilter() => FilterMaster = null;

    private Task LoadMastersAsync() => RunAsync(async () =>
    {
        var previous = SelectedMaster?.MasterId ?? FilterMaster?.MasterId;
        var masters = await _schedule.GetMastersForServiceAsync(SelectedService!.ServiceId);
        Masters.Clear();
        foreach (var m in masters) Masters.Add(m);
        SelectedMaster = Masters.FirstOrDefault(m => m.MasterId == previous);
    });

    private Task LoadWorkDaysAsync() => RunAsync(async () =>
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var shifts = await _schedule.GetShiftsAsync(today, today.AddDays(30), SelectedMaster!.MasterId);
        WorkDays.Clear();
        foreach (var d in shifts.Select(s => s.WorkDate).Distinct().OrderBy(d => d).Take(10))
            WorkDays.Add(d.ToDateTime(TimeOnly.MinValue));
        OnPropertyChanged(nameof(HasWorkDays));
        if (SelectedDate is null || SelectedDate < DateTime.Today)
            SelectedDate = WorkDays.Count > 0 ? WorkDays[0] : DateTime.Today;
    });

    private Task LoadSlotsAsync() => RunAsync(async () =>
    {
        var previous = SelectedSlot;
        var slots = await _schedule.GetFreeSlotsAsync(SelectedMaster!.MasterId, SelectedService!.ServiceId,
                                                      DateOnly.FromDateTime(SelectedDate!.Value));
        Slots.Clear();
        foreach (var s in slots) Slots.Add(s);
        SelectedSlot = previous is not null && Slots.Contains(previous.Value) ? previous : null;
        SlotsLoaded = true;
        OnPropertyChanged(nameof(HasNoSlots));
    });

    [RelayCommand]
    private void PickWorkDay(DateTime? day)
    {
        if (day is not null) SelectedDate = day;
    }

    private bool CanNext() => Step switch
    {
        BookingStep.Service => SelectedService is not null,
        BookingStep.Master => SelectedMaster is not null,
        BookingStep.Date => SelectedDate is not null && SelectedDate.Value.Date >= DateTime.Today,
        BookingStep.Time => SelectedSlot is not null,
        _ => false
    };

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task Next()
    {
        switch (Step)
        {
            case BookingStep.Service:
                await LoadMastersAsync();
                Step = BookingStep.Master;
                break;
            case BookingStep.Master:
                await LoadWorkDaysAsync();
                Step = BookingStep.Date;
                break;
            case BookingStep.Date:
                await LoadSlotsAsync();
                Step = BookingStep.Time;
                break;
            case BookingStep.Time:
                Step = BookingStep.Confirm;
                break;
        }
    }

    [RelayCommand]
    private void Back()
    {
        if (Step is > BookingStep.Service and < BookingStep.Done)
            Step = Step - 1;
    }

    [RelayCommand]
    private void GoToStep(StepItem? item)
    {
        if (item is null || Step == BookingStep.Done) return;
        if (item.Number < (int)Step) Step = (BookingStep)item.Number;
    }

    [RelayCommand]
    private async Task Confirm()
    {
        if (SelectedService is null || SelectedMaster is null || SelectedSlot is null) return;
        var draft = new BookingDraft(SelectedService.ServiceId, SelectedMaster.MasterId,
                                     DateOnly.FromDateTime(SelectedSlot.Value), SelectedSlot.Value);

        var user = _session.CurrentUser;
        if (user is null)
        {
            // гость: на вход, после входа вернёмся к подтверждению
            _navigation.SetReturnTarget(typeof(BookingViewModel), draft);
            Dialogs.Toast("Войдите или зарегистрируйтесь, чтобы подтвердить запись.", ToastKind.Info);
            _navigation.NavigateTo<LoginViewModel>();
            return;
        }
        if (user.Role != RoleNames.Client)
        {
            Dialogs.Toast("Онлайн-запись доступна клиентам салона.", ToastKind.Error);
            return;
        }

        Result<AppointmentDto>? result = null;
        if (!await RunAsync(async () => result = await _booking.CreateAsync(user.UserId, SelectedMaster.MasterId,
                                                                            SelectedService.ServiceId, SelectedSlot.Value)))
            return;

        if (result is null || !result.Ok)
        {
            Report(result ?? Result<AppointmentDto>.Fail("Не удалось создать запись."));
            // слот мог уйти — обновим список
            await LoadSlotsAsync();
            Step = BookingStep.Time;
            return;
        }

        Created = result.Value;
        Step = BookingStep.Done;
    }

    [RelayCommand]
    private void GoRegister()
    {
        if (SelectedService is null || SelectedMaster is null || SelectedSlot is null) return;
        _navigation.SetReturnTarget(typeof(BookingViewModel), new BookingDraft(SelectedService.ServiceId,
            SelectedMaster.MasterId, DateOnly.FromDateTime(SelectedSlot.Value), SelectedSlot.Value));
        _navigation.NavigateTo<RegisterViewModel>();
    }

    [RelayCommand]
    private void OpenMyAppointments() => _navigation.NavigateTo<MyAppointmentsViewModel>();

    [RelayCommand]
    private void GoHome() => _navigation.NavigateHome();

    [RelayCommand]
    private void BookAnother()
    {
        Created = null;
        SelectedSlot = null;
        Step = BookingStep.Service;
    }
}
