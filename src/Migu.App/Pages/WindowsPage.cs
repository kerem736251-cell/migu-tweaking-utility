using Migu.App.Ui;

namespace Migu.App.Pages;

public sealed class WindowsPage : PageBase
{
    public override void Build()
    {
        var list = new TweakList("windows");
        var refresh = new Btn(L.T("common.refresh"), "refresh", BtnKind.Ghost) { Busy = State.Detecting };
        refresh.Click += async () => { refresh.Busy = true; await State.RefreshStatuses(); refresh.Busy = false; };
        Add(U.PageHeader("windows", L.T("nav.windows"), L.T("windows.subtitle"), new SearchBox(null, q => list.Search = q), refresh));
        Add(list);
        On(() => State.Changed += list.Update, () => State.Changed -= list.Update);
    }
}
