using System;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;

namespace CodexRing;

sealed class RingSurface : Grid
{
    public Action? Press, OpenMenu, CloseMenu;
    public Func<bool>? MenuOpen;
    protected override AutomationPeer OnCreateAutomationPeer() => new SurfacePeer(this);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter) Press?.Invoke();
        else if (e.Key==Key.Apps || e.Key==Key.F10 && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            OpenMenu?.Invoke();
        else { base.OnKeyDown(e); return; }
        e.Handled = true;
    }

    sealed class SurfacePeer(RingSurface owner) : FrameworkElementAutomationPeer(owner),
        IInvokeProvider, IExpandCollapseProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(RingSurface);
        public override object? GetPattern(PatternInterface pattern) =>
            pattern is PatternInterface.Invoke or PatternInterface.ExpandCollapse ? this : base.GetPattern(pattern);
        public void Invoke() => owner.Dispatcher.BeginInvoke(() => owner.Press?.Invoke());
        public void Expand() => owner.Dispatcher.BeginInvoke(() => owner.OpenMenu?.Invoke());
        public void Collapse() => owner.Dispatcher.BeginInvoke(() => owner.CloseMenu?.Invoke());
        public ExpandCollapseState ExpandCollapseState => owner.MenuOpen?.Invoke() == true ?
            ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
    }
}
