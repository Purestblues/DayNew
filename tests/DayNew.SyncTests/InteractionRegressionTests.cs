using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Threading;
using DayNew.Core;
using DayNew.Services;
using DayNew.ViewModels;
using DayNew.Views;
using Xunit;

namespace DayNew.SyncTests;

public sealed class InteractionRegressionTests
{
    private static readonly Lazy<Dispatcher> WpfUiDispatcher = new(() =>
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            var app = new DayNew.App();
            app.InitializeComponent();
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    });

    [Fact]
    public void TrayDoubleClickOpensWithoutTogglingAndSingleClickStillToggles()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var opens = 0;
                var toggles = 0;
                using var tray = new TrayService(IntPtr.Zero, () => opens++, () => toggles++,
                    () => false, _ => { }, () => false, _ => { }, () => { });
                var timer = (DispatcherTimer)typeof(TrayService)
                    .GetField("_singleClickTimer", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(tray)!;
                timer.Interval = TimeSpan.FromMilliseconds(20);

                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0203);
                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                Pump();
                Assert.Equal(1, opens);
                Assert.Equal(0, toggles);

                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                Pump();
                Assert.Equal(1, opens);
                Assert.Equal(1, toggles);

                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                tray.Dispose();
                Pump();
                Assert.Equal(1, toggles);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Theory]
    [InlineData("StartChimeWav", 0.35, 0.50)]
    [InlineData("CompleteChimeWav", 0.45, 0.62)]
    public void FocusChimesHaveAudibleHeadroomWithoutClipping(string field, double minPeak, double maxPeak)
    {
        var wav = ((Lazy<byte[]>)typeof(FocusSoundService)
            .GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Value;
        using var reader = new BinaryReader(new MemoryStream(wav));
        reader.BaseStream.Position = 40;
        Assert.Equal(wav.Length - 44, reader.ReadInt32());
        var peak = 0;
        while (reader.BaseStream.Position < reader.BaseStream.Length)
            peak = Math.Max(peak, Math.Abs((int)reader.ReadInt16()));
        Assert.InRange(peak / (double)short.MaxValue, minPeak, maxPeak);
    }

    [Fact]
    public void GoalAutoLayoutSeparatesSubtreesWithoutOverlapOrWildDetour()
    {
        var goal = new GoalVM { Title = "写小论文" };
        var litSurvey = goal.AddChildSubGoal(goal.RootNode, "基础概念的文献调查", GoalEdgeKind.Belong);
        var vars = goal.AddChildSubGoal(goal.RootNode, "弄清楚变量", GoalEdgeKind.Belong);
        var litReview = goal.AddChildSubGoal(goal.RootNode, "写文献综述", GoalEdgeKind.Belong);
        var model = goal.AddChildSubGoal(goal.RootNode, "搭建研究模型", GoalEdgeKind.Belong);
        var industry = goal.AddChildSubGoal(goal.RootNode, "结合具体产业", GoalEdgeKind.Belong);

        var c1 = goal.AddChildSubGoal(litSurvey, "变量", GoalEdgeKind.Belong);
        var c2 = goal.AddChildSubGoal(litSurvey, "品牌态度", GoalEdgeKind.Belong);
        var c3 = goal.AddChildSubGoal(litSurvey, "感知本真性", GoalEdgeKind.Belong);
        var c4 = goal.AddChildSubGoal(litSurvey, "合作契合度", GoalEdgeKind.Belong);
        var c5 = goal.AddChildSubGoal(litSurvey, "合作频次", GoalEdgeKind.Belong);

        var r1 = goal.AddChildSubGoal(litReview, "变量综述", GoalEdgeKind.Belong);
        var r2 = goal.AddChildSubGoal(litReview, "品牌态度综述", GoalEdgeKind.Belong);
        var r3 = goal.AddChildSubGoal(litReview, "合作契合度综述", GoalEdgeKind.Belong);
        var r4 = goal.AddChildSubGoal(litReview, "感知本真性综述", GoalEdgeKind.Belong);
        var r5 = goal.AddChildSubGoal(litReview, "合作频次综述", GoalEdgeKind.Belong);

        var scale = goal.AddChildSubGoal(litReview, "找量表", GoalEdgeKind.Belong);
        var s1 = goal.AddChildSubGoal(scale, "变量量表", GoalEdgeKind.Belong);
        var s2 = goal.AddChildSubGoal(scale, "品牌态度量表", GoalEdgeKind.Belong);
        var s3 = goal.AddChildSubGoal(scale, "合作契合度量表", GoalEdgeKind.Belong);

        goal.AutoLayout();

        // 1. 任意两个节点之间不重叠，且保留安全间距
        var nodes = goal.AllCanvasNodes;
        for (var i = 0; i < nodes.Count; i++)
        {
            var a = new Rect(nodes[i].X, nodes[i].Y, nodes[i].Width, nodes[i].Height);
            for (var j = i + 1; j < nodes.Count; j++)
            {
                var b = new Rect(nodes[j].X, nodes[j].Y, nodes[j].Width, nodes[j].Height);
                Assert.False(a.IntersectsWith(b), $"节点 {nodes[i].Title} 与 {nodes[j].Title} 发生重叠");
            }
        }

        // 2. 父节点垂直居中于其直接子节点群（且各子树在 Y 轴不交叠）
        Assert.InRange(litSurvey.Y, c1.Y, c5.Y);
        Assert.InRange(litReview.Y, r1.Y, scale.Y);
        Assert.InRange(scale.Y, s1.Y, s3.Y);
        Assert.True(c5.Y + c5.Height < r1.Y, "一级分支的子树之间应垂直隔离");
        Assert.True(vars.X < c1.X && model.X == litSurvey.X && industry.X == litSurvey.X);

        // 3. 连线不会因为大垂直跨度而把贝塞尔曲线横向飙出列间隙
        var maxChildRight = nodes.Max(n => n.X + n.Width);
        foreach (var edge in goal.Edges)
        {
            Assert.NotNull(edge.LineGeometry);
            var bounds = edge.LineGeometry!.Bounds;
            var from = goal.FindNode(edge.FromId)!;
            var to = goal.FindNode(edge.ToId)!;
            Assert.True(bounds.Left >= from.X + from.Width - 2, $"{from.Title}->{to.Title} 曲线向左回穿卡片");
            Assert.True(bounds.Right <= Math.Max(to.X + 2, maxChildRight), $"{from.Title}->{to.Title} 曲线向右越界");
        }
    }

    [Fact]
    public void MainWindowPrewarmsTemplatesKeepsSearchTemplateTogglesFullscreenAndSmoothScrolls()
    {
        var testDataDir = Path.Combine(Path.GetTempPath(), "DayNewSyncTestData");
        Directory.CreateDirectory(testDataDir);
        var prevDir = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", testDataDir);

        try
        {
            WpfUiDispatcher.Value.Invoke(() =>
            {
                var vm = new MainViewModel();
                var window = new MainWindow(vm, () => { }, () => { }, () => { });
                try
                {
                    window.Show();
                    Pump(250);

                    // 1. 首帧后后台静默预热时间轴、搜索框与目标树编辑器模板
                    var timelineHost = (ContentControl)window.FindName("TimelinePageHost")!;
                    var searchHost = (ContentControl)window.FindName("SearchBodyHost")!;
                    var treeHost = (ContentControl)window.FindName("GoalTreeEditorBodyHost")!;
                    Assert.NotNull(timelineHost.Template);
                    Assert.NotNull(searchHost.Template);
                    Assert.NotNull(treeHost.Template);

                    // 切换概览 <-> 时间轴
                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Timeline);
                    Pump(80);
                    Assert.True(vm.IsTimeline);
                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Overview);
                    Pump(80);
                    Assert.True(vm.IsOverview);

                    // 2. 搜索框打开后关闭仍保留模板实例，避免二次呼出卡顿
                    vm.OpenSearch();
                    Pump(260);
                    Assert.NotNull(searchHost.Template);
                    vm.CloseSearch();
                    Pump(260);
                    Assert.NotNull(searchHost.Template);

                    // 3. 目标树编辑器全屏（带标题栏免拦截与尺寸过渡）、还原与全屏态平滑退场
                    var goal = vm.Goals.First();
                    vm.OpenGoalTreeEditor(goal);
                    Pump(260);

                    var toggleFs = typeof(MainWindow).GetMethod(
                        "GoalTreeEditorFullscreen_Click",
                        BindingFlags.NonPublic | BindingFlags.Instance)!;
                    var layer = (Grid)window.FindName("GoalTreeEditorLayer")!;
                    var dialog = (Grid)window.FindName("GoalTreeEditorDialog")!;
                    var shadow = (Border)window.FindName("GoalTreeEditorShadow")!;
                    var surface = (Border)window.FindName("GoalTreeEditorSurface")!;
                    var fsBtn = (Button)treeHost.Template!.FindName("TreeEditorFullscreenBtn", treeHost)!;
                    var closeBtn = (Button)treeHost.Template!.FindName("TreeEditorCloseBtn", treeHost)!;
                    var chrome = WindowChrome.GetWindowChrome(window)!;

                    Assert.True(WindowChrome.GetIsHitTestVisibleInChrome(fsBtn));
                    Assert.True(WindowChrome.GetIsHitTestVisibleInChrome(closeBtn));
                    Assert.Equal(38, chrome.CaptionHeight);

                    // 进入全屏并等待尺寸过渡完成
                    toggleFs.Invoke(window, new object?[] { window, new RoutedEventArgs() });
                    Assert.True(PumpUntil(() => dialog.HorizontalAlignment == HorizontalAlignment.Stretch), "进入全屏未在预期时间内完成过渡");
                    Assert.Equal(0, chrome.CaptionHeight);
                    Assert.Equal(VerticalAlignment.Stretch, dialog.VerticalAlignment);
                    Assert.True(double.IsNaN(dialog.Width));
                    Assert.Equal(Visibility.Collapsed, shadow.Visibility);
                    Assert.Equal(new CornerRadius(0), surface.CornerRadius);
                    Assert.Equal(new Thickness(0), surface.BorderThickness);

                    // 退出全屏并等待尺寸还原过渡完成
                    toggleFs.Invoke(window, new object?[] { window, new RoutedEventArgs() });
                    Assert.True(PumpUntil(() => shadow.Visibility == Visibility.Visible), "退出全屏未在预期时间内完成过渡");
                    Assert.Equal(38, chrome.CaptionHeight);
                    Assert.Equal(940, dialog.Width);
                    Assert.Equal(630, dialog.Height);
                    Assert.Equal(new CornerRadius(12), surface.CornerRadius);

                    // 再次进入全屏后直接关闭：退场中 Goal 保持不白屏，退场完才彻底清理并复位全屏态
                    toggleFs.Invoke(window, new object?[] { window, new RoutedEventArgs() });
                    Assert.True(PumpUntil(() => dialog.HorizontalAlignment == HorizontalAlignment.Stretch));
                    vm.CloseGoalTreeEditor();
                    Assert.NotNull(vm.GoalTreeEditor.Goal);
                    Assert.Equal(Visibility.Visible, layer.Visibility);

                    Assert.True(PumpUntil(() => layer.Visibility == Visibility.Collapsed), "全屏态关闭退场未在预期时间内完成");
                    Assert.Null(vm.GoalTreeEditor.Goal);
                    Assert.Equal(38, chrome.CaptionHeight);
                    Assert.NotNull(treeHost.Template);

                    // 4. 通用平滑滚动控制器可平稳推进真实页面的 ScrollViewer 偏移
                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Goals);
                    Pump(120);
                    var goalsHost = (ContentControl)window.FindName("GoalsPageHost")!;
                    var goalsScroll = (ScrollViewer)goalsHost.Template!.FindName("GoalsPageScroll", goalsHost)!;
                    var scroller = (SmoothScrollController)typeof(MainWindow)
                        .GetField("_smoothScroller", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(window)!;
                    if (goalsScroll.ScrollableHeight > 20)
                    {
                        var before = goalsScroll.VerticalOffset;
                        scroller.ScrollBy(goalsScroll, 0, 140, smooth: true);
                        Pump(350);
                        Assert.True(goalsScroll.VerticalOffset > before);
                    }
                    scroller.StopAll();
                }
                finally
                {
                    window.ForceCloseForExit();
                    vm.StopBackgroundTimers();
                }
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", prevDir);
        }
    }

    [Fact]
    public void TaskTagThemeFollowsFirstColoredTagAndClearsWhenDoneOrUntagged()
    {
        var task = new TaskVM { Title = "有氧跑" };
        Assert.False(task.HasTagThemeColor);
        Assert.False(task.HasActiveTagTheme);

        var tag = new TagVM("运动") { Color = DayStore.BrushFromHex("#10B981") };
        task.Tags.Add(tag);
        Assert.True(task.HasTagThemeColor);
        Assert.True(task.HasActiveTagTheme);

        var accent = Assert.IsType<System.Windows.Media.SolidColorBrush>(task.ThemeAccentBrush);
        var bg = Assert.IsType<System.Windows.Media.SolidColorBrush>(task.ThemeBackgroundBrush);
        var border = Assert.IsType<System.Windows.Media.SolidColorBrush>(task.ThemeBorderBrush);
        Assert.True(accent.IsFrozen && bg.IsFrozen && border.IsFrozen);
        Assert.Equal(System.Windows.Media.Color.FromArgb(255, 0x10, 0xB9, 0x81), accent.Color);
        Assert.Equal(System.Windows.Media.Color.FromArgb(41, 0x10, 0xB9, 0x81), bg.Color);
        Assert.Equal(System.Windows.Media.Color.FromArgb(184, 0x10, 0xB9, 0x81), border.Color);

        var changedProps = new List<string?>();
        task.PropertyChanged += (_, e) => changedProps.Add(e.PropertyName);
        tag.Color = DayStore.BrushFromHex("#3B82F6");
        Assert.Contains(nameof(TaskVM.ThemeAccentBrush), changedProps);
        Assert.Contains(nameof(TaskVM.ThemeBackgroundBrush), changedProps);
        Assert.Contains(nameof(TaskVM.ThemeBorderBrush), changedProps);
        var updatedAccent = Assert.IsType<System.Windows.Media.SolidColorBrush>(task.ThemeAccentBrush);
        Assert.Equal(System.Windows.Media.Color.FromArgb(255, 0x3B, 0x82, 0xF6), updatedAccent.Color);

        task.Done = true;
        Assert.True(task.HasTagThemeColor);
        Assert.False(task.HasActiveTagTheme);

        task.Done = false;
        task.Tags.Clear();
        Assert.False(task.HasTagThemeColor);
        Assert.False(task.HasActiveTagTheme);
    }

    private static bool PumpUntil(Func<bool> condition, int timeoutMs = 1500)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline) return false;
            Pump(30);
        }
        return true;
    }

    private static void Pump(int ms = 100)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
