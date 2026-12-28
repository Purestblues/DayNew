using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using DayNew.Core;
using DayNew.ViewModels;

namespace DayNew.Views;

public sealed class TimelineCard : SquircleBorder
{
    public TimelineCard()
    {
        AdaptiveShortRadius = true;
        ClipToCorner = true;
    }

    public event EventHandler? EditRequested;

    protected override AutomationPeer OnCreateAutomationPeer() => new CardPeer(this);

    private void RequestEdit() => EditRequested?.Invoke(this, EventArgs.Empty);

    private sealed class CardPeer(TimelineCard card) : FrameworkElementAutomationPeer(card), IInvokeProvider
    {
        protected override string GetClassNameCore() => nameof(TimelineCard);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override List<AutomationPeer>? GetChildrenCore() => null;

        protected override string GetNameCore() => ((TimelineCard)Owner).DataContext is TimelineBlockVM block
            ? $"{block.Task.Due:M月d日} {block.TimeText} {block.Title}" : base.GetNameCore();

        protected override string GetHelpTextCore() => ((TimelineCard)Owner).DataContext is TimelineBlockVM block
            ? $"{block.Task.MetaText} {block.Task.RemindLabel} {block.BlockToolTip}" : base.GetHelpTextCore();

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

        public void Invoke()
        {
            var owner = (TimelineCard)Owner;
            if (!owner.IsEnabled) throw new ElementNotEnabledException();
            owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (owner.IsVisible && owner.IsEnabled) owner.RequestEdit();
            }));
        }
    }
}
