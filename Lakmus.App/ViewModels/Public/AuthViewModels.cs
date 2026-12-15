using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Public;

public sealed partial class LoginViewModel : ViewModelBase
{
    private readonly IAuthService _auth;
    private readonly ISession _session;
    private readonly INavigationService _navigation;

    public LoginViewModel(IAuthService auth, ISession session, INavigationService navigation, IDialogService dialogs)
        : base(dialogs)
    {
        _auth = auth;
        _session = session;
        _navigation = navigation;
    }

    public override string Title => "Вход";

    [ObservableProperty] private string _phone = "+7";
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string? _phoneError;
    [ObservableProperty] private string? _passwordError;
    [ObservableProperty] private string? _formError;

    partial void OnPhoneChanged(string value) => PhoneError = null;
    partial void OnPasswordChanged(string value) => PasswordError = null;

    [RelayCommand]
    private async Task Login()
    {
        FormError = null;
        PhoneError = InputValidation.ValidatePhone(Phone);
        PasswordError = string.IsNullOrEmpty(Password) ? "Введите пароль." : null;
        if (PhoneError is not null || PasswordError is not null) return;

        var phone = InputValidation.NormalizePhone(Phone);
        Result<UserDto>? result = null;
        if (!await RunAsync(async () => result = await _auth.LoginAsync(phone, Password))) return;

        if (result is null || !result.Ok || result.Value is null)
        {
            FormError = result?.Error ?? "Неверный телефон или пароль.";
            return;
        }

        if (_session.CurrentUser?.UserId != result.Value.UserId)
            _session.SignIn(result.Value);
        Dialogs.Toast($"Добро пожаловать, {InputValidation.FirstName(result.Value.FullName)}!", ToastKind.Success);
        _navigation.NavigateAfterSignIn();
    }

    [RelayCommand]
    private void GoRegister() => _navigation.NavigateTo<RegisterViewModel>();

    [RelayCommand]
    private void GoHome() => _navigation.NavigateHome();
}

public sealed partial class RegisterViewModel : ViewModelBase
{
    private readonly IAuthService _auth;
    private readonly ISession _session;
    private readonly INavigationService _navigation;

    public RegisterViewModel(IAuthService auth, ISession session, INavigationService navigation, IDialogService dialogs)
        : base(dialogs)
    {
        _auth = auth;
        _session = session;
        _navigation = navigation;
    }

    public override string Title => "Регистрация";

    [ObservableProperty] private string _fullName = string.Empty;
    [ObservableProperty] private string _phone = "+7";
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _confirmPassword = string.Empty;

    [ObservableProperty] private string? _fullNameError;
    [ObservableProperty] private string? _phoneError;
    [ObservableProperty] private string? _passwordError;
    [ObservableProperty] private string? _confirmPasswordError;
    [ObservableProperty] private string? _formError;

    partial void OnFullNameChanged(string value) => FullNameError = null;
    partial void OnPhoneChanged(string value) => PhoneError = null;
    partial void OnPasswordChanged(string value) => PasswordError = null;
    partial void OnConfirmPasswordChanged(string value) => ConfirmPasswordError = null;

    private bool Validate()
    {
        FullNameError = InputValidation.ValidateFullName(FullName);
        PhoneError = InputValidation.ValidatePhone(Phone);
        PasswordError = InputValidation.ValidatePassword(Password);
        ConfirmPasswordError = string.IsNullOrEmpty(ConfirmPassword)
            ? "Повторите пароль."
            : ConfirmPassword != Password ? "Пароли не совпадают." : null;
        return FullNameError is null && PhoneError is null && PasswordError is null && ConfirmPasswordError is null;
    }

    [RelayCommand]
    private async Task Register()
    {
        FormError = null;
        if (!Validate()) return;

        var phone = InputValidation.NormalizePhone(Phone);
        Result<UserDto>? result = null;
        if (!await RunAsync(async () => result = await _auth.RegisterAsync(FullName.Trim(), phone, Password))) return;

        if (result is null || !result.Ok || result.Value is null)
        {
            FormError = result?.Error ?? "Не удалось зарегистрироваться.";
            return;
        }

        if (_session.CurrentUser?.UserId != result.Value.UserId)
            _session.SignIn(result.Value);
        Dialogs.Toast("Регистрация прошла успешно. Добро пожаловать в «Лакмус»!", ToastKind.Success);
        _navigation.NavigateAfterSignIn();
    }

    [RelayCommand]
    private void GoLogin() => _navigation.NavigateTo<LoginViewModel>();
}

public sealed partial class ContactsViewModel : ViewModelBase
{
    private readonly INavigationService _navigation;

    public ContactsViewModel(INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _navigation = navigation;
    }

    public override string Title => "Контакты";
    public string Address => SalonInfo.Address;
    public string Phone => SalonInfo.Phone;
    public string Hours => SalonInfo.Hours;
    public string Email => SalonInfo.Email;

    [RelayCommand]
    private void Book() => _navigation.NavigateTo<BookingViewModel>();
}
