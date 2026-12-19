using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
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
    public void SaveReusesCardsAndTimelineWhileSearchAndGoalEditsStayCurrent()
    {
        var previous = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        var directory = Path.Combine(Path.GetTempPath(), $"DayNewUpdates_{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", directory);
        try
        {
            WpfUiDispatcher.Value.Invoke(() =>
            {
                var vm = new MainViewModel();
                try
                {
                    var today = vm.LaneOfKind(LaneKind.Today);
                    var changes = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
                    today.Items.CollectionChanged += (_, args) => changes.Add(args.Action);
                    vm.OpenNewDeadlineSchedule();
                    vm.Editor.Title = "Incremental test";
                    vm.SaveEditor();
                    Assert.Equal(System.Collections.Specialized.NotifyCollectionChangedAction.Add, Assert.Single(changes));
                    var task = today.Items.Single(item => item.Title == "Incremental test");
                    var group = vm.DeadlineGroups.Single(item => item.Date == DateTime.Today);
                    Assert.Contains(task, group.Tasks);

                    vm.NavigateToTimeline();
                    var day = vm.TimelineDays.Single(item => item.IsToday);
                    var tick = vm.TimelineHours.First();
                    vm.OpenNewSchedule(DateTime.Today, 60, 90);
                    vm.Editor.Title = "Timed test";
                    vm.SaveEditor();
                    var block = day.Blocks.Single(item => item.Task.Title == "Timed test");
                    Assert.Contains(group, vm.DeadlineGroups);
                    Assert.Same(tick, vm.TimelineHours.First());
                    vm.MoveBlock(block.Task, DateTime.Today.AddDays(1), 90);
                    Assert.DoesNotContain(block, day.Blocks);
                    Assert.Contains(vm.TimelineDays[vm.TodayIndex + 1].Blocks, item => item.Task == block.Task);

                    vm.OpenSearch();
                    var first = vm.SearchResults.First();
                    vm.CloseSearch();
                    vm.OpenSearch();
                    Assert.Same(first, vm.SearchResults.First());
                    vm.SearchQuery = "Incremental test";
                    Assert.Same(task, Assert.Single(vm.SearchResults).Task);
                    vm.CloseSearch();

                    var goal = vm.Goals.First();
                    var title = goal.Title;
                    vm.OpenGoalTreeEditor(goal);
                    vm.CloseGoalTreeEditor(immediate: true);
                    Assert.Contains(day, vm.TimelineDays);
                    vm.OpenGoalTreeEditor(goal);
                    vm.GoalTreeEditor.SelectedNodeTitle = "Edited goal";
                    vm.CloseGoalTreeEditor(immediate: true);
                    Assert.Equal("Edited goal", goal.Title);
                    Assert.True(vm.Undo());
                    Assert.Equal(title, vm.Goals.First().Title);
                    Assert.True(vm.Redo());
                    Assert.Equal("Edited goal", vm.Goals.First().Title);
                }
                finally
                {
                    vm.StopBackgroundTimers();
                    vm.FlushSave();
                }
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", previous);
        }
    }

    [Fact]
    public void OverviewRecyclesCardsAndUsesAbsoluteDropIndexAfterScrolling()
    {
        var previous = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", Path.Combine(Path.GetTempPath(), $"DayNewLanes_{Guid.NewGuid():N}"));
        try
        {
            WpfUiDispatcher.Value.Invoke(() =>
            {
                var vm = new MainViewModel();
                var lane = vm.LaneOfKind(LaneKind.Today);
                for (var i = 0; i < 300; i++) lane.Items.Add(new TaskVM { Title = $"Lane {i}" });
                var window = new MainWindow(vm, () => { }, () => { }, () => { });
                try
                {
                    window.Show();
                    Pump(250);
                    var items = FindVisualChildren<ItemsControl>(window).Single(c => ReferenceEquals(c.ItemsSource, lane.Items));
                    var scroll = FindVisualChildren<ScrollViewer>(items).First();
                    var last = lane.Items.Count - 1;
                    Assert.Null(items.ItemContainerGenerator.ContainerFromIndex(last));
                    scroll.ScrollToBottom();
                    Assert.True(PumpUntil(() => items.ItemContainerGenerator.ContainerFromIndex(last) is FrameworkElement));
                    Assert.Null(items.ItemContainerGenerator.ContainerFromIndex(0));
                    var card = (FrameworkElement)items.ItemContainerGenerator.ContainerFromIndex(last);
                    var point = card.TranslatePoint(new Point(5, 2), window);
                    var insert = typeof(MainWindow).GetMethod("InsertIndex", BindingFlags.Instance | BindingFlags.NonPublic,
                        null, [typeof(LaneVM), typeof(Point)], null)!;
                    Assert.Equal(last, insert.Invoke(window, [lane, point]));
                    typeof(MainWindow).GetField("_pressedTask", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .SetValue(window, lane.Items[0]);
                    Assert.Equal(last - 1, insert.Invoke(window, [lane, point]));
                }
                finally
                {
                    window.ForceCloseForExit();
                    vm.StopBackgroundTimers();
                }
            });
        }
        finally { Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", previous); }
    }

    [Fact]
    public void FreeStartMatchesMinuteSearchAcrossZoomLevelsAndOverlappingRanges()
    {
        var previous = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", Path.Combine(Path.GetTempPath(), $"DayNewGaps_{Guid.NewGuid():N}"));
        try
        {
            WpfUiDispatcher.Value.Invoke(() =>
            {
                var vm = new MainViewModel();
                try
                {
                    var day = DateTime.Today.AddYears(2);
                    var tasks = vm.AllSchedules.Take(4).ToArray();
                    (int Start, int End)[] ranges = [(0, 60), (90, 180), (150, 210), (600, 1440)];
                    for (var i = 0; i < tasks.Length; i++)
                    {
                        tasks[i].Due = day;
                        tasks[i].StartTime = TimeSpan.FromMinutes(ranges[i].Start);
                        tasks[i].EndTime = TimeSpan.FromMinutes(ranges[i].End);
                    }
                    for (var zoom = 0; zoom < vm.ZoomOptions.Count; zoom++)
                    {
                        vm.SetZoom(zoom);
                        foreach (var duration in new[] { 1, 30, 390, 500, 1440 })
                        foreach (var desired in new[] { 0, 60, 120, 210, 571, 1439 })
                        foreach (var excluded in new[] { -1, 1, 3 })
                        {
                            var busy = ranges.Where((_, i) => i != excluded).ToArray();
                            var latest = 1440 - duration;
                            var origin = Math.Min(desired, latest);
                            var expected = Enumerable.Range(0, latest + 1)
                                .Where(m => (m - origin) % vm.IntervalMinutes == 0 && !busy.Any(r => m < r.End && r.Start < m + duration))
                                .OrderBy(m => Math.Abs(m - origin)).ThenByDescending(m => m)
                                .FirstOrDefault(Math.Min(latest, busy.Max(r => r.End)));
                            Assert.Equal(expected, vm.FindFreeStart(day, desired, duration, excluded < 0 ? null : tasks[excluded]));
                        }
                    }
                }
                finally { vm.StopBackgroundTimers(); vm.FlushSave(); }
            });
        }
        finally { Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", previous); }
    }

    [Fact]
    public void DetailVirtualizesDaysAndReopensWithoutLosingTodayOrInput()
    {
        var previous = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        var directory = Path.Combine(Path.GetTempPath(), $"DayNewDetail_{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", directory);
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
                    var tag = vm.Tags.First();
                    var task = vm.Lanes.SelectMany(lane => lane.Items).First();
                    if (!task.Tags.Contains(tag)) task.Tags.Add(tag);
                    task.Due = DateTime.Today.AddDays(-180);
                    vm.OpenTagDetail(tag);
                    var layer = (Grid)window.FindName("TagDetailLayer")!;
                    var dialog = (Grid)window.FindName("TagDetailDialog")!;
                    var body = (ContentControl)window.FindName("TagDetailBodyHost")!;
                    var host = (ItemsControl)body.Template.FindName("TagDetailDaysHost", body)!;
                    var scroll = (ScrollViewer)host.Template.FindName("TagDetailScroll", host)!;
                    var target = (vm.TagDetailTodayIndex - 1) * TagDayColumnVM.ColumnWidth;
                    Assert.True(PumpUntil(() => scroll.HorizontalOffset == target));
                    Assert.Contains(task, vm.TagDetailDays[0].Items);
                    Assert.True(vm.TagDetailDays[vm.TagDetailTodayIndex].IsToday);
                    Assert.NotNull(host.ItemContainerGenerator.ContainerFromIndex(vm.TagDetailTodayIndex));
                    Assert.True(PumpUntil(() => host.ItemContainerGenerator.ContainerFromIndex(0) is null));
                    scroll.ScrollToLeftEnd();
                    Assert.True(PumpUntil(() => scroll.HorizontalOffset == 0));
                    Assert.NotNull(host.ItemContainerGenerator.ContainerFromIndex(0));
                    vm.CloseTagDetail();
                    Pump(30);
                    vm.OpenTagDetail(tag);
                    Pump(300);
                    Assert.True(layer.IsVisible && layer.IsHitTestVisible);
                    Assert.Equal(1, dialog.Opacity);
                    Assert.Equal(0, Assert.IsType<System.Windows.Media.TranslateTransform>(dialog.RenderTransform).Y);
                    Assert.Equal(target, scroll.HorizontalOffset);
                    vm.CloseTagDetail();
                    Assert.True(PumpUntil(() => !layer.IsVisible));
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
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", previous);
        }
    }

    [Fact]
    public void MainWindowPrewarmsTemplatesKeepsSearchTemplateTogglesFullscreenAndSmoothScrolls()
    {
        var testDataDir = Path.Combine(Path.GetTempPath(), $"DayNewWindow_{Guid.NewGuid():N}");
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
                    Assert.True(PumpUntil(() => treeHost.Template is not null));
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

    [Fact]
    public void TimelineBlockVerticalLayoutBudgetAndGeometry()
    {
        var tag = new TagVM("跑步") { Color = DayStore.BrushFromHex("#10B981") };
        var goal = new GoalVM { Title = "日常与健康", Color = DayStore.BrushFromHex("#F59E0B") };
        var person = new PersonVM("教练");
        var location = new LocationVM("奥森公园");

        var task = new TaskVM
        {
            Title = "长距离有氧跑训练计划与恢复节奏",
            Due = DateTime.Today,
            StartTime = TimeSpan.FromMinutes(17 * 60 + 45),
            EndTime = TimeSpan.FromMinutes(19 * 60),
            Remind = "pre5,start",
            Note = "配速控制 5:30\n\n\n注意拉伸小腿"
        };
        task.Tags.Add(tag);
        task.Goal = goal;
        task.Persons.Add(person);
        task.Locations.Add(location);

        Assert.True(task.HasNote);
        Assert.True(task.ShowRemindBell);

        var block = new TimelineBlockVM(task, 0, 24) { Width = 150 };
        Assert.True(block.IsSingleLine);
        Assert.True(block.IsSmallBlock);
        Assert.False(block.ShowTagsAndGoals);

        block.Height = 44;
        Assert.True(block.IsCompact);
        Assert.False(block.ShowTagsAndGoals);
        Assert.False(block.ShowPeopleOrLocations);
        Assert.False(block.ShowNote);

        block.Height = 55;
        Assert.False(block.IsCompact);
        Assert.False(block.ShowTagsAndGoals);

        block.Height = 60;
        Assert.False(block.IsCompact);
        Assert.True(block.ShowTagsAndGoals);
        Assert.False(block.CanWrapTitle);

        block.Height = 76;
        Assert.True(block.CanWrapTitle);
        Assert.True(block.ShowTagsAndGoals);

        block.Height = 110;
        Assert.Equal(task.FullGoalChips.Count, block.GoalChips.Count);
        Assert.Equal("日常与健康", block.GoalChips[0].DisplayText);
        Assert.True(block.ShowTagsAndGoals);
        Assert.True(block.ShowPeopleOrLocations);
        Assert.True(block.ShowNote);
        Assert.True(block.NoteMaxHeight >= 15);
        Assert.Equal(0, (block.NoteMaxHeight - 1) % 14);

        var firedProps = new List<string?>();
        void OnBlockChanged(object? _, System.ComponentModel.PropertyChangedEventArgs e) => firedProps.Add(e.PropertyName);
        block.PropertyChanged += OnBlockChanged;
        block.Height = 111;
        block.Height = 112;
        block.Height = 113;
        block.PropertyChanged -= OnBlockChanged;
        Assert.Equal(3, firedProps.Count);
        Assert.All(firedProps, name => Assert.Equal(nameof(TimelineBlockVM.Height), name));

        block.Height = 160;
        Assert.True(block.ShowNote);
        Assert.True(block.NoteMaxHeight >= 29);

        block.SetGeometry(0, 110, deferLayout: false);
        var committedNoteMaxHeight = block.NoteMaxHeight;
        block.SetGeometry(0, 160, deferLayout: true);
        Assert.Equal(committedNoteMaxHeight, block.NoteMaxHeight);
        block.CommitDeferredLayout();
        Assert.True(block.NoteMaxHeight >= 29);

        Assert.Equal("配速控制 5:30\n注意拉伸小腿", block.NotePreview);
        Assert.Contains("备注：", block.BlockToolTip);

        block.Width = 74;
        Assert.Equal(44, block.ChipTextMaxWidth);

        var testDataDir = Path.Combine(Path.GetTempPath(), $"DayNewTimelineLayout_{Guid.NewGuid():N}");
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
                    Pump(200);

                    vm.Goals.Add(goal);
                    vm.Tags.Add(tag);
                    vm.Persons.Add(person);
                    vm.Locations.Add(location);

                    vm.OpenNewSchedule(DateTime.Today, 17 * 60 + 45, 19 * 60);
                    vm.Editor.Title = task.Title;
                    vm.Editor.Note = task.Note;
                    vm.SaveEditor();

                    var created = vm.AllSchedules.First(t => t.Title == task.Title);
                    created.Remind = "pre5,start";
                    created.Tags.Add(tag);
                    created.Goal = goal;
                    created.Persons.Add(person);
                    created.Locations.Add(location);
                    vm.RebuildTimeline();

                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Timeline);
                    ScrollToSchedule(window, vm, created);

                    Border? blockBorder = null;
                    Assert.True(
                        PumpUntil(() =>
                        {
                            blockBorder = FindVisualChildren<Border>(window)
                                .FirstOrDefault(b => Equals(b.Tag, "block")
                                    && b.DataContext is TimelineBlockVM blk
                                    && ReferenceEquals(blk.Task, created));
                            return blockBorder is not null && blockBorder.ActualWidth > 0 && blockBorder.ActualHeight > 0;
                        }, 2500),
                        "时间轴卡片未在预期时间内完成渲染");

                    window.UpdateLayout();
                    Pump(80);

                    var contentGrid = FindVisualChildren<Panel>(blockBorder!).First(g => g.Name == "blkContent");
                    var titleBlock = FindVisualChildren<TextBlock>(contentGrid).First(t => t.Name == "blkTitle");
                    var timeBlock = FindVisualChildren<TextBlock>(contentGrid).First(t => t.Name == "blkTime");
                    var bellBlock = FindVisualChildren<TextBlock>(contentGrid).First(t => t.Text == "\uEA8F");

                    Assert.Equal(Visibility.Visible, contentGrid.Visibility);
                    Assert.Equal(Visibility.Visible, titleBlock.Visibility);
                    Assert.Equal(Visibility.Visible, timeBlock.Visibility);
                    Assert.Equal(Visibility.Visible, bellBlock.Visibility);
                    Assert.True(bellBlock.ActualWidth > 0 && bellBlock.ActualHeight > 0);

                    var titlePos = titleBlock.TranslatePoint(new Point(0, 0), contentGrid);
                    var timePos = timeBlock.TranslatePoint(new Point(0, 0), contentGrid);
                    var bellPos = bellBlock.TranslatePoint(new Point(0, 0), contentGrid);

                    Assert.True(timePos.Y >= titlePos.Y + titleBlock.ActualHeight - 0.5);
                    Assert.True(bellPos.X >= timePos.X + timeBlock.ActualWidth - 0.5);
                    Assert.True(bellPos.X + bellBlock.ActualWidth <= contentGrid.ActualWidth + 0.5);
                    Assert.True(titleBlock.ActualWidth <= contentGrid.ActualWidth + 0.5);

                    var tagsGoalsPanel = FindVisualChildren<WrapPanel>(contentGrid)
                        .First(p => p.Visibility == Visibility.Visible);
                    var tagsPos = tagsGoalsPanel.TranslatePoint(new Point(0, 0), contentGrid);
                    Assert.True(tagsPos.Y >= timePos.Y + timeBlock.ActualHeight - 0.5);
                    Assert.True(tagsPos.Y + tagsGoalsPanel.ActualHeight <= contentGrid.ActualHeight + 0.5);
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
            try { Directory.Delete(testDataDir, true); } catch { }
        }
    }

    [Fact]
    public void TaskFailedStateIsMutuallyExclusiveWithDoneAndExitsOverdue()
    {
        var task = new TaskVM
        {
            Title = "健身",
            Due = DateTime.Today.AddDays(-1)
        };
        var tag = new TagVM("运动") { Color = DayStore.BrushFromHex("#10B981") };
        task.Tags.Add(tag);

        Assert.True(task.IsOverdue);
        Assert.False(task.IsEnded);
        Assert.True(task.HasActiveTagTheme);

        task.Done = true;
        Assert.True(task.Done);
        Assert.False(task.Failed);
        Assert.True(task.IsEnded);
        Assert.False(task.IsOverdue);
        Assert.False(task.HasActiveTagTheme);

        task.Failed = true;
        Assert.True(task.Failed);
        Assert.False(task.Done);
        Assert.True(task.IsEnded);
        Assert.False(task.IsOverdue);
        Assert.False(task.HasActiveTagTheme);

        task.Done = true;
        Assert.True(task.Done);
        Assert.False(task.Failed);

        task.Done = false;
        Assert.False(task.IsEnded);
        Assert.True(task.IsOverdue);
        Assert.True(task.HasActiveTagTheme);
    }

    [Fact]
    public void FailedScheduleExitsOverdueStaysInTodayAndDoesNotAdvanceRepeat()
    {
        var testDataDir = Path.Combine(Path.GetTempPath(), "daynew-failed-vm-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDataDir);
        var prevDir = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", testDataDir);

        try
        {
            WpfUiDispatcher.Value.Invoke(() =>
            {
                var vm = new MainViewModel();
                try
                {
                    // 1. 昨天逾期的重复日程标记失败：退出逾期，但不推进 Due
                    var yesterday = DateTime.Today.AddDays(-1);
                    vm.OpenNewSchedule(yesterday, 17 * 60, 18 * 60);
                    vm.Editor.Title = "昨天健身";
                    vm.Editor.Repeat = "每天";
                    vm.SaveEditor();

                    var overdueTask = vm.AllSchedules.First(t => t.Title == "昨天健身");
                    Assert.Contains(overdueTask, vm.OverdueLane.Items);

                    vm.SetFailed(overdueTask, true);
                    Assert.True(overdueTask.Failed);
                    Assert.False(overdueTask.Done);
                    Assert.Equal(yesterday, overdueTask.Due);
                    Assert.DoesNotContain(overdueTask, vm.OverdueLane.Items);
                    Assert.DoesNotContain(overdueTask, vm.LaneOfKind(LaneKind.Today).Items);

                    // 撤销后恢复为逾期待办
                    Assert.True(vm.CanUndo);
                    vm.Undo();
                    overdueTask = vm.AllSchedules.First(t => t.Title == "昨天健身");
                    Assert.False(overdueTask.Failed);
                    Assert.Contains(overdueTask, vm.OverdueLane.Items);

                    // 重做再次失败
                    Assert.True(vm.CanRedo);
                    vm.Redo();
                    overdueTask = vm.AllSchedules.First(t => t.Title == "昨天健身");
                    Assert.True(overdueTask.Failed);
                    Assert.DoesNotContain(overdueTask, vm.OverdueLane.Items);

                    // 2. 今天的逾期日程标记失败：留在「今天」档位，不再算逾期
                    var today = DateTime.Today;
                    vm.OpenNewDeadlineSchedule(today);
                    vm.Editor.Title = "今天健身";
                    vm.Editor.HasDueTime = true;
                    vm.Editor.DueTimeText = "00:01";
                    vm.SaveEditor();

                    var todayTask = vm.AllSchedules.First(t => t.Title == "今天健身");
                    Assert.Contains(todayTask, vm.OverdueLane.Items);

                    vm.SetFailed(todayTask, true);
                    Assert.DoesNotContain(todayTask, vm.OverdueLane.Items);
                    Assert.Contains(todayTask, vm.LaneOfKind(LaneKind.Today).Items);
                }
                finally
                {
                    vm.StopBackgroundTimers();
                }
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", prevDir);
            try { Directory.Delete(testDataDir, true); } catch { }
        }
    }

    [Fact]
    public void SharedUndoSnapshotsPreserveFieldClocksLinksAndDeletionHistory()
    {
        var store = new DayStore();
        var first = store.AddSchedule(s => s.Title = "原始");
        var second = store.AddSchedule(s => s.Title = "保留");
        first.Tags.Add(store.GetOrCreateTag("标签"));
        var initial = StoreFile.ToDto(store).Schedules[0];
        var undo = new UndoManager();
        var history = new CompletionLog();
        var before = undo.Capture(store);
        var exported = StoreFile.ToDto(store).Schedules[0];
        exported.TagIds.Clear();
        exported.FieldHlcs!.Clear();
        exported.Title = "外部改动";
        Assert.True(before.Matches(undo.Capture(store)));
        Assert.Equal(initial.Hlc, StoreFile.ToDto(store).Schedules[0].Hlc);

        first.Tags.Clear();
        first.Title = "修改";
        var after = undo.Capture(store);
        undo.Push("编辑", before, after);
        var changed = StoreFile.ToDto(store).Schedules[0];
        Assert.NotEqual(initial.FieldHlcs!["tags"], changed.FieldHlcs!["tags"]);
        Assert.Equal(initial.FieldHlcs["order"], changed.FieldHlcs["order"]);
        var saved = undo.Capture(store);
        Assert.False(after.Matches(saved));
        store.RemoveSchedule(first);
        undo.Push("删除", saved, undo.Capture(store));

        Assert.True(undo.TryUndo(store, history, out _));
        Assert.Empty(store.DeletedSchedules);
        Assert.Equal("修改", store.Schedules[0].Title);
        Assert.True(string.CompareOrdinal(store.Schedules[0].Hlc, changed.Hlc) > 0);
        Assert.True(undo.TryUndo(store, history, out _));
        Assert.Equal("原始", store.Schedules[0].Title);
        Assert.Equal(initial.FieldHlcs["tags"], store.Schedules[0].FieldHlcs["tags"]);
        Assert.Equal(initial.TagIds.Single(), Assert.Single(store.Schedules[0].Tags).Id);
        Assert.True(undo.TryRedo(store, history, out _));
        Assert.Empty(store.Schedules[0].Tags);
        Assert.True(undo.TryRedo(store, history, out _));
        Assert.Equal(second.Id, Assert.Single(store.Schedules).Id);
        Assert.Equal(first.Id, Assert.Single(store.DeletedSchedules).Id);
    }

    [Fact]
    public void StoreRoundTripAndSyncMergeConvergeDoneVsFailedByLatestHlc()
    {
        var store = new DayStore();
        var s = store.AddSchedule();
        s.Id = "sched-fail-1";
        s.Title = "跑步";
        s.Due = new DateTime(2026, 12, 7);
        s.Failed = true;

        var dto = StoreFile.ToDto(store);
        Assert.Single(dto.Schedules);
        Assert.True(dto.Schedules[0].Failed);
        Assert.False(dto.Schedules[0].Done);

        var restored = new DayStore();
        StoreFile.Apply(dto, restored);
        Assert.Single(restored.Schedules);
        Assert.True(restored.Schedules[0].Failed);
        Assert.False(restored.Schedules[0].Done);

        // 并发冲突测试：local 标为 Done（较早 HLC），remote 标为 Failed（较新 HLC）
        var local = new StoreDto
        {
            Schedules =
            [
                new ScheduleDto
                {
                    Id = "s1",
                    Title = "健身",
                    Done = true,
                    Failed = false,
                    Hlc = "000000000100-0001-devA",
                    FieldHlcs = new Dictionary<string, string>
                    {
                        ["done"] = "000000000100-0001-devA",
                        ["failed"] = "000000000050-0001-devA"
                    }
                }
            ]
        };

        var remote = new StoreDto
        {
            Schedules =
            [
                new ScheduleDto
                {
                    Id = "s1",
                    Title = "健身",
                    Done = false,
                    Failed = true,
                    Hlc = "000000000200-0001-devB",
                    FieldHlcs = new Dictionary<string, string>
                    {
                        ["done"] = "000000000050-0001-devB",
                        ["failed"] = "000000000200-0001-devB"
                    }
                }
            ]
        };

        var merged = SyncMergeEngine.MergeStore(local, remote, lastSyncedRemoteHlc: "");
        Assert.Single(merged.MergedDto.Schedules);
        var m = merged.MergedDto.Schedules[0];
        Assert.True(m.Failed);
        Assert.False(m.Done);
    }

    [Fact]
    public void FailedScheduleUiRenderingAndInteractionsWork()
    {
        var testDataDir = Path.Combine(Path.GetTempPath(), $"DayNewFailedUi_{Guid.NewGuid():N}");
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
                    window.Width = 1360;
                    window.Height = 820;
                    window.Show();
                    Pump(250);

                    // 1. 新建昨日逾期日程，切换到「逾期」页并用「失败」快捷按钮标为失败
                    vm.OpenNewSchedule(DateTime.Today.AddDays(-1), 17 * 60, 18 * 60);
                    vm.Editor.Title = "昨日逾期健身";
                    vm.SaveEditor();
                    var overdueTask = vm.AllSchedules.First(t => t.Title == "昨日逾期健身");
                    Assert.Contains(overdueTask, vm.OverdueLane.Items);

                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Overdue);
                    Pump(150);
                    window.UpdateLayout();

                    Border? overdueCard = null;
                    Assert.True(
                        PumpUntil(() =>
                        {
                            overdueCard = FindVisualChildren<Border>(window)
                                .FirstOrDefault(b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, overdueTask));
                            return overdueCard is not null && overdueCard.IsVisible;
                        }, 2000),
                        "逾期页卡片未渲染");

                    var failBtn = FindVisualChildren<Button>(overdueCard!)
                        .FirstOrDefault(b => Equals(b.Content, "失败"));
                    Assert.NotNull(failBtn);
                    Assert.Equal(Visibility.Visible, failBtn!.Visibility);

                    var overdueFailMethod = typeof(MainWindow).GetMethod(
                        "OverdueFail_Click",
                        BindingFlags.NonPublic | BindingFlags.Instance)!;
                    overdueFailMethod.Invoke(window, new object?[] { failBtn, new RoutedEventArgs() });
                    Pump(120);

                    Assert.True(overdueTask.Failed);
                    Assert.DoesNotContain(overdueTask, vm.OverdueLane.Items);

                    // 2. 新建今日带时段日程，通过编辑弹窗状态切换设为「已失败」
                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Overview);
                    Pump(120);
                    vm.OpenNewSchedule(DateTime.Today, 18 * 60, 19 * 60);
                    vm.Editor.Title = "今日健身计划";
                    vm.SaveEditor();
                    var todayTask = vm.AllSchedules.First(t => t.Title == "今日健身计划");

                    vm.OpenSchedule(todayTask);
                    Assert.True(vm.Editor.IsStatusPending);
                    vm.Editor.SetStatus(2);
                    Assert.True(vm.Editor.IsStatusFailed);
                    Assert.False(vm.Editor.IsStatusPending);
                    Assert.False(vm.Editor.IsStatusDone);
                    vm.SaveEditor();
                    Pump(150);
                    window.UpdateLayout();

                    Assert.True(todayTask.Failed);
                    Assert.False(todayTask.Done);
                    Assert.Contains(todayTask, vm.LaneOfKind(LaneKind.Today).Items);

                    // 验证概览卡片视觉元素：failedBadge、删除线、CheckDot 的叉号与红底
                    var todayCard = FindVisualChildren<Border>(window)
                        .First(b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, todayTask));
                    var failedBadge = FindVisualChildren<Border>(todayCard)
                        .First(b => b.Name == "failedBadge");
                    var titleText = FindVisualChildren<TextBlock>(todayCard)
                        .First(t => t.Name == "titleText");
                    var checkDot = FindVisualChildren<System.Windows.Controls.Primitives.ToggleButton>(todayCard).First();
                    checkDot.ApplyTemplate();
                    var crossPath = (System.Windows.Shapes.Path)checkDot.Template.FindName("cross", checkDot)!;
                    var failFill = (Border)checkDot.Template.FindName("failFill", checkDot)!;

                    Assert.Equal(Visibility.Visible, failedBadge.Visibility);
                    Assert.Contains(TextDecorations.Strikethrough[0], titleText.TextDecorations);
                    Assert.Equal(1.0, crossPath.Opacity);
                    Assert.Equal(1.0, failFill.Opacity);

                    // 导出概览页渲染截图供视觉审查
                    window.UpdateLayout();
                    Pump(120);
                    var previewDir = @"C:\Users\chife\.gemini\antigravity\brain\d8f5b7d9-6645-4216-851b-51dfb27b11f9\scratch";
                    Directory.CreateDirectory(previewDir);
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        (int)Math.Max(1, window.ActualWidth),
                        (int)Math.Max(1, window.ActualHeight),
                        96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    rtb.Render(window);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    using (var fs = File.Create(Path.Combine(previewDir, "failed-ui-preview.png")))
                        encoder.Save(fs);

                    // 3. 切换到「视图（时间轴）」页确认已失败时间轴块渲染与删除线
                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Timeline);
                    ScrollToSchedule(window, vm, todayTask);
                    Border? failedBlock = null;
                    Assert.True(
                        PumpUntil(() =>
                        {
                            failedBlock = FindVisualChildren<Border>(window)
                                .FirstOrDefault(b => Equals(b.Tag, "block")
                                    && b.DataContext is TimelineBlockVM blk
                                    && ReferenceEquals(blk.Task, todayTask));
                            return failedBlock is not null && failedBlock.ActualHeight > 0;
                        }, 2000),
                        "时间轴失败日程块未渲染");
                    window.UpdateLayout();
                    var blkTitle = FindVisualChildren<TextBlock>(failedBlock!).First(t => t.Name == "blkTitle");
                    Assert.Contains(TextDecorations.Strikethrough[0], blkTitle.TextDecorations);

                    // 4. 切换明/暗主题验证无异常
                    ThemeService.Toggle();
                    vm.RefreshTimelineBrushes();
                    Pump(80);
                    ThemeService.Toggle();
                    vm.RefreshTimelineBrushes();
                    Pump(80);

                    // 5. 切回概览页点击失败卡片的 CheckDot，直接恢复待办
                    vm.SelectedNav = vm.NavItems.First(n => n.Kind == PageKind.Overview);
                    Pump(120);
                    todayCard = FindVisualChildren<Border>(window)
                        .First(b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, todayTask));
                    checkDot = FindVisualChildren<System.Windows.Controls.Primitives.ToggleButton>(todayCard).First();
                    var checkClickMethod = typeof(MainWindow).GetMethod(
                        "Check_Click",
                        BindingFlags.NonPublic | BindingFlags.Instance)!;
                    checkClickMethod.Invoke(window, new object?[] { checkDot, new RoutedEventArgs() });
                    Pump(100);

                    Assert.False(todayTask.Failed);
                    Assert.False(todayTask.Done);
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

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T typed) yield return typed;
            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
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

    private static ScrollViewer ScrollToSchedule(MainWindow window, MainViewModel vm, TaskVM task)
    {
        var host = (ContentControl)window.FindName("TimelinePageHost")!;
        var body = (ScrollViewer)host.Template.FindName("BodyScroll", host)!;
        Assert.True(PumpUntil(() => body.ViewportHeight > 0));
        Pump(100);
        body.ScrollToHorizontalOffset((vm.TodayIndex - 1) * MainViewModel.DayWidth);
        var top = Math.Clamp(task.StartTime!.Value.TotalHours * vm.PxPerHourValue - 20, 0, body.ScrollableHeight);
        body.ScrollToVerticalOffset(top);
        Assert.True(PumpUntil(() => Math.Abs(body.VerticalOffset - top) < 1));
        return body;
    }

    [Fact]
    public void MinuteZoomKeepsOnlyNearbyBlocksAndTicksInTheVisualTree()
    {
        var previous = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        var directory = Path.Combine(Path.GetTempPath(), $"DayNewViewport_{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", directory);
        try
        {
            WpfUiDispatcher.Value.Invoke(() =>
            {
                var vm = new MainViewModel();
                var window = new MainWindow(vm, () => { }, () => { }, () => { });
                try
                {
                    window.Show();
                    vm.OpenNewSchedule(DateTime.Today, 1065, 1140);
                    vm.Editor.Title = "Viewport test";
                    vm.Editor.Note = string.Concat(Enumerable.Repeat("多行备注测试内容\n", 40));
                    vm.SaveEditor();
                    var task = vm.AllSchedules.Single(item => item.Title == "Viewport test");
                    vm.NavigateToTimeline();
                    vm.SetZoom(4);
                    var body = ScrollToSchedule(window, vm, task);
                    var day = vm.TimelineDays[vm.TodayIndex];
                    var block = day.Blocks.Single(item => item.Task == task);
                    Assert.True(PumpUntil(() => day.VisibleBlocks.Contains(block)));
                    Assert.InRange(vm.TimelineHours.Count, 1, (int)Math.Ceiling(body.ViewportHeight * 60 / vm.PxPerHourValue) + 5);
                    Assert.Contains(vm.TimelineHours, tick => Math.Abs(tick.Top - block.Top) < 0.01);
                    body.ScrollToTop();
                    Assert.True(PumpUntil(() => !day.VisibleBlocks.Contains(block)));
                    Assert.Contains(block, day.Blocks);
                    body.ScrollToVerticalOffset(block.Top - 20);
                    Assert.True(PumpUntil(() => day.VisibleBlocks.Contains(block)));
                    var card = FindVisualChildren<TimelineCard>(window).Single(item => item.DataContext == block);
                    var peer = UIElementAutomationPeer.CreatePeerForElement(card)!;
                    Assert.Contains(task.Title, peer.GetName());
                    Assert.Contains("多行备注", peer.GetHelpText());
                    Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
                    Assert.True(PumpUntil(() => vm.IsEditorOpen));
                    Assert.Same(task, vm.Editor.Task);
                    vm.CloseEditor();
                    body.ScrollToLeftEnd();
                    Assert.True(PumpUntil(() => day.VisibleBlocks.Count == 0));
                    Assert.True(vm.TimelineHours.Min(tick => tick.Top) <= body.VerticalOffset);
                    var overview = (PageSurface)window.FindName("PageOverview")!;
                    var timeline = (PageSurface)window.FindName("PageTimeline")!;
                    var overviewPeer = UIElementAutomationPeer.CreatePeerForElement(overview)!;
                    var timelinePeer = UIElementAutomationPeer.CreatePeerForElement(timeline)!;
                    Assert.Null(overviewPeer.GetChildren());
                    Assert.NotEmpty(timelinePeer.GetChildren());
                    vm.SelectedNav = vm.NavItems.First(item => item.Kind == PageKind.Overview);
                    Pump(300);
                    Assert.NotEmpty(overviewPeer.GetChildren());
                    Assert.Null(timelinePeer.GetChildren());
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
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", previous);
        }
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
