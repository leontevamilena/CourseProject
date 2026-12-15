using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Lakmus.App.Services;
using Lakmus.App.ViewModels;
using Lakmus.App.ViewModels.Admin;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Master;
using Lakmus.App.ViewModels.Public;
using Lakmus.App.Views;
using Lakmus.App.Views.Behaviors;
using Microsoft.Extensions.DependencyInjection;

namespace Lakmus.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Русская культура: даты, дни недели, формат денег
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Debug.WriteLine(args.Exception);
            args.SetObserved();
        };

        Ui.RegisterCalendarCaptureFix();

        try
        {
            Services = ConfigureServices();
            var shell = Services.GetRequiredService<MainViewModel>();
            var window = new MainWindow { DataContext = shell };
            MainWindow = window;
            window.Show();
            shell.Start();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            MessageBox.Show(
                "Не удалось запустить приложение «Лакмус».\n\n" +
                "Проверьте подключение к базе данных и попробуйте ещё раз.\n\nПодробности: " + ex.Message,
                "Лакмус — салон красоты", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();
        services.AddLakmusServices();

        // UI-инфраструктура
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<MainViewModel>();

        // Экраны (новый экземпляр при каждом переходе)
        services.AddTransient<HomeViewModel>();
        services.AddTransient<ServicesViewModel>();
        services.AddTransient<MastersViewModel>();
        services.AddTransient<ContactsViewModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<RegisterViewModel>();
        services.AddTransient<BookingViewModel>();
        services.AddTransient<MyAppointmentsViewModel>();
        services.AddTransient<ProfileViewModel>();
        services.AddTransient<MasterScheduleViewModel>();
        services.AddTransient<MasterAppointmentsViewModel>();
        services.AddTransient<AdminDashboardViewModel>();
        services.AddTransient<AdminCalendarViewModel>();
        services.AddTransient<ClientsViewModel>();
        services.AddTransient<StaffViewModel>();
        services.AddTransient<ShiftsViewModel>();
        services.AddTransient<AdminServicesViewModel>();

        return services.BuildServiceProvider();
    }

    /// <summary>Пишет необработанное исключение в %LocalAppData%\Lakmus\error.log (для диагностики).</summary>
    private static void WriteErrorLog(Exception ex)
    {
        try
        {
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lakmus");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // логирование не должно ронять приложение
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Debug.WriteLine(e.Exception);
        e.Handled = true;
        WriteErrorLog(e.Exception);

        const string text = "Что-то пошло не так, но ваши данные в безопасности. " +
                            "Попробуйте повторить действие. Если ошибка повторится — перезапустите приложение.";
        try
        {
            if (Services?.GetService<IDialogService>() is { } dialogs && MainWindow?.IsLoaded == true)
            {
                dialogs.Toast(text, ToastKind.Error);
                return;
            }
        }
        catch
        {
            // ниже — запасной вариант
        }
        MessageBox.Show(text, "Лакмус — салон красоты", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
