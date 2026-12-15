using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 触控屏支持：让 ScrollViewer 可以直接「划」内容来滚动（不用去够右边的滚动条）。
///
/// 两套输入分别处理：
/// - 手指 / 触笔：交给 WPF 原生 panning（把 PanningMode 从 None 改成 VerticalFirst，还带惯性）；
/// - 鼠标拖动：WPF 原生 panning 不管鼠标，这里自己补一段拖拽滚动。
///
/// 用法：XAML 里给 ScrollViewer（或 ListBox 这类内部自带 ScrollViewer 的控件）
/// 加 <c>svc:ScrollPan.Enabled="True"</c> 即可，两个问题一起解决。
/// </summary>
public static class ScrollPan
{
    /// <summary>拖动超过这个距离才算「划」，否则仍然当作点击</summary>
    private const double DragThreshold = 8;

    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(ScrollPan),
            new PropertyMetadata(false, OnEnabledChanged));

    /// <summary>同一个 ScrollViewer 只挂一次事件，避免重复滚动</summary>
    private static readonly DependencyProperty HookedProperty =
        DependencyProperty.RegisterAttached(
            "Hooked", typeof(bool), typeof(ScrollPan), new PropertyMetadata(false));

    // 每个 ScrollViewer 一份拖拽状态（弱引用，页面反复重建也不会攒住对象）
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScrollViewer, DragState> States = new();

    public static void SetEnabled(DependencyObject o, bool value) => o.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);

    /// <summary>诊断用：这个 ScrollViewer 是否已经接管好了</summary>
    public static bool IsHooked(DependencyObject o) => o is ScrollViewer && (bool)o.GetValue(HookedProperty);

    private sealed class DragState
    {
        public Point Start;          // 按下时的位置（相对 ScrollViewer）
        public double StartOffset;   // 按下时的滚动量
        public bool Dragging;
        public bool Skip;            // 按在输入框/滚动条上：这次不接管
    }

    // ---------------- 挂接 ----------------

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || !(bool)e.NewValue) return;

        // 本身就是 ScrollViewer：直接接管
        if (fe is ScrollViewer sv)
        {
            Attach(sv);
            return;
        }

        // 其它控件（如 ListBox）：等模板展开后把它内部的 ScrollViewer 找出来
        if (fe.IsLoaded) Hook(fe);
        else fe.Loaded += OnTargetLoaded;
    }

    private static void OnTargetLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe) return;
        fe.Loaded -= OnTargetLoaded;

        // 普通容器在这里就能找到；虚拟化列表的模板可能还没展开，等下一次布局再补一次
        if (!Hook(fe))
        {
            void Retry(object? s, EventArgs a)
            {
                fe.LayoutUpdated -= Retry;
                Hook(fe);
            }
            fe.LayoutUpdated += Retry;
        }
    }

    private static bool Hook(FrameworkElement root)
    {
        bool any = false;
        foreach (var sv in FindScrollViewers(root))
        {
            Attach(sv);
            any = true;
        }
        return any;
    }

    private static IEnumerable<ScrollViewer> FindScrollViewers(DependencyObject root)
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current is ScrollViewer sv)
            {
                yield return sv;
                continue;   // 内层嵌套的 ScrollViewer 各自处理，不再往里挖
            }

            int count = VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++)
                queue.Enqueue(VisualTreeHelper.GetChild(current, i));
        }
    }

    private static void Attach(ScrollViewer sv)
    {
        if (sv is null || (bool)sv.GetValue(HookedProperty)) return;
        sv.SetValue(HookedProperty, true);

        // 触摸 / 触笔：原生 panning（这两个默认是 None，所以手指划不动）
        sv.PanningMode = PanningMode.VerticalFirst;
        sv.PanningDeceleration = 0.001;
        sv.PanningRatio = 1;

        // 鼠标拖动：自己接管
        sv.PreviewMouseLeftButtonDown += OnMouseDown;
        sv.PreviewMouseMove += OnMouseMove;
        sv.PreviewMouseLeftButtonUp += OnMouseUp;
        sv.LostMouseCapture += OnLostCapture;
    }

    // ---------------- 鼠标拖动滚动 ----------------

    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var sv = (ScrollViewer)sender;

        var st = GetState(sv);
        st.Dragging = false;
        st.Skip = true;

        // 触摸/触笔被提升成鼠标事件时跳过，交给原生 panning，别两边抢
        if (e.StylusDevice != null) return;
        if (sv.ScrollableHeight <= 0) return;

        // 按在输入框里是要选文字，按在滚动条上是要拖滚动条，都别抢
        if (WantsOwnDrag(e.OriginalSource as DependencyObject)) return;

        st.Start = e.GetPosition(sv);
        st.StartOffset = sv.VerticalOffset;
        st.Skip = false;
    }

    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        var sv = (ScrollViewer)sender;
        if (e.LeftButton != MouseButtonState.Pressed || e.StylusDevice != null) return;

        var st = GetState(sv);
        if (st.Skip) return;

        var p = e.GetPosition(sv);

        if (!st.Dragging)
        {
            double dy = p.Y - st.Start.Y;
            double dx = p.X - st.Start.X;

            // 没动够，或者主要是横向在动：不抢，还是一次正常点击 / 框选
            if (Math.Abs(dy) < DragThreshold || Math.Abs(dy) <= Math.Abs(dx)) return;
            if (sv.ScrollableHeight <= 0) return;

            st.Dragging = true;
            sv.CaptureMouse();          // 抢走卡片按钮的鼠标捕获 → 松手不会再触发点击
            sv.Cursor = Cursors.SizeNS;
        }

        // 内容跟着指针走：手指往上划 → 内容上移 → 滚动条往下走
        sv.ScrollToVerticalOffset(st.StartOffset - (p.Y - st.Start.Y));
        e.Handled = true;
    }

    /// <summary>这个元素自己要用鼠标拖动（选文字、拖滚动条、拖滑块），别抢</summary>
    private static bool WantsOwnDrag(DependencyObject? source)
    {
        for (var cur = source; cur is not null; cur = ParentOf(cur))
        {
            if (cur is System.Windows.Controls.Primitives.TextBoxBase) return true;
            if (cur is System.Windows.Controls.Primitives.Thumb) return true;
            if (cur is System.Windows.Controls.Primitives.ScrollBar) return true;
        }
        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject node)
        => VisualTreeHelper.GetParent(node)
           ?? (node is FrameworkElement fe ? fe.Parent as DependencyObject : null);

    private static void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        var sv = (ScrollViewer)sender;
        var st = GetState(sv);
        if (!st.Dragging) return;

        st.Dragging = false;
        sv.Cursor = null;
        sv.ReleaseMouseCapture();
        e.Handled = true;              // 这次拖动不当成点击
    }

    private static void OnLostCapture(object sender, MouseEventArgs e)
    {
        var sv = (ScrollViewer)sender;
        if (!States.TryGetValue(sv, out var st)) return;
        st.Dragging = false;
        sv.Cursor = null;
    }

    private static DragState GetState(ScrollViewer sv) => States.GetValue(sv, _ => new DragState());

    /// <summary>诊断用：纯函数版的滚动结果，方便自检时验证方向对不对</summary>
    public static double OffsetAfterDrag(double startOffset, double startY, double currentY)
        => startOffset - (currentY - startY);

    /// <summary>诊断用：不经过真实鼠标，按「从 startY 划到 currentY」执行一次滚动</summary>
    public static double SimulateDrag(ScrollViewer sv, double startY, double currentY)
    {
        sv.ScrollToVerticalOffset(OffsetAfterDrag(sv.VerticalOffset, startY, currentY));
        sv.UpdateLayout();
        return sv.VerticalOffset;
    }
}
