using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Lakmus.App.Views.Behaviors;

/// <summary>Вид появления элемента.</summary>
public enum EntranceKind
{
    None,
    /// <summary>Прозрачность 0 → 1.</summary>
    Fade,
    /// <summary>Прозрачность + лёгкий сдвиг снизу вверх.</summary>
    FadeUp,
    /// <summary>Прозрачность + масштаб 0.96 → 1 (диалоги).</summary>
    Zoom,
    /// <summary>Прозрачность + въезд справа (уведомления).</summary>
    SlideLeft
}

/// <summary>
/// Анимации интерфейса. Все анимации короткие (150–350 мс), с плавным замедлением,
/// не бесконечные и после завершения снимаются (свойства возвращаются к базовым значениям),
/// поэтому не мешают автоматическому UI-тестированию. Если в системе выключена
/// анимация элементов окна (SystemParameters.ClientAreaAnimation), всё отключается.
/// </summary>
public static class Motion
{
    private static readonly IEasingFunction EaseOut = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction EaseInOut = Freeze(new QuadraticEase { EasingMode = EasingMode.EaseInOut });

    private static IEasingFunction Freeze(EasingFunctionBase e)
    {
        e.Freeze();
        return e;
    }

    /// <summary>Глобальный выключатель анимаций (наследуемый; читается и из шаблонов через триггеры).</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(Motion),
        new FrameworkPropertyMetadata(SystemAnimationsEnabled, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static bool SystemAnimationsEnabled
    {
        get
        {
            try { return SystemParameters.ClientAreaAnimation; }
            catch { return true; }
        }
    }

    private static bool Allowed(DependencyObject d) => GetIsEnabled(d);

    // ===================== Появление элемента =====================

    public static readonly DependencyProperty EntranceProperty = DependencyProperty.RegisterAttached(
        "Entrance", typeof(EntranceKind), typeof(Motion), new PropertyMetadata(EntranceKind.None, OnEntranceChanged));
    public static EntranceKind GetEntrance(DependencyObject d) => (EntranceKind)d.GetValue(EntranceProperty);
    public static void SetEntrance(DependencyObject d, EntranceKind value) => d.SetValue(EntranceProperty, value);

    /// <summary>При смене значения (не null) появление проигрывается заново (например, новое уведомление).</summary>
    public static readonly DependencyProperty ReplayOnProperty = DependencyProperty.RegisterAttached(
        "ReplayOn", typeof(object), typeof(Motion), new PropertyMetadata(null, OnReplayOnChanged));
    public static object? GetReplayOn(DependencyObject d) => d.GetValue(ReplayOnProperty);
    public static void SetReplayOn(DependencyObject d, object? value) => d.SetValue(ReplayOnProperty, value);

    private static void OnEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;
        fe.Loaded -= OnEntranceLoaded;
        fe.IsVisibleChanged -= OnEntranceVisibleChanged;
        if ((EntranceKind)e.NewValue == EntranceKind.None) return;
        fe.Loaded += OnEntranceLoaded;
        fe.IsVisibleChanged += OnEntranceVisibleChanged;
    }

    private static void OnEntranceLoaded(object sender, RoutedEventArgs e)
    {
        var fe = (FrameworkElement)sender;
        if (fe.Visibility == Visibility.Visible) PlayEntrance(fe);
    }

    private static void OnEntranceVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement { IsLoaded: true } fe) PlayEntrance(fe);
    }

    private static void OnReplayOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not null && d is FrameworkElement { IsLoaded: true, IsVisible: true } fe
            && GetEntrance(fe) != EntranceKind.None)
            PlayEntrance(fe);
    }

    /// <summary>Проиграть появление: элемент сразу прозрачен, затем плавно проявляется.</summary>
    public static void PlayEntrance(FrameworkElement fe, EntranceKind? kind = null, int delayMs = 0, int durationMs = 0)
    {
        if (!Allowed(fe)) return;
        var k = kind ?? GetEntrance(fe);
        if (k == EntranceKind.None) return;

        var dur = durationMs > 0 ? durationMs : k switch
        {
            EntranceKind.Fade => 200,
            EntranceKind.Zoom => 220,
            EntranceKind.SlideLeft => 300,
            _ => 280
        };

        AnimateFromTo(fe, UIElement.OpacityProperty, 0, 1, delayMs, dur);

        switch (k)
        {
            case EntranceKind.FadeUp:
                AnimateFromTo(EnsureTranslate(fe), TranslateTransform.YProperty, 10, 0, delayMs, dur);
                break;
            case EntranceKind.SlideLeft:
                AnimateFromTo(EnsureTranslate(fe), TranslateTransform.XProperty, 36, 0, delayMs, dur);
                break;
            case EntranceKind.Zoom:
                var scale = EnsureScale(fe);
                AnimateFromTo(scale, ScaleTransform.ScaleXProperty, 0.96, 1, delayMs, dur);
                AnimateFromTo(scale, ScaleTransform.ScaleYProperty, 0.96, 1, delayMs, dur);
                break;
        }
    }

    // ===================== Смена экранов =====================

    /// <summary>На ContentControl: при смене Content — fade + лёгкий сдвиг вверх.</summary>
    public static readonly DependencyProperty TransitionContentProperty = DependencyProperty.RegisterAttached(
        "TransitionContent", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnTransitionContentChanged));
    public static bool GetTransitionContent(DependencyObject d) => (bool)d.GetValue(TransitionContentProperty);
    public static void SetTransitionContent(DependencyObject d, bool value) => d.SetValue(TransitionContentProperty, value);

    private static readonly System.ComponentModel.DependencyPropertyDescriptor ContentDescriptor =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl));

    private static void OnTransitionContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ContentControl cc) return;
        ContentDescriptor.RemoveValueChanged(cc, OnContentChanged);
        if (e.NewValue is true) ContentDescriptor.AddValueChanged(cc, OnContentChanged);
    }

    private static void OnContentChanged(object? sender, EventArgs e)
    {
        if (sender is ContentControl { IsLoaded: true, Content: not null } cc)
            PlayEntrance(cc, EntranceKind.FadeUp, 0, 260);
    }

    // ===================== Карточки в списках =====================

    /// <summary>
    /// Для карточек: если элемент — элемент списка (ItemsControl), то при первом показе списка
    /// карточки появляются каскадом (задержка по порядку), а при наведении слегка приподнимаются.
    /// Карточки вне списков не анимируются (их показывает переход экрана).
    /// </summary>
    public static readonly DependencyProperty CardProperty = DependencyProperty.RegisterAttached(
        "Card", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnCardChanged));
    public static bool GetCard(DependencyObject d) => (bool)d.GetValue(CardProperty);
    public static void SetCard(DependencyObject d, bool value) => d.SetValue(CardProperty, value);

    private const int CascadeStepMs = 40;
    private const int CascadeMaxSteps = 10;
    private const int CascadeWindowMs = 900;

    private sealed class CascadeState
    {
        public DateTime Started;
        public int Count;
    }

    private static readonly ConditionalWeakTable<ItemsControl, CascadeState> Cascades = new();
    private static readonly ConditionalWeakTable<FrameworkElement, object> CardsSeen = new();

    private static void OnCardChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;
        fe.Loaded -= OnCardLoaded;
        fe.MouseEnter -= OnCardMouseEnter;
        fe.MouseLeave -= OnCardMouseLeave;
        if (e.NewValue is not true) return;
        fe.Loaded += OnCardLoaded;
    }

    private static void OnCardLoaded(object sender, RoutedEventArgs e)
    {
        var fe = (FrameworkElement)sender;
        if (CardsSeen.TryGetValue(fe, out _)) return; // Loaded может приходить повторно
        CardsSeen.Add(fe, new object());

        var list = FindOwningList(fe);
        if (list is null) return;

        fe.MouseEnter += OnCardMouseEnter;
        fe.MouseLeave += OnCardMouseLeave;

        if (!Allowed(fe)) return;
        var state = Cascades.GetValue(list, _ => new CascadeState { Started = DateTime.UtcNow });
        if ((DateTime.UtcNow - state.Started).TotalMilliseconds > CascadeWindowMs) return; // повторная фильтрация — без анимации
        var step = Math.Min(state.Count++, CascadeMaxSteps);
        PlayEntrance(fe, EntranceKind.FadeUp, step * CascadeStepMs, 280);
    }

    /// <summary>Самый внешний ItemsControl, в элементе которого находится карточка (в пределах экрана).</summary>
    private static ItemsControl? FindOwningList(FrameworkElement fe)
    {
        ItemsControl? owner = null;
        DependencyObject? current = fe;
        var depth = 0;
        while (current is not null)
        {
            if (current is UserControl or Window) break;
            if (owner is null && depth > 4) return null; // карточка не корень шаблона элемента списка
            if (owner is null && depth > 0 && GetCard(current)) return null; // анимирует внешняя карточка
            if (ItemsControl.ItemsControlFromItemContainer(current) is { } ic) owner = ic;
            current = VisualTreeHelper.GetParent(current);
            depth++;
        }
        return owner;
    }

    private static void OnCardMouseEnter(object sender, MouseEventArgs e) => Lift((FrameworkElement)sender, true);
    private static void OnCardMouseLeave(object sender, MouseEventArgs e) => Lift((FrameworkElement)sender, false);

    private static void Lift(FrameworkElement fe, bool up)
    {
        if (!Allowed(fe)) return;
        var dur = up ? 180 : 220;
        var t = EnsureTranslate(fe);
        Animate(t, TranslateTransform.YProperty, up ? -3 : 0, dur);

        if (fe.Effect is DropShadowEffect shadow)
        {
            if (!ShadowBase.TryGetValue(shadow, out var baseValues))
            {
                baseValues = new[] { shadow.BlurRadius, shadow.Opacity };
                if (shadow.IsFrozen)
                {
                    shadow = shadow.Clone(); // общая тень из ресурсов заморожена — у карточки своя копия
                    fe.Effect = shadow;
                }
                ShadowBase.Add(shadow, baseValues);
            }
            Animate(shadow, DropShadowEffect.BlurRadiusProperty, up ? baseValues[0] + 10 : baseValues[0], dur);
            Animate(shadow, DropShadowEffect.OpacityProperty, up ? Math.Min(baseValues[1] + 0.06, 1) : baseValues[1], dur);
        }
    }

    private static readonly ConditionalWeakTable<DropShadowEffect, double[]> ShadowBase = new();
    // ===================== Нажатие =====================

    /// <summary>Лёгкое «вдавливание» (масштаб 0.97) при нажатии — для элементов без своего шаблона нажатия.</summary>
    public static readonly DependencyProperty PressScaleProperty = DependencyProperty.RegisterAttached(
        "PressScale", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPressScaleChanged));
    public static bool GetPressScale(DependencyObject d) => (bool)d.GetValue(PressScaleProperty);
    public static void SetPressScale(DependencyObject d, bool value) => d.SetValue(PressScaleProperty, value);

    private static void OnPressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        el.PreviewMouseLeftButtonDown -= OnPressDown;
        el.PreviewMouseLeftButtonUp -= OnPressUp;
        el.MouseLeave -= OnPressLeave;
        if (e.NewValue is not true) return;
        el.PreviewMouseLeftButtonDown += OnPressDown;
        el.PreviewMouseLeftButtonUp += OnPressUp;
        el.MouseLeave += OnPressLeave;
    }

    private static void OnPressDown(object sender, MouseButtonEventArgs e) => Press((FrameworkElement)sender, true);
    private static void OnPressUp(object sender, MouseButtonEventArgs e) => Press((FrameworkElement)sender, false);
    private static void OnPressLeave(object sender, MouseEventArgs e) => Press((FrameworkElement)sender, false);

    private static void Press(FrameworkElement fe, bool down)
    {
        if (!Allowed(fe)) return;
        var s = EnsureScale(fe);
        Animate(s, ScaleTransform.ScaleXProperty, down ? 0.97 : 1, down ? 90 : 160);
        Animate(s, ScaleTransform.ScaleYProperty, down ? 0.97 : 1, down ? 90 : 160);
    }

    // ===================== Вспомогательное =====================

    private static TranslateTransform EnsureTranslate(UIElement el)
    {
        switch (el.RenderTransform)
        {
            case TranslateTransform { IsFrozen: false } t:
                return t;
            case TransformGroup { IsFrozen: false } g:
                return g.Children.OfType<TranslateTransform>().FirstOrDefault() ?? AddTo(g, new TranslateTransform());
            case ScaleTransform { IsFrozen: false } s:
            {
                var group = new TransformGroup();
                group.Children.Add(s);
                var t = new TranslateTransform();
                group.Children.Add(t);
                el.RenderTransform = group;
                return t;
            }
            default:
            {
                var t = new TranslateTransform();
                el.RenderTransform = t;
                return t;
            }
        }
    }

    private static ScaleTransform EnsureScale(UIElement el)
    {
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        switch (el.RenderTransform)
        {
            case ScaleTransform { IsFrozen: false } s:
                return s;
            case TransformGroup { IsFrozen: false } g:
                return g.Children.OfType<ScaleTransform>().FirstOrDefault() ?? AddTo(g, new ScaleTransform());
            case TranslateTransform { IsFrozen: false } t:
            {
                var group = new TransformGroup();
                var s = new ScaleTransform();
                group.Children.Add(s);
                group.Children.Add(t);
                el.RenderTransform = group;
                return s;
            }
            default:
            {
                var s = new ScaleTransform();
                el.RenderTransform = s;
                return s;
            }
        }
    }

    private static T AddTo<T>(TransformGroup g, T t) where T : Transform
    {
        g.Children.Add(t);
        return t;
    }

    /// <summary>
    /// From → To с задержкой: значение From действует сразу (без мигания до старта),
    /// по завершении анимация снимается и свойство возвращается к базовому значению.
    /// </summary>
    private static void AnimateFromTo(IAnimatable target, DependencyProperty property, double from, double to,
                                      int delayMs, int durationMs)
    {
        var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (delayMs > 0)
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs + durationMs)), EaseOut));
        anim.Completed += (_, _) => target.BeginAnimation(property, null);
        target.BeginAnimation(property, anim);
    }

    /// <summary>Плавно к значению (из текущего), значение удерживается.</summary>
    private static void Animate(IAnimatable target, DependencyProperty property, double to, int durationMs)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = EaseInOut };
        target.BeginAnimation(property, anim, HandoffBehavior.SnapshotAndReplace);
    }
}
