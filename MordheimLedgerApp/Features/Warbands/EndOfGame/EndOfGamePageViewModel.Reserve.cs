using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Réserve d'équipement de la bande : UNE seule source de vérité pour tout le wizard (2026-09-25,
/// retour utilisateur - "le tout c'est qu'on ait qu'une seule source de vérité", fin de l'unification
/// commencée le 2026-09-23 avec ReserveCollection).
///
/// **Principe** : la réserve n'est jamais stockée ni mutée par une étape. _session.Draft la RECALCULE à
/// chaque lecture à partir de l'instantané d'ouverture (_session.Opening) et de toutes les décisions du
/// wizard, enregistrées comme contributeurs du brouillon (StartSession), dans l'ordre du livre :
/// 1. sorties d'avant-Exploration sur la réserve d'origine - "Céder du matériel" (Où est l'Argent ?,
///    MercenaryStepsViewModel) et paiement d'un Dramatis Persona en objet (Johann) ;
/// 2. apports - Exploration, Récompenses du scénario, objets rares achetés (groupe Commerce), équipement
///    rendu par les renvois, achats de l'étape Achat/Vente ;
/// 3. ventes (groupe Commerce) ;
/// 4. recrutement (groupe Recrutement) - réserve consommée par les vétérans, puis par les nouvelles recrues ;
/// 5. déplacements de Réallouer (groupe Commerce).
/// Chaque étape lit la réserve à SON stade (DraftStage) : la Vente voit l'état avant ventes, le
/// Recrutement l'état après ventes, Réallouer l'état final. Plus aucune copie propre à une étape, plus
/// aucun instantané qui ignore une décision prise ailleurs.
///
/// **Persistance** : une seule écriture à Terminer, ReserveSaveStep, qui compare la réserve finale à
/// l'instantané d'ouverture (ligne réelle réduite/supprimée, ligne nouvelle créée). Les autres Apply*Async
/// ne touchent plus du tout WarbandEquipment - seulement l'équipement porté par les guerriers, la
/// trésorerie et l'historique.
///
/// **Retour en arrière** : une décision qui vise une ligne précise (vente, déplacement de Réallouer)
/// retient sa clé (ReserveLineKey). Pour qu'un changement fait plus haut ne la laisse jamais pointer vers
/// un objet disparu, quitter Achat/Vente ou Réallouer par Précédent annule ces décisions (voir Back()) ;
/// ce qu'une recrue prend dans la réserve est recalculé en direct (RecruitmentStepsViewModel),
/// jamais figé. RemoveByKey reste tolérant par sécurité.</summary>
public partial class EndOfGamePageViewModel
{
    private RecapStepsViewModel _recap = null!;

    /// <summary>Groupe Récapitulatif, lu par la vue Récap ; notifié : réaffecté à chaque nouvelle session (StartSession).</summary>
    public RecapStepsViewModel Recap
    {
        get => _recap;
        private set => SetProperty(ref _recap, value);
    }

    /// <summary>Nouvelle session sur cet instantané, et nouveaux groupes Résultat, Blessures, Exploration, Mercenaires, Commerce, Recrutement et Récap dessus, avec les
    /// décisions de la page et des groupes comme contributeurs du brouillon, dans l'ordre du livre (ceux du groupe Blessures,
    /// qui portent sur ses lignes de guerriers, sont enregistrés au chargement). Trésorerie : scénario, Blessures et captifs
    /// au stade AfterInjuries, gains et dépenses jusqu'à l'Exploration à AfterExploration, Mercenaires à BeforeSales, recrutement
    /// et commerce à Final - le solde de la page est celui du brouillon final. Une décision d'un groupe relit le solde de
    /// la page.</summary>
    private EndOfGameSession StartSession(WarbandSnapshot opening)
    {
        var session = new EndOfGameSession(opening);
        var connected = new LobbyConnectedGame(_lobby, opening.WarbandId);
        _connectedGame = connected;
        if (Result is not null)
        {
            Result.PropertyChanged -= OnResultPropertyChanged;
            Result.Dispose();
        }
        Result = CreateResult(session, connected);
        if (Advances is not null)
        {
            Advances.PromotedHeroRowAdded -= OnPromotedHeroRowAdded;
            Advances.PromotedHeroRowRemoved -= OnPromotedHeroRowRemoved;
        }
        Advances = CreateAdvances(session);
        Injuries?.Dispose();
        Injuries = CreateInjuries(session, connected);
        if (Mercenaries is not null) Mercenaries.PropertyChanged -= OnMercenariesPropertyChanged;
        Mercenaries = CreateMercenaries(session, connected);
        Mercenaries.IsPersonaRecruitedThisGame = id => Trading.IsPersonaRecruited(id);
        if (Exploration is not null) Exploration.PropertyChanged -= OnExplorationPropertyChanged;
        Exploration = CreateExploration(session);
        if (Trading is not null) Trading.PropertyChanged -= OnTradingPropertyChanged;
        Trading = CreateTrading(session);
        if (Recruitment is not null) Recruitment.PropertyChanged -= OnRecruitmentPropertyChanged;
        Recruitment = CreateRecruitment(session);
        var groups = new EndOfGameGroups(Result, Injuries, Advances, Exploration, Trading, Mercenaries, Recruitment);
        _roster = new EndOfGameRoster(Loc, groups);
        // En dernier : il relit les décisions de tous les autres groupes et ne contribue pas au brouillon.
        Recap = new RecapStepsViewModel(session, Loc, _dialogs, _warbandService, groups);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EndOfGameSession.Draft)) NotifyTreasuryChanged();
        };

        foreach (var contributor in Exploration.Contributors)
            session.Register(contributor);
        foreach (var contributor in Mercenaries.Contributors)
            session.Register(contributor);
        foreach (var contributor in Trading.Contributors)
            session.Register(contributor);
        // Apports à la réserve dans l'ordre des étapes : Exploration, scénario (groupe Résultat), objets rares achetés
        // (groupe Commerce), renvois (groupe Recrutement), achats (groupe Commerce).
        session.Register(Exploration.ReserveItemsContributor);
        foreach (var contributor in Result.Contributors)
            session.Register(contributor);
        foreach (var contributor in Trading.ReserveContributors)
            session.Register(contributor);
        session.Register(Recruitment.DismissalContributor);
        foreach (var contributor in Trading.EquipmentContributors)
            session.Register(contributor);
        foreach (var contributor in Recruitment.Contributors)
            session.Register(contributor);
        return session;
    }
}
