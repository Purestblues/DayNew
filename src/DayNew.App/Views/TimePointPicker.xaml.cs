using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DayNew.Core;

namespace DayNew.Views;

/// <summary>
/// Nord Frost 风格轻量时间点选择器：保留直接键盘键入 HH:mm 与上下键 ±5 分钟微调，
/// 点击时钟图标或 Alt+Down 弹出小时/分钟双列快选面板（Esc 优先关闭 Popup 不误关外层弹窗）。
/// </summary>
public partial class TimePointPicker : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(Text),
            typeof(string),
            typeof(TimePointPicker),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty Allow2400Property =
        DependencyProperty.Register(
            nameof(Allow2400),
            typeof(bool),
            typeof(TimePointPicker),
            new PropertyMetadata(false, OnAllow2400Changed));

    public static readonly DependencyProperty PickerAutomationIdProperty =
        DependencyProperty.Register(
            nameof(PickerAutomationId),
            typeof(string),
            typeof(TimePointPicker),
            new PropertyMetadata("", OnAutomationIdChanged));

    public static readonly DependencyProperty PickerNameProperty =
        DependencyProperty.Register(
            nameof(PickerName),
            typeof(string),
            typeof(TimePointPicker),
            new PropertyMetadata("时间点", OnAutomationNameChanged));

    public event KeyEventHandler? InputKeyDown;

    private bool _syncingLists;
    private int _selectedHour = 9;
    private int _selectedMinute;

    public TimePointPicker()
    {
        InitializeComponent();
        PopulateLists();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool Allow2400
    {
        get => (bool)GetValue(Allow2400Property);
        set => SetValue(Allow2400Property, value);
    }

    public string PickerAutomationId
    {
        get => (string)GetValue(PickerAutomationIdProperty);
        set => SetValue(PickerAutomationIdProperty, value);
    }

    public string PickerName
    {
        get => (string)GetValue(PickerNameProperty);
        set => SetValue(PickerNameProperty, value);
    }

    public bool IsPopupOpen => PickerPopup.IsOpen;

    public void ClosePopup() => PickerPopup.IsOpen = false;

    public void FocusInput()
    {
        InputBox.Focus();
        InputBox.SelectAll();
    }

    private static void OnAllow2400Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TimePointPicker picker) picker.PopulateLists();
    }

    private static void OnAutomationIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TimePointPicker picker && e.NewValue is string id && !string.IsNullOrEmpty(id))
        {
            AutomationProperties.SetAutomationId(picker.InputBox, id);
            AutomationProperties.SetAutomationId(picker.PickerToggleBtn, id + "_OpenBtn");
        }
    }

    private static void OnAutomationNameChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TimePointPicker picker && e.NewValue is string name && !string.IsNullOrEmpty(name))
        {
            AutomationProperties.SetName(picker.InputBox, name);
            AutomationProperties.SetName(picker.PickerToggleBtn, $"选择{name}");
        }
    }

    private void PopulateLists()
    {
        _syncingLists = true;
        try
        {
            var maxHour = Allow2400 ? 24 : 23;
            HourList.ItemsSource = Enumerable.Range(0, maxHour + 1).Select(h => $"{h:00}").ToList();
            MinuteList.ItemsSource = Enumerable.Range(0, 60).Select(m => $"{m:00}").ToList();
        }
        finally
        {
            _syncingLists = false;
        }
    }

    private void SyncSelectionFromText()
    {
        if (WorkHoursRules.TryParseMinutes(Text, Allow2400, out var mins))
        {
            _selectedHour = mins / 60;
            _selectedMinute = mins % 60;
        }
        else
        {
            _selectedHour = Math.Clamp(_selectedHour, 0, Allow2400 ? 24 : 23);
            _selectedMinute = _selectedHour == 24 ? 0 : Math.Clamp(_selectedMinute, 0, 59);
        }

        _syncingLists = true;
        try
        {
            HourList.SelectedIndex = Math.Clamp(_selectedHour, 0, HourList.Items.Count - 1);
            MinuteList.SelectedIndex = _selectedHour == 24 ? 0 : Math.Clamp(_selectedMinute, 0, 59);
            MinuteList.IsEnabled = _selectedHour != 24;
            if (HourList.SelectedItem is not null) HourList.ScrollIntoView(HourList.SelectedItem);
            if (MinuteList.SelectedItem is not null) MinuteList.ScrollIntoView(MinuteList.SelectedItem);
        }
        finally
        {
            _syncingLists = false;
        }
    }

    private void ApplySelectionToText()
    {
        if (_selectedHour == 24)
            _selectedMinute = 0;

        Text = $"{_selectedHour:00}:{_selectedMinute:00}";
    }

    private void PickerToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        PickerPopup.IsOpen = !PickerPopup.IsOpen;
    }

    private void PickerPopup_Opened(object sender, EventArgs e)
    {
        SyncSelectionFromText();
    }

    private void PickerPopup_Closed(object sender, EventArgs e)
    {
        // 保持干净无残留
    }

    private void PickerPopup_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            PickerPopup.IsOpen = false;
            e.Handled = true;
            InputBox.Focus();
        }
        else if (e.Key == Key.Enter)
        {
            PickerPopup.IsOpen = false;
            e.Handled = true;
        }
    }

    private void HourList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingLists || HourList.SelectedIndex < 0) return;
        _selectedHour = HourList.SelectedIndex;
        if (_selectedHour == 24)
        {
            _syncingLists = true;
            _selectedMinute = 0;
            MinuteList.SelectedIndex = 0;
            MinuteList.IsEnabled = false;
            _syncingLists = false;
        }
        else
        {
            MinuteList.IsEnabled = true;
        }
        ApplySelectionToText();
    }

    private void MinuteList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingLists || MinuteList.SelectedIndex < 0) return;
        if (_selectedHour == 24) return;
        _selectedMinute = MinuteList.SelectedIndex;
        ApplySelectionToText();
    }

    private void QuickMinute_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out var m)) return;
        if (_selectedHour == 24) _selectedHour = 23;
        _selectedMinute = m;
        _syncingLists = true;
        HourList.SelectedIndex = Math.Clamp(_selectedHour, 0, HourList.Items.Count - 1);
        MinuteList.SelectedIndex = m;
        MinuteList.IsEnabled = true;
        MinuteList.ScrollIntoView(MinuteList.SelectedItem);
        _syncingLists = false;
        ApplySelectionToText();
        PickerPopup.IsOpen = false;
        InputBox.Focus();
    }

    private void InputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && PickerPopup.IsOpen)
        {
            PickerPopup.IsOpen = false;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Down && (Keyboard.Modifiers & ModifierKeys.Alt) != 0)
        {
            PickerPopup.IsOpen = true;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Up || e.Key == Key.Down)
        {
            var maxMins = Allow2400 ? 1440 : 1439;
            var cur = WorkHoursRules.TryParseMinutes(Text, Allow2400, out var mins) ? mins : 9 * 60;
            var step = e.Key == Key.Up ? 5 : -5;
            var next = Math.Clamp(cur + step, 0, maxMins);
            Text = WorkHoursRules.FormatMinutes(next);
            InputBox.CaretIndex = Text.Length;
            e.Handled = true;
        }
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        InputKeyDown?.Invoke(sender, e);
    }

    private void InputBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (WorkHoursRules.TryParseMinutes(Text, Allow2400, out var mins))
            Text = WorkHoursRules.FormatMinutes(mins);
    }
}
