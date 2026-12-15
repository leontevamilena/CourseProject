using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;

namespace Lakmus.App.ViewModels.Public;

public sealed partial class HomeViewModel : ViewModelBase
{
    private readonly ICatalogService _catalog;
    private readonly INavigationService _navigation;

    public HomeViewModel(ICatalogService catalog, INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
        _navigation = navigation;
    }

    public override string Title => "Главная";

    public ObservableCollection<ServiceDto> Services { get; } = new();
    public ObservableCollection<MasterDto> Masters { get; } = new();

    public string Address => SalonInfo.Address;
    public string Phone => SalonInfo.Phone;
    public string Hours => SalonInfo.Hours;

    public override Task OnNavigatedToAsync(object? parameter) => RunAsync(async () =>
    {
        var services = await _catalog.GetServicesAsync();
        var masters = await _catalog.GetMastersAsync();

        Services.Clear();
        // по одной услуге из разных категорий, затем остальные
        foreach (var s in services.GroupBy(s => s.CategoryId).Select(g => g.First())
                                  .Concat(services).Distinct().Take(3))
            Services.Add(s);

        Masters.Clear();
        foreach (var m in masters.Take(3)) Masters.Add(m);
    });

    [RelayCommand]
    private void BookService(ServiceDto? service)
        => _navigation.NavigateTo<BookingViewModel>(new BookingDraft(ServiceId: service?.ServiceId));

    [RelayCommand]
    private void BookMaster(MasterDto? master)
        => _navigation.NavigateTo<BookingViewModel>(new BookingDraft(MasterId: master?.MasterId));

    [RelayCommand]
    private void OpenServices() => _navigation.NavigateTo<ServicesViewModel>();

    [RelayCommand]
    private void OpenMasters() => _navigation.NavigateTo<MastersViewModel>();
}

/// <summary>Контактные данные салона.</summary>
public static class SalonInfo
{
    public const string Address = "Москва, ул. Покровка, 18";
    public const string Phone = "+7 (495) 123-45-67";
    public const string Hours = "Ежедневно, 10:00–21:00";
    public const string Email = "hello@lakmus-salon.ru";
}
