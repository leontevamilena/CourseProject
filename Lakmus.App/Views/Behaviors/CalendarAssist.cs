using System.Windows;
using System.Windows.Controls;

namespace Lakmus.App.Views.Behaviors;

/// <summary>DisablePast="True" — прошедшие даты недоступны для выбора (Calendar и DatePicker).</summary>
public static class CalendarAssist
{
    public static readonly DependencyProperty DisablePastProperty = DependencyProperty.RegisterAttached(
        "DisablePast", typeof(bool), typeof(CalendarAssist), new PropertyMetadata(false, OnChanged));

    public static bool GetDisablePast(DependencyObject d) => (bool)d.GetValue(DisablePastProperty);
    public static void SetDisablePast(DependencyObject d, bool value) => d.SetValue(DisablePastProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        var yesterday = DateTime.Today.AddDays(-1);
        var range = new CalendarDateRange(DateTime.MinValue, yesterday);
        try
        {
            switch (d)
            {
                case Calendar c:
                    if (c.SelectedDate is { } s && s < DateTime.Today) c.SelectedDate = null;
                    c.BlackoutDates.Add(range);
                    break;
                case DatePicker p:
                    if (p.SelectedDate is { } ps && ps < DateTime.Today) p.SelectedDate = null;
                    p.BlackoutDates.Add(range);
                    break;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            // выбранная дата попала в диапазон — просто не блокируем
        }
    }
}
