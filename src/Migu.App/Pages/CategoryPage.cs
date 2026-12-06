using Migu.App.Ui;

namespace Migu.App.Pages;

/// <summary>A page that is one tweak category: Windows, Network, App Tuner.</summary>
public sealed class CategoryPage : PageBase
{
    readonly string _id;

    public CategoryPage(string id) { _id = id; }

    public override void Build()
    {
        var list = new TweakList(_id);
        var refresh = new Btn(L.T("common.refresh"), "refresh", BtnKind.Ghost) { Busy = State.Detecting };
        refresh.Click += async () => { refresh.Busy = true; await State.RefreshStatuses(); refresh.Busy = false; };
        var icon = _id switch { "network" => "wifi", "apps" => "layers", _ => _id };
        Pin(U.PageHeader(icon, L.T("nav." + _id), L.T(_id + ".subtitle"), refresh));
        Pin(list.Toolbar);
        Add(list);
        On(() => State.Changed += list.Update, () => State.Changed -= list.Update);
    }
}
