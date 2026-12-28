using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using DayNew.Core;
using DayNew.Services;
using DayNew.ViewModels;

namespace DayNew.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Action _onHideToTray;
    private readonly Action _onExitApp;
    private readonly Action _onTestNotify;
    private readonly Action? _onToggleFocusMini;
    private readonly Action? _onWindowPlacementChanged;
    private readonly Rect? _savedBounds;
    private readonly WindowState? _savedState;
    private bool _allowExit;
    private bool _closingToTray;
    private bool _hasCentered;
    private bool _cleanedUp;
    private bool _syncingPasswordBox;
    private bool _isFocusDurationOpen;
    private TaskVM? _pendingFocusTask;

    private Point _pressPoint;
    private TaskVM? _pressedTask;
    private Border? _pressedCard;
    private Border? _pressedTagCard;
    private TagRowVM? _pressedTagRow;
    private Border? _pressedPersonCard;
    private PersonRowVM? _pressedPersonRow;
    private Border? _pressedLocationCard;
    private LocationRowVM? _pressedLocationRow;
    private Border? _pressedGoalPageCard;
    private GoalVM? _pressedGoalPageItem;
    private GoalVM? _pressedGoal;
    private TimelineBlockVM? _pressedBlock;
    private FrameworkElement? _pressedBlockElement;
    private bool _draggingBlock;
    private Border? _blockGhost;
    private int _blockDay;
    private int _blockMinutes;
    private double _blockGrabOffsetY;
    private bool _timelineScrolled;

    // 快捷日程预设卡片拖到时间轴直接落盘建日程
    private SchedulePresetVM? _pressedPreset;
    private FrameworkElement? _pressedPresetElement;
    private bool _draggingPreset;
    private Border? _presetGhost;
    private bool _presetGhostPlaced;
    private bool _presetGhostInBody;
    private int _presetDay;
    private int _presetMinutes;

    // 在时间轴空白处拖一段（或单击红线附近） = 新建日程
    private bool _creating;
    private int _createDay;
    private int _createAnchorMinutes;
    private bool _createAnchorSnappedToNow;
    private Border? _createGhost;
    private const double RedLineSnapPx = 10.0;
    private bool _dragging;
    private Border? _ghost;
    private LaneVM? _hoverLane;
    private GoalVM? _hoverGoal;
    private QuadrantVM? _hoverQuadrant;

    // 拖拽时给其它卡片开缝（手机桌面拖图标那种手感）：元素 → 要挪到多少像素
    private ItemsControl? _gapItems;
    private readonly Dictionary<FrameworkElement, double> _gapTargets = new();

    /// <summary>双击命中的那条日程：按下时记下，松手时开弹窗。</summary>
    private TaskVM? _pendingOpen;

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(1800) };
    private readonly DispatcherTimer _nowLineTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _saveBoundsTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int _toastSeq;
    private bool _blockGhostPlaced;

    private readonly DispatcherTimer _expandTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private TaskVM? _pendingExpandTask;
    private bool _clickedPageBlank;

    private EventHandler? _scrollAnimHandler;
    private DateTime _scrollAnimStart;
    private double _scrollFromH, _scrollToH, _scrollFromV, _scrollToV;
    private bool _wheelScrolling;
    private bool _wheelScrollActiveH, _wheelScrollActiveV;
    private long _wheelScrollLastTick;
    private bool _adjustingTimelineWindow;
    private readonly TouchpadWheelDetector _touchpadDetector = new();
    private DateTime _timelineEdgeBounceTime;
    private double _timelineEdgeBounceTargetY;
    private bool _timelineEdgeBounceTop;
    private EventHandler? _timelineEdgeBounceHandler;

    private EventHandler? _tagDetailScrollAnimHandler;
    private DateTime _tagDetailScrollAnimStart;
    private double _tagDetailScrollFromH, _tagDetailScrollToH;
    private readonly SmoothScrollController _smoothScroller = new();
    private bool _isGoalTreeFullscreen;
    private int _goalTreeFsAnimSeq;

    // 目标树编辑器画布平滑惯性平移（H/V 分轴独立）
    private EventHandler? _treePanRenderHandler;
    private double _treePanTargetX, _treePanTargetY;
    private bool _treePanActiveX, _treePanActiveY;
    private double _treePanVelX, _treePanVelY;
    private double _treePanPrevMouseX, _treePanPrevMouseY;
    private long _treePanLastSampleTick;
    private long _treePanLastFrameTick;
    private bool _treePanCoastMode;

    // 视图平滑缩放（Alt+滚轮 / 档位按钮）
    private EventHandler? _zoomAnimHandler;
    private DateTime _zoomAnimLastTick;
    private double _zoomTargetPx;
    private double _zoomAnchorHours;
    private double _zoomAnchorViewportY;

    // 视图画布自由拖动（右键拖动 / 空格+左键拖动）
    private bool _spacePanKeyDown;
    private bool _panning;
    private bool _panWithRightButton;
    private Point _panStartPoint;
    private double _panStartH, _panStartV;

    // 视图日程块上下边缘调整时间（5 分钟为单位）
    private TimelineBlockVM? _resizeCandidateBlock;
    private bool _resizeTopEdge;
    private bool _resizingBlock;
    private int _resizeOrigStartMin, _resizeOrigEndMin;
    private int _resizeMinBound, _resizeMaxBound;
    private int _resizeCurrentStartMin, _resizeCurrentEndMin;
    private Border? _resizePill;

    // 目标导图画布交互（卡片内画布 / 结构编辑弹窗 / 目标树多选弹窗共用一套平移状态）
    private enum GoalCanvasTarget { None, Card, TreeEditor, Picker }
    private GoalCanvasTarget _goalPanTarget;
    private GoalVM? _goalPanCard;
    private bool _goalPanRightButton;
    private Point _goalPanStartPoint;
    private double _goalPanStartX, _goalPanStartY;

    // 目标卡片节点悬停信息防闪烁延时隐藏
    private readonly DispatcherTimer _goalHoverHideTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private GoalVM? _hoveredGoalCard;
    private bool _hoveringGoalPopover;

    // 目标树结构编辑器节点拖动 / 点击选择 / 四边拖拽连线 / 连线悬停防闪烁
    private GoalNodeVM? _pressedEditorNode;
    private bool _draggingEditorNode;
    private double _editorNodeStartX, _editorNodeStartY;
    private bool _draggingEditorPort;
    private readonly DispatcherTimer _edgeHoverHideTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private GoalEdgeVM? _hoveredEditorEdge;
    private bool _hoveringEdgeHit;
    private bool _hoveringEdgeOverlay;

    // 目标页大卡片内节点自由拖动
    private GoalNodeVM? _pressedCardGoalNode;
    private bool _draggingCardGoalNode;
    private double _cardNodeStartX, _cardNodeStartY;

    // 目标树多选弹窗节点点击
    private GoalNodeVM? _pressedPickerNode;

    // 卡片 / 标签就地编辑的撤销前快照
    private UndoManager.Snapshot? _inlineEditBeforeSnapshot;
    private string _inlineEditLabel = "编辑名称";
    private string? _inlineEditOriginalName;
    private TagVM? _colorPickerTag;

    public MainWindow(
        MainViewModel vm,
        Action onHideToTray,
        Action onExitApp,
        Action onTestNotify,
        Action? onToggleFocusMini = null,
        Rect? savedBounds = null,
        WindowState? savedState = null,
        Action? onWindowPlacementChanged = null)
    {
        _vm = vm;
        _onHideToTray = onHideToTray;
        _onExitApp = onExitApp;
        _onTestNotify = onTestNotify;
        _onToggleFocusMini = onToggleFocusMini;
        _savedBounds = savedBounds;
        _savedState = savedState;
        _onWindowPlacementChanged = onWindowPlacementChanged;

        InitializeComponent();
        if (_savedBounds is { } initialBounds && initialBounds.Width > 0 && initialBounds.Height > 0)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            ApplySavedBounds(initialBounds);
        }
        DataContext = _vm;
        EnsurePageTemplateLoaded(_vm.SelectedNav.Kind);
        ApplyThemeIcon();
        UpdateMaxIcon();

        PreviewMouseLeftButtonDown += OnPreviewDown;
        PreviewMouseMove += OnPreviewMove;
        PreviewMouseLeftButtonUp += OnPreviewUp;
        PreviewMouseRightButtonDown += OnPreviewRightDown;
        PreviewMouseRightButtonUp += OnPreviewRightUp;
        PreviewMouseWheel += OnWindowPreviewMouseWheel;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        Deactivated += OnWindowDeactivated;
        LostMouseCapture += OnWindowLostMouseCapture;
        StateChanged += OnWindowStateChangedEvent;
        LocationChanged += OnWindowLocationChanged;
        SizeChanged += OnWindowSizeChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        // 不依赖 WindowStartupLocation：在多屏 / 高 DPI 下它会把窗口丢到屏幕外；首开居中或恢复上次位置
        Loaded += OnWindowLoaded;

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.Focus.PropertyChanged += OnFocusPropertyChanged;
        _vm.DeadlinePicker.PropertyChanged += OnDeadlinePickerPropertyChanged;
        _vm.ToastRequested += ShowToast;
        _vm.TaskTouched += OnTaskTouched;
        ThemeService.ThemeChanged += OnThemeChanged;
        _toastTimer.Tick += OnToastTimerTick;
        _expandTimer.Tick += OnExpandTimerTick;
        _goalHoverHideTimer.Tick += OnGoalHoverHideTimerTick;
        _edgeHoverHideTimer.Tick += OnEdgeHoverHideTimerTick;
        _nowLineTimer.Tick += OnNowLineTimerTick;
        _saveBoundsTimer.Tick += OnSaveBoundsTimerTick;
        _nowLineTimer.Start();
        _vm.RefreshCurrentTime();
        UpdateFocusStatusBrushes();

        NavHost.SelectionChanged += OnNavHostSelectionChanged;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => CancelActiveInteractions();

    private void OnWindowLostMouseCapture(object? sender, MouseEventArgs e)
    {
        if (_dragging || _draggingBlock || _draggingPreset || _panning || _resizingBlock || _goalPanTarget != GoalCanvasTarget.None || _draggingEditorNode || _draggingEditorPort || _draggingCardGoalNode)
            CancelActiveInteractions();
    }

    private void OnWindowStateChangedEvent(object? sender, EventArgs e)
    {
        OnWindowStateChanged();
        ScheduleSaveWindowBounds();
    }

    private void OnWindowLocationChanged(object? sender, EventArgs e) => ScheduleSaveWindowBounds();

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            UpdateMaximizedLayout();
        else if (RootLayout.Margin != default)
            RootLayout.Margin = new Thickness(0);

        ScheduleSaveWindowBounds();
    }

    private void ScheduleSaveWindowBounds()
    {
        if (!_hasCentered || _cleanedUp || _closingToTray || _allowExit) return;
        _saveBoundsTimer.Stop();
        _saveBoundsTimer.Start();
    }

    private void OnSaveBoundsTimerTick(object? sender, EventArgs e)
    {
        _saveBoundsTimer.Stop();
        if (_cleanedUp || _closingToTray || _allowExit) return;
        _onWindowPlacementChanged?.Invoke();
    }

    private void ApplySavedBounds(Rect b)
    {
        var workArea = SystemParameters.WorkArea;
        var virtualArea = new Rect(
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);

        var width = Math.Max(MinWidth, b.Width);
        var height = Math.Max(MinHeight, b.Height);

        if (virtualArea.Width > 0 && virtualArea.Height > 0)
        {
            var titleBar = new Rect(b.Left, b.Top, width, Math.Min(40, height));
            var intersection = Rect.Intersect(titleBar, virtualArea);
            var onScreen = !intersection.IsEmpty
                           && intersection.Width >= 120
                           && intersection.Height >= 20
                           && b.Top >= virtualArea.Top - 16;

            if (onScreen)
            {
                var insidePrimary = b.Left >= workArea.Left - 8
                                    && b.Top >= workArea.Top - 8
                                    && b.Left + width <= workArea.Right + 8
                                    && b.Top + height <= workArea.Bottom + 8;

                if (insidePrimary && workArea.Width > 0 && workArea.Height > 0)
                {
                    Width = Math.Min(width, Math.Max(MinWidth, workArea.Width));
                    Height = Math.Min(height, Math.Max(MinHeight, workArea.Height));
                    Left = Math.Clamp(b.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - Width));
                    Top = Math.Clamp(b.Top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - Height));
                }
                else
                {
                    Width = Math.Min(width, Math.Max(MinWidth, virtualArea.Width));
                    Height = Math.Min(height, Math.Max(MinHeight, virtualArea.Height));
                    Left = b.Left;
                    Top = b.Top;
                }
                return;
            }
        }

        if (workArea.Width > 0 && workArea.Height > 0)
        {
            Width = Math.Min(width, Math.Max(MinWidth, workArea.Width));
            Height = Math.Min(height, Math.Max(MinHeight, workArea.Height));
            Left = Math.Clamp(b.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - Width));
            Top = Math.Clamp(b.Top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - Height));
        }
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_hasCentered) return;
        _hasCentered = true;
        if (_savedBounds is { } b && b.Width > 0 && b.Height > 0)
        {
            if (_savedState == WindowState.Maximized)
                WindowState = WindowState.Maximized;
        }
        else
        {
            CenterOnScreen();
            if (_savedState == WindowState.Maximized)
                WindowState = WindowState.Maximized;
        }

        UpdateMaximizedLayout();

        if (_vm.IsTimeline && !_timelineScrolled)
        {
            _timelineScrolled = true;
            Dispatcher.BeginInvoke(new Action(ScrollToToday), DispatcherPriority.Loaded);
        }

        // 首帧展示后在后台静默预热时间轴和搜索框模板，消除首次切换或 Ctrl+K 的实例化卡顿
        Dispatcher.BeginInvoke(new Action(PrewarmDeferredTemplates), DispatcherPriority.Background);
    }

    private void PrewarmDeferredTemplates()
    {
        if (_cleanedUp) return;

        if (!_vm.IsTimeline)
        {
            EnsurePageTemplateLoaded(PageKind.Timeline);
            _vm.RefreshTimelineBrushes();
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_cleanedUp) return;
            EnsureTemplateLoaded(SearchBodyHost, "SearchBodyTemplate");
            EnsureTemplateLoaded(GoalTreeEditorBodyHost, "GoalTreeEditorBodyTemplate");
            EnsureTemplateLoaded(EditorBodyHost, "EditorBodyTemplate");
            PrewarmDetailColumns();
        }), DispatcherPriority.ContextIdle);
    }

    private void PrewarmDetailColumns()
    {
        if (_cleanedUp || _vm.IsTagDetailOpen || _vm.TagDetailDays.Count != 0 || (!_vm.IsTags && !_vm.IsGoals)) return;
        _vm.PrepareDetailDays();
        EnsureTemplateLoaded(TagDetailBodyHost, "TagDetailBodyTemplate");
        TagDetailDialog.Measure(new Size(TagDetailDialog.Width, TagDetailDialog.Height));
    }

    private void EnsureTemplateLoaded(ContentControl host, string templateKey)
    {
        var desired = (ControlTemplate)FindResource(templateKey);
        if (ReferenceEquals(host.Template, desired)) return;
        host.Template = desired;
        host.ApplyTemplate();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        DetachWindowResources();
        if (_allowExit) _onExitApp();
    }

    private void OnToastTimerTick(object? sender, EventArgs e) => HideToast();
    private void OnExpandTimerTick(object? sender, EventArgs e) => CommitPendingExpand();

    private void OnGoalHoverHideTimerTick(object? sender, EventArgs e)
    {
        _goalHoverHideTimer.Stop();
        if (!_hoveringGoalPopover)
        {
            _hoveredGoalCard?.ClearHoverNode();
            _hoveredGoalCard = null;
        }
    }

    private void OnEdgeHoverHideTimerTick(object? sender, EventArgs e)
    {
        _edgeHoverHideTimer.Stop();
        if (!_hoveringEdgeHit && !_hoveringEdgeOverlay && _hoveredEditorEdge is not null && !_hoveredEditorEdge.IsEditingLabel)
        {
            _hoveredEditorEdge.IsHovered = false;
            _hoveredEditorEdge = null;
        }
    }

    private void OnNowLineTimerTick(object? sender, EventArgs e) => _vm.RefreshCurrentTime();

    private void OnNavHostSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        EnsurePageTemplateLoaded(_vm.SelectedNav.Kind);
        CancelPendingExpand();
        AnimateActivePage();
        if (_vm.IsTags || _vm.IsGoals)
            Dispatcher.BeginInvoke(new Action(PrewarmDetailColumns), DispatcherPriority.ContextIdle);

        if (!_vm.IsTimeline || _timelineScrolled) return;
        _timelineScrolled = true;
        Dispatcher.BeginInvoke(new Action(ScrollToToday), DispatcherPriority.Loaded);
    }

    private void EnsurePageTemplateLoaded(PageKind kind)
    {
        (ContentControl host, string templateKey) = kind switch
        {
            PageKind.Timeline => (TimelinePageHost, "TimelinePageTemplate"),
            PageKind.Goals => (GoalsPageHost, "GoalsPageTemplate"),
            PageKind.Tags => (TagsPageHost, "TagsPageTemplate"),
            PageKind.Eisenhower => (EisenhowerPageHost, "EisenhowerPageTemplate"),
            PageKind.Focus => (FocusPageHost, "FocusPageTemplate"),
            PageKind.Deadlines => (DeadlinesPageHost, "DeadlinesPageTemplate"),
            PageKind.Future => (FuturePageHost, "FuturePageTemplate"),
            PageKind.Overdue => (OverduePageHost, "OverduePageTemplate"),
            _ => default
        };

        if (host is null || string.IsNullOrEmpty(templateKey)) return;
        var desired = (ControlTemplate)FindResource(templateKey);
        if (ReferenceEquals(host.Template, desired)) return;
        host.Template = desired;
        host.ApplyTemplate();
        if (kind == PageKind.Focus) UpdateFocusStatusBrushes();
    }

    private static T? FindTemplateChild<T>(ContentControl host, string name) where T : class
        => host.Template?.FindName(name, host) as T;

    private ScrollViewer? BodyScroll => FindTemplateChild<ScrollViewer>(TimelinePageHost, "BodyScroll");
    private ScrollViewer? HeaderScroll => FindTemplateChild<ScrollViewer>(TimelinePageHost, "HeaderScroll");
    private ScrollViewer? GutterScroll => FindTemplateChild<ScrollViewer>(TimelinePageHost, "GutterScroll");
    private ItemsControl? DaysHost => FindTemplateChild<ItemsControl>(TimelinePageHost, "DaysHost");
    private ScrollViewer? PresetsScroll => FindTemplateChild<ScrollViewer>(TimelinePageHost, "PresetsScroll");
    private Border? TimelineTopEdgeHint => FindTemplateChild<Border>(TimelinePageHost, "TimelineTopEdgeHint");
    private Border? TimelineBottomEdgeHint => FindTemplateChild<Border>(TimelinePageHost, "TimelineBottomEdgeHint");
    private TranslateTransform? TimelineOverscrollTransform => FindTemplateChild<TranslateTransform>(TimelinePageHost, "TimelineOverscrollTransform");
    private ItemsControl? QuadrantsHost => FindTemplateChild<ItemsControl>(EisenhowerPageHost, "QuadrantsHost");
    private ItemsControl? DeadlinesHost => FindTemplateChild<ItemsControl>(DeadlinesPageHost, "DeadlinesHost");
    private ItemsControl? FutureHost => FindTemplateChild<ItemsControl>(FuturePageHost, "FutureHost");
    private ItemsControl? OverdueHost => FindTemplateChild<ItemsControl>(OverduePageHost, "OverdueHost");
    private ScrollViewer? TagDetailScroll => TagDetailDaysHost is { } host
        ? host.Template?.FindName("TagDetailScroll", host) as ScrollViewer : null;
    private ItemsControl? TagDetailDaysHost => FindTemplateChild<ItemsControl>(TagDetailBodyHost, "TagDetailDaysHost");
    private TextBox? EditorTitle => FindTemplateChild<TextBox>(EditorBodyHost, "EditorTitle");
    private TextBox? SearchInputBox => FindTemplateChild<TextBox>(SearchBodyHost, "SearchInputBox");
    private PasswordBox? WebDavPasswordBox => FindTemplateChild<PasswordBox>(SettingsBodyHost, "WebDavPasswordBox");
    private PasswordBox? S3SecretBox => FindTemplateChild<PasswordBox>(SettingsBodyHost, "S3SecretBox");
    private TextBox? PresetTitleBox => FindTemplateChild<TextBox>(PresetManagerBodyHost, "PresetTitleBox");
    private Button? TreeEditorFullscreenBtn => FindTemplateChild<Button>(GoalTreeEditorBodyHost, "TreeEditorFullscreenBtn");
    private Border? TreeEditorViewport => FindTemplateChild<Border>(GoalTreeEditorBodyHost, "TreeEditorViewport");
    private Border? TreeEditorConnectMenu => FindTemplateChild<Border>(GoalTreeEditorBodyHost, "TreeEditorConnectMenu");
    private Border? GoalPickerViewport => FindTemplateChild<Border>(GoalPickerBodyHost, "GoalPickerViewport");
    private Ellipse? FocusHeroDot => FindTemplateChild<Ellipse>(FocusPageHost, "heroDot");
    private Border? FocusHeroProgressFill => FindTemplateChild<Border>(FocusPageHost, "heroProgressFill");
    private TextBox? FreeFocusTitleInput => FindTemplateChild<TextBox>(FocusPageHost, "FreeFocusTitleInput");

    private void OnFocusPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FocusTimerVM.StatusKind) or nameof(FocusTimerVM.IsOvertime) or nameof(FocusTimerVM.IsPaused))
            UpdateFocusStatusBrushes();
    }

    private void UpdateFocusStatusBrushes()
    {
        var key = _vm.Focus.StatusKind switch
        {
            "overtime" => "Danger",
            "paused" => "Warning",
            "break" => "Success",
            "idle" => "TextDisabled",
            _ => "Accent"
        };

        focusBarDot?.SetResourceReference(Shape.FillProperty, key);
        focusBarFill?.SetResourceReference(Border.BackgroundProperty, _vm.Focus.IsOvertime ? "Danger" : key);
        FocusHeroDot?.SetResourceReference(Shape.FillProperty, key);
        FocusHeroProgressFill?.SetResourceReference(Border.BackgroundProperty, _vm.Focus.IsOvertime ? "Danger" : key);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsEditorOpen))
        {
            AnimateModalVisibility(EditorLayer, EditorScrim, EditorDialog,
                EditorBodyHost, "EditorBodyTemplate",
                _vm.IsEditorOpen, () => _vm.IsEditorOpen, keepTemplate: true);
            if (_vm.IsEditorOpen)
                FindTemplateChild<ScrollViewer>(EditorBodyHost, "EditorFormScroll")?.ScrollToTop();
        }
        else if (e.PropertyName == nameof(MainViewModel.IsSettingsOpen))
        {
            AnimateModalVisibility(SettingsLayer, SettingsScrim, SettingsDialog,
                SettingsBodyHost, "SettingsBodyTemplate",
                _vm.IsSettingsOpen, () => _vm.IsSettingsOpen);
            if (_vm.IsSettingsOpen)
            {
                SyncWebDavPasswordBox();
                SyncS3SecretBox();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.IsImportConfirmOpen))
            AnimateModalVisibility(ImportConfirmLayer, ImportConfirmScrim, ImportConfirmDialog,
                ImportConfirmBodyHost, "ImportConfirmBodyTemplate",
                _vm.IsImportConfirmOpen, () => _vm.IsImportConfirmOpen);
        else if (e.PropertyName == nameof(MainViewModel.IsExportDialogOpen))
            AnimateModalVisibility(ExportDialogLayer, ExportDialogScrim, ExportDialogDialog,
                ExportDialogBodyHost, "ExportDialogBodyTemplate",
                _vm.IsExportDialogOpen, () => _vm.IsExportDialogOpen);
        else if (e.PropertyName == nameof(MainViewModel.IsPresetManagerOpen))
            AnimateModalVisibility(PresetManagerLayer, PresetManagerScrim, PresetManagerDialog,
                PresetManagerBodyHost, "PresetManagerBodyTemplate",
                _vm.IsPresetManagerOpen, () => _vm.IsPresetManagerOpen);
        else if (e.PropertyName == nameof(MainViewModel.IsTagDetailOpen))
        {
            StopTagDetailScrollAnimation();
            AnimateModalVisibility(TagDetailLayer, TagDetailScrim, TagDetailDialog,
                TagDetailBodyHost, "TagDetailBodyTemplate",
                _vm.IsTagDetailOpen, () => _vm.IsTagDetailOpen, keepTemplate: true);
            if (_vm.IsTagDetailOpen)
            {
                TagDetailDaysHost?.ApplyTemplate();
                ScrollTagDetailToToday(animate: false);
            }
            else if (TagDetailScroll is { } scroll) _smoothScroller.Stop(scroll);
        }
        else if (e.PropertyName == nameof(MainViewModel.IsGoalTreeEditorOpen))
        {
            if (_vm.IsGoalTreeEditorOpen)
            {
                SetGoalTreeFullscreen(false, animate: false);
                AnimateModalVisibility(GoalTreeEditorLayer, GoalTreeEditorScrim, GoalTreeEditorDialog,
                    GoalTreeEditorBodyHost, "GoalTreeEditorBodyTemplate",
                    true, () => _vm.IsGoalTreeEditorOpen, keepTemplate: true);
                UpdateTreeEditorFullscreenButtonVisual();
            }
            else
            {
                StopTreePanAnimation();
                AnimateModalVisibility(GoalTreeEditorLayer, GoalTreeEditorScrim, GoalTreeEditorDialog,
                    GoalTreeEditorBodyHost, "GoalTreeEditorBodyTemplate",
                    false, () => _vm.IsGoalTreeEditorOpen, keepTemplate: true, onClosed: () =>
                    {
                        SetGoalTreeFullscreen(false, animate: false);
                        _vm.FinalizeGoalTreeEditorClosed();
                    });
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.IsGoalPickerOpen))
            AnimateModalVisibility(GoalPickerLayer, GoalPickerScrim, GoalPickerDialog,
                GoalPickerBodyHost, "GoalPickerBodyTemplate",
                _vm.IsGoalPickerOpen, () => _vm.IsGoalPickerOpen);
        else if (e.PropertyName == nameof(MainViewModel.IsSearchOpen))
        {
            AnimateModalVisibility(SearchLayer, SearchScrim, SearchDialog,
                SearchBodyHost, "SearchBodyTemplate",
                _vm.IsSearchOpen, () => _vm.IsSearchOpen, keepTemplate: true);
            if (_vm.IsSearchOpen)
                FindTemplateChild<ScrollViewer>(SearchBodyHost, "SearchResultsScroll")?.ScrollToTop();
        }
    }

    private void OnDeadlinePickerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DeadlinePickerVM.IsOpen))
            AnimateModalVisibility(DeadlinePickerLayer, DeadlinePickerScrim, DeadlinePickerDialog,
                DeadlinePickerBodyHost, "DeadlinePickerBodyTemplate",
                _vm.DeadlinePicker.IsOpen, () => _vm.DeadlinePicker.IsOpen);
    }

    // ==================== 标题栏 ====================

    // 最大化时 Windows 会把 SingleBorderWindow 的缩放边框推到屏幕工作区外，
    // 这里按窗口外接矩形相对显示器工作区的溢出量内缩 RootLayout.Margin，避免底部滚动条和状态栏被切掉。
    private const int WmSysCommand = 0x0112;
    private const int ScKeyMenu = 0xF100;
    private const int WmSettingChange = 0x001A;
    private const int WmMouseHWheel = 0x020E;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const int WmNcLButtonDblClk = 0x00A3;
    private const int HtCaption = 2;
    private const int MonitorDefaultToNearest = 2;
    private const int SmCxSizeFrame = 32;
    private const int SmCySizeFrame = 33;
    private const int SmCxPaddedBorder = 92;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private const uint RdwInvalidate = 0x0001;
    private const uint RdwAllChildren = 0x0080;
    private const uint RdwUpdateNow = 0x0100;
    private const uint RdwFrame = 0x0400;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WindowHook);
        ApplyDwmWindowTheme();
    }

    private IntPtr WindowHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmSettingChange)
        {
            var area = lParam != IntPtr.Zero ? Marshal.PtrToStringUni(lParam) : null;
            if (area is null || string.Equals(area, "ImmersiveColorSet", StringComparison.OrdinalIgnoreCase))
                ThemeService.HandleSystemThemeChanged();
        }

        if (msg == App.WmShowMainWindow)
        {
            ShowFromTray();
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WmSysCommand && (wParam.ToInt64() & 0xFFF0) == ScKeyMenu)
        {
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WmNcLButtonDblClk && wParam.ToInt64() == HtCaption && ResizeMode != ResizeMode.NoResize)
        {
            if (_vm.IsGoalTreeEditorOpen && _isGoalTreeFullscreen)
            {
                handled = true;
                return IntPtr.Zero;
            }
            ToggleMaximizeRestore();
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WmMouseHWheel)
        {
            var delta = unchecked((short)((wParam.ToInt64() >> 16) & 0xFFFF));
            if (delta != 0 && HandleHorizontalWheel(delta))
            {
                handled = true;
                return IntPtr.Zero;
            }
            return IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    private bool IsTouchpadWheel(int delta) => _touchpadDetector.ObserveVerticalWheel(delta);

    private bool IsTouchpadHorizontalWheel(int delta) => _touchpadDetector.ObserveHorizontalWheel(delta);

    private static DependencyObject? GetParentNode(DependencyObject d)
        => d is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(d)
            : LogicalTreeHelper.GetParent(d);

    private static ScrollViewer? FindScrollableAncestor(
        DependencyObject? origin,
        bool horizontal,
        int offsetDelta,
        ScrollViewer? stopAt = null)
    {
        var d = origin;
        while (d is not null)
        {
            if (stopAt is not null && ReferenceEquals(d, stopAt))
                return null;

            if (d is System.Windows.Controls.Primitives.TextBoxBase tb &&
                tb.Template?.FindName("PART_ContentHost", tb) is ScrollViewer tbHost)
            {
                if (horizontal)
                {
                    if (tbHost.ScrollableWidth > 0 &&
                        ((offsetDelta > 0 && tbHost.HorizontalOffset < tbHost.ScrollableWidth - 0.5) ||
                         (offsetDelta < 0 && tbHost.HorizontalOffset > 0.5)))
                    {
                        return tbHost;
                    }
                }
                else
                {
                    if (tbHost.ScrollableHeight > 0 &&
                        ((offsetDelta > 0 && tbHost.VerticalOffset < tbHost.ScrollableHeight - 0.5) ||
                         (offsetDelta < 0 && tbHost.VerticalOffset > 0.5)))
                    {
                        return tbHost;
                    }
                }
            }

            if (d is ScrollViewer sv)
            {
                if (horizontal)
                {
                    if (sv.ScrollableWidth > 0 &&
                        ((offsetDelta > 0 && sv.HorizontalOffset < sv.ScrollableWidth - 0.5) ||
                         (offsetDelta < 0 && sv.HorizontalOffset > 0.5)))
                    {
                        return sv;
                    }
                }
                else
                {
                    if (sv.ScrollableHeight > 0 &&
                        ((offsetDelta > 0 && sv.VerticalOffset < sv.ScrollableHeight - 0.5) ||
                         (offsetDelta < 0 && sv.VerticalOffset > 0.5)))
                    {
                        return sv;
                    }
                }
            }

            d = GetParentNode(d);
        }

        return null;
    }

    private void OnWindowPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0) return;

        var mods = Keyboard.Modifiers;
        var pos = e.GetPosition(this);
        var hasAnyOverlay = _isFocusDurationOpen || _vm.DeadlinePicker.IsOpen || _vm.IsSearchOpen ||
                            _vm.IsEditorOpen || _vm.IsExportDialogOpen || _vm.IsImportConfirmOpen || _vm.IsSettingsOpen ||
                            _vm.IsPresetManagerOpen || _vm.IsTagDetailOpen || _vm.IsGoalPickerOpen ||
                            _vm.IsGoalTreeEditorOpen;

        if (_vm.IsGoalTreeEditorOpen && IsInsideElement(pos, TreeEditorViewport)) return;
        if (_vm.IsGoalPickerOpen && IsInsideElement(pos, GoalPickerViewport)) return;
        if (_vm.IsTagDetailOpen && IsInsideElement(pos, TagDetailDialog)) return;
        if (!hasAnyOverlay && _vm.IsTimeline && IsInsideElement(pos, PageTimeline)) return;

        var origin = e.OriginalSource as DependencyObject;
        if (!hasAnyOverlay && _vm.IsGoals && FindAncestorTag(origin, "goalcanvas") is not null)
            return;

        var wantHorizontal = (mods & ModifierKeys.Shift) != 0;
        var offsetDelta = -e.Delta;
        var isTouchpad = IsTouchpadWheel(e.Delta);
        var target = FindScrollableAncestor(origin, wantHorizontal, offsetDelta);

        if (target is not null)
        {
            e.Handled = true;
            var smooth = !isTouchpad;
            if (wantHorizontal)
                _smoothScroller.ScrollBy(target, offsetDelta * 0.38, 0, smooth);
            else
                _smoothScroller.ScrollBy(target, 0, offsetDelta * 0.35, smooth);
            return;
        }

        if (isTouchpad)
            e.Handled = true;
    }

    private bool HandleHorizontalWheel(int delta)
    {
        var isTouchpad = IsTouchpadHorizontalWheel(delta);
        var pos = Mouse.GetPosition(this);

        if (_vm.IsGoalTreeEditorOpen && IsInsideElement(pos, TreeEditorViewport))
        {
            _vm.GoalTreeEditor.CancelConnectMenu();
            PanTreeEditorBy(-delta * 0.50, 0, smooth: !isTouchpad);
            return true;
        }

        if (_vm.IsGoalPickerOpen && IsInsideElement(pos, GoalPickerViewport))
        {
            _vm.GoalPicker.PanX -= delta * 0.50;
            return true;
        }

        var hit = VisualTreeHelper.HitTest(this, pos)?.VisualHit;
        var modalBlocksGoals = _isFocusDurationOpen || _vm.DeadlinePicker.IsOpen || _vm.IsSearchOpen ||
                               _vm.IsEditorOpen || _vm.IsExportDialogOpen || _vm.IsImportConfirmOpen || _vm.IsSettingsOpen ||
                               _vm.IsPresetManagerOpen || _vm.IsTagDetailOpen;

        if (!modalBlocksGoals && _vm.IsGoals &&
            FindAncestorTag(hit, "goalcanvas") is FrameworkElement { DataContext: GoalVM goalCard })
        {
            goalCard.ClearHoverNode();
            goalCard.ViewPanX -= delta * 0.50;
            return true;
        }

        ScrollViewer? target = FindScrollableAncestor(hit, horizontal: true, delta);

        if (target is null && _vm.IsTagDetailOpen && IsInsideElement(pos, TagDetailDialog) && TagDetailScroll is { ScrollableWidth: > 0 } tds)
            target = tds;
        else if (target is null && !modalBlocksGoals && _vm.IsTimeline && IsInsideElement(pos, PageTimeline) && BodyScroll is { } bs)
            target = bs;

        if (target is null) return false;

        if (ReferenceEquals(target, BodyScroll))
        {
            ScrollTimelineBy(delta * 0.35, 0, smooth: !isTouchpad);
            return true;
        }
        if (ReferenceEquals(target, TagDetailScroll)) StopTagDetailScrollAnimation();
        _smoothScroller.ScrollBy(target, delta * 0.35, 0, smooth: !isTouchpad);
        return true;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out WinRect lpRect);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(
        IntPtr hWnd,
        IntPtr lprcUpdate,
        IntPtr hrgnUpdate,
        uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public WinRect Monitor;
        public WinRect Work;
        public uint Flags;
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private void ApplyDwmWindowTheme()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var dark = ThemeService.IsDark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref dark, sizeof(int));
    }

    private void OnThemeChanged(bool _)
    {
        void Refresh()
        {
            if (_cleanedUp) return;
            ApplyThemeIcon();
            ApplyDwmWindowTheme();
            _vm.NotifyThemeModeChanged();
            UpdateFocusStatusBrushes();
        }

        if (Dispatcher.CheckAccess()) Refresh();
        else Dispatcher.BeginInvoke(Refresh);
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        _vm.ToggleThemeManual();
    }

    private void ThemeMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag })
            _vm.SetThemeMode(ThemeService.ParseMode(tag));
    }

    private void ThemePack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string packId })
            _vm.SetThemePack(packId);
    }

    private void ApplyThemeIcon()
    {
        ThemeButton.Content = ThemeService.IsDark ? "\uE706" : "\uE708";
        ThemeButton.ToolTip = ThemeService.CanChangeLightDark
            ? (ThemeService.IsDark ? "切换浅色" : "切换深色")
            : $"切回「{ThemeCatalog.FindById(ThemeService.LastDualPackId).DisplayName}」{(ThemeService.IsDark ? "浅色" : "深色")}";
    }

    private void CenterOnScreen()
    {
        var area = SystemParameters.WorkArea;
        if (area.Width <= 0 || area.Height <= 0) return;

        Left = Math.Max(area.Left, area.Left + (area.Width - ActualWidth) / 2);
        Top = Math.Max(area.Top, area.Top + (area.Height - ActualHeight) / 2);
    }

    private void OnWindowStateChanged()
    {
        UpdateMaxIcon();
        UpdateMaximizedLayout();
        ForceWindowRedraw();

        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            UpdateMaximizedLayout(allowDefer: false);
            ForceWindowRedraw();
        }));
    }

    private void ForceWindowRedraw()
    {
        RootLayout.InvalidateMeasure();
        RootLayout.InvalidateArrange();
        RootLayout.InvalidateVisual();
        InvalidateMeasure();
        InvalidateVisual();

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
        RedrawWindow(
            hwnd,
            IntPtr.Zero,
            IntPtr.Zero,
            RdwInvalidate | RdwFrame | RdwAllChildren | RdwUpdateNow);
    }

    private void UpdateMaximizedLayout() => UpdateMaximizedLayout(allowDefer: true);

    private void UpdateMaximizedLayout(bool allowDefer)
    {
        if (WindowState != WindowState.Maximized)
        {
            if (RootLayout.Margin != default)
                RootLayout.Margin = new Thickness(0);
            return;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        double left = 0, top = 0, right = 0, bottom = 0;

        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var winRect))
        {
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    left = Math.Max(0, info.Work.Left - winRect.Left) / scaleX;
                    top = Math.Max(0, info.Work.Top - winRect.Top) / scaleY;
                    right = Math.Max(0, winRect.Right - info.Work.Right) / scaleX;
                    bottom = Math.Max(0, winRect.Bottom - info.Work.Bottom) / scaleY;
                }
            }
        }

        if (left == 0 && top == 0 && right == 0 && bottom == 0)
        {
            var pad = GetSystemMetrics(SmCxPaddedBorder);
            var insetX = Math.Max(0, GetSystemMetrics(SmCxSizeFrame) + pad) / scaleX;
            var insetY = Math.Max(0, GetSystemMetrics(SmCySizeFrame) + pad) / scaleY;
            var fallback = new Thickness(insetX, insetY, insetX, insetY);
            if (RootLayout.Margin != fallback)
                RootLayout.Margin = fallback;

            if (allowDefer)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdateMaximizedLayout(allowDefer: false)));
            return;
        }

        var target = new Thickness(left, top, right, bottom);
        if (RootLayout.Margin != target)
            RootLayout.Margin = target;
    }

    private void UpdateMaxIcon()
        => MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void ToggleMaximizeRestore()
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximizeRestore();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ==================== 托盘 / 窗口显隐 / 设置 ====================

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_closingToTray && !_allowExit && _vm.CloseToTray)
        {
            PrepareHideToTray();
            _closingToTray = true;
        }
        _vm.FlushSave();
        if (_closingToTray) e.Cancel = false;
        else _allowExit = true;
    }

    public void ShowFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;

        Activate();
        if (!IsActive)
        {
            Topmost = true;
            Topmost = false;
            Focus();
        }
    }

    public void CloseToTray()
    {
        if (_closingToTray || _allowExit) return;
        PrepareHideToTray();
        _closingToTray = true;
        Close();
    }

    public void ForceCloseForExit()
    {
        _allowExit = true;
        Close();
    }

    private void PrepareHideToTray()
    {
        CancelActiveInteractions();
        CloseFocusDurationPicker();
        _vm.DeadlinePicker.Close();
        _vm.CloseGoalPicker();
        SetGoalTreeFullscreen(false, animate: false);
        _vm.CloseGoalTreeEditor(immediate: true);
        _vm.CancelImportConfirm();
        _vm.CloseSearch();
        _vm.CloseSettings();
        _vm.ClosePresetManager();
        _vm.CloseTagDetail();
    }

    private void DetachWindowResources()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;

        _nowLineTimer.Stop();
        _toastTimer.Stop();
        _expandTimer.Stop();
        _goalHoverHideTimer.Stop();
        _edgeHoverHideTimer.Stop();
        _saveBoundsTimer.Stop();

        StopScrollAnimation();
        ResetTimelineVerticalEdgeFeedback();
        StopTagDetailScrollAnimation();
        StopZoomAnimation();
        StopTreePanAnimation();
        _smoothScroller.StopAll();

        _vm.PropertyChanged -= OnViewModelPropertyChanged;
        ThemeService.ThemeChanged -= OnThemeChanged;
        _vm.Focus.PropertyChanged -= OnFocusPropertyChanged;
        _vm.DeadlinePicker.PropertyChanged -= OnDeadlinePickerPropertyChanged;
        _vm.ToastRequested -= ShowToast;
        _vm.TaskTouched -= OnTaskTouched;

        _toastTimer.Tick -= OnToastTimerTick;
        _expandTimer.Tick -= OnExpandTimerTick;
        _goalHoverHideTimer.Tick -= OnGoalHoverHideTimerTick;
        _edgeHoverHideTimer.Tick -= OnEdgeHoverHideTimerTick;
        _nowLineTimer.Tick -= OnNowLineTimerTick;
        _saveBoundsTimer.Tick -= OnSaveBoundsTimerTick;
        LocationChanged -= OnWindowLocationChanged;
        SizeChanged -= OnWindowSizeChanged;
        StateChanged -= OnWindowStateChangedEvent;

        NavHost.SelectionChanged -= OnNavHostSelectionChanged;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            HwndSource.FromHwnd(hwnd)?.RemoveHook(WindowHook);

        DataContext = null;
    }

    private void SettingsOpen_Click(object sender, RoutedEventArgs e) => _vm.OpenSettings();

    private void SettingsClose_Click(object sender, RoutedEventArgs e) => _vm.CloseSettings();

    private void SettingsScrim_Click(object sender, MouseButtonEventArgs e) => _vm.CloseSettings();

    private void SettingsTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string raw } btn)
        {
            if (Enum.TryParse<SettingsTab>(raw, out var tab))
                _vm.SelectedSettingsTab = tab;
            SyncToggleBinding(btn);
            if (_vm.IsSettingsTabSyncAndAi)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SyncWebDavPasswordBox();
                    SyncS3SecretBox();
                }), DispatcherPriority.Loaded);
            }
        }
    }

    private void ShortcutRecord_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            _vm.BeginShortcutRecording(id);
    }

    private void ShortcutClear_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            _vm.ClearShortcut(id);
    }

    private void ShortcutReset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            _vm.ResetShortcut(id);
    }

    private void ResetAllShortcuts_Click(object sender, RoutedEventArgs e) => _vm.ResetAllShortcuts();

    public void OpenSearchFromExternal()
    {
        _vm.DeadlinePicker.Close();
        _vm.CloseGoalPicker();
        SetGoalTreeFullscreen(false, animate: false);
        _vm.CloseGoalTreeEditor(immediate: true);
        _vm.CancelImportConfirm();
        _vm.CloseSettings();
        _vm.ClosePresetManager();
        _vm.CloseEditor();
        _vm.CloseTagDetail();
        _vm.CollapseAll();
        _vm.OpenSearch();
        FocusSearchInput();
    }

    public void OpenQuickNewFromExternal()
    {
        CloseFocusDurationPicker();
        _vm.DeadlinePicker.Close();
        _vm.CloseGoalPicker();
        SetGoalTreeFullscreen(false, animate: false);
        _vm.CloseGoalTreeEditor(immediate: true);
        _vm.CancelImportConfirm();
        _vm.CloseSettings();
        _vm.ClosePresetManager();
        _vm.CloseSearch();
        _vm.CloseTagDetail();
        _vm.CollapseAll();
        _vm.OpenQuickNewSchedule();
        FocusEditorTitle();
    }

    public void FocusEditorTitleFromExternal()
    {
        CloseFocusDurationPicker();
        _vm.DeadlinePicker.Close();
        _vm.CloseGoalPicker();
        SetGoalTreeFullscreen(false, animate: false);
        _vm.CloseGoalTreeEditor(immediate: true);
        _vm.CancelImportConfirm();
        _vm.CloseSettings();
        _vm.ClosePresetManager();
        _vm.CloseSearch();
        _vm.CloseTagDetail();
        _vm.CollapseAll();
        FocusEditorTitle();
    }

    private void FocusSearchInput()
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            SearchInputBox?.Focus();
            SearchInputBox?.SelectAll();
        }), DispatcherPriority.Input);

    private void SearchOpen_Click(object sender, RoutedEventArgs e)
    {
        _vm.CollapseAll();
        _vm.OpenSearch();
        FocusSearchInput();
    }

    private void SearchClose_Click(object sender, RoutedEventArgs e) => _vm.CloseSearch();

    private void SearchScrim_Click(object sender, MouseButtonEventArgs e) => _vm.CloseSearch();

    private void SearchInputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_vm.IsSearchOpen) return;

        switch (e.Key)
        {
            case Key.Down:
                _vm.MoveSearchSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                _vm.MoveSearchSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                if (_vm.ActivateCurrentSearchResult() && _vm.IsEditorOpen)
                    FocusEditorTitle();
                e.Handled = true;
                break;
        }
    }

    private void SearchItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SearchItemVM item })
        {
            _vm.ActivateSearchResult(item);
            if (_vm.IsEditorOpen) FocusEditorTitle();
            e.Handled = true;
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => _vm.Undo();

    private void Redo_Click(object sender, RoutedEventArgs e) => _vm.Redo();

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => _vm.OpenDataFolder();

    private void TestNotify_Click(object sender, RoutedEventArgs e) => _onTestNotify();

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e) => await _vm.CheckForUpdatesAsync(silent: false);

    private void ApplyUpdate_Click(object sender, RoutedEventArgs e) => _vm.ApplyDownloadedUpdate();

    private void DismissUpdateBanner_Click(object sender, RoutedEventArgs e) => _vm.DismissUpdateBanner();

    private void SettingsDefaultRemind_Click(object sender, RoutedEventArgs e)
        => HandleRemindChipClick(sender, _vm.ToggleDefaultRemindNode);

    private void OpenSystemNotificationSettings_Click(object sender, RoutedEventArgs e)
        => _vm.OpenSystemNotificationSettings();

    private PasswordBox? ExportPasswordBox => FindTemplateChild<PasswordBox>(ExportDialogBodyHost, "ExportPasswordBox");
    private PasswordBox? ExportPasswordConfirmBox => FindTemplateChild<PasswordBox>(ExportDialogBodyHost, "ExportPasswordConfirmBox");
    private Button? ExportConfirmButton => FindTemplateChild<Button>(ExportDialogBodyHost, "ExportConfirmButton");
    private PasswordBox? ImportPasswordBox => FindTemplateChild<PasswordBox>(ImportConfirmBodyHost, "ImportPasswordBox");

    private void ClearExportPasswordBoxes()
    {
        if (ExportPasswordBox is { } p1) p1.Password = "";
        if (ExportPasswordConfirmBox is { } p2) p2.Password = "";
    }

    private void UpdateExportConfirmState()
    {
        var ok = _vm.ValidateExportPasswords(ExportPasswordBox?.Password, ExportPasswordConfirmBox?.Password);
        if (ExportConfirmButton is { } btn) btn.IsEnabled = ok;
    }

    private void ExportData_Click(object sender, RoutedEventArgs e)
    {
        ClearExportPasswordBoxes();
        _vm.OpenExportDialog();
        Dispatcher.BeginInvoke(UpdateExportConfirmState, DispatcherPriority.Loaded);
    }

    private void ExportDialogScrim_Click(object sender, MouseButtonEventArgs e)
    {
        ClearExportPasswordBoxes();
        _vm.CloseExportDialog();
    }

    private void ExportDialogCancel_Click(object sender, RoutedEventArgs e)
    {
        ClearExportPasswordBoxes();
        _vm.CloseExportDialog();
    }

    private void ExportIncludeCloudSync_Click(object sender, RoutedEventArgs e)
    {
        Dispatcher.BeginInvoke(UpdateExportConfirmState, DispatcherPriority.Loaded);
    }

    private void ExportPassword_Changed(object sender, RoutedEventArgs e) => UpdateExportConfirmState();

    private void ExportDialogConfirm_Click(object sender, RoutedEventArgs e)
    {
        var pwd = ExportPasswordBox?.Password;
        var confirm = ExportPasswordConfirmBox?.Password;
        if (!_vm.ValidateExportPasswords(pwd, confirm))
        {
            if (ExportConfirmButton is { } btn) btn.IsEnabled = false;
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出全部数据",
            DefaultExt = ".daynew.zip",
            AddExtension = true,
            Filter = "日新备份包 (*.daynew.zip)|*.daynew.zip|ZIP 压缩包 (*.zip)|*.zip",
            FileName = $"DayNew-备份-{DateTime.Now:yyyyMMdd}.daynew.zip"
        };

        if (dialog.ShowDialog(this) == true)
        {
            _vm.ExportAllData(dialog.FileName, new BackupExportOptions(_vm.ExportIncludeCloudSync, pwd));
            ClearExportPasswordBoxes();
        }
    }

    private void ImportData_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要导入的备份包或数据文件",
            Filter = "日新备份包或数据文件 (*.daynew.zip;*.zip;*.json)|*.daynew.zip;*.zip;*.json|所有文件 (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            if (ImportPasswordBox is { } ip) ip.Password = "";
            _vm.BeginImportData(dialog.FileName);
        }
    }

    private void ImportPasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ImportUnlock_Click(sender, e);
        e.Handled = true;
    }

    private void ImportUnlock_Click(object sender, RoutedEventArgs e)
    {
        var pwd = ImportPasswordBox?.Password;
        if (_vm.UnlockPendingImport(pwd) && ImportPasswordBox is { } ip)
            ip.Password = "";
    }

    private void ImportConfirmScrim_Click(object sender, MouseButtonEventArgs e)
    {
        if (ImportPasswordBox is { } ip) ip.Password = "";
        _vm.CancelImportConfirm();
    }

    private void ImportConfirmCancel_Click(object sender, RoutedEventArgs e)
    {
        if (ImportPasswordBox is { } ip) ip.Password = "";
        _vm.CancelImportConfirm();
    }

    private void ImportConfirmMerge_Click(object sender, RoutedEventArgs e)
    {
        _vm.ConfirmImportMerge();
        SyncWebDavPasswordBox();
        SyncS3SecretBox();
    }

    private void ImportConfirmOverwrite_Click(object sender, RoutedEventArgs e)
    {
        _vm.ConfirmImportOverwrite();
        SyncWebDavPasswordBox();
        SyncS3SecretBox();
    }

    private void SyncWebDavPasswordBox()
    {
        if (WebDavPasswordBox is not { } box || box.Password == _vm.WebDavPassword) return;
        _syncingPasswordBox = true;
        try
        {
            box.Password = _vm.WebDavPassword;
        }
        finally
        {
            _syncingPasswordBox = false;
        }
    }

    private void SyncS3SecretBox()
    {
        if (S3SecretBox is not { } box || box.Password == _vm.S3AccessKeySecret) return;
        _syncingPasswordBox = true;
        try
        {
            box.Password = _vm.S3AccessKeySecret;
        }
        finally
        {
            _syncingPasswordBox = false;
        }
    }

    private void WebDavPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncingPasswordBox || WebDavPasswordBox is not { } box) return;
        _vm.WebDavPassword = box.Password;
    }

    private void S3SecretBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncingPasswordBox || S3SecretBox is not { } box) return;
        _vm.S3AccessKeySecret = box.Password;
    }

    private void SyncProvider_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string provider } btn)
        {
            _vm.SyncProvider = provider;
            SyncToggleBinding(btn);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SyncWebDavPasswordBox();
                SyncS3SecretBox();
            }), DispatcherPriority.Loaded);
        }
    }

    private async void WebDavTest_Click(object sender, RoutedEventArgs e) => await _vm.TestWebDavConnectionAsync();

    private async void WebDavUpload_Click(object sender, RoutedEventArgs e) => await _vm.UploadWebDavBackupAsync();

    private async void WebDavRestore_Click(object sender, RoutedEventArgs e) => await _vm.DownloadWebDavBackupAsync();

    private async void WebDavSyncNow_Click(object sender, RoutedEventArgs e) => await _vm.SyncWebDavNowAsync();

    private void McpApplyPort_Click(object sender, RoutedEventArgs e) => _vm.ApplyMcpPort();

    private void McpToggleReveal_Click(object sender, RoutedEventArgs e) => _vm.ToggleMcpTokenReveal();

    private void McpCopyToken_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_vm.GetMcpTokenPlain());
            ShowToast("已复制 MCP Bearer Token", highlight: false);
        }
        catch
        {
            ShowToast("复制失败，请手动复制", highlight: true);
        }
    }

    private void McpRegenerateToken_Click(object sender, RoutedEventArgs e) => _vm.RegenerateMcpToken();

    private void McpCopyJson_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_vm.BuildMcpJsonConfig());
            ShowToast("已复制 MCP JSON 配置片段", highlight: false);
        }
        catch
        {
            ShowToast("复制失败，请手动复制", highlight: true);
        }
    }

    private void McpCopyPrompt_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_vm.BuildMcpInstallPrompt());
            ShowToast("已复制安装提示词（HTTP 优先、STDIO 回退）", highlight: false);
        }
        catch
        {
            ShowToast("复制失败，请手动复制", highlight: true);
        }
    }

    // ==================== 卡片内操作 ====================

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TaskVM task) return;
        if (task.Failed)
            _vm.SetFailed(task, false);
        else
            _vm.ToggleDone(task);
    }

    private void OverdueFail_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskVM task)
            _vm.SetFailed(task, true);
    }

    private void Repeat_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskVM task) _vm.CycleRepeat(task);
    }

    private void TaskRemindChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskVM task, Tag: string node })
        {
            _vm.ToggleTaskRemindNode(task, node);
            SyncToggleBinding(sender);
        }
    }

    private static void HandleRemindChipClick(object sender, Action<string> toggleNode)
    {
        if (sender is not FrameworkElement { Tag: string node }) return;
        toggleNode(node);
        SyncToggleBinding(sender);
    }

    private static void SyncToggleBinding(object sender)
    {
        if (sender is ToggleButton toggle)
            BindingOperations.GetBindingExpression(toggle, ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskVM task) _vm.Delete(task);
    }

    private void TagRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TagVM tag } fe) return;
        if (FindDataContext<TaskVM>(fe) is { } task) _vm.RemoveTag(task, tag);
    }

    private void TagInput_KeyDown(object sender, KeyEventArgs e)
        => HandleTaskChipInput(sender, e, _vm.AddTag);

    private void PersonRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PersonVM person } fe) return;
        if (FindDataContext<TaskVM>(fe) is { } task) _vm.RemovePerson(task, person);
    }

    private void PersonInput_KeyDown(object sender, KeyEventArgs e)
        => HandleTaskChipInput(sender, e, _vm.AddPerson);

    private void LocationRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: LocationVM location } fe) return;
        if (FindDataContext<TaskVM>(fe) is { } task) _vm.RemoveLocation(task, location);
    }

    private void LocationInput_KeyDown(object sender, KeyEventArgs e)
        => HandleTaskChipInput(sender, e, _vm.AddLocation);

    private static void HandleTaskChipInput(object sender, KeyEventArgs e, Action<TaskVM, string> addAction)
    {
        if (sender is not TextBox box || e.Key != Key.Enter) return;

        var task = FindDataContext<TaskVM>(box);
        if (task is not null) addAction(task, box.Text);
        box.Text = "";
        e.Handled = true;
    }

    private void InlineTaskField_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && FindDataContext<TaskVM>(fe) is { } task)
        {
            _inlineEditBeforeSnapshot = _vm.BeginUndoSnapshot();
            _inlineEditLabel = $"编辑「{task.Title}」";
        }
    }

    private void InlineTaskField_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_inlineEditBeforeSnapshot is not { } snap) return;
        _inlineEditBeforeSnapshot = null;
        _vm.CommitUndoSnapshot(_inlineEditLabel, snap);
    }

    private void TitleBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Keyboard.ClearFocus();
            _vm.CollapseAll();
            e.Handled = true;
        }
    }

    // ==================== 目标 ====================

    // ==================== 侧边栏 / 右键菜单 ====================

    private void DockToggle_Click(object sender, RoutedEventArgs e)
    {
        _vm.IsDockExpanded = !_vm.IsDockExpanded;

        DockBorder.BeginAnimation(WidthProperty,
            new DoubleAnimation(_vm.IsDockExpanded ? 196 : 56, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = Motion.EaseOut
            });

        DockToggleRotate.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(_vm.IsDockExpanded ? 0 : 180, Motion.S)
            {
                EasingFunction = Motion.EaseOut
            });
    }

    private static TaskVM? MenuTask(object sender)
    {
        if (sender is MenuItem { DataContext: TaskVM task }) return task;

        // ContextMenu 的 DataContext 是从 PlacementTarget 继承的，拿不到时退一步再找
        return sender is MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement fe } }
            ? fe.DataContext as TaskVM
            : null;
    }

    private void MenuToggleDone_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) _vm.ToggleDone(task);
    }

    private void MenuToggleFailed_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) _vm.ToggleFailed(task);
    }

    private void MenuMoveToday_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) _vm.MoveToDay(task, DateTime.Today);
    }

    private void MenuMoveTomorrow_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) _vm.MoveToDay(task, DateTime.Today.AddDays(1));
    }

    private void MenuMoveFuture_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) _vm.MoveToFuture(task);
    }

    private void AddDeadline_Click(object sender, RoutedEventArgs e)
    {
        _vm.CollapseAll();
        _vm.OpenNewDeadlineSchedule();
        FocusEditorTitle();
    }

    private void AddFuture_Click(object sender, RoutedEventArgs e)
    {
        _vm.CollapseAll();
        _vm.OpenNewFutureSchedule();
        FocusEditorTitle();
    }

    private void DeadlineGoal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DeadlineGoalItemVM item }) return;
        _vm.OpenGoalTreeEditor(item.Goal);
        if (item.Node is { } node)
            _vm.GoalTreeEditor.SelectNodeOnly(node);
    }

    private void MenuDelete_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) _vm.Delete(task);
    }

    private void MenuStartFocus_Click(object sender, RoutedEventArgs e)
    {
        if (MenuTask(sender) is { } task) StartFocusForTask(task);
    }

    private void ExpandFocus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && FindDataContext<TaskVM>(fe) is { } task)
            StartFocusForTask(task);
    }

    private static TimelineBlockVM? MenuBlock(object sender)
    {
        if (sender is MenuItem { DataContext: TimelineBlockVM block }) return block;
        return sender is MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement fe } }
            ? fe.DataContext as TimelineBlockVM
            : null;
    }

    private void MenuStartFocusBlock_Click(object sender, RoutedEventArgs e)
    {
        if (MenuBlock(sender) is { } block) StartFocusForTask(block.Task);
    }

    private void MenuEditBlock_Click(object sender, RoutedEventArgs e)
    {
        if (MenuBlock(sender) is { } block)
        {
            _vm.OpenSchedule(block.Task);
            FocusEditorTitle();
        }
    }

    private void MenuToggleDoneBlock_Click(object sender, RoutedEventArgs e)
    {
        if (MenuBlock(sender) is { } block) _vm.ToggleDone(block.Task);
    }

    private void MenuToggleFailedBlock_Click(object sender, RoutedEventArgs e)
    {
        if (MenuBlock(sender) is { } block) _vm.ToggleFailed(block.Task);
    }

    private void StartFocusForTask(TaskVM task)
    {
        if (task.HasTime)
        {
            _vm.Focus.StartTaskFocus(task);
            return;
        }

        _pendingFocusTask = task;
        FocusDurationTaskTitle.Text = string.IsNullOrWhiteSpace(task.Title) ? "未命名日程" : task.Title;
        OpenFocusDurationPicker();
    }

    private void OpenFocusDurationPicker()
    {
        _isFocusDurationOpen = true;
        TransitionLayer(FocusDurationLayer, FocusDurationScrim, FocusDurationDialog, true);
    }

    private void CloseFocusDurationPicker()
    {
        if (!_isFocusDurationOpen) return;
        _isFocusDurationOpen = false;
        _pendingFocusTask = null;
        TransitionLayer(FocusDurationLayer, FocusDurationScrim, FocusDurationDialog, false);
    }

    private void FocusDurationScrim_Click(object sender, MouseButtonEventArgs e) => CloseFocusDurationPicker();

    private void FocusDurationClose_Click(object sender, RoutedEventArgs e) => CloseFocusDurationPicker();

    private void FocusDurationPick_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingFocusTask is not { } task) return;
        var mins = sender is FrameworkElement { Tag: string raw } && int.TryParse(raw, out var m) ? m : 25;
        CloseFocusDurationPicker();
        _vm.Focus.StartTaskFocus(task, customMinutes: mins);
    }

    private void FocusDurationStopwatch_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingFocusTask is not { } task) return;
        CloseFocusDurationPicker();
        _vm.Focus.StartTaskFocus(task, stopwatch: true);
    }

    private void FocusBarOpenPage_Click(object sender, RoutedEventArgs e) => _vm.NavigateToFocusPage();

    private void FocusPause_Click(object sender, RoutedEventArgs e) => _vm.Focus.TogglePause();

    private void FocusExtend_Click(object sender, RoutedEventArgs e) => _vm.Focus.ExtendMinutes(5);

    private void FocusComplete_Click(object sender, RoutedEventArgs e) => _vm.Focus.CompleteCurrent();

    private void FocusLongContinue_Click(object sender, RoutedEventArgs e) => _vm.Focus.ConfirmStillFocusing();

    private void FocusLongEnd_Click(object sender, RoutedEventArgs e) => _vm.Focus.CompleteCurrent();

    private void FocusStop_Click(object sender, RoutedEventArgs e) => _vm.Focus.StopOrSkip();

    private void FocusStartInterval_Click(object sender, RoutedEventArgs e) => _vm.StartAutoIntervalFocus();

    private void FocusIntervalKeep_Click(object sender, RoutedEventArgs e) => _vm.Focus.KeepAutoIntervalOnConflict();

    private void FocusIntervalSwitch_Click(object sender, RoutedEventArgs e) => _vm.Focus.SwitchToConflictSchedule();

    private void IntervalSummaryCommit_Click(object sender, RoutedEventArgs e) => _vm.CommitIntervalSummary();

    private void IntervalSummaryDismiss_Click(object sender, RoutedEventArgs e) => _vm.DismissIntervalSummary();

    private void IntervalSummaryUnified_Click(object sender, RoutedEventArgs e) => _vm.IntervalSummary.UseUnifiedMode = true;

    private void IntervalSummaryPerSeg_Click(object sender, RoutedEventArgs e) => _vm.IntervalSummary.UseUnifiedMode = false;

    private void IntervalSummaryReusePrev_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: IntervalFocusItemVM item })
            _vm.IntervalSummary.ReusePreviousSegment(item.Index);
    }

    private void IntervalSummaryGoalPick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: GoalPickVM pick } fe) return;
        DependencyObject? cur = VisualTreeHelper.GetParent(fe);
        while (cur is not null)
        {
            if (cur is FrameworkElement { DataContext: IntervalFocusItemVM item })
            {
                item.ToggleGoal(pick);
                return;
            }
            cur = VisualTreeHelper.GetParent(cur);
        }
    }

    private void ToggleFocusMini_Click(object sender, RoutedEventArgs e) => _onToggleFocusMini?.Invoke();

    private void FocusStartFree_Click(object sender, RoutedEventArgs e) => _vm.Focus.StartFreeFocus();

    private void FreeFocusInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm.Focus.StartFreeFocus();
        e.Handled = true;
    }

    private void FocusCandidateAuto_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskVM task })
            _vm.Focus.StartTaskFocus(task);
    }

    private void FocusCandidate25_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskVM task })
            _vm.Focus.StartTaskFocus(task, customMinutes: 25);
    }

    private void FocusCandidate45_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskVM task })
            _vm.Focus.StartTaskFocus(task, customMinutes: 45);
    }

    private void FocusCandidateStopwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskVM task })
            _vm.Focus.StartTaskFocus(task, stopwatch: true);
    }

    private void GoalInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm.AddGoalFromInput();
        e.Handled = true;
    }

    private void DeleteGoal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalVM goal }) _vm.DeleteGoal(goal);
    }

    private void OpenGoalDetail_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalVM goal }) OpenGoalDetailModal(goal);
    }

    private void OpenGoalTreeEditor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalVM goal }) _vm.OpenGoalTreeEditor(goal);
    }

    private void ResetGoalCanvas_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalVM goal }) goal.ResetViewport();
    }

    private void ToggleGoalComplete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalVM goal }) _vm.ToggleGoalCompleted(goal);
    }

    private void GoalCardSetDue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalVM goal }) _vm.OpenGoalDeadlinePicker(goal);
    }

    private void GoalCardCanvas_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not FrameworkElement viewport || viewport.DataContext is not GoalVM goal) return;
        e.Handled = true;
        goal.ClearHoverNode();

        var mods = Keyboard.Modifiers;
        // 统一交互：仅 Ctrl+滚轮（触控板捏合）或 Alt+滚轮缩放；普通双指滑动一律平移不误缩放（DY-12）
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
        {
            var factor = Math.Pow(1.14, e.Delta / 120.0);
            goal.ZoomAt(factor, e.GetPosition(viewport));
            return;
        }

        _ = IsTouchpadWheel(e.Delta);
        if ((mods & ModifierKeys.Shift) != 0)
            goal.ViewPanX += e.Delta * 0.45;
        else
            goal.ViewPanY += e.Delta * 0.55;
    }

    private void GoalCardNode_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_goalPanTarget != GoalCanvasTarget.None || _dragging || _draggingCardGoalNode) return;
        if (sender is not FrameworkElement { DataContext: GoalNodeVM node } el) return;
        if (FindAncestorTag(el, "goalcanvas") is not FrameworkElement viewport) return;

        _goalHoverHideTimer.Stop();
        _hoveringGoalPopover = false;

        if (_hoveredGoalCard is not null && !ReferenceEquals(_hoveredGoalCard, node.Owner))
            _hoveredGoalCard.ClearHoverNode();

        _hoveredGoalCard = node.Owner;
        node.Owner.SetHoverNode(node, viewport.ActualWidth, viewport.ActualHeight);
    }

    private void GoalCardNode_MouseLeave(object sender, MouseEventArgs e) => _goalHoverHideTimer.Start();

    private void GoalCardHoverPopover_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoveringGoalPopover = true;
        _goalHoverHideTimer.Stop();
    }

    private void GoalCardHoverPopover_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoveringGoalPopover = false;
        _goalHoverHideTimer.Start();
    }

    private void GoalCardCanvas_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_hoveringGoalPopover) _goalHoverHideTimer.Start();
    }

    private void GoalCardNodeToggleComplete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GoalNodeVM node })
            _vm.ToggleGoalNodeCompleted(node.Owner, node);
    }

    private void GoalCardNodeDetail_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: GoalNodeVM node }) return;
        node.Owner.ClearHoverNode();
        _vm.OpenGoalNodeDetail(node.Owner, node);
    }

    private void GoalCardNodeSetDue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: GoalNodeVM node }) return;
        node.Owner.ClearHoverNode();
        _vm.OpenNodeDeadlinePicker(node);
    }

    // ==================== 目标树结构编辑弹窗 ====================

    private void GoalTreeEditorClose_Click(object sender, RoutedEventArgs e) => _vm.CloseGoalTreeEditor();

    private void GoalTreeEditorFullscreen_Click(object sender, RoutedEventArgs e)
    {
        SetGoalTreeFullscreen(!_isGoalTreeFullscreen, animate: true);
    }

    private void SetGoalTreeFullscreen(bool fullscreen, bool animate = true)
    {
        _isGoalTreeFullscreen = fullscreen;
        var seq = ++_goalTreeFsAnimSeq;

        if (WindowChrome.GetWindowChrome(this) is { } chrome)
            chrome.CaptionHeight = fullscreen && _vm.IsGoalTreeEditorOpen ? 0 : 38;

        GoalTreeEditorDialog.BeginAnimation(WidthProperty, null);
        GoalTreeEditorDialog.BeginAnimation(HeightProperty, null);

        var canAnimate = animate
            && SystemParameters.ClientAreaAnimation
            && GoalTreeEditorLayer.Visibility == Visibility.Visible
            && GoalTreeEditorDialog.ActualWidth > 0
            && GoalTreeEditorDialog.ActualHeight > 0;

        if (!canAnimate)
        {
            ApplyGoalTreeBoundsImmediate(fullscreen);
            UpdateTreeEditorFullscreenButtonVisual();
            return;
        }

        var fromW = GoalTreeEditorDialog.ActualWidth;
        var fromH = GoalTreeEditorDialog.ActualHeight;
        GoalTreeEditorDialog.HorizontalAlignment = HorizontalAlignment.Center;
        GoalTreeEditorDialog.VerticalAlignment = VerticalAlignment.Center;
        GoalTreeEditorDialog.Margin = new Thickness(0);
        GoalTreeEditorDialog.Width = fromW;
        GoalTreeEditorDialog.Height = fromH;

        GoalTreeEditorShadow.Visibility = Visibility.Collapsed;

        double targetW;
        double targetH;
        if (fullscreen)
        {
            targetW = Math.Max(940, RootLayout.ActualWidth > 0 ? RootLayout.ActualWidth : ActualWidth);
            targetH = Math.Max(630, RootLayout.ActualHeight > 0 ? RootLayout.ActualHeight : ActualHeight);
        }
        else
        {
            targetW = 940;
            targetH = 630;
            GoalTreeEditorSurface.CornerRadius = new CornerRadius(24);
            GoalTreeEditorSurface.BorderThickness = new Thickness(1);
        }

        var wAnim = new DoubleAnimation(fromW, targetW, Motion.M) { EasingFunction = Motion.EaseOut };
        var hAnim = new DoubleAnimation(fromH, targetH, Motion.M) { EasingFunction = Motion.EaseOut };
        wAnim.Completed += (_, _) =>
        {
            if (seq != _goalTreeFsAnimSeq || _cleanedUp) return;
            GoalTreeEditorDialog.BeginAnimation(WidthProperty, null);
            GoalTreeEditorDialog.BeginAnimation(HeightProperty, null);
            ApplyGoalTreeBoundsImmediate(_isGoalTreeFullscreen);
        };

        GoalTreeEditorDialog.BeginAnimation(WidthProperty, wAnim);
        GoalTreeEditorDialog.BeginAnimation(HeightProperty, hAnim);
        UpdateTreeEditorFullscreenButtonVisual();
    }

    private void ApplyGoalTreeBoundsImmediate(bool fullscreen)
    {
        if (fullscreen)
        {
            GoalTreeEditorDialog.Width = double.NaN;
            GoalTreeEditorDialog.Height = double.NaN;
            GoalTreeEditorDialog.HorizontalAlignment = HorizontalAlignment.Stretch;
            GoalTreeEditorDialog.VerticalAlignment = VerticalAlignment.Stretch;
            GoalTreeEditorDialog.Margin = new Thickness(0);
            GoalTreeEditorShadow.Visibility = Visibility.Collapsed;
            GoalTreeEditorSurface.CornerRadius = new CornerRadius(0);
            GoalTreeEditorSurface.BorderThickness = new Thickness(0);
        }
        else
        {
            GoalTreeEditorDialog.Width = 940;
            GoalTreeEditorDialog.Height = 630;
            GoalTreeEditorDialog.HorizontalAlignment = HorizontalAlignment.Center;
            GoalTreeEditorDialog.VerticalAlignment = VerticalAlignment.Center;
            GoalTreeEditorDialog.Margin = new Thickness(0);
            GoalTreeEditorShadow.Visibility = Visibility.Visible;
            GoalTreeEditorSurface.CornerRadius = new CornerRadius(24);
            GoalTreeEditorSurface.BorderThickness = new Thickness(1);
        }
    }

    private void UpdateTreeEditorFullscreenButtonVisual()
    {
        if (TreeEditorFullscreenBtn is not { } btn) return;
        btn.Content = _isGoalTreeFullscreen ? "\uE73F" : "\uE740";
        btn.ToolTip = _isGoalTreeFullscreen ? "退出全屏" : "全屏编辑";
    }

    private void GoalTreeEditorScrim_Click(object sender, MouseButtonEventArgs e) => _vm.CloseGoalTreeEditor();

    private void TreeEditorDeadline_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.GoalTreeEditor.SelectedNode is { } node)
            _vm.OpenNodeDeadlinePicker(node);
    }

    private void TreeEditorClearDeadline_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.GoalTreeEditor.SelectedNode is { } node)
            _vm.GoalTreeEditor.SetNodeDue(node, null);
    }

    private void TreeEditorAddBelong_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.AddChild(GoalEdgeKind.Belong);

    private void TreeEditorAddSibling_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.AddSibling();

    private void TreeEditorAddProgress_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.AddChild(GoalEdgeKind.Progress);

    private void TreeEditorLinkBelong_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.ToggleLinkMode(GoalEdgeKind.Belong);

    private void TreeEditorLinkProgress_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.ToggleLinkMode(GoalEdgeKind.Progress);

    private void TreeEditorAutoLayout_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.AutoLayout();

    private void TreeEditorDeleteNode_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.DeleteSelected();

    private void TreeEditorResetView_Click(object sender, RoutedEventArgs e)
    {
        StopTreePanAnimation();
        if (TreeEditorViewport is { ActualWidth: > 100, ActualHeight: > 100 } vp)
            _vm.GoalTreeEditor.ResetViewport(vp.ActualWidth, vp.ActualHeight);
        else
            _vm.GoalTreeEditor.ResetViewport();
    }

    private void TreeEditorConnectBelong_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.ConfirmConnectMenu(GoalEdgeKind.Belong);

    private void TreeEditorConnectProgress_Click(object sender, RoutedEventArgs e)
        => _vm.GoalTreeEditor.ConfirmConnectMenu(GoalEdgeKind.Progress);

    private void TreeEditorViewport_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var mods = Keyboard.Modifiers;
        // 统一交互：仅 Ctrl+滚轮（触控板捏合）或 Alt+滚轮缩放；普通双指滑动一律平移不误缩放（DY-12）
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
        {
            StopTreePanAnimation();
            var factor = Math.Pow(1.14, e.Delta / 120.0);
            _vm.GoalTreeEditor.ZoomAt(factor, e.GetPosition(TreeEditorViewport));
            return;
        }

        _vm.GoalTreeEditor.CancelConnectMenu();
        var smooth = !IsTouchpadWheel(e.Delta);
        if ((mods & ModifierKeys.Shift) != 0)
            PanTreeEditorBy(e.Delta * 0.45, 0, smooth);
        else
            PanTreeEditorBy(0, e.Delta * 0.55, smooth);
    }

    private void TreeEditorNode_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_draggingEditorPort || _draggingEditorNode || _goalPanTarget != GoalCanvasTarget.None) return;
        if (sender is FrameworkElement { DataContext: GoalNodeVM node })
            node.IsEditorHovered = true;
    }

    private void TreeEditorNode_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GoalNodeVM node })
            node.IsEditorHovered = false;
    }

    private void TreeEditorInlineBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox { IsVisible: true } box)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                box.Focus();
                box.SelectAll();
            }), DispatcherPriority.Input);
        }
    }

    private void TreeEditorInlineBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: GoalNodeVM node }) return;
        if (e.Key is Key.Enter or Key.Escape)
        {
            _vm.GoalTreeEditor.CommitInlineNodeEdit(node);
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void TreeEditorInlineBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: GoalNodeVM node })
            _vm.GoalTreeEditor.CommitInlineNodeEdit(node);
    }

    private void TreeEdgeHit_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_draggingEditorPort || _draggingEditorNode || _goalPanTarget != GoalCanvasTarget.None) return;
        if (sender is not FrameworkElement { DataContext: GoalEdgeVM edge }) return;

        _edgeHoverHideTimer.Stop();
        _hoveringEdgeHit = true;

        if (_hoveredEditorEdge is not null && !ReferenceEquals(_hoveredEditorEdge, edge))
            _hoveredEditorEdge.IsHovered = false;

        _hoveredEditorEdge = edge;
        edge.IsHovered = true;
    }

    private void TreeEdgeHit_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoveringEdgeHit = false;
        _edgeHoverHideTimer.Start();
    }

    private void TreeEdgeOverlay_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_draggingEditorPort || _draggingEditorNode || _goalPanTarget != GoalCanvasTarget.None) return;
        if (sender is not FrameworkElement { DataContext: GoalEdgeVM edge }) return;

        _edgeHoverHideTimer.Stop();
        _hoveringEdgeOverlay = true;

        if (_hoveredEditorEdge is not null && !ReferenceEquals(_hoveredEditorEdge, edge))
            _hoveredEditorEdge.IsHovered = false;

        _hoveredEditorEdge = edge;
        edge.IsHovered = true;
    }

    private void TreeEdgeOverlay_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoveringEdgeOverlay = false;
        _edgeHoverHideTimer.Start();
    }

    private void TreeEdgeAddNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: GoalEdgeVM edge }) return;
        _hoveringEdgeHit = false;
        _hoveringEdgeOverlay = false;
        _hoveredEditorEdge = null;
        _vm.GoalTreeEditor.StartEdgeLabelEdit(edge);
    }

    private void TreeEdgeDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: GoalEdgeVM edge }) return;
        _hoveringEdgeHit = false;
        _hoveringEdgeOverlay = false;
        _hoveredEditorEdge = null;
        _vm.GoalTreeEditor.RemoveEdge(edge);
    }

    private void TreeEdgeLabelBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox { IsVisible: true } box)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                box.Focus();
                box.SelectAll();
            }), DispatcherPriority.Input);
        }
    }

    private void TreeEdgeLabelBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: GoalEdgeVM edge }) return;
        if (e.Key is Key.Enter or Key.Escape)
        {
            _vm.GoalTreeEditor.CommitEdgeLabelEdit(edge);
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void TreeEdgeLabelBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: GoalEdgeVM edge })
            _vm.GoalTreeEditor.CommitEdgeLabelEdit(edge);
    }

    // ==================== 目标截止日期选择浮层 ====================

    private void DeadlinePickerClose_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.Close();

    private void DeadlinePickerScrim_Click(object sender, MouseButtonEventArgs e) => _vm.DeadlinePicker.Close();

    private void DeadlineToday_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.PickToday();

    private void DeadlineTomorrow_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.PickTomorrow();

    private void DeadlineEndOfWeek_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.PickEndOfWeek();

    private void DeadlineNextWeek_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.PickNextWeek();

    private void DeadlineClear_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.ClearDate();

    private void DeadlinePrevMonth_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.StepMonth(-1);

    private void DeadlineNextMonth_Click(object sender, RoutedEventArgs e) => _vm.DeadlinePicker.StepMonth(1);

    private void DeadlineDay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CalendarDayVM day })
            _vm.DeadlinePicker.SelectDate(day.Date);
    }

    private void DeadlineApplyManual_Click(object sender, RoutedEventArgs e)
        => _vm.DeadlinePicker.TryApplyManualText();

    private void DeadlineManualBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm.DeadlinePicker.TryApplyManualText();
        e.Handled = true;
    }

    // ==================== 目标树多选弹窗 ====================

    private void GoalPickerConfirm_Click(object sender, RoutedEventArgs e) => _vm.ConfirmGoalPicker();

    private void GoalPickerCancel_Click(object sender, RoutedEventArgs e) => _vm.CloseGoalPicker();

    private void GoalPickerScrim_Click(object sender, MouseButtonEventArgs e) => _vm.CloseGoalPicker();

    private void GoalPickerClear_Click(object sender, RoutedEventArgs e) => _vm.GoalPicker.ClearPicks();

    private void GoalPickerResetView_Click(object sender, RoutedEventArgs e) => _vm.GoalPicker.ResetViewport();

    private void GoalPickerViewport_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var mods = Keyboard.Modifiers;
        // 统一交互：仅 Ctrl+滚轮（触控板捏合）或 Alt+滚轮缩放；普通双指滑动一律平移不误缩放（DY-12）
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
        {
            var factor = Math.Pow(1.14, e.Delta / 120.0);
            _vm.GoalPicker.ZoomAt(factor, e.GetPosition(GoalPickerViewport));
            return;
        }

        _ = IsTouchpadWheel(e.Delta);
        if ((mods & ModifierKeys.Shift) != 0)
            _vm.GoalPicker.PanX += e.Delta * 0.45;
        else
            _vm.GoalPicker.PanY += e.Delta * 0.55;
    }

    // ==================== 标签 / 四象限 ====================

    private void Urgent_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskVM task) _vm.ToggleUrgent(task);
    }

    private void Important_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskVM task) _vm.ToggleImportant(task);
    }

    private void TagPageTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string raw } btn)
        {
            if (Enum.TryParse<TagPageTab>(raw, out var tab))
                _vm.SelectedTagPageTab = tab;
            SyncToggleBinding(btn);
        }
    }

    private void TagEntityInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm.SubmitTagEntityInput();
        e.Handled = true;
    }

    private void SubmitTagEntity_Click(object sender, RoutedEventArgs e)
        => _vm.SubmitTagEntityInput();

    private void EntityNameBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _inlineEditBeforeSnapshot = _vm.BeginUndoSnapshot();
        _inlineEditLabel = "重命名";
        _inlineEditOriginalName = (sender as FrameworkElement)?.DataContext switch
        {
            TagRowVM row => row.Tag.Name,
            PersonRowVM row => row.Person.Name,
            LocationRowVM row => row.Location.Name,
            _ => null
        };
    }

    private void EntityNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var original = _inlineEditOriginalName;
        _inlineEditOriginalName = null;

        switch ((sender as FrameworkElement)?.DataContext)
        {
            case TagRowVM row:
            {
                var trimmed = (row.Tag.Name ?? "").Trim().TrimStart('#').Trim();
                if (trimmed.Length == 0 || _vm.Store.FindTag(trimmed, row.Tag.Id) is not null)
                {
                    if (original is not null) row.Tag.Name = original;
                    _inlineEditBeforeSnapshot = null;
                    _vm.Notify(trimmed.Length == 0 ? "标签名称不能为空" : $"标签「#{trimmed}」已存在");
                    return;
                }
                if (row.Tag.Name != trimmed) row.Tag.Name = trimmed;
                if (trimmed == original)
                {
                    _inlineEditBeforeSnapshot = null;
                    return;
                }
                break;
            }
            case PersonRowVM row:
            {
                var trimmed = (row.Person.Name ?? "").Trim().TrimStart('@').Trim();
                if (trimmed.Length == 0 || _vm.Store.FindPerson(trimmed, row.Person.Id) is not null)
                {
                    if (original is not null) row.Person.Name = original;
                    _inlineEditBeforeSnapshot = null;
                    _vm.Notify(trimmed.Length == 0 ? "人物名称不能为空" : $"人物「@{trimmed}」已存在");
                    return;
                }
                if (row.Person.Name != trimmed) row.Person.Name = trimmed;
                if (trimmed == original)
                {
                    _inlineEditBeforeSnapshot = null;
                    return;
                }
                break;
            }
            case LocationRowVM row:
            {
                var trimmed = (row.Location.Name ?? "").Trim();
                if (trimmed.Length == 0 || _vm.Store.FindLocation(trimmed, row.Location.Id) is not null)
                {
                    if (original is not null) row.Location.Name = original;
                    _inlineEditBeforeSnapshot = null;
                    _vm.Notify(trimmed.Length == 0 ? "地点名称不能为空" : $"地点「{trimmed}」已存在");
                    return;
                }
                if (row.Location.Name != trimmed) row.Location.Name = trimmed;
                if (trimmed == original)
                {
                    _inlineEditBeforeSnapshot = null;
                    return;
                }
                break;
            }
        }

        if (_inlineEditBeforeSnapshot is { } snap)
        {
            _inlineEditBeforeSnapshot = null;
            _vm.CommitUndoSnapshot(_inlineEditLabel, snap);
        }
        _vm.OnEntityRenamed();
    }

    private void EntityNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void TagColorDot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TagVM tag } anchor) return;
        _colorPickerTag = tag;
        PopulateTagColorPalette(tag);
        TagColorPopup.PlacementTarget = anchor;
        TagColorPopup.IsOpen = true;
    }

    private void PopulateTagColorPalette(TagVM tag)
    {
        TagColorPaletteGrid.Children.Clear();
        var currentHex = tag.ColorHex;
        var ringBrush = TryFindResource("TextPrimary") as Brush ?? Brushes.Gray;
        var ghostStyle = TryFindResource("GhostButton") as Style;
        var iconFont = TryFindResource("IconFont") as FontFamily;

        foreach (var hex in DayStore.TagPalette)
        {
            var isCurrent = string.Equals(currentHex, hex, StringComparison.OrdinalIgnoreCase);
            var contentGrid = new Grid();

            if (isCurrent)
            {
                contentGrid.Children.Add(new Ellipse
                {
                    Width = 24,
                    Height = 24,
                    Stroke = ringBrush,
                    StrokeThickness = 1.5,
                    Opacity = 0.72
                });
            }

            contentGrid.Children.Add(new Ellipse
            {
                Width = 18,
                Height = 18,
                Fill = DayStore.BrushFromHex(hex)
            });

            if (isCurrent)
            {
                contentGrid.Children.Add(new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = iconFont,
                    FontSize = 9,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var btn = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                Content = contentGrid,
                ToolTip = hex
            };
            if (ghostStyle is not null) btn.Style = ghostStyle;
            System.Windows.Automation.AutomationProperties.SetName(btn, $"选择颜色 {hex}");

            var pickedHex = hex;
            btn.Click += (_, _) =>
            {
                if (_colorPickerTag is not null)
                    _vm.SetTagColor(_colorPickerTag, pickedHex);
                TagColorPopup.IsOpen = false;
            };

            TagColorPaletteGrid.Children.Add(btn);
        }
    }

    private void DeleteTagRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TagVM tag }) _vm.DeleteTag(tag);
    }

    private void DeletePersonRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PersonVM person }) _vm.DeletePerson(person);
    }

    private void DeleteLocationRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LocationVM location }) _vm.DeleteLocation(location);
    }

    // ==================== 标签 / 人物 / 地点 / 目标详情按日时间流弹窗 ====================

    private void OpenTagDetailModal(TagVM tag) => _vm.OpenTagDetail(tag);

    private void OpenPersonDetailModal(PersonVM person) => _vm.OpenPersonDetail(person);

    private void OpenLocationDetailModal(LocationVM location) => _vm.OpenLocationDetail(location);

    private void OpenGoalDetailModal(GoalVM goal) => _vm.OpenGoalDetail(goal);

    private void DetailColumn_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not ScrollViewer scroll || e.NewValue is not TagDayColumnVM || scroll.VerticalOffset == 0) return;
        _smoothScroller.Stop(scroll);
        scroll.ScrollToTop();
    }

    private void TagDetailClose_Click(object sender, RoutedEventArgs e)
    {
        StopTagDetailScrollAnimation();
        _vm.CloseTagDetail();
    }

    private void TagDetailScrim_Click(object sender, MouseButtonEventArgs e)
    {
        StopTagDetailScrollAnimation();
        _vm.CloseTagDetail();
    }

    private void TagDetailToday_Click(object sender, RoutedEventArgs e) => ScrollTagDetailToToday(animate: true);

    private void TagDetailScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!_vm.IsTagDetailOpen || _vm.IsEditorOpen || TagDetailScroll is not { } scroll) return;

        var offsetDelta = -e.Delta;
        var isTouchpad = IsTouchpadWheel(e.Delta);
        var smooth = !isTouchpad;
        var hasShift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (!hasShift)
        {
            var inner = FindScrollableAncestor(e.OriginalSource as DependencyObject, horizontal: false, offsetDelta, stopAt: scroll);
            if (inner is not null)
            {
                e.Handled = true;
                _smoothScroller.ScrollBy(inner, 0, offsetDelta * 0.35, smooth);
                return;
            }

            // 触控板自带原生横向双指滑动，天列竖滑到底时不再误甩横向日期列表（DY-12）
            if (isTouchpad)
            {
                e.Handled = true;
                return;
            }
        }

        StopTagDetailScrollAnimation();
        e.Handled = true;
        _smoothScroller.ScrollBy(scroll, offsetDelta * 0.40, 0, smooth);
    }

    private void ScrollTagDetailToToday(bool animate)
    {
        StopTagDetailScrollAnimation();
        if (_vm.TagDetailDays.Count == 0 || TagDetailScroll is not { } scroll) return;
        _smoothScroller.Stop(scroll);

        var targetH = Math.Max(0, _vm.TagDetailTodayIndex - 1) * TagDayColumnVM.ColumnWidth;

        if (!animate)
        {
            scroll.ScrollToHorizontalOffset(targetH);
            return;
        }

        _tagDetailScrollFromH = scroll.HorizontalOffset;
        _tagDetailScrollToH = Math.Min(targetH, scroll.ScrollableWidth);
        if (Math.Abs(_tagDetailScrollToH - _tagDetailScrollFromH) < 1) return;

        _tagDetailScrollAnimStart = DateTime.UtcNow;
        _tagDetailScrollAnimHandler = OnTagDetailScrollAnimationFrame;
        CompositionTarget.Rendering += _tagDetailScrollAnimHandler;
    }

    private void OnTagDetailScrollAnimationFrame(object? sender, EventArgs e)
    {
        if (TagDetailScroll is not { } scroll)
        {
            StopTagDetailScrollAnimation();
            return;
        }

        var elapsed = (DateTime.UtcNow - _tagDetailScrollAnimStart).TotalMilliseconds;
        var t = Math.Clamp(elapsed / Motion.M.TotalMilliseconds, 0, 1);
        var eased = Motion.EaseOut.Ease(t);

        scroll.ScrollToHorizontalOffset(
            _tagDetailScrollFromH + (_tagDetailScrollToH - _tagDetailScrollFromH) * eased);

        if (t >= 1) StopTagDetailScrollAnimation();
    }

    private void StopTagDetailScrollAnimation()
    {
        if (_tagDetailScrollAnimHandler is null) return;
        CompositionTarget.Rendering -= _tagDetailScrollAnimHandler;
        _tagDetailScrollAnimHandler = null;
    }

    // ==================== 视图（时间轴） ====================

    private void Zoom_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int index } || BodyScroll is not { } body) return;

        StopScrollAnimation();

        var targetPx = _vm.PresetPxPerHour(index);
        var centerY = body.ViewportHeight * 0.5;
        StartSmoothZoom(targetPx, centerY);
    }

    private void PageTimeline_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_vm.IsEditorOpen || _vm.IsImportConfirmOpen || _vm.IsSettingsOpen || _vm.IsPresetManagerOpen) return;
        if (BodyScroll is not { } body) return;

        var mods = Keyboard.Modifiers;
        // Windows 精密触控板双指捏合发送 Ctrl+MouseWheel，同时保留 Alt+MouseWheel 缩放
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
        {
            e.Handled = true;
            StopScrollAnimation();
            var factor = Math.Pow(1.18, e.Delta / 120.0);
            var basePx = _zoomAnimHandler is not null ? _zoomTargetPx : _vm.PxPerHourValue;
            var anchorY = Math.Clamp(e.GetPosition(body).Y, 0, Math.Max(1, body.ViewportHeight));
            StartSmoothZoom(basePx * factor, anchorY);
            return;
        }

        // 工具条里的快捷卡片区如果横向溢出，优先横向滚它自己
        var isTouchpad = IsTouchpadWheel(e.Delta);
        if (PresetsScroll is { } presets && IsInsideElement(e.GetPosition(this), presets) && presets.ScrollableWidth > 0)
        {
            e.Handled = true;
            _smoothScroller.ScrollBy(presets, -e.Delta * 0.35, 0, smooth: !isTouchpad);
            return;
        }

        if ((mods & ModifierKeys.Shift) != 0)
        {
            e.Handled = true;
            ScrollTimelineBy(-e.Delta * 0.45, 0, smooth: !isTouchpad);
            return;
        }

        e.Handled = true;
        ScrollTimelineBy(0, -e.Delta * 0.35, smooth: !isTouchpad);
    }

    private void ScrollTimelineBy(double horizontal, double vertical, bool smooth = true)
    {
        if (BodyScroll is not { } body) return;
        StopZoomAnimation();

        var hasH = Math.Abs(horizontal) > double.Epsilon;
        var hasV = Math.Abs(vertical) > double.Epsilon;
        if (!hasH && !hasV) return;

        // 触底反馈检测（DY-06）
        if (hasV)
        {
            if (body.VerticalOffset <= 0.5 && vertical < 0)
                TriggerTimelineVerticalEdgeFeedback(isTop: true, Math.Abs(vertical));
            else if (body.VerticalOffset >= body.ScrollableHeight - 0.5 && vertical > 0)
                TriggerTimelineVerticalEdgeFeedback(isTop: false, Math.Abs(vertical));
        }

        if (!smooth || !SystemParameters.ClientAreaAnimation)
        {
            // 分轴独立：仅停掉本次更新的轴，避免触控板双指斜滑 H/V 互相清零（DY-12）
            if (hasH)
            {
                _wheelScrollActiveH = false;
                _scrollToH = body.HorizontalOffset;
                body.ScrollToHorizontalOffset(Math.Clamp(body.HorizontalOffset + horizontal, 0, body.ScrollableWidth));
                _scrollToH = body.HorizontalOffset;
            }
            if (hasV)
            {
                _wheelScrollActiveV = false;
                _scrollToV = body.VerticalOffset;
                body.ScrollToVerticalOffset(Math.Clamp(body.VerticalOffset + vertical, 0, body.ScrollableHeight));
                _scrollToV = body.VerticalOffset;
            }
            if (!_wheelScrollActiveH && !_wheelScrollActiveV && _wheelScrolling)
                StopScrollAnimation();
            return;
        }

        if (!_wheelScrolling)
        {
            StopScrollAnimation();
            _scrollToH = body.HorizontalOffset;
            _scrollToV = body.VerticalOffset;
        }

        if (hasH)
        {
            var baseH = _wheelScrollActiveH ? _scrollToH : body.HorizontalOffset;
            if (horizontal * (baseH - body.HorizontalOffset) < 0) baseH = body.HorizontalOffset;
            _scrollToH = Math.Clamp(baseH + horizontal, 0, body.ScrollableWidth);
            _wheelScrollActiveH = true;
        }
        if (hasV)
        {
            var baseV = _wheelScrollActiveV ? _scrollToV : body.VerticalOffset;
            if (vertical * (baseV - body.VerticalOffset) < 0) baseV = body.VerticalOffset;
            _scrollToV = Math.Clamp(baseV + vertical, 0, body.ScrollableHeight);
            _wheelScrollActiveV = true;
        }

        if (_wheelScrolling) return;
        _wheelScrolling = true;
        _wheelScrollLastTick = System.Diagnostics.Stopwatch.GetTimestamp();
        _scrollAnimHandler = OnWheelScrollFrame;
        CompositionTarget.Rendering += _scrollAnimHandler;
    }

    private void OnWheelScrollFrame(object? sender, EventArgs e)
    {
        if (!_vm.IsTimeline || !IsVisible || BodyScroll is not { } body)
        {
            StopScrollAnimation();
            return;
        }

        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var dt = Math.Clamp(System.Diagnostics.Stopwatch.GetElapsedTime(_wheelScrollLastTick, now).TotalSeconds, 0.001, 0.05);
        _wheelScrollLastTick = now;
        var blend = 1 - Math.Exp(-dt * 32);

        if (_wheelScrollActiveH)
        {
            _scrollToH = Math.Clamp(_scrollToH, 0, body.ScrollableWidth);
            var remainingH = _scrollToH - body.HorizontalOffset;
            if (Math.Abs(remainingH) < 0.5)
            {
                body.ScrollToHorizontalOffset(_scrollToH);
                _wheelScrollActiveH = false;
            }
            else
            {
                body.ScrollToHorizontalOffset(body.HorizontalOffset + remainingH * blend);
            }
        }

        if (_wheelScrollActiveV)
        {
            _scrollToV = Math.Clamp(_scrollToV, 0, body.ScrollableHeight);
            var remainingV = _scrollToV - body.VerticalOffset;
            if (Math.Abs(remainingV) < 0.5)
            {
                body.ScrollToVerticalOffset(_scrollToV);
                _wheelScrollActiveV = false;
            }
            else
            {
                body.ScrollToVerticalOffset(body.VerticalOffset + remainingV * blend);
            }
        }

        if (!_wheelScrollActiveH && !_wheelScrollActiveV) StopScrollAnimation();
    }

    private void StartSmoothZoom(double targetPx, double anchorViewportY)
    {
        if (BodyScroll is not { } body) return;
        _zoomTargetPx = Math.Clamp(targetPx, MainViewModel.MinPxPerHour, MainViewModel.MaxPxPerHour);
        _zoomAnchorViewportY = Math.Clamp(anchorViewportY, 0, Math.Max(1, body.ViewportHeight));

        var currentPx = _vm.PxPerHourValue;
        _zoomAnchorHours = currentPx > 0 ? (body.VerticalOffset + _zoomAnchorViewportY) / currentPx : 0;

        if (_zoomAnimHandler is null)
        {
            _vm.BeginSmoothZoom();
            _zoomAnimLastTick = DateTime.UtcNow;
            _zoomAnimHandler = OnZoomAnimationFrame;
            CompositionTarget.Rendering += _zoomAnimHandler;
        }
    }

    private void OnZoomAnimationFrame(object? sender, EventArgs e)
    {
        if (BodyScroll is not { } body)
        {
            StopZoomAnimation();
            return;
        }

        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _zoomAnimLastTick).TotalSeconds, 0.001, 0.05);
        _zoomAnimLastTick = now;

        var current = _vm.PxPerHourValue;
        var diff = _zoomTargetPx - current;
        var done = Math.Abs(diff) < 0.35;
        var nextPx = done ? _zoomTargetPx : current + diff * (1.0 - Math.Exp(-dt * 28.0));

        var scrollableHeight = Math.Max(0, 24 * nextPx - body.ViewportHeight);
        var offset = Math.Clamp(_zoomAnchorHours * nextPx - _zoomAnchorViewportY, 0, scrollableHeight);
        _vm.SetPxPerHour(nextPx, offset);
        body.ScrollToVerticalOffset(offset);

        if (done) StopZoomAnimation();
    }

    private void StopZoomAnimation()
    {
        if (_zoomAnimHandler is null) return;
        CompositionTarget.Rendering -= _zoomAnimHandler;
        _zoomAnimHandler = null;
        _vm.EndSmoothZoom();
    }

    private void Today_Click(object sender, RoutedEventArgs e)
    {
        if (!_vm.IsTodayInTimelineWindow)
        {
            _adjustingTimelineWindow = true;
            try
            {
                _vm.ResetTimelineWindowToToday();
                BodyScroll?.UpdateLayout();
                ScrollToToday();
            }
            finally
            {
                _adjustingTimelineWindow = false;
            }
            return;
        }
        SmoothScrollToToday();
    }

    private (double Horizontal, double Vertical) GetTodayNowScrollOffset()
    {
        _vm.RefreshCurrentTime();
        var h = Math.Max(0, (_vm.TodayIndex - 1) * MainViewModel.DayWidth);
        var maxV = Math.Max(0, _vm.GridHeight - (BodyScroll?.ViewportHeight ?? 0));
        var v = Math.Clamp(_vm.NowLineTop - 44, 0, maxV);
        return (h, v);
    }

    private void ScrollToToday()
    {
        StopZoomAnimation();
        StopScrollAnimation();
        if (BodyScroll is not { } body) return;
        var (h, v) = GetTodayNowScrollOffset();
        body.ScrollToHorizontalOffset(h);
        body.ScrollToVerticalOffset(v);
    }

    private void SmoothScrollToToday()
    {
        StopZoomAnimation();
        StopScrollAnimation();
        if (BodyScroll is not { } body) return;

        var (h, v) = GetTodayNowScrollOffset();
        _scrollFromH = body.HorizontalOffset;
        _scrollToH = h;
        _scrollFromV = body.VerticalOffset;
        _scrollToV = v;

        if (Math.Abs(_scrollToH - _scrollFromH) < 1 && Math.Abs(_scrollToV - _scrollFromV) < 1) return;

        _scrollAnimStart = DateTime.UtcNow;
        _scrollAnimHandler = OnScrollAnimationFrame;
        CompositionTarget.Rendering += _scrollAnimHandler;
    }

    private void OnScrollAnimationFrame(object? sender, EventArgs e)
    {
        if (BodyScroll is not { } body)
        {
            StopScrollAnimation();
            return;
        }

        var elapsed = (DateTime.UtcNow - _scrollAnimStart).TotalMilliseconds;
        var t = Math.Clamp(elapsed / Motion.M.TotalMilliseconds, 0, 1);
        var eased = Motion.EaseOut.Ease(t);

        body.ScrollToHorizontalOffset(_scrollFromH + (_scrollToH - _scrollFromH) * eased);
        body.ScrollToVerticalOffset(_scrollFromV + (_scrollToV - _scrollFromV) * eased);

        if (t >= 1) StopScrollAnimation();
    }

    private void StopScrollAnimation()
    {
        _wheelScrolling = false;
        _wheelScrollActiveH = false;
        _wheelScrollActiveV = false;
        if (_scrollAnimHandler is null) return;
        CompositionTarget.Rendering -= _scrollAnimHandler;
        _scrollAnimHandler = null;
    }

    private void BodyScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer body || !ReferenceEquals(e.OriginalSource, body)) return;
        if (e.HorizontalChange != 0 || e.ViewportWidthChange != 0)
            HeaderScroll?.ScrollToHorizontalOffset(body.HorizontalOffset);
        if (e.VerticalChange != 0 || e.ViewportHeightChange != 0 || e.ExtentHeightChange != 0)
            GutterScroll?.ScrollToVerticalOffset(body.VerticalOffset);
        _vm.SetTimelineViewport(body.HorizontalOffset, body.VerticalOffset, body.ViewportWidth, body.ViewportHeight);

        // 动态滑动窗口无限加载（DY-05）：主动拖拽/新建/缩放期间暂缓前插/裁剪避免索引抖动
        if (!_adjustingTimelineWindow && _vm.IsTimeline && _vm.TimelineDays.Count > 0 &&
            body.ViewportWidth > 0 &&
            !_draggingBlock && !_draggingPreset && !_creating && _zoomAnimHandler is null)
        {
            const double threshold = 5 * MainViewModel.DayWidth;
            _adjustingTimelineWindow = true;
            try
            {
                if (body.HorizontalOffset < threshold)
                {
                    var added = _vm.PrependTimelineDays(MainViewModel.TimelineExtendBatchDays);
                    if (added > 0)
                    {
                        var shift = added * MainViewModel.DayWidth;
                        body.UpdateLayout();
                        var newOffset = body.HorizontalOffset + shift;
                        body.ScrollToHorizontalOffset(newOffset);
                        HeaderScroll?.ScrollToHorizontalOffset(newOffset);
                        _scrollFromH += shift;
                        _scrollToH += shift;
                        _panStartH += shift;
                        _vm.SetTimelineViewport(newOffset, body.VerticalOffset, body.ViewportWidth, body.ViewportHeight);
                    }
                }
                else if (body.ScrollableWidth > 0 && body.ScrollableWidth - body.HorizontalOffset < threshold)
                {
                    _vm.AppendTimelineDays(MainViewModel.TimelineExtendBatchDays);
                }

                if (!_panning && _scrollAnimHandler is null &&
                    _vm.TrimTimelineWindowIfNeeded(body.HorizontalOffset, body.ViewportWidth, out var trimmedLeading) > 0 &&
                    trimmedLeading > 0)
                {
                    var shift = trimmedLeading * MainViewModel.DayWidth;
                    body.UpdateLayout();
                    var newOffset = Math.Max(0, body.HorizontalOffset - shift);
                    body.ScrollToHorizontalOffset(newOffset);
                    HeaderScroll?.ScrollToHorizontalOffset(newOffset);
                    _scrollFromH = Math.Max(0, _scrollFromH - shift);
                    _scrollToH = Math.Max(0, _scrollToH - shift);
                    _panStartH = Math.Max(0, _panStartH - shift);
                    _vm.SetTimelineViewport(newOffset, body.VerticalOffset, body.ViewportWidth, body.ViewportHeight);
                }
            }
            finally
            {
                _adjustingTimelineWindow = false;
            }
        }
    }

    private void TriggerTimelineVerticalEdgeFeedback(bool isTop, double magnitude)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var norm = Math.Clamp(magnitude / 48.0, 0.25, 1.0);
        _timelineEdgeBounceTop = isTop;
        _timelineEdgeBounceTargetY = (isTop ? 1.0 : -1.0) * (2.5 + 3.5 * norm);
        _timelineEdgeBounceTime = DateTime.UtcNow;

        if (_timelineEdgeBounceHandler is not null) return;
        _timelineEdgeBounceHandler = OnTimelineEdgeBounceFrame;
        CompositionTarget.Rendering += _timelineEdgeBounceHandler;
    }

    private void OnTimelineEdgeBounceFrame(object? sender, EventArgs e)
    {
        var elapsed = (DateTime.UtcNow - _timelineEdgeBounceTime).TotalMilliseconds;
        const double totalMs = 180.0;
        var t = Math.Clamp(elapsed / totalMs, 0, 1);
        var decay = 1.0 - Motion.EaseOut.Ease(t);

        if (TimelineOverscrollTransform is { } tf)
            tf.Y = _timelineEdgeBounceTargetY * decay;
        if (TimelineTopEdgeHint is { } topHint)
            topHint.Opacity = _timelineEdgeBounceTop ? 0.55 * decay : 0;
        if (TimelineBottomEdgeHint is { } botHint)
            botHint.Opacity = !_timelineEdgeBounceTop ? 0.55 * decay : 0;

        if (t >= 1) ResetTimelineVerticalEdgeFeedback();
    }

    private void ResetTimelineVerticalEdgeFeedback()
    {
        if (_timelineEdgeBounceHandler is not null)
        {
            CompositionTarget.Rendering -= _timelineEdgeBounceHandler;
            _timelineEdgeBounceHandler = null;
        }
        if (TimelineOverscrollTransform is { } tf) tf.Y = 0;
        if (TimelineTopEdgeHint is { } topHint) topHint.Opacity = 0;
        if (TimelineBottomEdgeHint is { } botHint) botHint.Opacity = 0;
    }

    private void TimelineDeadlineBadge_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: TimelineDeadlineMarkerVM marker }) return;
        if (marker.Items.Count == 1)
        {
            _vm.OpenDeadlineItem(marker.Items[0]);
            return;
        }

        TimelineDeadlinePopupList.ItemsSource = marker.Items;
        TimelineDeadlinePopup.PlacementTarget = (UIElement)sender;
        TimelineDeadlinePopup.IsOpen = true;
    }

    private void TimelineDeadlineItem_Click(object sender, RoutedEventArgs e)
    {
        TimelineDeadlinePopup.IsOpen = false;
        if (sender is FrameworkElement { DataContext: TimelineDeadlineItemVM item })
            _vm.OpenDeadlineItem(item);
    }

    private void AddWorkHourSegment_Click(object sender, RoutedEventArgs e) => _vm.AddWorkHourSegment();

    private void RemoveWorkHourSegment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WorkHourSegmentEditVM row })
            _vm.RemoveWorkHourSegment(row);
    }

    private void ResetWorkHours_Click(object sender, RoutedEventArgs e) => _vm.ResetWorkHoursToDefault();

    // ==================== 时间是手打字 ====================

    private void TimeBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitTime(sender as TextBox);
        e.Handled = true;
    }

    private void TimeBox_LostFocus(object sender, RoutedEventArgs e) => CommitTime(sender as TextBox);

    private void CommitTime(TextBox? box)
    {
        if (box?.DataContext is not TaskVM task) return;

        var text = (box.Text ?? "").Trim();
        if (text.Length == 0)
        {
            _vm.ClearTime(task);
            return;
        }

        if (TryParseRange(text, out var start, out var end))
        {
            _vm.SetTime(task, start, end);
            box.Text = task.TimeLabel;
        }
        else
        {
            box.Text = task.TimeLabel;
        }
    }

    private static bool TryParseRange(string text, out TimeSpan start, out TimeSpan end)
    {
        start = default;
        end = default;

        var parts = text.Split(new[] { '-', '–', '—', '~', ' ', '到' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !TryParseClock(parts[0], out start)) return false;

        if (parts.Length == 1)
        {
            end = start.Add(TimeSpan.FromMinutes(30));
            return true;
        }

        if (!TryParseClock(parts[1], out end)) return false;
        if (end <= start) end = start.Add(TimeSpan.FromMinutes(30));
        return true;
    }

    private static bool TryParseClock(string text, out TimeSpan value)
    {
        value = default;
        text = text.Trim();

        if (text.Contains(':'))
            return TimeSpan.TryParse(text, out value) && value >= TimeSpan.Zero && value < TimeSpan.FromDays(1);

        if (int.TryParse(text, out var hour) && hour is >= 0 and < 24)
        {
            value = TimeSpan.FromHours(hour);
            return true;
        }

        return false;
    }

    // ==================== 窗口级键盘 ====================

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (actualKey == Key.ImeProcessed) actualKey = e.ImeProcessedKey;

        // 快捷键录制模式：最优先拦截并保存新按键定义
        if (_vm.IsSettingsOpen && _vm.IsRecordingShortcut)
        {
            if (actualKey == Key.None || ShortcutGesture.IsModifierOnly(actualKey))
            {
                e.Handled = true;
                return;
            }

            if (_vm.CommitRecordedShortcut(Keyboard.Modifiers, actualKey))
            {
                e.Handled = true;
                return;
            }
        }

        // 拦截单独的 Alt 键，防止 Alt+滚轮缩放松开后激活 Win32 系统菜单模式而吞掉后续滚轮事件
        if (e.Key == Key.System && e.SystemKey is Key.LeftAlt or Key.RightAlt)
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_vm.IntervalSummary.IsOpen)
            {
                _vm.DismissIntervalSummary();
                e.Handled = true;
                return;
            }

            if (_isFocusDurationOpen)
            {
                CloseFocusDurationPicker();
                e.Handled = true;
                return;
            }

            if (_vm.DeadlinePicker.IsOpen)
            {
                _vm.DeadlinePicker.Close();
                e.Handled = true;
                return;
            }

            if (_vm.IsGoalPickerOpen)
            {
                _vm.CloseGoalPicker();
                e.Handled = true;
                return;
            }

            if (_vm.IsGoalTreeEditorOpen)
            {
                if (_draggingEditorPort)
                {
                    _draggingEditorPort = false;
                    _vm.GoalTreeEditor.CancelPortDrag();
                    if (IsMouseCaptured) ReleaseMouseCapture();
                    Mouse.Capture(null);
                }
                else if (_vm.GoalTreeEditor.IsConnectMenuOpen)
                {
                    _vm.GoalTreeEditor.CancelConnectMenu();
                }
                else if (_vm.GoalTreeEditor.IsLinking)
                {
                    _vm.GoalTreeEditor.ClearLinkMode();
                }
                else
                {
                    _vm.CloseGoalTreeEditor();
                }
                e.Handled = true;
                return;
            }

            if (_vm.IsExportDialogOpen)
            {
                ClearExportPasswordBoxes();
                _vm.CloseExportDialog();
                e.Handled = true;
                return;
            }

            if (_vm.IsImportConfirmOpen)
            {
                _vm.CancelImportConfirm();
                e.Handled = true;
                return;
            }

            if (_vm.IsSearchOpen)
            {
                _vm.CloseSearch();
                e.Handled = true;
                return;
            }

            if (_vm.IsSettingsOpen)
            {
                _vm.CloseSettings();
                e.Handled = true;
                return;
            }

            if (TimelineDeadlinePopup.IsOpen)
            {
                TimelineDeadlinePopup.IsOpen = false;
                e.Handled = true;
                return;
            }

            if (_vm.IsPresetManagerOpen)
            {
                _vm.ClosePresetManager();
                e.Handled = true;
                return;
            }

            if (_vm.IsEditorOpen)
            {
                _vm.CloseEditor();
                e.Handled = true;
                return;
            }

            if (_vm.IsTagDetailOpen)
            {
                StopTagDetailScrollAnimation();
                _vm.CloseTagDetail();
                e.Handled = true;
                return;
            }

            if (_panning || _goalPanTarget != GoalCanvasTarget.None || _resizingBlock || _dragging || _draggingBlock || _draggingPreset || _creating || _draggingEditorNode || _draggingEditorPort || _draggingCardGoalNode)
            {
                CancelActiveInteractions();
                e.Handled = true;
                return;
            }

            _vm.CollapseAll();
            return;
        }

        var modalBlocksGlobal = _isFocusDurationOpen || _vm.DeadlinePicker.IsOpen || _vm.IsSearchOpen || _vm.IsEditorOpen || _vm.IsExportDialogOpen || _vm.IsImportConfirmOpen || _vm.IsSettingsOpen || _vm.IsPresetManagerOpen || _vm.IsTagDetailOpen;
        var canSpacePan = (!_vm.DeadlinePicker.IsOpen && (_vm.IsGoalPickerOpen || _vm.IsGoalTreeEditorOpen || (!modalBlocksGlobal && (_vm.IsTimeline || _vm.IsGoals))))
                          && Keyboard.FocusedElement is not TextBoxBase;

        if (e.Key == Key.Space && canSpacePan)
        {
            if (!_spacePanKeyDown)
            {
                _spacePanKeyDown = true;
                UpdatePanCursor();
            }
            e.Handled = true;
            return;
        }

        var mods = Keyboard.Modifiers;

        // 搜索面板内部若按了关闭搜索的快捷键（再次按 Ctrl+K），也顺手收起
        if (_vm.IsSearchOpen && _vm.MatchesShortcut(ShortcutIds.AppSearch, mods, actualKey))
        {
            _vm.CloseSearch();
            e.Handled = true;
            return;
        }

        // 弹窗开着就别再响应主界面应用内快捷键
        if (modalBlocksGlobal || _vm.IsGoalPickerOpen || _vm.IsGoalTreeEditorOpen) return;

        if (_vm.MatchesShortcut(ShortcutIds.AppSearch, mods, actualKey) ||
            (mods == ModifierKeys.Control && actualKey == Key.F && string.IsNullOrEmpty(_vm.GetShortcutGesture(ShortcutIds.AppSearch))))
        {
            _vm.CollapseAll();
            _vm.OpenSearch();
            FocusSearchInput();
            e.Handled = true;
            return;
        }

        var isEditingText = Keyboard.FocusedElement is TextBoxBase tb && !tb.IsReadOnly;

        if (!isEditingText && _vm.MatchesShortcut(ShortcutIds.AppUndo, mods, actualKey))
        {
            _vm.Undo();
            e.Handled = true;
            return;
        }

        if (!isEditingText && (_vm.MatchesShortcut(ShortcutIds.AppRedo, mods, actualKey) ||
            (mods == (ModifierKeys.Control | ModifierKeys.Shift) && actualKey == Key.Z)))
        {
            _vm.Redo();
            e.Handled = true;
            return;
        }

        if (_vm.MatchesShortcut(ShortcutIds.AppNewSchedule, mods, actualKey))
        {
            _vm.CollapseAll();
            _vm.OpenQuickNewSchedule();
            FocusEditorTitle();
            e.Handled = true;
            return;
        }

        if (_vm.MatchesShortcut(ShortcutIds.AppSettings, mods, actualKey))
        {
            _vm.OpenSettings();
            e.Handled = true;
            return;
        }

        ReadOnlySpan<string> navIds =
        [
            ShortcutIds.AppNav1, ShortcutIds.AppNav2, ShortcutIds.AppNav3, ShortcutIds.AppNav4,
            ShortcutIds.AppNav5, ShortcutIds.AppNav6, ShortcutIds.AppNav7, ShortcutIds.AppNav8,
            ShortcutIds.AppNav9
        ];
        for (var i = 0; i < navIds.Length; i++)
        {
            if (_vm.MatchesShortcut(navIds[i], mods, actualKey))
            {
                _vm.NavigateToPageIndex(i + 1);
                if (_vm.IsTimeline)
                    Dispatcher.BeginInvoke(new Action(ScrollToToday), DispatcherPriority.Loaded);
                e.Handled = true;
                return;
            }
        }
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.System && e.SystemKey is Key.LeftAlt or Key.RightAlt)
        {
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Space) return;

        _spacePanKeyDown = false;
        if (!_panning && _goalPanTarget == GoalCanvasTarget.None) UpdatePanCursor();
    }

    // ==================== 视图 / 目标导图画布自由拖动（右键 / 空格+左键） ====================

    private void OnPreviewRightDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm.DeadlinePicker.IsOpen) return;

        var p = e.GetPosition(this);
        var src = e.OriginalSource as DependencyObject;

        if (_vm.IsGoalPickerOpen && IsInsideElement(p, GoalPickerViewport))
        {
            BeginGoalCanvasPan(GoalCanvasTarget.Picker, null, p, rightButton: true);
            e.Handled = true;
            return;
        }

        if (_vm.IsGoalTreeEditorOpen && IsInsideElement(p, TreeEditorViewport))
        {
            _vm.GoalTreeEditor.CancelConnectMenu();
            BeginGoalCanvasPan(GoalCanvasTarget.TreeEditor, null, p, rightButton: true);
            e.Handled = true;
            return;
        }

        if (_vm.IsEditorOpen || _vm.IsImportConfirmOpen || _vm.IsSettingsOpen || _vm.IsPresetManagerOpen || _vm.IsTagDetailOpen || _vm.IsGoalPickerOpen || _vm.IsGoalTreeEditorOpen)
            return;

        if (_vm.IsGoals && FindAncestorTag(src, "goalcanvas") is FrameworkElement { DataContext: GoalVM goalCard } && !IsInteractive(src))
        {
            BeginGoalCanvasPan(GoalCanvasTarget.Card, goalCard, p, rightButton: true);
            e.Handled = true;
            return;
        }

        if (!_vm.IsTimeline) return;
        if (IsInteractive(src)) return;
        if (!IsInsideBody(p)) return;

        BeginPan(p, rightButton: true);
        e.Handled = true;
    }

    private void OnPreviewRightUp(object sender, MouseButtonEventArgs e)
    {
        if (_goalPanTarget != GoalCanvasTarget.None && _goalPanRightButton)
        {
            EndGoalCanvasPan();
            e.Handled = true;
            return;
        }

        if (!_panning || !_panWithRightButton) return;

        EndPan();
        e.Handled = true;
    }

    private void BeginGoalCanvasPan(GoalCanvasTarget target, GoalVM? card, Point p, bool rightButton)
    {
        _goalPanTarget = target;
        _goalPanCard = card;
        _goalPanRightButton = rightButton;
        _goalPanStartPoint = p;

        switch (target)
        {
            case GoalCanvasTarget.Card when card is not null:
                card.ClearHoverNode();
                _goalPanStartX = card.ViewPanX;
                _goalPanStartY = card.ViewPanY;
                break;
            case GoalCanvasTarget.TreeEditor:
                StopTreePanAnimation();
                _goalPanStartX = _vm.GoalTreeEditor.PanX;
                _goalPanStartY = _vm.GoalTreeEditor.PanY;
                _treePanTargetX = _goalPanStartX;
                _treePanTargetY = _goalPanStartY;
                _treePanVelX = 0;
                _treePanVelY = 0;
                _treePanPrevMouseX = p.X;
                _treePanPrevMouseY = p.Y;
                _treePanLastSampleTick = Stopwatch.GetTimestamp();
                break;
            case GoalCanvasTarget.Picker:
                _goalPanStartX = _vm.GoalPicker.PanX;
                _goalPanStartY = _vm.GoalPicker.PanY;
                break;
        }

        Mouse.OverrideCursor = Cursors.SizeAll;
        Mouse.Capture(this, CaptureMode.SubTree);
    }

    private void UpdateGoalCanvasPan(Point p)
    {
        var dx = p.X - _goalPanStartPoint.X;
        var dy = p.Y - _goalPanStartPoint.Y;

        switch (_goalPanTarget)
        {
            case GoalCanvasTarget.Card when _goalPanCard is not null:
                _goalPanCard.ViewPanX = _goalPanStartX + dx;
                _goalPanCard.ViewPanY = _goalPanStartY + dy;
                break;
            case GoalCanvasTarget.TreeEditor:
                var now = Stopwatch.GetTimestamp();
                var sampleDt = Stopwatch.GetElapsedTime(_treePanLastSampleTick, now).TotalSeconds;
                if (sampleDt > 0.002)
                {
                    var instVx = (p.X - _treePanPrevMouseX) / sampleDt;
                    var instVy = (p.Y - _treePanPrevMouseY) / sampleDt;
                    _treePanVelX = _treePanVelX * 0.45 + instVx * 0.55;
                    _treePanVelY = _treePanVelY * 0.45 + instVy * 0.55;
                    _treePanPrevMouseX = p.X;
                    _treePanPrevMouseY = p.Y;
                    _treePanLastSampleTick = now;
                }
                _treePanTargetX = _goalPanStartX + dx;
                _treePanTargetY = _goalPanStartY + dy;
                StartTreePanAnimation(coast: false);
                break;
            case GoalCanvasTarget.Picker:
                _vm.GoalPicker.PanX = _goalPanStartX + dx;
                _vm.GoalPicker.PanY = _goalPanStartY + dy;
                break;
        }
    }

    private void EndGoalCanvasPan()
    {
        if (_goalPanTarget == GoalCanvasTarget.None) return;

        var wasTreeEditor = _goalPanTarget == GoalCanvasTarget.TreeEditor;
        _goalPanTarget = GoalCanvasTarget.None;
        _goalPanCard = null;
        UpdatePanCursor();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.Capture(null);

        if (wasTreeEditor && SystemParameters.ClientAreaAnimation)
        {
            var sinceLastMove = Stopwatch.GetElapsedTime(_treePanLastSampleTick, Stopwatch.GetTimestamp()).TotalSeconds;
            if (sinceLastMove < 0.06)
            {
                var speed = Math.Sqrt(_treePanVelX * _treePanVelX + _treePanVelY * _treePanVelY);
                if (speed > 80)
                {
                    var throwX = Math.Clamp(_treePanVelX * 0.14, -260, 260);
                    var throwY = Math.Clamp(_treePanVelY * 0.14, -260, 260);
                    _treePanTargetX += throwX;
                    _treePanTargetY += throwY;
                    StartTreePanAnimation(coast: true);
                }
            }
        }
    }

    private void PanTreeEditorBy(double dx, double dy, bool smooth)
    {
        var hasX = Math.Abs(dx) > double.Epsilon;
        var hasY = Math.Abs(dy) > double.Epsilon;
        if (!hasX && !hasY) return;

        if (!smooth || !SystemParameters.ClientAreaAnimation)
        {
            // 分轴独立：触控板双指斜滑时只停掉本次更新的轴，避免 X/Y 互相清除（DY-12）
            if (hasX)
            {
                _treePanActiveX = false;
                _vm.GoalTreeEditor.PanX += dx;
                _treePanTargetX = _vm.GoalTreeEditor.PanX;
            }
            if (hasY)
            {
                _treePanActiveY = false;
                _vm.GoalTreeEditor.PanY += dy;
                _treePanTargetY = _vm.GoalTreeEditor.PanY;
            }
            if (!_treePanActiveX && !_treePanActiveY && _goalPanTarget != GoalCanvasTarget.TreeEditor)
                StopTreePanAnimation();
            return;
        }

        if (hasX)
        {
            var baseX = _treePanActiveX ? _treePanTargetX : _vm.GoalTreeEditor.PanX;
            if (dx * (baseX - _vm.GoalTreeEditor.PanX) < 0) baseX = _vm.GoalTreeEditor.PanX;
            _treePanTargetX = baseX + dx;
            _treePanActiveX = true;
        }
        if (hasY)
        {
            var baseY = _treePanActiveY ? _treePanTargetY : _vm.GoalTreeEditor.PanY;
            if (dy * (baseY - _vm.GoalTreeEditor.PanY) < 0) baseY = _vm.GoalTreeEditor.PanY;
            _treePanTargetY = baseY + dy;
            _treePanActiveY = true;
        }
        StartTreePanAnimation(coast: true);
    }

    private void StartTreePanAnimation(bool coast)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            _vm.GoalTreeEditor.PanX = _treePanTargetX;
            _vm.GoalTreeEditor.PanY = _treePanTargetY;
            StopTreePanAnimation();
            return;
        }

        _treePanCoastMode = coast;
        if (!coast)
        {
            _treePanActiveX = true;
            _treePanActiveY = true;
        }
        if (_treePanRenderHandler is not null) return;
        _treePanLastFrameTick = Stopwatch.GetTimestamp();
        _treePanRenderHandler = OnTreePanAnimationFrame;
        CompositionTarget.Rendering += _treePanRenderHandler;
    }

    private void OnTreePanAnimationFrame(object? sender, EventArgs e)
    {
        if (!_vm.IsGoalTreeEditorOpen || _cleanedUp)
        {
            StopTreePanAnimation();
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var dt = Math.Clamp(Stopwatch.GetElapsedTime(_treePanLastFrameTick, now).TotalSeconds, 0.001, 0.05);
        _treePanLastFrameTick = now;

        var rate = _treePanCoastMode ? 16.0 : 42.0;
        var blend = 1.0 - Math.Exp(-dt * rate);

        if (_treePanActiveX)
        {
            var curX = _vm.GoalTreeEditor.PanX;
            var remX = _treePanTargetX - curX;
            if (Math.Abs(remX) < 0.35)
            {
                _vm.GoalTreeEditor.PanX = _treePanTargetX;
                _treePanActiveX = false;
            }
            else
            {
                _vm.GoalTreeEditor.PanX = curX + remX * blend;
            }
        }

        if (_treePanActiveY)
        {
            var curY = _vm.GoalTreeEditor.PanY;
            var remY = _treePanTargetY - curY;
            if (Math.Abs(remY) < 0.35)
            {
                _vm.GoalTreeEditor.PanY = _treePanTargetY;
                _treePanActiveY = false;
            }
            else
            {
                _vm.GoalTreeEditor.PanY = curY + remY * blend;
            }
        }

        if (!_treePanActiveX && !_treePanActiveY && _goalPanTarget != GoalCanvasTarget.TreeEditor)
            StopTreePanAnimation();
    }

    private void StopTreePanAnimation()
    {
        _treePanCoastMode = false;
        _treePanActiveX = false;
        _treePanActiveY = false;
        _treePanVelX = 0;
        _treePanVelY = 0;
        if (_treePanRenderHandler is null) return;
        CompositionTarget.Rendering -= _treePanRenderHandler;
        _treePanRenderHandler = null;
    }

    private void BeginPan(Point p, bool rightButton)
    {
        if (BodyScroll is not { } body) return;
        ResetTimelineVerticalEdgeFeedback();
        StopZoomAnimation();
        StopScrollAnimation();
        _panning = true;
        _panWithRightButton = rightButton;
        _panStartPoint = p;
        _panStartH = body.HorizontalOffset;
        _panStartV = body.VerticalOffset;
        UpdatePanCursor();
        Mouse.Capture(this, CaptureMode.SubTree);
    }

    private void UpdatePan(Point p)
    {
        if (BodyScroll is not { } body) return;
        var dx = p.X - _panStartPoint.X;
        var dy = p.Y - _panStartPoint.Y;
        var rawV = _panStartV - dy;
        if (rawV < -1.0)
            TriggerTimelineVerticalEdgeFeedback(isTop: true, -rawV);
        else if (rawV > body.ScrollableHeight + 1.0)
            TriggerTimelineVerticalEdgeFeedback(isTop: false, rawV - body.ScrollableHeight);
        body.ScrollToHorizontalOffset(Math.Clamp(_panStartH - dx, 0, body.ScrollableWidth));
        body.ScrollToVerticalOffset(Math.Clamp(rawV, 0, body.ScrollableHeight));
    }

    private void EndPan()
    {
        if (!_panning) return;

        _panning = false;
        UpdatePanCursor();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.Capture(null);
    }

    private void UpdatePanCursor()
    {
        var body = BodyScroll;
        if (_panning || _goalPanTarget != GoalCanvasTarget.None)
        {
            if (_panning && body is not null)
            {
                body.Cursor = Cursors.SizeAll;
                body.ForceCursor = true;
            }
            Mouse.OverrideCursor = Cursors.SizeAll;
        }
        else if (_spacePanKeyDown && (_vm.IsGoalPickerOpen || _vm.IsGoalTreeEditorOpen || _vm.IsGoals || (_vm.IsTimeline && !_vm.IsEditorOpen)))
        {
            Mouse.OverrideCursor = Cursors.SizeAll;
            if (_vm.IsTimeline && body is not null)
            {
                body.Cursor = Cursors.SizeAll;
                body.ForceCursor = true;
            }
        }
        else
        {
            Mouse.OverrideCursor = null;
            if (body is not null)
            {
                body.ForceCursor = false;
                body.ClearValue(CursorProperty);
            }
        }
    }

    // ==================== 拖拽 ====================

    private void OnPreviewDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject downSrc)
        {
            if (FindAncestorOfType<ScrollBar>(downSrc) is { } sb && FindAncestorOfType<ScrollViewer>(sb) is { } ownerScroll)
                _smoothScroller.Stop(ownerScroll);
            if (_vm.IsGoalTreeEditorOpen && IsInsideElement(e.GetPosition(this), TreeEditorViewport))
                StopTreePanAnimation();
        }

        _pressedGoal = null;
        _pressedGoalPageCard = null;
        _pressedGoalPageItem = null;
        _pressedBlock = null;
        _pressedPreset = null;
        _pressedPresetElement = null;
        _pressedTagCard = null;
        _pressedTagRow = null;
        _pressedPersonCard = null;
        _pressedPersonRow = null;
        _pressedLocationCard = null;
        _pressedLocationRow = null;
        _resizeCandidateBlock = null;
        _pendingOpen = null;
        _clickedPageBlank = false;
        _pressedEditorNode = null;
        _draggingEditorNode = false;
        _draggingEditorPort = false;
        _pressedCardGoalNode = null;
        _draggingCardGoalNode = false;
        _pressedPickerNode = null;

        if (_vm.DeadlinePicker.IsOpen) return;

        var src = e.OriginalSource as DependencyObject;
        var p = e.GetPosition(this);
        if (_vm.IsTimeline && IsInsideElement(p, PageTimeline))
        {
            StopScrollAnimation();
            StopZoomAnimation();
        }

        if (_vm.IsGoalPickerOpen)
        {
            if (IsInteractive(src)) return;

            if (_spacePanKeyDown && IsInsideElement(p, GoalPickerViewport))
            {
                BeginGoalCanvasPan(GoalCanvasTarget.Picker, null, p, rightButton: false);
                e.Handled = true;
                return;
            }

            if (FindAncestorTag(src, "goalpickernode") is FrameworkElement { DataContext: GoalNodeVM pickerNode })
            {
                _pressedPickerNode = pickerNode;
                _pressPoint = p;
            }
            return;
        }

        if (_vm.IsGoalTreeEditorOpen)
        {
            if (_vm.GoalTreeEditor.IsConnectMenuOpen && !IsInsideElement(p, TreeEditorConnectMenu))
                _vm.GoalTreeEditor.CancelConnectMenu();

            if (IsInteractive(src)) return;

            // 从节点四边悬停圆点按住拖出连线
            if (FindAncestorTag(src, "nodeport") is FrameworkElement { DataContext: GoalNodeVM portNode } portEl)
            {
                _vm.GoalTreeEditor.FinishAnyInlineNodeEdit();
                CommitAnyEdgeLabelEdit();
                Keyboard.ClearFocus();

                _draggingEditorPort = true;
                _pressPoint = p;
                var portSide = ParsePortSide(portEl.Uid);
                _vm.GoalTreeEditor.BeginPortDrag(portNode, portSide, ToTreeEditorCanvasPoint(p));
                Mouse.Capture(this, CaptureMode.SubTree);
                e.Handled = true;
                return;
            }

            // 点击画布区域时提交就地编辑并让出文本框焦点，确保随后按空格可平移画布
            if (IsInsideElement(p, TreeEditorViewport))
            {
                _vm.GoalTreeEditor.FinishAnyInlineNodeEdit();
                CommitAnyEdgeLabelEdit();
                Keyboard.ClearFocus();
            }

            if (_spacePanKeyDown && IsInsideElement(p, TreeEditorViewport))
            {
                BeginGoalCanvasPan(GoalCanvasTarget.TreeEditor, null, p, rightButton: false);
                e.Handled = true;
                return;
            }

            if (FindAncestorTag(src, "treeeditornode") is FrameworkElement { DataContext: GoalNodeVM editorNode })
            {
                if (e.ClickCount >= 2 && !_vm.GoalTreeEditor.IsLinking)
                {
                    _vm.GoalTreeEditor.StartInlineNodeEdit(editorNode);
                    e.Handled = true;
                    return;
                }

                _pressedEditorNode = editorNode;
                _pressPoint = p;
                _editorNodeStartX = editorNode.X;
                _editorNodeStartY = editorNode.Y;
            }
            return;
        }

        // 弹窗开着时，底下的东西一概不接鼠标
        if (_isFocusDurationOpen || _vm.IsEditorOpen || _vm.IsImportConfirmOpen || _vm.IsSettingsOpen || _vm.IsPresetManagerOpen) return;

        if (IsInteractive(src))
        {
            _pressedTask = null;
            _pressedCard = null;
            return;
        }

        if (_vm.IsTagDetailOpen)
        {
            _pressedTask = null;
            _pressedCard = null;
            var tagTaskCard = FindAncestorTag(src, "tagtaskcard") as Border;
            if (tagTaskCard?.DataContext is TaskVM tagTask)
            {
                _pressedCard = tagTaskCard;
                Motion.AnimateScale(tagTaskCard, 0.985, Motion.Xs);
                if (e.ClickCount >= 2) _pendingOpen = tagTask;
            }
            return;
        }

        _pressPoint = p;

        // 空格 + 左键拖动目标卡片内画布
        if (_spacePanKeyDown && _vm.IsGoals && FindAncestorTag(src, "goalcanvas") is FrameworkElement { DataContext: GoalVM goalCard })
        {
            BeginGoalCanvasPan(GoalCanvasTarget.Card, goalCard, _pressPoint, rightButton: false);
            e.Handled = true;
            return;
        }

        // 目标页大卡片内的目标/子目标节点：按住可自由拖拽位置
        if (_vm.IsGoals && FindAncestorTag(src, "goalcardnode") is FrameworkElement { DataContext: GoalNodeVM cardGoalNode })
        {
            _pressedCardGoalNode = cardGoalNode;
            _cardNodeStartX = cardGoalNode.X;
            _cardNodeStartY = cardGoalNode.Y;
            return;
        }

        // 空格 + 左键拖动视图画布：优先于建日程 / 拖块
        if (_spacePanKeyDown && _vm.IsTimeline && IsInsideBody(_pressPoint))
        {
            _pressedTask = null;
            _pressedCard = null;
            BeginPan(_pressPoint, rightButton: false);
            e.Handled = true;
            return;
        }

        _pressedCard = FindAncestorTag(src, "card") as Border
                       ?? FindAncestorTag(src, "boardrow") as Border;
        _pressedTask = _pressedCard?.DataContext as TaskVM;
        if (_pressedCard is not null) Motion.AnimateScale(_pressedCard, 0.985, Motion.Xs);

        if (_pressedTask is null)
        {
            var presetElement = FindAncestorTag(src, "preset") as FrameworkElement;
            _pressedPreset = presetElement?.DataContext as SchedulePresetVM;
            _pressedPresetElement = presetElement;
            if (_pressedPresetElement is not null)
                Motion.AnimateScale(_pressedPresetElement, 0.97, Motion.Xs);

            if (_pressedPreset is null)
                _pressedGoal = (FindAncestorTag(src, "goal") as FrameworkElement)?.DataContext as GoalVM;

            if (_pressedPreset is null && _pressedGoal is null && FindAncestorTag(src, "goalcanvas") is null)
            {
                var goalPageCard = FindAncestorTag(src, "goalpagecard") as Border;
                if (goalPageCard?.DataContext is GoalVM goalItem && !goalItem.HasSubGoals)
                {
                    _pressedGoalPageCard = goalPageCard;
                    _pressedGoalPageItem = goalItem;
                    Motion.AnimateScale(goalPageCard, 0.985, Motion.Xs);
                }
            }

            if (_pressedPreset is null && _pressedGoal is null && _pressedGoalPageItem is null)
            {
                if (FindAncestorTag(src, "tagcard") is Border { DataContext: TagRowVM tagRow } tagCard)
                {
                    _pressedTagCard = tagCard;
                    _pressedTagRow = tagRow;
                    Motion.AnimateScale(tagCard, 0.985, Motion.Xs);
                }
                else if (FindAncestorTag(src, "personcard") is Border { DataContext: PersonRowVM personRow } personCard)
                {
                    _pressedPersonCard = personCard;
                    _pressedPersonRow = personRow;
                    Motion.AnimateScale(personCard, 0.985, Motion.Xs);
                }
                else if (FindAncestorTag(src, "locationcard") is Border { DataContext: LocationRowVM locationRow } locationCard)
                {
                    _pressedLocationCard = locationCard;
                    _pressedLocationRow = locationRow;
                    Motion.AnimateScale(locationCard, 0.985, Motion.Xs);
                }
            }

            if (_pressedPreset is null && _pressedGoal is null && _pressedGoalPageItem is null &&
                _pressedTagRow is null && _pressedPersonRow is null && _pressedLocationRow is null)
            {
                var topEdge = FindAncestorTag(src, "blockTopEdge") as FrameworkElement;
                var bottomEdge = topEdge is null ? FindAncestorTag(src, "blockBottomEdge") as FrameworkElement : null;
                var blockElement = FindAncestorTag(src, "block") as FrameworkElement;
                _pressedBlock = blockElement?.DataContext as TimelineBlockVM;
                _pressedBlockElement = blockElement;
                if (_pressedBlock is not null && BodyScroll is { } body)
                {
                    var origin = body.TranslatePoint(new Point(0, 0), this);
                    _blockGrabOffsetY = p.Y - origin.Y + body.VerticalOffset - _pressedBlock.Top;
                }

                if (_pressedBlock is not null && (topEdge is not null || bottomEdge is not null))
                {
                    _resizeCandidateBlock = _pressedBlock;
                    _resizeTopEdge = topEdge is not null;
                }
                else if (_pressedBlockElement is not null)
                {
                    Motion.AnimateScale(_pressedBlockElement, 0.98, Motion.Xs);
                }
            }

            // 空白处按下：在时间轴网格内进入「点击或拖一段建日程」状态，否则记下页面空白点击用于收起展开卡片
            if (_pressedPreset is null && _pressedGoal is null && _pressedGoalPageItem is null &&
                _pressedTagRow is null && _pressedPersonRow is null && _pressedLocationRow is null &&
                _pressedBlock is null)
            {
                var day = DayIndexAt(_pressPoint);
                if (day >= 0)
                {
                    _creating = true;
                    _createDay = day;
                    _createAnchorSnappedToNow = IsNearRedLine(_pressPoint);
                    _createAnchorMinutes = _createAnchorSnappedToNow
                        ? Math.Clamp(_vm.CurrentMinutes, 0, 24 * 60)
                        : MinutesAt(_pressPoint, floor: true);
                }
                else if (IsInsideElement(_pressPoint, PageHost))
                {
                    _clickedPageBlank = true;
                }
            }
        }

        // 双击：按下时就把要编辑的那条记下来（包含仍在双击等待窗内的第二次点击）
        if (e.ClickCount >= 2 || (_pressedTask is not null && ReferenceEquals(_pressedTask, _pendingExpandTask)))
        {
            CancelPendingExpand();
            _pendingOpen = _pressedTask ?? _pressedBlock?.Task;
        }
    }

    private void OnPreviewMove(object sender, MouseEventArgs e)
    {
        if (_goalPanTarget != GoalCanvasTarget.None)
        {
            var pressed = _goalPanRightButton
                ? e.RightButton == MouseButtonState.Pressed
                : e.LeftButton == MouseButtonState.Pressed;
            if (!pressed)
            {
                EndGoalCanvasPan();
                return;
            }

            UpdateGoalCanvasPan(e.GetPosition(this));
            return;
        }

        if (_draggingEditorPort)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _draggingEditorPort = false;
                _vm.GoalTreeEditor.CancelPortDrag();
                if (IsMouseCaptured) ReleaseMouseCapture();
                Mouse.Capture(null);
                return;
            }

            var canvasPt = ToTreeEditorCanvasPoint(e.GetPosition(this));
            var (snapNode, snapSide) = HitTreeEditorTargetNode(canvasPt, exclude: null);
            _vm.GoalTreeEditor.UpdatePortDrag(canvasPt, snapNode, snapSide);
            return;
        }

        if (_pressedCardGoalNode is not null)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_draggingCardGoalNode)
                {
                    _draggingCardGoalNode = false;
                    if (IsMouseCaptured) ReleaseMouseCapture();
                    Mouse.Capture(null);
                    CommitCardGoalNodeDrag(_pressedCardGoalNode);
                }
                _pressedCardGoalNode = null;
                return;
            }

            var gp = e.GetPosition(this);
            if (!_draggingCardGoalNode)
            {
                if (Math.Abs(gp.X - _pressPoint.X) < 5 && Math.Abs(gp.Y - _pressPoint.Y) < 5)
                    return;

                _draggingCardGoalNode = true;
                _pressedCardGoalNode.Owner.ClearHoverNode();
                Mouse.Capture(this, CaptureMode.SubTree);
            }

            var cardZoom = Math.Max(0.1, _pressedCardGoalNode.Owner.ViewZoom);
            _pressedCardGoalNode.X = _cardNodeStartX + (gp.X - _pressPoint.X) / cardZoom;
            _pressedCardGoalNode.Y = _cardNodeStartY + (gp.Y - _pressPoint.Y) / cardZoom;
            _pressedCardGoalNode.Owner.RefreshEdgeGeometries();
            return;
        }

        if (_pressedEditorNode is not null)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_draggingEditorNode)
                {
                    _draggingEditorNode = false;
                    if (IsMouseCaptured) ReleaseMouseCapture();
                    Mouse.Capture(null);
                    _vm.GoalTreeEditor.CommitNodeDrag();
                }
                _pressedEditorNode = null;
                return;
            }

            var ep = e.GetPosition(this);
            if (!_draggingEditorNode)
            {
                if (_vm.GoalTreeEditor.IsLinking || (Math.Abs(ep.X - _pressPoint.X) < 5 && Math.Abs(ep.Y - _pressPoint.Y) < 5))
                    return;

                _draggingEditorNode = true;
                Mouse.Capture(this, CaptureMode.SubTree);
            }

            var zoom = Math.Max(0.1, _vm.GoalTreeEditor.Zoom);
            _pressedEditorNode.X = _editorNodeStartX + (ep.X - _pressPoint.X) / zoom;
            _pressedEditorNode.Y = _editorNodeStartY + (ep.Y - _pressPoint.Y) / zoom;
            _vm.GoalTreeEditor.Goal?.RefreshEdgeGeometries();
            return;
        }

        if (_panning)
        {
            var pressed = _panWithRightButton
                ? e.RightButton == MouseButtonState.Pressed
                : e.LeftButton == MouseButtonState.Pressed;
            if (!pressed)
            {
                EndPan();
                return;
            }

            UpdatePan(e.GetPosition(this));
            return;
        }

        if (_resizingBlock)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndBlockResize(restoreVisual: true);
                return;
            }

            UpdateBlockResize(e.GetPosition(this));
            return;
        }

        if (_resizeCandidateBlock is not null)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            var rp = e.GetPosition(this);
            if (Math.Abs(rp.Y - _pressPoint.Y) < 4 && Math.Abs(rp.X - _pressPoint.X) < 4) return;

            BeginBlockResize(rp);
            return;
        }

        if (_draggingPreset)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndPresetDrag();
                return;
            }

            UpdatePresetDrag(e.GetPosition(this));
            return;
        }

        if (_draggingBlock)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndBlockDrag();
                return;
            }

            UpdateBlockDrag(e.GetPosition(this));
            return;
        }

        if (_dragging)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                CancelDrag();
                return;
            }
            UpdateDrag(e.GetPosition(this));
            return;
        }

        if (_creating)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishCreate(e.GetPosition(this));
                return;
            }

            var cp = e.GetPosition(this);
            if (_createGhost is null && Math.Abs(cp.Y - _pressPoint.Y) < 4 && Math.Abs(cp.X - _pressPoint.X) < 4)
                return;

            UpdateCreateGhost(cp);
            return;
        }

        if (_pressedPreset is not null && _pressedPresetElement is not null)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            var pp = e.GetPosition(this);
            if (Math.Abs(pp.X - _pressPoint.X) < 6 && Math.Abs(pp.Y - _pressPoint.Y) < 6) return;

            BeginPresetDrag(pp);
            return;
        }

        if (_pressedBlock is not null && _pressedBlockElement is not null)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            var bp = e.GetPosition(this);
            if (Math.Abs(bp.X - _pressPoint.X) < 6 && Math.Abs(bp.Y - _pressPoint.Y) < 6) return;

            BeginBlockDrag(bp);
            return;
        }

        if (_pressedTask is null || e.LeftButton != MouseButtonState.Pressed) return;

        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _pressPoint.X) < 6 && Math.Abs(p.Y - _pressPoint.Y) < 6) return;

        BeginDrag(p);    }

    private void OnPreviewUp(object sender, MouseButtonEventArgs e)
    {
        if (_goalPanTarget != GoalCanvasTarget.None && !_goalPanRightButton)
        {
            EndGoalCanvasPan();
            e.Handled = true;
            return;
        }

        if (_pressedPickerNode is not null)
        {
            var pNode = _pressedPickerNode;
            _pressedPickerNode = null;
            var upPos = e.GetPosition(this);
            if (Math.Abs(upPos.X - _pressPoint.X) < 6 && Math.Abs(upPos.Y - _pressPoint.Y) < 6)
                _vm.GoalPicker.TogglePick(pNode);
            e.Handled = true;
            return;
        }

        if (_draggingEditorPort)
        {
            _draggingEditorPort = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Mouse.Capture(null);

            var winPt = e.GetPosition(this);
            var canvasPt = ToTreeEditorCanvasPoint(winPt);
            var vp = TreeEditorViewport;
            var viewportPt = vp is not null ? e.GetPosition(vp) : winPt;
            var (targetNode, targetSide) = HitTreeEditorTargetNode(canvasPt, exclude: null);
            _vm.GoalTreeEditor.CompletePortDrag(
                canvasPt,
                viewportPt,
                vp?.ActualWidth ?? 0,
                vp?.ActualHeight ?? 0,
                targetNode,
                targetSide);
            e.Handled = true;
            return;
        }

        if (_pressedCardGoalNode is not null)
        {
            var cNode = _pressedCardGoalNode;
            _pressedCardGoalNode = null;
            if (_draggingCardGoalNode)
            {
                _draggingCardGoalNode = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                Mouse.Capture(null);
                CommitCardGoalNodeDrag(cNode);
            }
            e.Handled = true;
            return;
        }

        if (_pressedEditorNode is not null)
        {
            var eNode = _pressedEditorNode;
            _pressedEditorNode = null;
            if (_draggingEditorNode)
            {
                _draggingEditorNode = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                Mouse.Capture(null);
                _vm.GoalTreeEditor.CommitNodeDrag();
            }
            else
            {
                _vm.GoalTreeEditor.HandleNodeClick(eNode);
            }
            e.Handled = true;
            return;
        }

        if (_panning && !_panWithRightButton)
        {
            EndPan();
            e.Handled = true;
            return;
        }

        if (_resizingBlock)
        {
            var task = _resizeCandidateBlock?.Task;
            var start = _resizeCurrentStartMin;
            var end = _resizeCurrentEndMin;
            var changed = start != _resizeOrigStartMin || end != _resizeOrigEndMin;

            EndBlockResize(restoreVisual: !changed);

            if (changed && task is not null)
                _vm.ResizeBlock(task, start, end);

            e.Handled = true;
            return;
        }

        if (_creating)
        {
            FinishCreate(e.GetPosition(this));
            e.Handled = true;
            return;
        }

        if (_draggingPreset)
        {
            var p = e.GetPosition(this);
            var inside = IsInsideBody(p);
            var preset = _pressedPreset;
            var day = _presetDay;
            var minutes = _presetMinutes;

            EndPresetDrag();

            if (inside && preset is not null && day >= 0 && day < _vm.TimelineDays.Count)
                _vm.CreateScheduleFromPreset(preset, _vm.TimelineDays[day].Date, minutes);

            e.Handled = true;
            return;
        }

        if (_draggingBlock)
        {
            var p = e.GetPosition(this);
            var inside = IsInsideBody(p);
            var task = _pressedBlock?.Task;
            var day = _blockDay;
            var minutes = _blockMinutes;

            EndBlockDrag();

            if (inside && task is not null && day >= 0 && day < _vm.TimelineDays.Count)
                _vm.MoveBlock(task, _vm.TimelineDays[day].Date, minutes);

            e.Handled = true;
            return;
        }

        if (_dragging)
        {
            var p = e.GetPosition(this);
            var goal = HitGoal(p);
            var lane = goal is null ? HitLane(p) : null;
            var quadrant = goal is null && lane is null ? HitQuadrant(p) : null;

            if (goal is not null && _pressedTask is not null)
            {
                var target = _pressedTask;
                EndDrag();
                _vm.AssignGoal(target, goal);
            }
            else if (quadrant is not null && _pressedTask is not null)
            {
                var target = _pressedTask;
                EndDrag();
                _vm.SetQuadrant(target, quadrant);
            }
            else if (lane is not null && _pressedTask is not null)
            {
                var index = InsertIndex(lane, p);
                var task = _pressedTask;
                EndDrag();
                _vm.MoveTask(task, lane, index);
            }
            else
            {
                EndDrag();
            }

            e.Handled = true;
            return;
        }

        var open = _pendingOpen;
        _pendingOpen = null;
        var clickedBlank = _clickedPageBlank;
        _clickedPageBlank = false;

        if (open is not null)
        {
            // 双击：时间轴上的块、概览/逾期里的卡片、展开态卡片空白处都走同一个弹窗
            OpenEditor(open);
        }
        else if (_pressedTask is not null)
        {
            // 已展开卡片内单击空白区域不收起，以便继续双击；未展开则等双击窗口后展开
            if (Equals(_pressedCard?.Tag, "card") && !_pressedTask.IsExpanded)
                SchedulePendingExpand(_pressedTask);
        }
        else if (_pressedPreset is not null)
        {
            ShowToast("按住快捷卡片拖到下方时间轴即可添加", highlight: false);
        }
        else if (_pressedGoal is not null)
        {
            _vm.ToggleGoalExpand(_pressedGoal);
        }
        else if (_pressedGoalPageItem is not null)
        {
            if (IsCardTap(e, _pressedGoalPageCard, "goalpagecard"))
                OpenGoalDetailModal(_pressedGoalPageItem);
        }
        else if (_pressedTagRow is not null)
        {
            if (IsCardTap(e, _pressedTagCard, "tagcard"))
                OpenTagDetailModal(_pressedTagRow.Tag);
        }
        else if (_pressedPersonRow is not null)
        {
            if (IsCardTap(e, _pressedPersonCard, "personcard"))
                OpenPersonDetailModal(_pressedPersonRow.Person);
        }
        else if (_pressedLocationRow is not null)
        {
            if (IsCardTap(e, _pressedLocationCard, "locationcard"))
                OpenLocationDetailModal(_pressedLocationRow.Location);
        }
        else if (clickedBlank)
        {
            _vm.CollapseAll();
        }

        ResetPressedVisuals();

        _pressedTask = null;
        _pressedCard = null;
        _pressedTagCard = null;
        _pressedTagRow = null;
        _pressedPersonCard = null;
        _pressedPersonRow = null;
        _pressedLocationCard = null;
        _pressedLocationRow = null;
        _pressedPersonCard = null;
        _pressedPersonRow = null;
        _pressedLocationCard = null;
        _pressedLocationRow = null;
        _pressedGoalPageCard = null;
        _pressedGoalPageItem = null;
        _pressedPreset = null;
        _pressedPresetElement = null;
        _pressedGoal = null;
        _pressedBlock = null;
        _resizeCandidateBlock = null;
        _pressedBlockElement = null;
    }

    private bool IsCardTap(MouseButtonEventArgs e, Border? card, string tag)
    {
        if (card is null) return false;
        var releaseSrc = e.OriginalSource as DependencyObject;
        return !IsInteractive(releaseSrc) &&
               (ReferenceEquals(FindAncestorTag(releaseSrc, tag), card) ||
                IsInsideElement(e.GetPosition(this), card));
    }

    private void SchedulePendingExpand(TaskVM task)
    {
        _expandTimer.Stop();
        _pendingExpandTask = task;
        _expandTimer.Start();
    }

    private void CommitPendingExpand()
    {
        _expandTimer.Stop();
        var task = _pendingExpandTask;
        _pendingExpandTask = null;
        if (task is not null && !_vm.IsEditorOpen) _vm.ToggleExpand(task);
    }

    private void CancelPendingExpand()
    {
        _expandTimer.Stop();
        _pendingExpandTask = null;
    }

    private void BeginDrag(Point p)
    {
        if (_pressedTask is null || _pressedCard is null) return;
        if (!LanesHost.IsVisible && QuadrantsHost is not { IsVisible: true }) return;

        CancelPendingExpand();
        _dragging = true;
        Motion.AnimateScale(_pressedCard, 1.0, Motion.Xs);
        Motion.AnimateOpacity(_pressedCard, 0.3, Motion.Xs);

        var ghost = new SquircleBorder
        {
            Width = Math.Max(_pressedCard.ActualWidth, 80),
            Height = Math.Max(_pressedCard.ActualHeight, 34),
            Background = (Brush)FindResource("Surface2"),
            BorderBrush = (Brush)FindResource("Accent"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Elevation = 2,
            Padding = new Thickness(14, 12, 14, 12),
            Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(0.98, 0.98),
            Effect = Motion.CreateFloatingShadow(),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = _pressedTask.Title,
                Foreground = (Brush)FindResource("TextPrimary"),
                FontFamily = (FontFamily)FindResource("AppFont"),
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            }
        };

        _ghost = ghost;
        DragLayer.Children.Add(ghost);
        Motion.AnimateOpacity(ghost, 0.96, Motion.Xs);
        Motion.AnimateScale(ghost, 1.02, TimeSpan.FromMilliseconds(120));
        Mouse.Capture(this, CaptureMode.SubTree);
        UpdateDrag(p);
    }

    private void UpdateDrag(Point p)
    {
        if (_ghost is null) return;

        Canvas.SetLeft(_ghost, p.X - 24);
        Canvas.SetTop(_ghost, p.Y - 16);

        var goal = HitGoal(p);
        var lane = goal is null ? HitLane(p) : null;
        var quadrant = goal is null && lane is null ? HitQuadrant(p) : null;

        if (!ReferenceEquals(goal, _hoverGoal))
        {
            if (_hoverGoal is not null) _hoverGoal.IsDropTarget = false;
            _hoverGoal = goal;
            if (_hoverGoal is not null) _hoverGoal.IsDropTarget = true;
        }

        if (!ReferenceEquals(quadrant, _hoverQuadrant))
        {
            if (_hoverQuadrant is not null) _hoverQuadrant.IsDropTarget = false;
            _hoverQuadrant = quadrant;
            if (_hoverQuadrant is not null) _hoverQuadrant.IsDropTarget = true;
        }

        if (goal is not null || quadrant is not null)
        {
            if (_hoverLane is not null)
            {
                _hoverLane.IsDropTarget = false;
                _hoverLane = null;
            }

            ClearGaps();
            return;
        }

        if (!ReferenceEquals(lane, _hoverLane))
        {
            if (_hoverLane is not null) _hoverLane.IsDropTarget = false;
            _hoverLane = lane;
            if (_hoverLane is not null) _hoverLane.IsDropTarget = true;
        }

        UpdateGaps(lane, p);
    }

    private void EndDrag()
    {
        ResetAllShifts();

        if (_ghost is not null)
        {
            DragLayer.Children.Remove(_ghost);
            _ghost = null;
        }

        if (_pressedCard is not null) Motion.AnimateOpacity(_pressedCard, 1, Motion.S);

        if (_hoverLane is not null)
        {
            _hoverLane.IsDropTarget = false;
            _hoverLane = null;
        }

        if (_hoverGoal is not null)
        {
            _hoverGoal.IsDropTarget = false;
            _hoverGoal = null;
        }

        if (_hoverQuadrant is not null)
        {
            _hoverQuadrant.IsDropTarget = false;
            _hoverQuadrant = null;
        }

        _dragging = false;
        _pressedTask = null;
        _pressedCard = null;
        _pressedGoal = null;
        _pressedBlock = null;
        _pendingOpen = null;

        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.Capture(null);
    }

    private void CancelDrag() => EndDrag();

    // ==================== 在时间轴上拖出一段，就建一条日程 ====================

    private int DayIndexAt(Point p)
    {
        if (BodyScroll is not { IsVisible: true } body || _vm.TimelineDays.Count == 0 || !IsInsideBody(p)) return -1;
        var contentX = body.HorizontalOffset + (p.X - body.TranslatePoint(new Point(0, 0), this).X);
        if (contentX < 0) return -1;
        var index = (int)Math.Floor(contentX / MainViewModel.DayWidth);
        return index >= 0 && index < _vm.TimelineDays.Count ? index : -1;
    }

    private bool IsNearRedLine(Point p)
    {
        if (!IsInsideBody(p) || BodyScroll is not { } body) return false;
        var origin = body.TranslatePoint(new Point(0, 0), this);
        var contentY = p.Y - origin.Y + body.VerticalOffset;
        return Math.Abs(contentY - _vm.NowLineTop) <= RedLineSnapPx;
    }

    private int SnapMinutesToGridOrRedLine(Point p, bool floor)
        => IsNearRedLine(p)
            ? Math.Clamp(_vm.CurrentMinutes, 0, 24 * 60)
            : MinutesAt(p, floor);

    /// <summary>把窗口坐标换算成「第几分钟」，按当前缩放间隔取整。</summary>
    private int MinutesAt(Point p, bool floor)
    {
        if (BodyScroll is not { } body) return 0;
        var origin = body.TranslatePoint(new Point(0, 0), this);
        var contentY = p.Y - origin.Y + body.VerticalOffset;
        var minutes = contentY / _vm.PxPerHourValue * 60.0;

        var interval = Math.Max(1, _vm.IntervalMinutes);
        // 起点向下取整，终点四舍五入：刚好拖到刻度线就是整段时间，不会莫名多半小时
        var snapped = floor ? Math.Floor(minutes / interval) : Math.Round(minutes / interval);

        return Math.Clamp((int)(snapped * interval), 0, 24 * 60);
    }

    private (int Start, int End) CreateRange(Point p)
    {
        var interval = Math.Max(1, _vm.IntervalMinutes);
        var minStep = interval == 1 ? 1 : 5;
        var a = _createAnchorMinutes;
        var b = SnapMinutesToGridOrRedLine(p, floor: false);

        int start;
        int end;
        if (b > a)
        {
            start = a;
            end = Math.Max(a + minStep, b);
        }
        else if (b < a)
        {
            start = b;
            end = Math.Max(b + minStep, a);
        }
        else
        {
            var fallback = _createAnchorSnappedToNow ? Math.Min(interval, 30) : interval;
            start = Math.Clamp(a, 0, 24 * 60 - minStep);
            end = start + fallback;
        }

        start = Math.Clamp(start, 0, 24 * 60 - minStep);
        end = Math.Clamp(end, start + minStep, 24 * 60);

        return (start, end);
    }

    private void UpdateCreateGhost(Point p)
    {
        if (BodyScroll is not { } body) return;
        var (start, end) = CreateRange(p);
        var origin = body.TranslatePoint(new Point(0, 0), this);

        var height = (end - start) / 60.0 * _vm.PxPerHourValue;

        if (_createGhost is null)
        {
            _createGhost = new SquircleBorder
            {
                Width = MainViewModel.DayWidth - 10,
                Background = (Brush)FindResource("AccentTint"),
                BorderBrush = (Brush)FindResource("Accent"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6, 3, 6, 3),
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    FontFamily = (FontFamily)FindResource("AppFont"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = (Brush)FindResource("Accent")
                }
            };
            DragLayer.Children.Add(_createGhost);
        }

        if (_createGhost.Child is TextBlock label) label.Text = $"{Clock(start)}–{Clock(end)}";
        _createGhost.Height = Math.Max(16, height);

        Canvas.SetLeft(_createGhost, origin.X + _createDay * MainViewModel.DayWidth + 5 - body.HorizontalOffset);
        Canvas.SetTop(_createGhost, origin.Y + start / 60.0 * _vm.PxPerHourValue - body.VerticalOffset);
    }

    private void FinishCreate(Point p)
    {
        var hadGhost = _createGhost is not null;

        if (_createGhost is not null)
        {
            DragLayer.Children.Remove(_createGhost);
            _createGhost = null;
        }

        var day = _createDay;
        var snappedNow = _createAnchorSnappedToNow;
        _creating = false;
        _createAnchorSnappedToNow = false;

        if (day < 0 || day >= _vm.TimelineDays.Count) return;

        // 单击空白格：红线附近从当前时刻起（30分），其余空白格按点击刻度起建日程
        if (!hadGhost)
        {
            if (snappedNow)
            {
                var nowStart = Math.Clamp(_vm.CurrentMinutes, 0, 24 * 60 - 5);
                var nowEnd = Math.Min(24 * 60, nowStart + 30);
                OpenNewEditor(_vm.TimelineDays[day].Date, nowStart, nowEnd);
                return;
            }

            var clickDuration = _vm.IntervalMinutes is 15 or 30 or 60 ? _vm.IntervalMinutes : 30;
            var clickStart = Math.Clamp(_createAnchorMinutes, 0, 24 * 60 - clickDuration);
            var clickEnd = Math.Min(24 * 60, clickStart + clickDuration);
            OpenNewEditor(_vm.TimelineDays[day].Date, clickStart, clickEnd);
            return;
        }

        var (start, end) = CreateRange(p);
        OpenNewEditor(_vm.TimelineDays[day].Date, start, end);
    }

    // ==================== 日程编辑弹窗 ====================

    private void TimelineCard_EditRequested(object? sender, EventArgs e)
    {
        if (!_vm.IsTimeline || _vm.IsEditorOpen || _vm.IsSettingsOpen || _vm.IsSearchOpen ||
            _vm.IsImportConfirmOpen || _vm.IsPresetManagerOpen || _vm.IsGoalTreeEditorOpen ||
            _vm.IsTagDetailOpen || _vm.IsGoalPickerOpen || _vm.DeadlinePicker.IsOpen || _isFocusDurationOpen) return;
        if (sender is TimelineCard { DataContext: TimelineBlockVM block }) OpenEditor(block.Task);
    }

    private void OpenEditor(TaskVM task)
    {
        // 卡片里的就地编辑器与弹窗同时开着会让人分心，先收起来
        _vm.CollapseAll();
        _vm.OpenSchedule(task);
        FocusEditorTitle();
    }

    private void OpenNewEditor(DateTime date, int startMinutes, int endMinutes)
    {
        _vm.OpenNewSchedule(date, startMinutes, endMinutes);
        FocusEditorTitle();
    }

    private void FocusEditorTitle()
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            EditorTitle?.Focus();
            EditorTitle?.SelectAll();
        }), DispatcherPriority.Input);

    private void EditorSave_Click(object sender, RoutedEventArgs e) => _vm.SaveEditor();

    private void EditorCancel_Click(object sender, RoutedEventArgs e) => _vm.CloseEditor();

    private void EditorScrim_Click(object sender, MouseButtonEventArgs e) => _vm.CloseEditor();

    private void EditorDelete_Click(object sender, RoutedEventArgs e) => _vm.DeleteEdited();

    private void EditorPrevDay_Click(object sender, RoutedEventArgs e) => _vm.Editor.StepDay(-1);

    private void EditorNextDay_Click(object sender, RoutedEventArgs e) => _vm.Editor.StepDay(1);

    private void EditorRepeat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string repeat }) _vm.Editor.Repeat = repeat;
    }

    private void EditorRemind_Click(object sender, RoutedEventArgs e)
        => HandleRemindChipClick(sender, _vm.Editor.ToggleRemindNode);

    private void EditorStatus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && int.TryParse(raw, out var status))
            _vm.Editor.SetStatus(status);
    }

    private void EditorGoal_Click(object sender, RoutedEventArgs e)
        => HandleGoalPickClick(sender, _vm.Editor.ClickGoalPick);

    private void EditorNewTag_KeyDown(object sender, KeyEventArgs e)
        => HandleModalChipInput(sender, e, _vm.AddEditorTag, () => _vm.Editor.NewTagText = "");

    private void EditorNewPerson_KeyDown(object sender, KeyEventArgs e)
        => HandleModalChipInput(sender, e, _vm.AddEditorPerson, () => _vm.Editor.NewPersonText = "");

    private void EditorNewLocation_KeyDown(object sender, KeyEventArgs e)
        => HandleModalChipInput(sender, e, _vm.AddEditorLocation, () => _vm.Editor.NewLocationText = "");

    private static void HandleModalChipInput(
        object sender,
        KeyEventArgs e,
        Action<string> addAction,
        Action clearVmText)
    {
        if (e.Key != Key.Enter || sender is not TextBox box) return;

        addAction(box.Text);
        clearVmText();
        box.Clear();
        e.Handled = true;
    }

    /// <summary>弹窗里回车 = 保存；备注或新建胶囊框里回车不直接提交表单。</summary>
    private void Editor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (Keyboard.FocusedElement is TextBox tb &&
            (tb.AcceptsReturn || tb.Name is "EditorNewTag" or "EditorNewPerson" or "EditorNewLocation"))
            return;

        _vm.SaveEditor();
        e.Handled = true;
    }

    private static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    // ==================== 快捷日程预设管理弹窗 ====================

    private void ManagePresets_Click(object sender, RoutedEventArgs e)
    {
        _vm.OpenPresetManager();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            PresetTitleBox?.Focus();
            PresetTitleBox?.SelectAll();
        }), DispatcherPriority.Input);
    }

    private void PresetManagerClose_Click(object sender, RoutedEventArgs e) => _vm.ClosePresetManager();

    private void PresetManagerScrim_Click(object sender, MouseButtonEventArgs e) => _vm.ClosePresetManager();

    private void PresetManager_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (Keyboard.FocusedElement is TextBox tb &&
            tb.Name is "PresetNewTag" or "PresetNewPerson" or "PresetNewLocation")
            return;
        _vm.SavePreset();
        e.Handled = true;
    }

    private void PresetCancelEdit_Click(object sender, RoutedEventArgs e) => _vm.CancelEditPreset();

    private void PresetDurationChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int minutes }) _vm.PresetManager.SetDuration(minutes);
    }

    private void PresetGoal_Click(object sender, RoutedEventArgs e)
        => HandleGoalPickClick(sender, _vm.PresetManager.ClickGoalPick);

    private static void HandleGoalPickClick(object sender, Action<GoalPickVM> onPick)
    {
        if (sender is not ToggleButton btn || btn.DataContext is not GoalPickVM pick) return;
        onPick(pick);
        // ToggleButton.OnToggle 会在触发 Click 前本地改写 IsChecked，需同步回数据源状态
        btn.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    private void PresetRemind_Click(object sender, RoutedEventArgs e)
        => HandleRemindChipClick(sender, _vm.PresetManager.ToggleRemindNode);

    private void PresetNewTag_KeyDown(object sender, KeyEventArgs e)
        => HandleModalChipInput(sender, e, _vm.AddPresetManagerTag, () => _vm.PresetManager.NewTagText = "");

    private void PresetNewPerson_KeyDown(object sender, KeyEventArgs e)
        => HandleModalChipInput(sender, e, _vm.AddPresetManagerPerson, () => _vm.PresetManager.NewPersonText = "");

    private void PresetNewLocation_KeyDown(object sender, KeyEventArgs e)
        => HandleModalChipInput(sender, e, _vm.AddPresetManagerLocation, () => _vm.PresetManager.NewLocationText = "");

    private void PresetSave_Click(object sender, RoutedEventArgs e) => _vm.SavePreset();

    private void PresetEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SchedulePresetVM preset })
        {
            _vm.StartEditPreset(preset);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                PresetTitleBox?.Focus();
                PresetTitleBox?.SelectAll();
            }), DispatcherPriority.Input);
        }
    }

    private void PresetDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SchedulePresetVM preset }) _vm.DeletePreset(preset);
    }

    // ==================== 快捷卡片拖到时间轴 ====================

    private void BeginPresetDrag(Point p)
    {
        if (_pressedPreset is null || _pressedPresetElement is null) return;

        _draggingPreset = true;
        _presetGhostPlaced = false;
        _presetGhostInBody = false;
        Motion.AnimateScale(_pressedPresetElement, 1.0, Motion.Xs);
        Motion.AnimateOpacity(_pressedPresetElement, 0.35, Motion.Xs);

        var ghost = new SquircleBorder
        {
            Background = (Brush)FindResource("Surface2"),
            BorderBrush = (Brush)FindResource("Accent"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 4, 10, 4),
            Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(0.98, 0.98),
            Effect = Motion.CreateFloatingShadow(),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = $"{_pressedPreset.DisplayTitle} · {_pressedPreset.DurationLabel}",
                Foreground = (Brush)FindResource("TextPrimary"),
                FontFamily = (FontFamily)FindResource("AppFont"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        };

        _presetGhost = ghost;
        DragLayer.Children.Add(ghost);
        Motion.AnimateOpacity(ghost, 0.96, Motion.Xs);
        Motion.AnimateScale(ghost, 1.02, TimeSpan.FromMilliseconds(120));
        Mouse.Capture(this, CaptureMode.SubTree);
        UpdatePresetDrag(p);
    }

    private void UpdatePresetDrag(Point p)
    {
        if (_presetGhost is null || _pressedPreset is null) return;

        var label = _presetGhost.Child as TextBlock;

        if (!IsInsideBody(p))
        {
            if (_presetGhostInBody)
            {
                _presetGhostInBody = false;
                _presetGhostPlaced = false;
                _presetGhost.BeginAnimation(Canvas.LeftProperty, null);
                _presetGhost.BeginAnimation(Canvas.TopProperty, null);
                _presetGhost.Width = double.NaN;
                _presetGhost.Height = double.NaN;
                _presetGhost.CornerRadius = new CornerRadius(10);
                _presetGhost.Padding = new Thickness(10, 4, 10, 4);
                _presetGhost.Background = (Brush)FindResource("Surface2");
                if (label is not null)
                    label.Text = $"{_pressedPreset.DisplayTitle} · {_pressedPreset.DurationLabel}";
            }

            Canvas.SetLeft(_presetGhost, p.X - 24);
            Canvas.SetTop(_presetGhost, p.Y - 14);
            return;
        }

        var duration = Math.Clamp(_pressedPreset.DurationMinutes, 5, 24 * 60);
        var (day, minutes, left, top) = SnapSlotAt(p, duration);
        var height = Math.Max(20, duration / 60.0 * _vm.PxPerHourValue);

        if (!_presetGhostInBody)
        {
            _presetGhostInBody = true;
            _presetGhost.Width = MainViewModel.DayWidth - 10;
            _presetGhost.Height = height;
            _presetGhost.CornerRadius = new CornerRadius(10);
            _presetGhost.Padding = height < 28 ? new Thickness(6, 1, 6, 1) : new Thickness(6, 3, 6, 3);
            _presetGhost.Background = (Brush)FindResource("AccentTint");
        }

        if (label is not null)
            label.Text = $"{_pressedPreset.DisplayTitle}  {Clock(minutes)}–{Clock(minutes + duration)}";

        if (!_presetGhostPlaced)
        {
            _presetGhostPlaced = true;
            _presetDay = day;
            _presetMinutes = minutes;
            _presetGhost.BeginAnimation(Canvas.LeftProperty, null);
            _presetGhost.BeginAnimation(Canvas.TopProperty, null);
            Canvas.SetLeft(_presetGhost, left);
            Canvas.SetTop(_presetGhost, top);
            return;
        }

        if (_presetDay == day && _presetMinutes == minutes) return;

        _presetDay = day;
        _presetMinutes = minutes;

        var snap = TimeSpan.FromMilliseconds(75);
        _presetGhost.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(left, snap) { EasingFunction = Motion.EaseOut });
        _presetGhost.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(top, snap) { EasingFunction = Motion.EaseOut });
    }

    private void EndPresetDrag()
    {
        if (_presetGhost is not null)
        {
            DragLayer.Children.Remove(_presetGhost);
            _presetGhost = null;
        }

        if (_pressedPresetElement is not null) Motion.AnimateOpacity(_pressedPresetElement, 1, Motion.S);

        _presetGhostPlaced = false;
        _presetGhostInBody = false;
        _draggingPreset = false;
        _pressedPreset = null;
        _pressedPresetElement = null;

        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.Capture(null);
    }

    // ==================== 时间轴拖块 ====================

    private void BeginBlockDrag(Point p)
    {
        if (_pressedBlock is null || _pressedBlockElement is null) return;

        _draggingBlock = true;
        _blockGhostPlaced = false;
        Motion.AnimateScale(_pressedBlockElement, 1.0, Motion.Xs);
        Motion.AnimateOpacity(_pressedBlockElement, 0.3, Motion.Xs);

        var height = Math.Max(22, MainViewModel.DurationMinutes(_pressedBlock.Task) / 60.0 * _vm.PxPerHourValue);

        var ghost = new SquircleBorder
        {
            Width = MainViewModel.DayWidth - 10,
            Height = height,
            Background = (Brush)FindResource("Surface2"),
            BorderBrush = (Brush)FindResource("Accent"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = height < 28 ? new Thickness(6, 1, 6, 1) : new Thickness(6, 3, 6, 3),
            Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(0.98, 0.98),
            Effect = Motion.CreateFloatingShadow(),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = _pressedBlock.Title,
                Foreground = (Brush)FindResource("TextPrimary"),
                FontFamily = (FontFamily)FindResource("AppFont"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        };

        _blockGhost = ghost;
        DragLayer.Children.Add(ghost);
        Motion.AnimateOpacity(ghost, 0.96, Motion.Xs);
        Motion.AnimateScale(ghost, 1.02, TimeSpan.FromMilliseconds(120));
        Mouse.Capture(this, CaptureMode.SubTree);
        UpdateBlockDrag(p);
    }

    private (int Day, int Minutes, double Left, double Top) SnapSlotAt(Point p, int duration, TaskVM? exclude = null)
    {
        if (BodyScroll is not { } body) return (0, 0, p.X, p.Y);
        var origin = body.TranslatePoint(new Point(0, 0), this);
        var contentX = p.X - origin.X + body.HorizontalOffset;
        var contentY = p.Y - origin.Y + body.VerticalOffset;

        var day = (int)Math.Floor(contentX / MainViewModel.DayWidth);
        day = Math.Clamp(day, 0, Math.Max(0, _vm.TimelineDays.Count - 1));

        var interval = Math.Max(1, _vm.IntervalMinutes);
        var minutes = IsNearRedLine(p)
            ? _vm.CurrentMinutes
            : (int)Math.Round(contentY / _vm.PxPerHourValue * 60.0 / interval) * interval;

        minutes = Math.Clamp(minutes, 0, Math.Max(0, 24 * 60 - duration));

        // 幽灵直接吸到最近的空档：看到的就是松手后落的位置，不会先重叠再跳
        if (day < _vm.TimelineDays.Count)
            minutes = _vm.FindFreeStart(_vm.TimelineDays[day].Date, minutes, duration, exclude);

        var left = origin.X + day * MainViewModel.DayWidth + 5 - body.HorizontalOffset;
        var top = origin.Y + minutes / 60.0 * _vm.PxPerHourValue - body.VerticalOffset;
        return (day, minutes, left, top);
    }

    private void UpdateBlockDrag(Point p)
    {
        if (_blockGhost is null || _pressedBlock is null) return;

        var duration = MainViewModel.DurationMinutes(_pressedBlock.Task);
        var anchor = new Point(p.X, p.Y - _blockGrabOffsetY);
        var (day, minutes, left, top) = SnapSlotAt(anchor, duration, _pressedBlock.Task);

        if (!_blockGhostPlaced)
        {
            _blockGhostPlaced = true;
            _blockDay = day;
            _blockMinutes = minutes;
            Canvas.SetLeft(_blockGhost, left);
            Canvas.SetTop(_blockGhost, top);
            return;
        }

        if (_blockDay == day && _blockMinutes == minutes) return;

        _blockDay = day;
        _blockMinutes = minutes;

        var snap = TimeSpan.FromMilliseconds(75);
        _blockGhost.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(left, snap) { EasingFunction = Motion.EaseOut });
        _blockGhost.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(top, snap) { EasingFunction = Motion.EaseOut });
    }

    private void EndBlockDrag()
    {
        if (_blockGhost is not null)
        {
            DragLayer.Children.Remove(_blockGhost);
            _blockGhost = null;
        }

        if (_pressedBlockElement is not null) Motion.AnimateOpacity(_pressedBlockElement, 1, Motion.S);

        _blockGhostPlaced = false;
        _draggingBlock = false;
        _pressedBlock = null;
        _pressedBlockElement = null;

        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.Capture(null);
    }

    // ==================== 时间轴块边缘调整时间（5 分钟为单位） ====================

    private double RawMinutesAt(Point p)
    {
        if (BodyScroll is not { } body) return 0;
        var origin = body.TranslatePoint(new Point(0, 0), this);
        var contentY = p.Y - origin.Y + body.VerticalOffset;
        return contentY / _vm.PxPerHourValue * 60.0;
    }

    private void BeginBlockResize(Point p)
    {
        if (_resizeCandidateBlock is null) return;

        var task = _resizeCandidateBlock.Task;
        if (task.StartTime is not { } startTime) return;

        _pendingOpen = null;
        _resizingBlock = true;
        _resizeOrigStartMin = (int)startTime.TotalMinutes;
        _resizeOrigEndMin = (int)(task.EndTime?.TotalMinutes ?? _resizeOrigStartMin + 30);
        if (_resizeOrigEndMin <= _resizeOrigStartMin) _resizeOrigEndMin = _resizeOrigStartMin + 30;

        (_resizeMinBound, _resizeMaxBound) = _vm.GetResizeBounds(task);
        _resizeCurrentStartMin = _resizeOrigStartMin;
        _resizeCurrentEndMin = _resizeOrigEndMin;

        _resizePill = new SquircleBorder
        {
            Background = (Brush)FindResource("Surface4"),
            BorderBrush = (Brush)FindResource("Accent"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3, 8, 3),
            Effect = Motion.CreateFloatingShadow(10, 3, 0.2),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                FontFamily = (FontFamily)FindResource("AppFont"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimary")
            }
        };
        DragLayer.Children.Add(_resizePill);

        Mouse.OverrideCursor = Cursors.SizeNS;
        Mouse.Capture(this, CaptureMode.SubTree);
        UpdateBlockResize(p);
    }

    private void UpdateBlockResize(Point p)
    {
        if (_resizeCandidateBlock is null) return;

        var rawMinutes = RawMinutesAt(p);
        var snapped = IsNearRedLine(p)
            ? _vm.CurrentMinutes
            : (int)Math.Round(rawMinutes / 5.0) * 5;

        int newStart;
        int newEnd;
        if (_resizeTopEdge)
        {
            newStart = Math.Clamp(snapped, _resizeMinBound, _resizeOrigEndMin - 5);
            newEnd = _resizeOrigEndMin;
        }
        else
        {
            newStart = _resizeOrigStartMin;
            newEnd = Math.Clamp(snapped, _resizeOrigStartMin + 5, _resizeMaxBound);
        }

        _resizeCurrentStartMin = newStart;
        _resizeCurrentEndMin = newEnd;

        var pxPerHour = _vm.PxPerHourValue;
        _resizeCandidateBlock.Top = newStart / 60.0 * pxPerHour;
        _resizeCandidateBlock.Height = Math.Max(22, (newEnd - newStart) / 60.0 * pxPerHour);
        _resizeCandidateBlock.PreviewTimeText = $"{Clock(newStart)}–{Clock(newEnd)}";

        if (_resizePill is not null)
        {
            if (_resizePill.Child is TextBlock label)
                label.Text = $"{Clock(newStart)}–{Clock(newEnd)} · {FormatDuration(newEnd - newStart)}";

            _resizePill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var edgeY = (_resizeTopEdge ? newStart : newEnd) / 60.0 * pxPerHour;
            var origin = BodyScroll?.TranslatePoint(new Point(0, 0), this) ?? default;
            var blockScreenY = origin.Y + edgeY - (BodyScroll?.VerticalOffset ?? 0);
            var pillY = _resizeTopEdge
                ? blockScreenY - _resizePill.DesiredSize.Height - 6
                : blockScreenY + 6;
            pillY = Math.Clamp(pillY, 44, Math.Max(44, ActualHeight - 48));
            var pillX = Math.Clamp(p.X + 14, 16, Math.Max(16, ActualWidth - _resizePill.DesiredSize.Width - 16));

            Canvas.SetLeft(_resizePill, pillX);
            Canvas.SetTop(_resizePill, pillY);
        }
    }

    private void EndBlockResize(bool restoreVisual)
    {
        if (_resizeCandidateBlock is not null)
        {
            _resizeCandidateBlock.PreviewTimeText = null;
            if (restoreVisual)
            {
                var pxPerHour = _vm.PxPerHourValue;
                _resizeCandidateBlock.Top = _resizeOrigStartMin / 60.0 * pxPerHour;
                _resizeCandidateBlock.Height = Math.Max(22, (_resizeOrigEndMin - _resizeOrigStartMin) / 60.0 * pxPerHour);
            }
        }

        if (_resizePill is not null)
        {
            DragLayer.Children.Remove(_resizePill);
            _resizePill = null;
        }

        _resizingBlock = false;
        _resizeCandidateBlock = null;
        _pressedBlock = null;
        _pressedBlockElement = null;

        Mouse.OverrideCursor = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.Capture(null);
    }

    private static string FormatDuration(int minutes)
    {
        var h = minutes / 60;
        var m = minutes % 60;
        if (h == 0) return $"{m}分";
        return m == 0 ? $"{h}小时" : $"{h}小时{m}分";
    }

    private bool IsInsideBody(Point p)
    {
        if (BodyScroll is not { } body || body.ActualWidth <= 0 || body.ActualHeight <= 0) return false;

        var topLeft = body.TranslatePoint(new Point(0, 0), this);
        return new Rect(topLeft, body.RenderSize).Contains(p);
    }

    // ==================== 命中测试 ====================

    private LaneVM? HitLane(Point p)
    {
        if (!LanesHost.IsVisible) return null;

        foreach (var lane in _vm.OverviewLanes)
        {
            if (LanesHost.ItemContainerGenerator.ContainerFromItem(lane) is not FrameworkElement el) continue;
            if (!el.IsVisible) continue;

            var topLeft = el.TranslatePoint(new Point(0, 0), this);
            var rect = new Rect(topLeft, el.RenderSize);
            if (rect.Contains(p)) return lane;
        }

        return null;
    }

    private GoalVM? HitGoal(Point p)
    {
        if (!GoalsHost.IsVisible) return null;

        foreach (var goal in _vm.ActiveGoals)
        {
            if (GoalsHost.ItemContainerGenerator.ContainerFromItem(goal) is not FrameworkElement el) continue;
            if (!el.IsVisible) continue;

            var topLeft = el.TranslatePoint(new Point(0, 0), this);
            var rect = new Rect(topLeft, el.RenderSize);
            if (rect.Contains(p)) return goal;
        }

        return null;
    }

    private QuadrantVM? HitQuadrant(Point p)
    {
        if (QuadrantsHost is not { IsVisible: true } qHost) return null;

        foreach (var quadrant in _vm.Quadrants)
        {
            if (qHost.ItemContainerGenerator.ContainerFromItem(quadrant) is not FrameworkElement el) continue;
            if (!el.IsVisible) continue;

            var topLeft = el.TranslatePoint(new Point(0, 0), this);
            var rect = new Rect(topLeft, el.RenderSize);
            if (rect.Contains(p)) return quadrant;
        }

        return null;
    }

    private ItemsControl? LaneItemsControl(LaneVM lane)
    {
        if (!LanesHost.IsVisible) return null;
        if (LanesHost.ItemContainerGenerator.ContainerFromItem(lane) is not FrameworkElement laneEl) return null;

        return FindDescendant<ItemsControl>(laneEl, ic => ReferenceEquals(ic.ItemsSource, lane.Items));
    }

    /// <summary>
    /// 落点在「去掉被拖那张之后」的第几位。不排自己：否则同一档位内向下拖会差一位。
    /// 比较的是布局位置（减掉开缝时的位移），否则卡片一让位就把落点算翻了。
    /// </summary>
    private int InsertIndex(LaneVM lane, Point p)
    {
        var itemsControl = LaneItemsControl(lane);
        if (itemsControl is null) return Math.Max(0, lane.Items.Count - 1);

        var source = _pressedTask is null ? -1 : lane.Items.IndexOf(_pressedTask);
        return InsertIndex(itemsControl, p, source);
    }

    private static IEnumerable<(int Index, FrameworkElement Container)> RealizedCards(ItemsControl items)
    {
        var panel = FindDescendant<VirtualizingStackPanel>(items, panel => panel.IsItemsHost);
        if (panel is null) yield break;
        foreach (FrameworkElement container in panel.Children)
        {
            var index = items.ItemContainerGenerator.IndexFromContainer(container);
            if (index >= 0) yield return (index, container);
        }
    }

    private int InsertIndex(ItemsControl items, Point p, int source)
    {
        var insertion = 0;
        foreach (var (i, container) in RealizedCards(items))
        {
            var shift = _gapTargets.ContainsKey(container) && container.RenderTransform is TranslateTransform t ? t.Y : 0;
            var center = container.TranslatePoint(new Point(0, 0), this).Y - shift + container.ActualHeight / 2;
            insertion = i;
            if (p.Y < center) break;
            insertion++;
        }
        return source >= 0 && insertion > source ? insertion - 1 : insertion;
    }

    // ==================== 拖拽开缝（手机桌面拖图标那种手感） ====================

    /// <summary>
    /// 目标位置之后的卡片滑开一个卡高，让出一个空位。
    /// 同一档位内是「先抽出、再插入」：往下的拖动会让中间那些卡片上滑补齐，反之亦然。
    /// </summary>
    private void UpdateGaps(LaneVM? lane, Point p)
    {
        var itemsControl = lane is null ? null : LaneItemsControl(lane);

        if (itemsControl is null || _pressedTask is null || _pressedCard is null)
        {
            ClearGaps();
            return;
        }

        if (!ReferenceEquals(itemsControl, _gapItems))
        {
            ClearGaps();
            _gapItems = itemsControl;
        }

        var step = Math.Max(8, _pressedCard.ActualHeight + 8); // CardBorder 的下边距是 8
        var source = lane!.Items.IndexOf(_pressedTask);
        var index = InsertIndex(itemsControl, p, source);
        foreach (var (i, container) in RealizedCards(itemsControl))
        {
            var target = 0d;
            if (i != source)
            {
                var index2 = source >= 0 && i > source ? i - 1 : i;
                if (source < 0)
                    target = index2 >= index ? step : 0;                       // 跨档位：往下推开
                else if (index > source)
                    target = index2 >= source && index2 < index ? -step : 0;   // 往下拖：中间的往上补
                else if (index < source)
                    target = index2 >= index && index2 < source ? step : 0;    // 往上拖：中间的往下让
            }
            ShiftTo(container, target);
        }
    }

    private void ShiftTo(FrameworkElement element, double target)
    {
        if (Math.Abs(_gapTargets.GetValueOrDefault(element) - target) < 0.5) return;

        _gapTargets[element] = target;

        if (element.RenderTransform is not TranslateTransform transform)
        {
            transform = new TranslateTransform();
            element.RenderTransform = transform;
        }

        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(target, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    /// <summary>松手 / 离开档位：把所有位移清掉。重建列表后也要再清一遍，防止容器复用把偏移带过去。</summary>
    private void ClearGaps()
    {
        foreach (var element in _gapTargets.Keys)
        {
            if (element.RenderTransform is not TranslateTransform transform) continue;

            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;
        }

        _gapTargets.Clear();
        _gapItems = null;
    }

    private void ResetAllShifts()
    {
        ClearGaps();

        foreach (var lane in _vm.OverviewLanes)
        {
            var itemsControl = LaneItemsControl(lane);
            if (itemsControl is null) continue;

            foreach (var (_, container) in RealizedCards(itemsControl))
            {
                if (container.RenderTransform is not TranslateTransform transform) continue;

                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = 0;
            }
        }
    }

    // ==================== 视觉树工具 ====================

    private Point ToTreeEditorCanvasPoint(Point windowPoint)
    {
        if (TreeEditorViewport is not { } vp) return windowPoint;
        var vpPt = TranslatePoint(windowPoint, vp);
        var zoom = Math.Max(0.1, _vm.GoalTreeEditor.Zoom);
        return new Point(
            (vpPt.X - _vm.GoalTreeEditor.PanX) / zoom,
            (vpPt.Y - _vm.GoalTreeEditor.PanY) / zoom);
    }

    private static GoalPortSide ParsePortSide(string? uid) => (uid ?? "").Trim() switch
    {
        "Top" => GoalPortSide.Top,
        "Right" => GoalPortSide.Right,
        "Bottom" => GoalPortSide.Bottom,
        "Left" => GoalPortSide.Left,
        _ => GoalPortSide.Auto
    };

    private (GoalNodeVM? Node, GoalPortSide Side) HitTreeEditorTargetNode(Point canvasPoint, GoalNodeVM? exclude)
    {
        var goal = _vm.GoalTreeEditor.Goal;
        if (goal is null) return (null, GoalPortSide.Auto);

        foreach (var node in goal.AllCanvasNodes)
        {
            if (node.IsRoot || ReferenceEquals(node, exclude)) continue;
            var hitRect = new Rect(node.X - 14, node.Y - 14, node.Width + 28, node.Height + 28);
            if (hitRect.Contains(canvasPoint))
                return (node, node.NearestPortSide(canvasPoint));
        }

        return (null, GoalPortSide.Auto);
    }

    private void CommitAnyEdgeLabelEdit()
    {
        var goal = _vm.GoalTreeEditor.Goal;
        if (goal is null) return;
        foreach (var edge in goal.Edges)
        {
            if (edge.IsEditingLabel)
                _vm.GoalTreeEditor.CommitEdgeLabelEdit(edge);
        }
    }

    private void CommitCardGoalNodeDrag(GoalNodeVM node)
    {
        var goal = node.Owner;
        var (sx, sy) = goal.NormalizeMinBounds();
        if (sx > 0 || sy > 0)
        {
            goal.ViewPanX -= sx * goal.ViewZoom;
            goal.ViewPanY -= sy * goal.ViewZoom;
        }
        _vm.OnGoalStructureChanged(rebuildTimelineAndCards: false);
    }

    private static bool IsInteractive(DependencyObject? source)
    {
        var d = source;
        while (d is not null)
        {
            if (d is ButtonBase or TextBoxBase or Thumb or ListBoxItem) return true;

            // 滚动条上的任何一个位置都不该变成「在空白处按住」——
            // 否则拖滚动条会被当成拖时间段，凭空建出一条日程。
            if (d is ScrollBar) return true;

            d = VisualTreeHelper.GetParent(d);
        }

        return false;
    }

    private bool IsInsideElement(Point p, FrameworkElement? element)
    {
        if (element is null || !element.IsVisible || element.ActualWidth <= 0 || element.ActualHeight <= 0) return false;
        var topLeft = element.TranslatePoint(new Point(0, 0), this);
        return new Rect(topLeft, element.RenderSize).Contains(p);
    }

    private void CancelActiveInteractions()
    {
        CancelPendingExpand();
        StopZoomAnimation();
        StopScrollAnimation();
        ResetTimelineVerticalEdgeFeedback();
        StopTagDetailScrollAnimation();
        _spacePanKeyDown = false;
        if (_goalPanTarget != GoalCanvasTarget.None) EndGoalCanvasPan();
        if (_draggingEditorPort)
        {
            _draggingEditorPort = false;
            _vm.GoalTreeEditor.CancelPortDrag();
            if (IsMouseCaptured) ReleaseMouseCapture();
            Mouse.Capture(null);
        }
        if (_draggingCardGoalNode)
        {
            _draggingCardGoalNode = false;
            _pressedCardGoalNode = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Mouse.Capture(null);
        }
        else
        {
            _pressedCardGoalNode = null;
        }
        if (_draggingEditorNode)
        {
            _draggingEditorNode = false;
            _pressedEditorNode = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Mouse.Capture(null);
        }
        _pressedPickerNode = null;
        if (_panning) EndPan();
        else UpdatePanCursor();
        if (_resizingBlock) EndBlockResize(restoreVisual: true);
        _resizeCandidateBlock = null;
        if (_dragging) CancelDrag();
        if (_draggingPreset) EndPresetDrag();
        if (_draggingBlock) EndBlockDrag();
        if (_creating)
        {
            if (_createGhost is not null)
            {
                DragLayer.Children.Remove(_createGhost);
                _createGhost = null;
            }
            _creating = false;
            _createAnchorSnappedToNow = false;
        }

        ResetPressedVisuals();
    }

    private void ResetPressedVisuals()
    {
        if (_pressedCard is not null) Motion.AnimateScale(_pressedCard, 1.0, Motion.S);
        if (_pressedTagCard is not null) Motion.AnimateScale(_pressedTagCard, 1.0, Motion.S);
        if (_pressedPersonCard is not null) Motion.AnimateScale(_pressedPersonCard, 1.0, Motion.S);
        if (_pressedLocationCard is not null) Motion.AnimateScale(_pressedLocationCard, 1.0, Motion.S);
        if (_pressedGoalPageCard is not null) Motion.AnimateScale(_pressedGoalPageCard, 1.0, Motion.S);
        if (_pressedPresetElement is not null) Motion.AnimateScale(_pressedPresetElement, 1.0, Motion.S);
        if (_pressedBlockElement is not null) Motion.AnimateScale(_pressedBlockElement, 1.0, Motion.S);
    }

    // ==================== 页面 / 弹窗 / 提示动效 ====================

    private void AnimateActivePage()
    {
        FrameworkElement? page = _vm.SelectedNav.Kind switch
        {
            PageKind.Overview => PageOverview,
            PageKind.Timeline => PageTimeline,
            PageKind.Goals => PageGoals,
            PageKind.Tags => PageTags,
            PageKind.Eisenhower => PageEisenhower,
            PageKind.Focus => PageFocus,
            PageKind.Deadlines => PageDeadlines,
            PageKind.Future => PageFuture,
            PageKind.Overdue => PageOverdue,
            _ => null
        };

        if (page is null) return;

        page.BeginAnimation(OpacityProperty, null);
        page.Opacity = 0;

        if (page.RenderTransform is TranslateTransform shift)
        {
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            shift.Y = 8;
            Motion.AnimateOffsetY(shift, 0, Motion.M);
        }

        Motion.AnimateOpacity(page, 1, Motion.M);
    }

    private static T? FindAncestorOfType<T>(DependencyObject? origin) where T : DependencyObject
    {
        var d = origin;
        while (d is not null)
        {
            if (d is T match) return match;
            d = GetParentNode(d);
        }
        return null;
    }

    private void AnimateModalVisibility(
        Grid layer,
        Border scrim,
        FrameworkElement dialog,
        ContentControl bodyHost,
        string templateKey,
        bool open,
        Func<bool> isStillOpen,
        bool keepTemplate = false,
        Action? onClosed = null)
    {
        if (open) EnsureTemplateLoaded(bodyHost, templateKey);
        TransitionLayer(layer, scrim, dialog, open, () =>
        {
            if (isStillOpen()) return;
            if (!keepTemplate) bodyHost.Template = null;
            onClosed?.Invoke();
        });
    }

    private static void TransitionLayer(Grid layer, Border scrim, FrameworkElement dialog, bool open, Action? onClosed = null)
    {
        var fresh = layer.Visibility != Visibility.Visible;
        if (open) layer.Visibility = Visibility.Visible;
        layer.IsHitTestVisible = open;
        if (open && fresh && dialog.ActualWidth == 0 && SystemParameters.ClientAreaAnimation)
        {
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (layer.Visibility == Visibility.Visible && layer.IsHitTestVisible)
                    Motion.TransitionDialog(dialog, true, true, scrim);
            }));
            return;
        }
        Motion.TransitionDialog(dialog, open, fresh, scrim, () =>
        {
            if (layer.IsHitTestVisible) return;
            layer.Visibility = Visibility.Collapsed;
            onClosed?.Invoke();
        });
    }

    private void ShowToast(string message, bool highlight)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ShowToast(message, highlight));
            return;
        }

        _toastSeq++;
        _toastTimer.Stop();

        ToastText.Text = message;
        ToastDot.SetResourceReference(Shape.FillProperty, highlight ? "Warning" : "Accent");
        ToastPill.Visibility = Visibility.Visible;

        ToastPill.BeginAnimation(OpacityProperty, null);
        ToastShift.BeginAnimation(TranslateTransform.YProperty, null);
        ToastPill.Opacity = 0;
        ToastShift.Y = 8;

        Motion.AnimateOpacity(ToastPill, 1, Motion.S);
        Motion.AnimateOffsetY(ToastShift, 0, Motion.S);
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        var seq = _toastSeq;

        Motion.AnimateOffsetY(ToastShift, 4, TimeSpan.FromMilliseconds(180), Motion.EaseIn);
        Motion.AnimateOpacity(ToastPill, 0, TimeSpan.FromMilliseconds(180), Motion.EaseIn, () =>
        {
            if (seq == _toastSeq) ToastPill.Visibility = Visibility.Collapsed;
        });
    }

    private void OnTaskTouched(TaskVM task)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            FrameworkElement? target = null;

            if (_vm.IsTagDetailOpen)
                target = FindDescendant<Border>(TagDetailDaysHost, b => Equals(b.Tag, "tagtaskcard") && ReferenceEquals(b.DataContext, task));
            else if (_vm.IsOverview)
                target = FindDescendant<Border>(LanesHost, b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, task));
            else if (_vm.IsDeadlines)
                target = FindDescendant<Border>(DeadlinesHost, b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, task));
            else if (_vm.IsFuture)
                target = FindDescendant<Border>(FutureHost, b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, task));
            else if (_vm.IsOverduePage)
                target = FindDescendant<Border>(OverdueHost, b => Equals(b.Tag, "card") && ReferenceEquals(b.DataContext, task));
            else if (_vm.IsEisenhower)
                target = FindDescendant<Border>(QuadrantsHost, b => Equals(b.Tag, "boardrow") && ReferenceEquals(b.DataContext, task));
            else if (_vm.IsTimeline)
                target = FindDescendant<Border>(DaysHost, b => Equals(b.Tag, "block") &&
                    b.DataContext is TimelineBlockVM blk && ReferenceEquals(blk.Task, task));

            if (target is null) return;

            var scale = Motion.EnsureScale(target);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = 0.96;
            scale.ScaleY = 0.96;
            Motion.AnimateScale(target, 1.0, TimeSpan.FromMilliseconds(180));
        }), DispatcherPriority.Loaded);
    }

    private static DependencyObject? FindAncestorTag(DependencyObject? source, string tag)
    {
        var d = source;
        while (d is not null)
        {
            if (d is FrameworkElement fe && Equals(fe.Tag, tag)) return d;
            d = GetParentNode(d);
        }

        return null;
    }

    private static T? FindDataContext<T>(DependencyObject? source) where T : class
    {
        var d = source;
        while (d is not null)
        {
            if (d is FrameworkElement { DataContext: T match }) return match;
            d = VisualTreeHelper.GetParent(d);
        }

        return null;
    }

    private static T? FindDescendant<T>(DependencyObject? root, Func<T, bool>? match = null) where T : DependencyObject
    {
        if (root is null) return null;
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var count = VisualTreeHelper.GetChildrenCount(current);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(current, i);
                if (child is T typed && (match is null || match(typed))) return typed;
                queue.Enqueue(child);
            }
        }

        return null;
    }
}
