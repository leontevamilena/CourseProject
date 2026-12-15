using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Admin;

public sealed record MasterShiftInfo(string Name, string Specialization, string ShiftText, string StateText, bool IsBusyNow);

public sealed record PopularItem(string Name, int Count, double Percent, Brush Brush, Geometry Arc)
{
    public string PercentText => $"{Percent:0}%";
}

/// <summary>Карточка клиента (обзор и раздел «Клиенты»).</summary>
public sealed class ClientCardViewModel
{
    public ClientCardViewModel(string name, string phone, AppointmentItem? current, IReadOnlyList<AppointmentItem> history)
    {
        Name = name;
        Phone = phone;
        Current = current;
        History = history;
    }

    public string Name { get; }
    public string Phone { get; }
    public AppointmentItem? Current { get; }
    public bool HasCurrent => Current is not null;
    public IReadOnlyList<AppointmentItem> History { get; }
    public bool HasHistory => History.Count > 0;
}

/// <summary>Обзор администратора (макет 2).</summary>
public sealed partial class AdminDashboardViewModel : ViewModelBase
{
    private readonly IBookingService _booking;
    private readonly IScheduleService _schedule;
    private readonly ICatalogService _catalog;
    private readonly IUserAdminService _users;
    private readonly ISession _session;
    private readonly INavigationService _navigation;

    public AdminDashboardViewModel(IBookingService booking, IScheduleService schedule, ICatalogService catalog,
                                   IUserAdminService users, ISession session, INavigationService navigation,
                                   IDialogService dialogs) : base(dialogs)
    {
        _booking = booking;
        _schedule = schedule;
        _catalog = catalog;
        _users = users;
        _session = session;
        _navigation = navigation;
        Board.SelectionChanged = a => _ = ShowClientAsync(a);
    }

    public override string Title => "Обзор";

    public string Greeting => $"Добрый день, {InputValidation.FirstName(_session.CurrentUser?.FullName)}!";
    public string TodayText => Formatters.Capitalize(DateTime.Today.ToString("d MMMM yyyy, dddd"));

    public ScheduleBoardViewModel Board { get; } = new();
    public ObservableCollection<MasterShiftInfo> MastersOnShift { get; } = new();
    public ObservableCollection<PopularItem> Popular { get; } = new();

    [ObservableProperty] private int _todayCount;
    [ObservableProperty] private string _todayHint = string.Empty;
    [ObservableProperty] private decimal _todayRevenue;
    [ObservableProperty] private string _revenueHint = string.Empty;
    [ObservableProperty] private int _activeClients;
    [ObservableProperty] private string _clientsHint = string.Empty;
    [ObservableProperty] private int _loadPercent;
    [ObservableProperty] private string _loadHint = string.Empty;
    [ObservableProperty] private string _boardSubtitle = string.Empty;
    [ObservableProperty] private int _monthTotal;
    [ObservableProperty] private string _monthTitle = string.Empty;
    [ObservableProperty] private ClientCardViewModel? _clientCard;

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var masters = await _catalog.GetMastersAsync();
        var shifts = await _schedule.GetShiftsAsync(today, today);
        var month = await _booking.GetAllAsync(monthStart, monthEnd);
        var clients = await _users.GetClientsAsync();
        var lastWeek = await _booking.GetAllAsync(today.AddDays(-7), today.AddDays(-7));

        var todayApps = month.Where(a => DateOnly.FromDateTime(a.StartTime) == today).ToList();
        var active = todayApps.Where(a => a.Status != StatusNames.Cancelled).ToList();

        // KPI
        TodayCount = active.Count;
        var lastWeekCount = lastWeek.Count(a => a.Status != StatusNames.Cancelled);
        TodayHint = lastWeekCount == 0 ? $"отменено сегодня: {todayApps.Count - active.Count}"
                                       : $"{(TodayCount - lastWeekCount):+0;-0;0} к прошлой неделе";
        TodayRevenue = active.Where(a => a.Status is StatusNames.Completed or StatusNames.Confirmed).Sum(a => a.Price);
        var done = active.Where(a => a.Status == StatusNames.Completed).Sum(a => a.Price);
        RevenueHint = $"оказано на {done:N0} ₽";
        ActiveClients = clients.Count(c => c.IsActive);
        var monthClients = month.Where(a => a.Status != StatusNames.Cancelled).Select(a => a.ClientId).Distinct().Count();
        ClientsHint = $"{monthClients} записались в этом месяце";

        var shiftMinutes = shifts.Sum(s => (s.EndTime - s.StartTime).TotalMinutes);
        var bookedMinutes = active.Sum(a => a.DurationMinutes);
        LoadPercent = shiftMinutes <= 0 ? 0 : (int)Math.Round(Math.Min(100, bookedMinutes * 100 / shiftMinutes));
        LoadHint = shifts.Count == 0 ? "сегодня нет смен" : $"мастеров на смене: {shifts.Count}";

        // Сетка: мастера на смене + мастера с записями
        var columnIds = shifts.Select(s => s.MasterId).Concat(active.Select(a => a.MasterId)).Distinct().ToHashSet();
        var columns = masters.Where(m => columnIds.Contains(m.MasterId))
                             .Select(m => new ScheduleBoardViewModel.MasterInfo(m.MasterId, m.FullName, m.Specialization));
        Board.Build(today, columns, shifts, todayApps);
        BoardSubtitle = $"{Formatters.Capitalize(DateTime.Today.ToString("d MMMM"))} · {active.Count} {Plural(active.Count, "запись", "записи", "записей")} · {columnIds.Count} {Plural(columnIds.Count, "мастер", "мастера", "мастеров")}";

        // Мастера по сменам
        MastersOnShift.Clear();
        var now = DateTime.Now;
        foreach (var s in shifts.OrderBy(s => s.StartTime))
        {
            var spec = masters.FirstOrDefault(m => m.MasterId == s.MasterId)?.Specialization ?? string.Empty;
            var own = active.Where(a => a.MasterId == s.MasterId).OrderBy(a => a.StartTime).ToList();
            var current = own.FirstOrDefault(a => a.StartTime <= now && a.EndTime > now);
            var next = own.FirstOrDefault(a => a.StartTime > now);
            var shiftEnd = today.ToDateTime(s.EndTime);
            string state;
            if (current is not null) state = $"Занята до {current.EndTime:HH:mm}";
            else if (now >= shiftEnd) state = "Смена окончена";
            else if (next is not null) state = $"Свободна до {next.StartTime:HH:mm}";
            else state = "Свободна до конца смены";
            MastersOnShift.Add(new MasterShiftInfo(s.MasterName, spec, $"{s.StartTime:HH\\:mm}–{s.EndTime:HH\\:mm}", state, current is not null));
        }

        // Популярные услуги за месяц (по категориям)
        var monthActive = month.Where(a => a.Status != StatusNames.Cancelled).ToList();
        MonthTotal = monthActive.Count;
        MonthTitle = $"за {DateTime.Today:MMMM yyyy}";
        var services = await _catalog.GetServicesAsync(activeOnly: false);
        var byCategory = monthActive
            .GroupBy(a => services.FirstOrDefault(s => s.ServiceId == a.ServiceId)?.CategoryName ?? a.ServiceName)
            .Select(g => (Name: g.Key, Count: g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();
        if (byCategory.Count > 5)
        {
            var rest = byCategory.Skip(4).Sum(x => x.Count);
            byCategory = byCategory.Take(4).Append(("Другое", rest)).ToList();
        }
        Popular.Clear();
        double angle = 0;
        var i = 0;
        foreach (var (name, count) in byCategory)
        {
            var share = MonthTotal == 0 ? 0 : count * 100.0 / MonthTotal;
            var sweep = share * 3.6;
            var brush = Application.Current?.TryFindResource($"Chart{i % 6}Brush") as Brush ?? Brushes.Pink;
            Popular.Add(new PopularItem(name, count, share, brush, BuildArc(angle, sweep)));
            angle += sweep;
            i++;
        }
    });

    private static string Plural(int n, string one, string few, string many)
    {
        var n10 = n % 10;
        var n100 = n % 100;
        if (n10 == 1 && n100 != 11) return one;
        if (n10 is >= 2 and <= 4 && n100 is < 12 or > 14) return few;
        return many;
    }

    /// <summary>Дуга кольцевой диаграммы (центр 90;90, радиус 72), углы в градусах от 12 часов по часовой.</summary>
    private static Geometry BuildArc(double startDeg, double sweepDeg)
    {
        const double cx = 90, cy = 90, r = 72;
        var gap = sweepDeg >= 359.9 ? 0 : Math.Min(2, sweepDeg / 3);
        var a0 = (startDeg + gap / 2 - 90) * Math.PI / 180;
        var a1 = (startDeg + Math.Min(sweepDeg, 359.99) - gap / 2 - 90) * Math.PI / 180;
        var p0 = new Point(cx + r * Math.Cos(a0), cy + r * Math.Sin(a0));
        var p1 = new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1));
        var figure = new PathFigure { StartPoint = p0, IsClosed = false, IsFilled = false };
        figure.Segments.Add(new ArcSegment(p1, new Size(r, r), 0, sweepDeg - gap > 180, SweepDirection.Clockwise, true));
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }

    private async Task ShowClientAsync(AppointmentDto appointment)
    {
        await RunAsync(async () =>
        {
            var history = await _users.GetClientHistoryAsync(appointment.ClientId);
            var items = history.Where(a => a.AppointmentId != appointment.AppointmentId)
                               .OrderByDescending(a => a.StartTime).Take(4)
                               .Select(a => new AppointmentItem(a)).ToList();
            ClientCard = new ClientCardViewModel(appointment.ClientName, appointment.ClientPhone,
                                                 new AppointmentItem(appointment), items);
        });
    }

    [RelayCommand] private void CloseClientCard() => ClientCard = null;

    [RelayCommand]
    private async Task NewAppointment()
    {
        var dialog = new AdminBookingDialogViewModel(Dialogs, _catalog, _schedule, _booking, _users);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand] private void ManageShifts() => _navigation.NavigateTo<ShiftsViewModel>();
    [RelayCommand] private void OpenCalendar() => _navigation.NavigateTo<AdminCalendarViewModel>();
    [RelayCommand] private void OpenClients() => _navigation.NavigateTo<ClientsViewModel>();
    [RelayCommand] private Task Refresh() => LoadAsync();
}
