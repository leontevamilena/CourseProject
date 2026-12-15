using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Admin;

/// <summary>Диалог ввода одной строки (имя категории, новый пароль).</summary>
public sealed partial class PromptDialogViewModel : DialogViewModel
{
    private readonly Func<string, string?> _validate;

    public PromptDialogViewModel(IDialogService dialogs, string title, string message, string label, string confirmText,
                                 bool isPassword, Func<string, string?> validate, string initial = "") : base(dialogs)
    {
        DialogTitle = title;
        Message = message;
        Label = label;
        ConfirmText = confirmText;
        IsPassword = isPassword;
        _validate = validate;
        _value = initial;
    }

    public string DialogTitle { get; }
    public string Message { get; }
    public string Label { get; }
    public string ConfirmText { get; }
    public bool IsPassword { get; }
    public bool IsText => !IsPassword;

    [ObservableProperty] private string _value;
    [ObservableProperty] private string? _error;

    partial void OnValueChanged(string value) => Error = null;

    [RelayCommand]
    private void Confirm()
    {
        Error = _validate(Value ?? string.Empty);
        if (Error is null) Close(true);
    }
}

/// <summary>Создание записи администратором за клиента.</summary>
public sealed partial class AdminBookingDialogViewModel : DialogViewModel
{
    private readonly ICatalogService _catalog;
    private readonly IScheduleService _schedule;
    private readonly IBookingService _booking;
    private readonly IUserAdminService _users;
    private readonly int? _preselectedClientId;

    public AdminBookingDialogViewModel(IDialogService dialogs, ICatalogService catalog, IScheduleService schedule,
                                       IBookingService booking, IUserAdminService users,
                                       int? clientId = null, DateTime? date = null, int? masterId = null) : base(dialogs)
    {
        _catalog = catalog;
        _schedule = schedule;
        _booking = booking;
        _users = users;
        _preselectedClientId = clientId;
        _preselectedMasterId = masterId;
        _selectedDate = date is { } d && d.Date >= DateTime.Today ? d.Date : DateTime.Today;
        _ = LoadAsync();
    }

    private int? _preselectedMasterId;

    public override double DialogWidth => 760;

    public ObservableCollection<ClientSummaryDto> Clients { get; } = new();
    public ObservableCollection<ServiceDto> Services { get; } = new();
    public ObservableCollection<MasterDto> Masters { get; } = new();
    public ObservableCollection<DateTime> Slots { get; } = new();

    [ObservableProperty] private ClientSummaryDto? _selectedClient;
    [ObservableProperty] private ServiceDto? _selectedService;
    [ObservableProperty] private MasterDto? _selectedMaster;
    [ObservableProperty] private DateTime? _selectedDate;
    [ObservableProperty] private DateTime? _selectedSlot;
    [ObservableProperty] private bool _slotsLoaded;
    [ObservableProperty] private string? _error;

    public bool HasNoSlots => SlotsLoaded && Slots.Count == 0;

    private async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            var clients = await _users.GetClientsAsync();
            Clients.Clear();
            foreach (var c in clients.Where(c => c.IsActive).OrderBy(c => c.FullName)) Clients.Add(c);
            SelectedClient = Clients.FirstOrDefault(c => c.UserId == _preselectedClientId);

            var services = await _catalog.GetServicesAsync();
            Services.Clear();
            foreach (var s in services.OrderBy(s => s.CategoryName).ThenBy(s => s.Name)) Services.Add(s);
        });
    }

    partial void OnSelectedServiceChanged(ServiceDto? value)
    {
        Error = null;
        _ = LoadMastersAsync();
    }

    partial void OnSelectedMasterChanged(MasterDto? value) => _ = LoadSlotsAsync();
    partial void OnSelectedDateChanged(DateTime? value) => _ = LoadSlotsAsync();
    partial void OnSelectedClientChanged(ClientSummaryDto? value) => Error = null;
    partial void OnSelectedSlotChanged(DateTime? value) => Error = null;

    private async Task LoadMastersAsync()
    {
        var previous = SelectedMaster?.MasterId ?? _preselectedMasterId;
        Masters.Clear();
        SelectedMaster = null;
        if (SelectedService is null) return;
        await RunAsync(async () =>
        {
            var masters = await _schedule.GetMastersForServiceAsync(SelectedService.ServiceId);
            foreach (var m in masters) Masters.Add(m);
            SelectedMaster = Masters.FirstOrDefault(m => m.MasterId == previous) ?? (Masters.Count == 1 ? Masters[0] : null);
        });
    }

    private async Task LoadSlotsAsync()
    {
        SelectedSlot = null;
        Slots.Clear();
        SlotsLoaded = false;
        OnPropertyChanged(nameof(HasNoSlots));
        if (SelectedMaster is null || SelectedService is null || SelectedDate is null) return;
        var master = SelectedMaster;
        var date = SelectedDate.Value;
        await RunAsync(async () =>
        {
            var slots = await _schedule.GetFreeSlotsAsync(master.MasterId, SelectedService.ServiceId, DateOnly.FromDateTime(date));
            if (SelectedMaster != master || SelectedDate != date) return;
            foreach (var s in slots) Slots.Add(s);
            SlotsLoaded = true;
        });
        OnPropertyChanged(nameof(HasNoSlots));
    }

    [RelayCommand]
    private async Task Create()
    {
        Error = SelectedClient is null ? "Выберите клиента."
              : SelectedService is null ? "Выберите услугу."
              : SelectedMaster is null ? "Выберите мастера."
              : SelectedSlot is null ? "Выберите время."
              : null;
        if (Error is not null) return;

        Result<AppointmentDto>? result = null;
        if (!await RunAsync(async () => result = await _booking.CreateAsync(SelectedClient!.UserId, SelectedMaster!.MasterId,
                                                                            SelectedService!.ServiceId, SelectedSlot!.Value)))
            return;
        if (result is null || !result.Ok)
        {
            Error = result?.Error ?? "Не удалось создать запись.";
            await LoadSlotsAsync();
            return;
        }
        Dialogs.Toast("Запись создана.", ToastKind.Success);
        Close(true);
    }
}

public sealed partial class SelectableService : ObservableObject
{
    public SelectableService(ServiceDto service, bool isSelected)
    {
        Service = service;
        _isSelected = isSelected;
    }

    public ServiceDto Service { get; }
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Добавление мастера (учётка + услуги), редактирование данных мастера (ФИО, телефон, специализация + услуги)
/// или изменение только набора услуг мастера.
/// </summary>
public sealed partial class MasterEditDialogViewModel : DialogViewModel
{
    private readonly IUserAdminService _users;
    private readonly MasterDto? _master;
    private readonly bool _editDetails;

    public MasterEditDialogViewModel(IDialogService dialogs, IUserAdminService users, IReadOnlyList<ServiceDto> services,
                                     MasterDto? master = null, bool editDetails = false) : base(dialogs)
    {
        _users = users;
        _master = master;
        _editDetails = master is not null && editDetails;
        foreach (var s in services.OrderBy(s => s.CategoryName).ThenBy(s => s.Name))
            Services.Add(new SelectableService(s, master?.ServiceIds.Contains(s.ServiceId) == true));
        if (_editDetails)
        {
            _fullName = master!.FullName;
            _phone = string.IsNullOrWhiteSpace(master.Phone) ? "+7" : master.Phone;
            _specialization = master.Specialization;
        }
    }

    public override double DialogWidth => 640;

    public bool IsNew => _master is null;
    /// <summary>Показывать поля ФИО/телефон/специализация (создание или редактирование данных).</summary>
    public bool ShowDetails => IsNew || _editDetails;
    /// <summary>Данные сотрудника уже сохранены в БД (даже если затем не удалось сохранить услуги).</summary>
    public bool HasChanges { get; private set; }
    public string DialogTitle => IsNew ? "Новый сотрудник"
        : _editDetails ? "Редактировать сотрудника" : $"Услуги мастера: {_master!.FullName}";
    public string Subtitle => IsNew
        ? "Создаётся учётная запись с ролью «Мастер». Телефон и пароль — для входа в приложение."
        : _editDetails
            ? "Телефон — логин для входа в приложение. Пароль меняется отдельно: «Сбросить пароль» на карточке."
            : "Отметьте услуги, которые оказывает мастер. По ним клиенты смогут к нему записаться.";

    public ObservableCollection<SelectableService> Services { get; } = new();

    [ObservableProperty] private string _fullName = string.Empty;
    [ObservableProperty] private string _phone = "+7";
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _specialization = string.Empty;

    [ObservableProperty] private string? _fullNameError;
    [ObservableProperty] private string? _phoneError;
    [ObservableProperty] private string? _passwordError;
    [ObservableProperty] private string? _specializationError;
    [ObservableProperty] private string? _error;

    [RelayCommand]
    private async Task Save()
    {
        Error = null;
        var ids = Services.Where(s => s.IsSelected).Select(s => s.Service.ServiceId).ToList();

        if (ShowDetails)
        {
            FullNameError = InputValidation.ValidateFullName(FullName);
            PhoneError = InputValidation.ValidatePhone(Phone);
            PasswordError = IsNew ? InputValidation.ValidatePassword(Password) : null;
            SpecializationError = string.IsNullOrWhiteSpace(Specialization) ? "Укажите специализацию."
                                : Specialization.Trim().Length > 100 ? "Слишком длинная специализация." : null;
            if (FullNameError is not null || PhoneError is not null || PasswordError is not null || SpecializationError is not null)
                return;
        }
        if (ids.Count == 0)
        {
            Error = "Отметьте хотя бы одну услугу.";
            return;
        }

        var phone = InputValidation.NormalizePhone(Phone);
        Result? result = null;
        var ok = await RunAsync(async () =>
        {
            if (IsNew)
            {
                result = await _users.SaveMasterAsync(FullName.Trim(), phone, Password, Specialization.Trim(), ids);
                return;
            }
            if (_editDetails && DetailsChanged(phone))
            {
                result = await _users.UpdateMasterAsync(_master!.MasterId, FullName.Trim(), phone, Specialization.Trim());
                if (!result.Ok) return;
                HasChanges = true;
            }
            result = await _users.SetMasterServicesAsync(_master!.MasterId, ids);
        });
        if (!ok) return;
        if (result is null || !result.Ok)
        {
            Error = result?.Error ?? "Не удалось сохранить.";
            return;
        }
        HasChanges = true;
        Dialogs.Toast(IsNew ? "Сотрудник добавлен." : _editDetails ? "Данные сотрудника сохранены." : "Услуги мастера обновлены.",
                      ToastKind.Success);
        Close(true);
    }

    private bool DetailsChanged(string normalizedPhone) =>
        _master is not null
        && (FullName.Trim() != _master.FullName || normalizedPhone != _master.Phone || Specialization.Trim() != _master.Specialization);

    partial void OnFullNameChanged(string value) => FullNameError = null;
    partial void OnPhoneChanged(string value) => PhoneError = null;
    partial void OnPasswordChanged(string value) => PasswordError = null;
    partial void OnSpecializationChanged(string value) => SpecializationError = null;
}

/// <summary>Создание/изменение/удаление смены мастера.</summary>
public sealed partial class ShiftEditDialogViewModel : DialogViewModel
{
    private readonly IScheduleService _schedule;

    public ShiftEditDialogViewModel(IDialogService dialogs, IScheduleService schedule, int masterId, string masterName,
                                    DateOnly date, ShiftDto? shift, int cancelledCount = 0) : base(dialogs)
    {
        _schedule = schedule;
        CancelledCount = cancelledCount;
        MasterId = masterId;
        MasterName = masterName;
        Date = date;
        Shift = shift;
        for (var t = new TimeOnly(7, 0); ; t = t.AddMinutes(30))
        {
            TimeOptions.Add(t);
            if (t == new TimeOnly(23, 0)) break;
        }
        _startTime = shift?.StartTime ?? new TimeOnly(10, 0);
        _endTime = shift?.EndTime ?? new TimeOnly(19, 0);
        if (!TimeOptions.Contains(_startTime)) TimeOptions.Insert(0, _startTime);
        if (!TimeOptions.Contains(_endTime)) TimeOptions.Add(_endTime);
    }

    public override double DialogWidth => 460;

    public int MasterId { get; }
    public string MasterName { get; }
    public DateOnly Date { get; }
    public ShiftDto? Shift { get; }
    /// <summary>Отменённые записи мастера в этот день — удаляются вместе со сменой.</summary>
    public int CancelledCount { get; }
    public bool IsExisting => Shift is not null;
    public string DialogTitle => IsExisting ? "Изменить смену" : "Новая смена";
    public string DateText => Formatters.Capitalize(Date.ToString("dddd, d MMMM yyyy", CultureInfo.CurrentCulture));
    public ObservableCollection<TimeOnly> TimeOptions { get; } = new();

    [ObservableProperty] private TimeOnly _startTime;
    [ObservableProperty] private TimeOnly _endTime;
    [ObservableProperty] private string? _error;

    public string DurationText => EndTime > StartTime ? Formatters.DurationText((int)(EndTime - StartTime).TotalMinutes) : "—";

    partial void OnStartTimeChanged(TimeOnly value)
    {
        Error = null;
        OnPropertyChanged(nameof(DurationText));
    }

    partial void OnEndTimeChanged(TimeOnly value)
    {
        Error = null;
        OnPropertyChanged(nameof(DurationText));
    }

    [RelayCommand]
    private async Task Save()
    {
        if (StartTime >= EndTime)
        {
            Error = "Начало смены должно быть раньше окончания.";
            return;
        }
        Result? result = null;
        var dto = new ShiftDto(Shift?.WorkShiftId ?? 0, MasterId, MasterName, Date, StartTime, EndTime);
        if (!await RunAsync(async () => result = await _schedule.SaveShiftAsync(dto))) return;
        if (result is null || !result.Ok)
        {
            Error = result?.Error ?? "Не удалось сохранить смену.";
            return;
        }
        Dialogs.Toast("Смена сохранена.", ToastKind.Success);
        Close(true);
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (Shift is null) return;
        var message = $"{MasterName}, {DateText}.";
        if (CancelledCount > 0)
            message += $"\nВместе со сменой будут удалены отменённые записи ({CancelledCount}).";
        if (!await Dialogs.ConfirmAsync("Удалить смену?", message, "Удалить", danger: true)) return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _schedule.DeleteShiftAsync(Shift.WorkShiftId))) return;
        if (result is null || !result.Ok)
        {
            Dialogs.Toast(result?.Error ?? "Не удалось удалить смену.", ToastKind.Error);
            return;
        }
        Dialogs.Toast(CancelledCount > 0 ? $"Смена удалена вместе с отменёнными записями ({CancelledCount})." : "Смена удалена.",
                      ToastKind.Success);
        Close(true);
    }
}

/// <summary>Добавление/редактирование услуги.</summary>
public sealed partial class ServiceEditDialogViewModel : DialogViewModel
{
    private readonly ICatalogService _catalog;
    private readonly ServiceDto? _service;

    public ServiceEditDialogViewModel(IDialogService dialogs, ICatalogService catalog, IReadOnlyList<CategoryDto> categories,
                                      ServiceDto? service, int? categoryId = null) : base(dialogs)
    {
        _catalog = catalog;
        _service = service;
        foreach (var c in categories.OrderBy(c => c.Name)) Categories.Add(c);
        _name = service?.Name ?? string.Empty;
        _priceText = service is null ? string.Empty : service.Price.ToString("0.##", CultureInfo.CurrentCulture);
        _durationText = service?.DurationMinutes.ToString(CultureInfo.CurrentCulture) ?? "60";
        _isActive = service?.IsActive ?? true;
        var catId = service?.CategoryId ?? categoryId;
        _selectedCategory = Categories.FirstOrDefault(c => c.CategoryId == catId) ?? Categories.FirstOrDefault();
    }

    public override double DialogWidth => 520;

    public bool IsNew => _service is null;
    public string DialogTitle => IsNew ? "Новая услуга" : "Редактировать услугу";
    public ObservableCollection<CategoryDto> Categories { get; } = new();

    [ObservableProperty] private string _name;
    [ObservableProperty] private CategoryDto? _selectedCategory;
    [ObservableProperty] private string _priceText;
    [ObservableProperty] private string _durationText;
    [ObservableProperty] private bool _isActive;

    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _categoryError;
    [ObservableProperty] private string? _priceError;
    [ObservableProperty] private string? _durationError;
    [ObservableProperty] private string? _error;

    [RelayCommand]
    private async Task Save()
    {
        Error = null;
        NameError = string.IsNullOrWhiteSpace(Name) ? "Введите название." : Name.Trim().Length > 150 ? "Слишком длинное название." : null;
        CategoryError = SelectedCategory is null ? "Выберите категорию." : null;

        var priceRaw = (PriceText ?? string.Empty).Replace(" ", "").Replace(" ", "").Replace("₽", "").Replace('.', ',');
        var priceOk = decimal.TryParse(priceRaw, NumberStyles.Number, CultureInfo.GetCultureInfo("ru-RU"), out var price);
        PriceError = !priceOk ? "Введите цену числом." : price < 0 ? "Цена не может быть отрицательной." : null;

        var durOk = int.TryParse((DurationText ?? string.Empty).Trim(), out var duration);
        DurationError = !durOk ? "Введите длительность в минутах." : duration <= 0 ? "Длительность должна быть больше нуля."
                      : duration > 600 ? "Слишком большая длительность." : null;

        if (NameError is not null || CategoryError is not null || PriceError is not null || DurationError is not null) return;

        var dto = new ServiceDto(_service?.ServiceId ?? 0, SelectedCategory!.CategoryId, SelectedCategory.Name, Name.Trim(),
                                 price, duration, IsActive);
        Result? result = null;
        if (!await RunAsync(async () => result = await _catalog.SaveServiceAsync(dto))) return;
        if (result is null || !result.Ok)
        {
            Error = result?.Error ?? "Не удалось сохранить услугу.";
            return;
        }
        Dialogs.Toast(IsNew ? "Услуга добавлена." : "Изменения сохранены.", ToastKind.Success);
        Close(true);
    }
}
