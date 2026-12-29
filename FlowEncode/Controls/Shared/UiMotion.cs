using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace FlowEncode.Controls.Shared;

public static class UiMotion
{
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<string, Storyboard>> ActiveAnimations = new();
    private static readonly ConditionalWeakTable<FrameworkElement, VisibilityState> VisibilityStates = new();

    public static readonly DependencyProperty AnimateOnVisibleProperty = DependencyProperty.RegisterAttached(
        "AnimateOnVisible",
        typeof(bool),
        typeof(UiMotion),
        new PropertyMetadata(false, OnAnimateOnVisibleChanged));

    public static bool GetAnimateOnVisible(DependencyObject obj) => (bool)obj.GetValue(AnimateOnVisibleProperty);
    public static void SetAnimateOnVisible(DependencyObject obj, bool value) => obj.SetValue(AnimateOnVisibleProperty, value);

    private static bool AnimationsEnabled => UiMotionPolicy.AreCustomAnimationsEnabled();

    internal static void PlayPageEntrance(FrameworkElement element, double offsetX, double offsetY)
    {
        // Whole-page fading exposes the Mica backdrop and causes a brightness pulse.
        // Keep surfaces opaque while retaining the navigation's directional motion.
        ResetEntranceState(element);
        if (!AnimationsEnabled)
        {
            return;
        }

        var transform = EnsureCompositeTransform(element);
        transform.TranslateX = offsetX;
        transform.TranslateY = offsetY;
        AnimateDouble(transform, nameof(CompositeTransform.TranslateX), offsetX, 0, UiTokens.MotionFastDuration, UiTokens.MotionEasingEnter, false);
        AnimateDouble(transform, nameof(CompositeTransform.TranslateY), offsetY, 0, UiTokens.MotionFastDuration, UiTokens.MotionEasingEnter, false);
    }

    public static void PlayEntrance(FrameworkElement element, double offsetY)
    {
        if (!AnimationsEnabled)
        {
            ResetEntranceState(element);
            return;
        }

        var transform = EnsureCompositeTransform(element);
        transform.TranslateY = offsetY;
        element.Opacity = 0;
        AnimateDouble(transform, nameof(CompositeTransform.TranslateY), transform.TranslateY, 0, UiTokens.MotionNormalDuration, UiTokens.MotionEasingEnter, false);
        AnimateDouble(element, nameof(UIElement.Opacity), element.Opacity, 1, UiTokens.MotionNormalDuration, UiTokens.MotionEasingEnter, false);
    }

    public static void PlayHorizontalEntrance(FrameworkElement element, double offsetX)
    {
        if (!AnimationsEnabled)
        {
            ResetEntranceState(element);
            return;
        }

        var transform = EnsureCompositeTransform(element);
        transform.TranslateX = offsetX;
        element.Opacity = 0;
        AnimateDouble(transform, nameof(CompositeTransform.TranslateX), transform.TranslateX, 0, UiTokens.MotionEmphasisDuration, UiTokens.MotionEasingEnter, false);
        AnimateDouble(element, nameof(UIElement.Opacity), element.Opacity, 1, UiTokens.MotionEmphasisDuration, UiTokens.MotionEasingEnter, false);
    }

    public static bool PlayExit(FrameworkElement element, double offsetY)
    {
        if (!AnimationsEnabled)
        {
            ResetEntranceState(element);
            return false;
        }

        var transform = EnsureCompositeTransform(element);
        AnimateDouble(transform, nameof(CompositeTransform.TranslateY), transform.TranslateY, offsetY, UiTokens.MotionFastDuration, UiTokens.MotionEasingInOut, false);
        AnimateDouble(element, nameof(UIElement.Opacity), element.Opacity, 0, UiTokens.MotionFastDuration, UiTokens.MotionEasingInOut, false);
        return true;
    }

    private static void OnAnimateOnVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            VisibilityStates.GetValue(element, CreateVisibilityState);
        }
        else if (VisibilityStates.TryGetValue(element, out var state))
        {
            state.Detach();
            VisibilityStates.Remove(element);
        }
    }

    private static VisibilityState CreateVisibilityState(FrameworkElement element)
    {
        return new VisibilityState(element);
    }

    private static void ResetEntranceState(FrameworkElement element)
    {
        StopAnimation(element, GetStoryboardKey(element, nameof(UIElement.Opacity)));
        element.Opacity = 1;
        var transform = EnsureCompositeTransform(element);
        StopAnimation(transform, GetStoryboardKey(transform, nameof(CompositeTransform.TranslateX)));
        StopAnimation(transform, GetStoryboardKey(transform, nameof(CompositeTransform.TranslateY)));
        transform.TranslateX = 0;
        transform.TranslateY = 0;
    }

    private static CompositeTransform EnsureCompositeTransform(FrameworkElement element)
    {
        if (element.RenderTransform is CompositeTransform transform)
        {
            return transform;
        }

        if (element.RenderTransform is null || element.RenderTransform is MatrixTransform)
        {
            transform = new CompositeTransform();
            element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            element.RenderTransform = transform;
            return transform;
        }

        transform = new CompositeTransform();
        element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        element.RenderTransform = transform;
        return transform;
    }

    private static void AnimateDouble(
        DependencyObject target,
        string propertyName,
        double from,
        double to,
        Duration duration,
        EasingFunctionBase easing,
        bool enableDependentAnimation)
    {
        var storyboardKey = GetStoryboardKey(target, propertyName);
        StopAnimation(target, storyboardKey);

        if (Math.Abs(from - to) < 0.0001)
        {
            return;
        }

        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = duration,
            EasingFunction = easing,
            EnableDependentAnimation = enableDependentAnimation
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, propertyName);

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Completed += (_, _) => RemoveAnimation(target, storyboardKey, storyboard);

        StoreAnimation(target, storyboardKey, storyboard);
        storyboard.Begin();
    }

    private static void StoreAnimation(DependencyObject target, string key, Storyboard storyboard)
    {
        var storyboards = ActiveAnimations.GetOrCreateValue(target);
        storyboards[key] = storyboard;
    }

    private static void StopAnimation(DependencyObject target, string key)
    {
        if (!ActiveAnimations.TryGetValue(target, out var storyboards)
            || !storyboards.TryGetValue(key, out var storyboard))
        {
            return;
        }

        storyboard.Stop();
        storyboards.Remove(key);
    }

    private static string GetStoryboardKey(DependencyObject target, string propertyName)
    {
        return $"{target.GetType().FullName}:{propertyName}";
    }

    private static void RemoveAnimation(DependencyObject target, string key, Storyboard storyboard)
    {
        if (!ActiveAnimations.TryGetValue(target, out var storyboards)
            || !storyboards.TryGetValue(key, out var current)
            || !ReferenceEquals(current, storyboard))
        {
            return;
        }

        storyboards.Remove(key);
    }

    private sealed class VisibilityState
    {
        private readonly FrameworkElement _element;
        private readonly long _visibilityToken;

        public VisibilityState(FrameworkElement element)
        {
            _element = element;
            _visibilityToken = _element.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, OnVisibilityChanged);
            _element.Loaded += Element_Loaded;
            _element.Unloaded += Element_Unloaded;
        }

        public void Detach()
        {
            _element.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, _visibilityToken);
            _element.Loaded -= Element_Loaded;
            _element.Unloaded -= Element_Unloaded;
        }

        private void OnVisibilityChanged(DependencyObject sender, DependencyProperty property)
        {
            if (_element.Visibility == Visibility.Visible)
            {
                PlayEntrance(_element, UiTokens.MotionFieldOffsetY);
            }
            else
            {
                ResetEntranceState(_element);
            }
        }

        private void Element_Loaded(object sender, RoutedEventArgs e)
        {
            if (_element.Visibility == Visibility.Visible)
            {
                PlayEntrance(_element, UiTokens.MotionFieldOffsetY);
            }
        }

        private void Element_Unloaded(object sender, RoutedEventArgs e)
        {
            ResetEntranceState(_element);
        }
    }
}
