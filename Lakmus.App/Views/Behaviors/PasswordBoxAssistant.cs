using System.Windows;
using System.Windows.Controls;

namespace Lakmus.App.Views.Behaviors;

/// <summary>Двусторонняя привязка PasswordBox.Password и флаг HasPassword для плейсхолдера.</summary>
public static class PasswordBoxAssistant
{
    public static readonly DependencyProperty BoundPasswordProperty = DependencyProperty.RegisterAttached(
        "BoundPassword", typeof(string), typeof(PasswordBoxAssistant),
        // Значение по умолчанию null (а не ""), чтобы начальная привязка "" вызывала колбэк и подключала PasswordChanged.
        new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundPasswordChanged));

    public static string GetBoundPassword(DependencyObject d) => (string)d.GetValue(BoundPasswordProperty);
    public static void SetBoundPassword(DependencyObject d, string value) => d.SetValue(BoundPasswordProperty, value);

    public static readonly DependencyProperty HasPasswordProperty = DependencyProperty.RegisterAttached(
        "HasPassword", typeof(bool), typeof(PasswordBoxAssistant), new PropertyMetadata(false));

    public static bool GetHasPassword(DependencyObject d) => (bool)d.GetValue(HasPasswordProperty);
    public static void SetHasPassword(DependencyObject d, bool value) => d.SetValue(HasPasswordProperty, value);

    private static readonly DependencyProperty IsUpdatingProperty = DependencyProperty.RegisterAttached(
        "IsUpdating", typeof(bool), typeof(PasswordBoxAssistant), new PropertyMetadata(false));

    private static readonly DependencyProperty IsHookedProperty = DependencyProperty.RegisterAttached(
        "IsHooked", typeof(bool), typeof(PasswordBoxAssistant), new PropertyMetadata(false));

    private static void OnBoundPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PasswordBox box) return;

        if (!(bool)box.GetValue(IsHookedProperty))
        {
            box.SetValue(IsHookedProperty, true);
            box.PasswordChanged += OnPasswordChanged;
        }

        if ((bool)box.GetValue(IsUpdatingProperty)) return;

        var newValue = e.NewValue as string ?? string.Empty;
        if (box.Password != newValue)
            box.Password = newValue;
        SetHasPassword(box, newValue.Length > 0);
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        var box = (PasswordBox)sender;
        box.SetValue(IsUpdatingProperty, true);
        SetBoundPassword(box, box.Password);
        box.SetValue(IsUpdatingProperty, false);
        SetHasPassword(box, box.Password.Length > 0);
    }
}
