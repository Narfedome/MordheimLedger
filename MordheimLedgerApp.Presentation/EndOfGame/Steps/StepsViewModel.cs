using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>ViewModel d'un groupe d'étapes de la Fin de partie : il lit le brouillon de la session à son stade, n'y publie
/// que ses décisions (<see cref="Contributors"/>) et fournit ses écritures de Terminer (<see cref="SaveSteps"/>).</summary>
public abstract class StepsViewModel : ObservableObject
{
    protected StepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs)
    {
        Session = session;
        Loc = loc;
        Dialogs = dialogs;
    }

    public ILocalizer Loc { get; }

    public EndOfGameSession Session { get; }

    protected IEndOfGameDialogs Dialogs { get; }

    /// <summary>Suivant est-il permis sur cette étape du groupe ? Pose les messages d'erreur des saisies manquantes.</summary>
    public virtual bool CanGoNext(StepKind kind) => true;

    /// <summary>Le joueur quitte cette étape par Précédent.</summary>
    public virtual void OnLeavingBack(StepKind kind) { }

    public abstract IEnumerable<IDraftContributor> Contributors { get; }

    public abstract IEnumerable<SaveStep> SaveSteps { get; }

    /// <summary>Pose l'erreur d'une saisie manquante ; vrai si la saisie est là.</summary>
    protected static bool Require(bool isMissing, Action setError)
    {
        if (isMissing) setError();
        return !isMissing;
    }
}
