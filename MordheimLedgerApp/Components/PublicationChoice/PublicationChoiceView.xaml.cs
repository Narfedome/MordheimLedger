namespace MordheimLedgerApp.Components;

public partial class PublicationChoiceView : ContentView
{
    public static readonly BindableProperty ChoiceProperty =
        BindableProperty.Create(nameof(Choice), typeof(PublicationChoice), typeof(PublicationChoiceView),
            propertyChanged: (b, _, n) => ((PublicationChoiceView)b).OnChoiceChanged(n as PublicationChoice));

    public PublicationChoice? Choice
    {
        get => (PublicationChoice?)GetValue(ChoiceProperty);
        set => SetValue(ChoiceProperty, value);
    }

    public PublicationChoiceView()
    {
        InitializeComponent();
    }

    private void OnChoiceChanged(PublicationChoice? choice)
    {
        var showsGrade = choice?.ShowsGrade ?? true;
        Layout.ColumnDefinitions = showsGrade
            ? new ColumnDefinitionCollection(new ColumnDefinition(new GridLength(2, GridUnitType.Star)), new ColumnDefinition(GridLength.Star))
            : new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star));
    }
}
