using System.Windows.Input;

namespace MordheimLedgerApp.Components;

/// <summary>Action secondaire d'un dialog, en texte souligné discret (« Plus tard »).</summary>
public partial class LinkButton : ContentView
{
    public LinkButton()
    {
        InitializeComponent();
    }

    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(nameof(Text), typeof(string), typeof(LinkButton), default(string));
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly BindableProperty CommandProperty =
        BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(LinkButton));
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>Repère des tests de bout en bout, posé sur le bouton qui reçoit l'appui.</summary>
    public string ButtonAutomationId
    {
        get => TapButton.AutomationId;
        set => TapButton.AutomationId = value;
    }
}
