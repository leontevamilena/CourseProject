using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;

namespace Lakmus.App.ViewModels.Public;

public sealed record CategoryFilter(int? CategoryId, string Name);

public sealed record ServiceGroup(string Name, int Count, IReadOnlyList<ServiceDto> Services);

public sealed partial class ServicesViewModel : ViewModelBase
{
    private readonly ICatalogService _catalog;
    private readonly INavigationService _navigation;
    private IReadOnlyList<ServiceDto> _all = Array.Empty<ServiceDto>();

    public ServicesViewModel(ICatalogService catalog, INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
        _navigation = navigation;
    }

    public override string Title => "Услуги";

    public ObservableCollection<CategoryFilter> Categories { get; } = new();
    public ObservableCollection<ServiceGroup> Groups { get; } = new();

    [ObservableProperty] private CategoryFilter? _selectedCategory;
    [ObservableProperty] private bool _isEmpty;

    partial void OnSelectedCategoryChanged(CategoryFilter? value) => Apply();

    public override Task OnNavigatedToAsync(object? parameter) => RunAsync(async () =>
    {
        var categories = await _catalog.GetCategoriesAsync();
        _all = await _catalog.GetServicesAsync();

        Categories.Clear();
        Categories.Add(new CategoryFilter(null, "Все услуги"));
        foreach (var c in categories.Where(c => _all.Any(s => s.CategoryId == c.CategoryId)))
            Categories.Add(new CategoryFilter(c.CategoryId, c.Name));
        SelectedCategory = Categories[0];
        Apply();
    });

    private void Apply()
    {
        Groups.Clear();
        var filtered = _all.Where(s => SelectedCategory?.CategoryId is null || s.CategoryId == SelectedCategory.CategoryId);
        foreach (var g in filtered.GroupBy(s => s.CategoryName).OrderBy(g => g.Key))
        {
            var list = g.OrderBy(s => s.Name).ToList();
            Groups.Add(new ServiceGroup(g.Key, list.Count, list));
        }
        IsEmpty = Groups.Count == 0;
    }

    [RelayCommand]
    private void Book(ServiceDto? service)
        => _navigation.NavigateTo<BookingViewModel>(new BookingDraft(ServiceId: service?.ServiceId));
}
