using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Public;

namespace Lakmus.App.ViewModels.Admin;

public sealed class AdminServiceGroup
{
    public required CategoryDto Category { get; init; }
    public required IReadOnlyList<ServiceDto> Services { get; init; }
    public string Name => Category.Name;
    public int Count => Services.Count;
    public bool IsEmpty => Services.Count == 0;
}

/// <summary>Справочник услуг (макет 4): категории, карточки, добавить/изменить/скрыть.</summary>
public sealed partial class AdminServicesViewModel : ViewModelBase
{
    private readonly ICatalogService _catalog;
    private IReadOnlyList<CategoryDto> _categories = Array.Empty<CategoryDto>();
    private IReadOnlyList<ServiceDto> _services = Array.Empty<ServiceDto>();

    public AdminServicesViewModel(ICatalogService catalog, IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
    }

    public override string Title => "Услуги";

    public ObservableCollection<CategoryFilter> CategoryFilters { get; } = new();
    public ObservableCollection<AdminServiceGroup> Groups { get; } = new();

    [ObservableProperty] private CategoryFilter? _selectedFilter;
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private bool _showHidden = true;
    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private bool _isEmpty;

    partial void OnSelectedFilterChanged(CategoryFilter? value) => Apply();
    partial void OnSearchChanged(string value) => Apply();
    partial void OnShowHiddenChanged(bool value) => Apply();

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        _categories = await _catalog.GetCategoriesAsync();
        _services = await _catalog.GetServicesAsync(activeOnly: false);

        var selected = SelectedFilter?.CategoryId;
        CategoryFilters.Clear();
        CategoryFilters.Add(new CategoryFilter(null, "Все категории"));
        foreach (var c in _categories.OrderBy(c => c.Name)) CategoryFilters.Add(new CategoryFilter(c.CategoryId, c.Name));
        SelectedFilter = CategoryFilters.FirstOrDefault(f => f.CategoryId == selected) ?? CategoryFilters[0];

        var hidden = _services.Count(s => !s.IsActive);
        Summary = $"{_services.Count} услуг · {_categories.Count} категорий" + (hidden > 0 ? $" · скрыто: {hidden}" : string.Empty);
        Apply();
    });

    private void Apply()
    {
        Groups.Clear();
        var search = Search?.Trim() ?? string.Empty;
        foreach (var c in _categories.OrderBy(c => c.Name))
        {
            if (SelectedFilter?.CategoryId is { } id && id != c.CategoryId) continue;
            var list = _services.Where(s => s.CategoryId == c.CategoryId)
                                .Where(s => ShowHidden || s.IsActive)
                                .Where(s => search.Length == 0 || s.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                                .OrderBy(s => !s.IsActive).ThenBy(s => s.Name).ToList();
            if (list.Count == 0 && search.Length > 0) continue;
            Groups.Add(new AdminServiceGroup { Category = c, Services = list });
        }
        IsEmpty = Groups.Count == 0;
    }

    [RelayCommand]
    private async Task Add(AdminServiceGroup? group)
    {
        if (_categories.Count == 0)
        {
            Dialogs.Toast("Сначала создайте категорию.", ToastKind.Info);
            return;
        }
        var dialog = new ServiceEditDialogViewModel(Dialogs, _catalog, _categories, null,
                                                    group?.Category.CategoryId ?? SelectedFilter?.CategoryId);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task Edit(ServiceDto? service)
    {
        if (service is null) return;
        var dialog = new ServiceEditDialogViewModel(Dialogs, _catalog, _categories, service);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task ToggleActive(ServiceDto? service)
    {
        if (service is null) return;
        if (service.IsActive && !await Dialogs.ConfirmAsync("Скрыть услугу?",
                $"«{service.Name}» пропадёт из каталога и онлайн-записи. Существующие записи сохранятся.", "Скрыть"))
            return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _catalog.SetServiceActiveAsync(service.ServiceId, !service.IsActive))) return;
        if (result is not null && Report(result, service.IsActive ? "Услуга скрыта." : "Услуга снова доступна.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task Delete(ServiceDto? service)
    {
        if (service is null) return;
        if (!await Dialogs.ConfirmAsync("Удалить услугу?",
                $"Удалить услугу «{service.Name}»? Это действие нельзя отменить.", "Удалить", danger: true))
            return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _catalog.DeleteServiceAsync(service.ServiceId))) return;
        if (result is not null && Report(result, "Услуга удалена.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task DeleteCategory(AdminServiceGroup? group)
    {
        if (group is null) return;
        if (!await Dialogs.ConfirmAsync("Удалить категорию?",
                $"Удалить категорию «{group.Name}»? Это действие нельзя отменить.", "Удалить", danger: true))
            return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _catalog.DeleteCategoryAsync(group.Category.CategoryId))) return;
        if (result is not null && Report(result, "Категория удалена.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task AddCategory()
    {
        var prompt = new PromptDialogViewModel(Dialogs, "Новая категория", "Например: «Брови и ресницы».",
            "Название категории", "Создать", isPassword: false, ValidateCategoryName);
        if (!await Dialogs.ShowAsync(prompt)) return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _catalog.SaveCategoryAsync(new CategoryDto(0, prompt.Value.Trim())))) return;
        if (result is not null && Report(result, "Категория создана.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task RenameCategory(AdminServiceGroup? group)
    {
        if (group is null) return;
        var prompt = new PromptDialogViewModel(Dialogs, "Переименовать категорию", string.Empty,
            "Название категории", "Сохранить", isPassword: false,
            v => v.Trim() == group.Name ? null : ValidateCategoryName(v), group.Name);
        if (!await Dialogs.ShowAsync(prompt)) return;
        if (prompt.Value.Trim() == group.Name) return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _catalog.SaveCategoryAsync(group.Category with { Name = prompt.Value.Trim() }))) return;
        if (result is not null && Report(result, "Категория переименована.")) await LoadAsync();
    }

    private string? ValidateCategoryName(string value)
    {
        var v = value.Trim();
        if (v.Length == 0) return "Введите название.";
        if (v.Length > 100) return "Слишком длинное название.";
        return _categories.Any(c => string.Equals(c.Name, v, StringComparison.CurrentCultureIgnoreCase))
            ? "Такая категория уже есть." : null;
    }
}
