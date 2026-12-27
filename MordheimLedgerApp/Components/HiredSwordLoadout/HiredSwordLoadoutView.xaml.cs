using System.Windows.Input;
using MordheimLedgerApp.Presentation.Components;

namespace MordheimLedgerApp.Components;

public partial class HiredSwordLoadoutView : ContentView
{
    public static readonly BindableProperty LoadoutProperty =
        BindableProperty.Create(nameof(Loadout), typeof(HiredSwordLoadoutPick), typeof(HiredSwordLoadoutView));

    public HiredSwordLoadoutPick? Loadout
    {
        get => (HiredSwordLoadoutPick?)GetValue(LoadoutProperty);
        set => SetValue(LoadoutProperty, value);
    }

    public static readonly BindableProperty ChangeCommandProperty =
        BindableProperty.Create(nameof(ChangeCommand), typeof(ICommand), typeof(HiredSwordLoadoutView));

    public ICommand? ChangeCommand
    {
        get => (ICommand?)GetValue(ChangeCommandProperty);
        set => SetValue(ChangeCommandProperty, value);
    }

    public static readonly BindableProperty ChangeCommandParameterProperty =
        BindableProperty.Create(nameof(ChangeCommandParameter), typeof(object), typeof(HiredSwordLoadoutView));

    public object? ChangeCommandParameter
    {
        get => GetValue(ChangeCommandParameterProperty);
        set => SetValue(ChangeCommandParameterProperty, value);
    }

    public HiredSwordLoadoutView()
    {
        InitializeComponent();
    }
}
