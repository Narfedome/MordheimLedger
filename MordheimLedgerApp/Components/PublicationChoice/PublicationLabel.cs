using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Components;

/// <summary>Ligne discrète « Source : Mordheim Rulebook · Core » des récaps du Codex (XxxDetailDialog), masquée
/// quand l'entrée n'a pas de publication. Texte : Core.Rules.PublicationText.</summary>
public class PublicationLabel : Label
{
    public static readonly BindableProperty ItemProperty =
        BindableProperty.Create(nameof(Item), typeof(IPublished), typeof(PublicationLabel),
            propertyChanged: (b, _, n) => ((PublicationLabel)b).Refresh(n as IPublished));

    public IPublished? Item
    {
        get => (IPublished?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public PublicationLabel()
    {
        FontSize = 12;
        SetDynamicResource(TextColorProperty, "AppTextMuted");
        IsVisible = false;
    }

    private void Refresh(IPublished? item)
    {
        var text = item is null ? null : PublicationText.Format(item.Publication, item.Grade);
        Text = text is null ? null : string.Format(LocalizationService.Instance["PublicationLine"], text);
        IsVisible = text is not null;
    }
}
