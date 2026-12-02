using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DayNew.Core;

/// <summary>
/// 全局 ScrollViewer 鼠标滚轮平滑滚动控制器，复用单一 CompositionTarget.Rendering 驱动多区域指数阻尼插值。
/// </summary>
public sealed class SmoothScrollController
{
    private sealed class ScrollTarget
    {
        public double TargetH;
        public double TargetV;
        public bool ActiveH;
        public bool ActiveV;
    }

    private readonly Dictionary<ScrollViewer, ScrollTarget> _targets = new();
    private readonly List<ScrollViewer> _toRemove = new();
    private bool _subscribed;
    private long _lastTick;

    public void ScrollBy(ScrollViewer sv, double deltaH, double deltaV, bool smooth = true)
    {
        if (sv is null) return;

        if (!smooth || !SystemParameters.ClientAreaAnimation)
        {
            Stop(sv);
            if (Math.Abs(deltaH) > double.Epsilon)
                sv.ScrollToHorizontalOffset(Math.Clamp(sv.HorizontalOffset + deltaH, 0, sv.ScrollableWidth));
            if (Math.Abs(deltaV) > double.Epsilon)
                sv.ScrollToVerticalOffset(Math.Clamp(sv.VerticalOffset + deltaV, 0, sv.ScrollableHeight));
            return;
        }

        if (!_targets.TryGetValue(sv, out var state))
        {
            state = new ScrollTarget
            {
                TargetH = sv.HorizontalOffset,
                TargetV = sv.VerticalOffset
            };
            _targets[sv] = state;
        }

        if (Math.Abs(deltaH) > double.Epsilon)
        {
            var baseH = state.ActiveH ? state.TargetH : sv.HorizontalOffset;
            if (deltaH * (baseH - sv.HorizontalOffset) < 0) baseH = sv.HorizontalOffset;
            state.TargetH = Math.Clamp(baseH + deltaH, 0, sv.ScrollableWidth);
            state.ActiveH = true;
        }

        if (Math.Abs(deltaV) > double.Epsilon)
        {
            var baseV = state.ActiveV ? state.TargetV : sv.VerticalOffset;
            if (deltaV * (baseV - sv.VerticalOffset) < 0) baseV = sv.VerticalOffset;
            state.TargetV = Math.Clamp(baseV + deltaV, 0, sv.ScrollableHeight);
            state.ActiveV = true;
        }

        EnsureSubscribed();
    }

    public void Stop(ScrollViewer? sv)
    {
        if (sv is null) return;
        _targets.Remove(sv);
        if (_targets.Count == 0) Unsubscribe();
    }

    public void StopAll()
    {
        _targets.Clear();
        Unsubscribe();
    }

    private void EnsureSubscribed()
    {
        if (_subscribed) return;
        _subscribed = true;
        _lastTick = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnRendering;
    }

    private void Unsubscribe()
    {
        if (!_subscribed) return;
        _subscribed = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_targets.Count == 0)
        {
            Unsubscribe();
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var dt = Math.Clamp(Stopwatch.GetElapsedTime(_lastTick, now).TotalSeconds, 0.001, 0.05);
        _lastTick = now;

        var blend = 1.0 - Math.Exp(-dt * 32.0);
        _toRemove.Clear();

        foreach (var (sv, state) in _targets)
        {
            if (!sv.IsVisible)
            {
                _toRemove.Add(sv);
                continue;
            }

            if (state.ActiveH)
            {
                state.TargetH = Math.Clamp(state.TargetH, 0, sv.ScrollableWidth);
                var remH = state.TargetH - sv.HorizontalOffset;
                if (Math.Abs(remH) < 0.5)
                {
                    sv.ScrollToHorizontalOffset(state.TargetH);
                    state.ActiveH = false;
                }
                else
                {
                    sv.ScrollToHorizontalOffset(sv.HorizontalOffset + remH * blend);
                }
            }

            if (state.ActiveV)
            {
                state.TargetV = Math.Clamp(state.TargetV, 0, sv.ScrollableHeight);
                var remV = state.TargetV - sv.VerticalOffset;
                if (Math.Abs(remV) < 0.5)
                {
                    sv.ScrollToVerticalOffset(state.TargetV);
                    state.ActiveV = false;
                }
                else
                {
                    sv.ScrollToVerticalOffset(sv.VerticalOffset + remV * blend);
                }
            }

            if (!state.ActiveH && !state.ActiveV)
                _toRemove.Add(sv);
        }

        for (var i = 0; i < _toRemove.Count; i++)
            _targets.Remove(_toRemove[i]);

        if (_targets.Count == 0)
            Unsubscribe();
    }
}
