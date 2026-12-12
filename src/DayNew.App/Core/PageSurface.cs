using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace DayNew.Core;

public sealed class PageSurface : Grid
{
    public PageSurface()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (UIElementAutomationPeer.FromElement(this) is not PagePeer peer) return;
            peer.Refresh();
        };
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PagePeer(this);

    private sealed class PagePeer(PageSurface owner) : FrameworkElementAutomationPeer(owner)
    {
        public void Refresh()
        {
            ResetChildrenCache();
            InvalidatePeer();
        }

        protected override string GetClassNameCore() => nameof(PageSurface);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override List<AutomationPeer>? GetChildrenCore() => Owner.IsVisible ? base.GetChildrenCore() : null;
    }
}
