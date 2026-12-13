using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands;

/// <summary>
/// Ligne de la liste des bandes : porte l'état de sélection en plus du modèle, la sélection n'étant
/// pas gérée par le CollectionView natif (son rendu diverge trop entre Windows et Android) - cf.
/// SelectionMarkerStyle dans Styles.xaml.
/// </summary>
public partial class WarbandRow : ObservableObject
{
    public Warband Warband { get; }
    public string Name => Warband.Name;

    /// <summary>Clés du bouton de la ligne (libellé, nom accessible) selon ce qu'il fait : consulter une bande archivée,
    /// reprendre la partie connectée, ou jouer.</summary>
    private (string Text, string AccessibleName) OpenButtonKeys =>
        IsArchived ? ("BtnView", "A11yViewWarband")
        : CanResume ? ("LobbyResume", "A11yResumeWarband")
        : ("BtnPlay", "A11yPlayWarband");

    /// <summary>Nom accessible du bouton Jouer de la ligne : « Jouer, Les Roses Sanglantes » (un simple « Jouer »
    /// répété sur chaque ligne ne dit pas laquelle).</summary>
    public string PlayAccessibleName => string.Format(LocalizationService.Instance[OpenButtonKeys.AccessibleName], Name);

    /// <summary>Bande archivée (onglet « Archivées ») : le bouton de la ligne la consulte au lieu de la jouer.</summary>
    public bool IsArchived => Warband.IsArchived;

    public string OpenButtonText => LocalizationService.Instance[OpenButtonKeys.Text];

    /// <summary>Hôte de la partie connectée que cette bande peut reprendre (appli relancée pendant la partie, décision 6) :
    /// ligne ambre « Partie connectée chez … » et « Reprendre » au lieu de « Jouer ». Null sinon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanResume), nameof(ResumeWhereText), nameof(OpenButtonText), nameof(PlayAccessibleName))]
    private string? resumeHostName;

    public bool CanResume => ResumeHostName is not null;

    public string ResumeWhereText => CanResume ? string.Format(LocalizationService.Instance["LobbyResumeWhere"], ResumeHostName) : string.Empty;

    /// <summary>Ligne secondaire : type de bande · Valeur, ou date d'archivage pour une bande archivée.</summary>
    public string Subtitle => IsArchived && Warband.ArchivedAt is { } at
        ? string.Format(LocalizationService.Instance["WarbandArchivedOnFormat"], ArchetypeName,
            at.ToString("d MMM yyyy", LocalizationService.Instance.Culture))
        : $"{ArchetypeName} · {RatingDisplay}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle))]
    private string archetypeName = string.Empty;

    /// <summary>Rulebook "calculate the warband rating" - see IWarbandService.GetWarbandRatingAsync.
    /// Fetched alongside ArchetypeName at list-load time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RatingDisplay), nameof(Subtitle))]
    private int rating;

    public string RatingDisplay => string.Format(LocalizationService.Instance["WarbandRatingDisplay"], Rating);

    [ObservableProperty]
    private bool isSelected;

    public WarbandRow(Warband warband) => Warband = warband;
}
